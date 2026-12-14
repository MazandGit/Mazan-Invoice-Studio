using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Services
{
    public static class ExcelArchive
    {
        public static string DefaultPath => Path.Combine(Database.DataDirectory, "InvoiceArchive.xlsx");

        public static string EffectivePath
        {
            get
            {
                var configured = Database.GetSetting("ArchivePath", "");
                return string.IsNullOrWhiteSpace(configured) ? DefaultPath : configured;
            }
        }

        public static void Upsert(Invoice invoice)
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));
            string path = EffectivePath;
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (string.IsNullOrWhiteSpace(directory))
                throw new InvalidOperationException("مسیر آرشیو معتبر نیست.");
            Directory.CreateDirectory(directory);

            using (var workbook = File.Exists(path) ? new XLWorkbook(path) : new XLWorkbook())
            {
                ApplyInvoice(workbook, invoice);
                workbook.SaveAs(path);
            }
        }

        public static int RebuildAll()
        {
            var uids = new List<string>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Uid FROM Invoices ORDER BY IssueDate,InvoiceNumber";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) uids.Add(reader.GetString(0));
            }

            string path = EffectivePath;
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (string.IsNullOrWhiteSpace(directory))
                throw new InvalidOperationException("مسیر آرشیو معتبر نیست.");
            Directory.CreateDirectory(directory);

            string temporary = Path.Combine(directory, Path.GetFileNameWithoutExtension(path) + ".rebuild-" + Guid.NewGuid().ToString("N") + Path.GetExtension(path));
            try
            {
                using (var workbook = new XLWorkbook())
                {
                    foreach (var uid in uids)
                    {
                        var invoice = Database.LoadInvoiceByUid(uid);
                        if (invoice != null) ApplyInvoice(workbook, invoice);
                    }
                    workbook.SaveAs(temporary);
                }

                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
            return uids.Count;
        }

        public static bool RemoveInvoice(string uid)
        {
            if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("شناسهٔ فاکتور الزامی است.", nameof(uid));
            string path = EffectivePath;
            if (!File.Exists(path)) return false;
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (string.IsNullOrWhiteSpace(directory)) throw new InvalidOperationException("مسیر آرشیو معتبر نیست.");
            string temporary = Path.Combine(directory, Path.GetFileNameWithoutExtension(path) + ".remove-" + Guid.NewGuid().ToString("N") + Path.GetExtension(path));
            try
            {
                using (var workbook = new XLWorkbook(path))
                {
                    foreach (string name in new[] { "فاکتورها", "خرید", "فروش", "بررسی نوع", "اقلام", "پرداخت‌ها", "تخصیص‌های بانکی" })
                        if (workbook.Worksheets.Contains(name)) RemoveRowsByUid(workbook.Worksheet(name), uid, 1);
                    workbook.SaveAs(temporary);
                }
                File.Replace(temporary, path, null);
                return true;
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static void ApplyInvoice(XLWorkbook workbook, Invoice invoice)
        {
            var lines = invoice.Lines.Where(x => !string.IsNullOrWhiteSpace(x.ProductName)).ToList();
            var main = GetSheet(workbook, "فاکتورها", new[]
            {
                "شناسه یکتا","شماره فاکتور","تاریخ","کد شخص","نام شخص","تلفن","تعداد اقلام","شرح اقلام",
                "مجموع تعداد سبد","وزن باسکول","وزن سبد","وزن افت","وزن خالص خام","وزن خالص صورتحسابی",
                "جمع اقلام","تخفیف","هزینه اضافی","مبلغ نهایی","مجموع پرداخت","مانده","وضعیت","توضیحات","نوع فاکتور","روش فروش","واحد پول","نرخ مالیات","مالیات","کرایه","نحوه کرایه","نحوه هزینه جانبی","کارمزد امانی","خالص صاحب بار","تعدیل گردکردن","پارامترهای دقیق","تاریخ میلادی"
            });

            decimal basketCount = 0m;
            decimal grossWeight = 0m;
            decimal tareTotal = 0m;
            decimal lossTotal = 0m;
            var description = new List<string>();
            foreach (var line in lines)
            {
                basketCount += line.BasketCount;
                grossWeight += line.GrossWeight;
                tareTotal += line.BasketTareTotal;
                lossTotal += line.LossWeight;
                description.Add(line.ProductName + " / " + line.BasketName + " / " +
                    line.BillableNetWeight.ToString("0.##", CultureInfo.InvariantCulture) + " kg");
            }

            object[] mainValues =
            {
                invoice.Uid, invoice.InvoiceNumber, JalaliDate.Format(invoice.IssueDate),
                invoice.CustomerCode, invoice.CustomerName, invoice.CustomerPhone, lines.Count,
                string.Join(" | ", description), basketCount, grossWeight, tareTotal, lossTotal,
                invoice.RawNetWeight, invoice.NetWeight, invoice.Subtotal, invoice.DiscountAmount,
                invoice.ExtraCost, invoice.Total, invoice.Paid, invoice.Balance, invoice.Status, invoice.Notes,
                invoice.Options.KindUnconfirmed?"تعیین نشده":invoice.Options.Kind=="purchase"?"خرید":"فروش",invoice.Options.SaleMode,invoice.Options.Currency,invoice.Options.TaxPercent,invoice.Financial.Tax,invoice.Options.Freight,invoice.Options.FreightTreatment,invoice.Options.ExtraTreatment,invoice.Financial.Commission,invoice.Financial.OwnerSettlement,invoice.Financial.RoundingDifference,invoice.Options.ToJson(),invoice.IssueDate.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)
            };
            WriteRow(main, FindOrAppendUniqueRow(main, invoice.Uid, 1), mainValues);
            FormatMainSheet(main);
            string reportName=invoice.Options.KindUnconfirmed?"بررسی نوع":invoice.Options.Kind=="purchase"?"خرید":"فروش",otherName=invoice.Options.Kind=="purchase"?"فروش":"خرید";
            if(reportName!="بررسی نوع" && workbook.Worksheets.Contains("بررسی نوع"))RemoveRowsByUid(workbook.Worksheet("بررسی نوع"),invoice.Uid,1);
            if(workbook.Worksheets.Contains(otherName))RemoveRowsByUid(workbook.Worksheet(otherName),invoice.Uid,1);
            var report=GetSheet(workbook,reportName,Enumerable.Range(1,mainValues.Length).Select(n=>main.Cell(1,n).GetString()).ToArray());
            WriteRow(report,FindOrAppendUniqueRow(report,invoice.Uid,1),mainValues);FormatMainSheet(report);

            var detailLines = GetSheet(workbook, "اقلام", new[]
            {
                "شناسه یکتا","شماره فاکتور","ردیف","نوع محصول / بار","نوع سبد","تعداد سبد",
                "وزن باسکول","وزن هر سبد","درصد افت","وزن سبد کل","وزن افت","وزن خالص خام",
                "وزن خالص صورتحسابی","فی","مبلغ"
            });
            RemoveRowsByUid(detailLines, invoice.Uid, 1);
            int row = NextRow(detailLines);
            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                WriteRow(detailLines, row++, new object[]
                {
                    invoice.Uid, invoice.InvoiceNumber, i + 1, line.ProductName, line.BasketName,
                    line.BasketCount, line.GrossWeight, line.TarePerBasket, line.LossPercent,
                    line.BasketTareTotal, line.LossWeight, line.NetWeight, line.BillableNetWeight,
                    line.Price, line.Amount
                });
            }
            FormatDetailSheet(detailLines, 15);

            var payments = GetSheet(workbook, "پرداخت‌ها", new[]
            {
                "شناسه یکتا","شماره فاکتور","ردیف","روش پرداخت","مبلغ","تاریخ و ساعت",
                "بانک","کد پیگیری","شماره چک","سررسید","توضیحات","وضعیت تأیید"
            });
            RemoveRowsByUid(payments, invoice.Uid, 1);
            row = NextRow(payments);
            for (int i = 0; i < invoice.Payments.Count; i++)
            {
                var payment = invoice.Payments[i];
                WriteRow(payments, row++, new object[]
                {
                    invoice.Uid, invoice.InvoiceNumber, i + 1, payment.Method, payment.Amount,
                    payment.PaymentDate.HasValue?JalaliDate.Format(payment.PaymentDate.Value):"", payment.Bank, payment.TrackingCode, payment.ChequeNumber,
                    payment.DueDate.HasValue?JalaliDate.Format(payment.DueDate.Value):"", payment.Notes, payment.StateLabel
                });
            }
            FormatDetailSheet(payments, 12);

            var bankAllocations = GetSheet(workbook, "تخصیص‌های بانکی", new[]
            {
                "شناسه فاکتور","شماره فاکتور","شناسه تخصیص","شناسه تراکنش بانکی","تاریخ تراکنش",
                "طرف حساب","جهت","بانک","شناسه / پیگیری","مبلغ تخصیص","واحد پول","وضعیت تراکنش"
            });
            RemoveRowsByUid(bankAllocations, invoice.Uid, 1);
            row = NextRow(bankAllocations);
            foreach (var allocation in invoice.BankTransactionAllocations.Where(item => item.IsLinked))
            {
                WriteRow(bankAllocations, row++, new object[]
                {
                    invoice.Uid, invoice.InvoiceNumber, allocation.AllocationId, allocation.TransactionId,
                    JalaliDate.Format(allocation.TransactionDate), invoice.CustomerCode,
                    allocation.DirectionLabel, allocation.Bank, allocation.Reference, allocation.Amount,
                    allocation.Currency, allocation.ConfirmationLabel
                });
            }
            FormatDetailSheet(bankAllocations, 12);
        }

        private static IXLWorksheet GetSheet(XLWorkbook workbook, string name, string[] headers)
        {
            var sheet = workbook.Worksheets.Contains(name) ? workbook.Worksheet(name) : workbook.Worksheets.Add(name);
            for (int i = 0; i < headers.Length; i++)
                if (sheet.Cell(1, i + 1).IsEmpty()) sheet.Cell(1, i + 1).Value = headers[i];

            sheet.SheetView.FreezeRows(1);
            sheet.Row(1).Style.Font.Bold = true;
            sheet.Row(1).Style.Font.FontColor = XLColor.FromHtml("#172536");
            sheet.Row(1).Style.Fill.BackgroundColor = XLColor.FromHtml("#E8EEF1");
            sheet.Row(1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            return sheet;
        }

        private static int FindOrAppendUniqueRow(IXLWorksheet sheet, string uid, int uidColumn)
        {
            var matches = sheet.RowsUsed()
                .Where(x => x.RowNumber() > 1 && string.Equals(x.Cell(uidColumn).GetString(), uid, StringComparison.Ordinal))
                .Select(x => x.RowNumber())
                .ToList();

            if (matches.Count == 0) return NextRow(sheet);
            foreach (var duplicate in matches.Skip(1).OrderByDescending(x => x))
                sheet.Row(duplicate).Delete();
            return matches[0];
        }

        private static void RemoveRowsByUid(IXLWorksheet sheet, string uid, int uidColumn)
        {
            var matches = sheet.RowsUsed()
                .Where(x => x.RowNumber() > 1 && string.Equals(x.Cell(uidColumn).GetString(), uid, StringComparison.Ordinal))
                .Select(x => x.RowNumber())
                .OrderByDescending(x => x)
                .ToList();
            foreach (var row in matches) sheet.Row(row).Delete();
        }

        private static int NextRow(IXLWorksheet sheet) => Math.Max(2, (sheet.LastRowUsed()?.RowNumber() ?? 1) + 1);

        private static void WriteRow(IXLWorksheet sheet, int row, object[] values)
        {
            for (int i = 0; i < values.Length; i++)
            {
                var cell = sheet.Cell(row, i + 1);
                object value = values[i];
                if (value == null) cell.Clear();
                else if (value is decimal) cell.Value = (decimal)value;
                else if (value is int) cell.Value = (int)value;
                else if (value is long) cell.Value = (long)value;
                else if (value is DateTime) cell.Value = (DateTime)value;
                else cell.Value = Convert.ToString(value, CultureInfo.InvariantCulture);
            }
            sheet.Row(row).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        }

        private static void FormatMainSheet(IXLWorksheet sheet)
        {
            sheet.Column(1).Width = 34;
            sheet.Column(8).Width = 60;
            sheet.Column(22).Width = 36;
            sheet.Columns(2, 22).AdjustToContents(1, Math.Max(1, sheet.LastRowUsed()?.RowNumber() ?? 1));
            sheet.Column(10).Style.NumberFormat.Format = "#,##0.00";
            sheet.Columns(11, 14).Style.NumberFormat.Format = "#,##0.00";
            sheet.Columns(15, 20).Style.NumberFormat.Format = "#,##0";
        }

        private static void FormatDetailSheet(IXLWorksheet sheet, int columnCount)
        {
            sheet.Column(1).Width = 34;
            sheet.Columns(2, columnCount).AdjustToContents(1, Math.Max(1, sheet.LastRowUsed()?.RowNumber() ?? 1));
            sheet.Columns(6, columnCount).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }
    }
}


using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    public static class InvoiceDocument
    {
        private sealed class PrintColumn
        {
            public string Header { get; set; }
            public int WidthIndex { get; set; }
            public Func<InvoiceLine, string> Value { get; set; }
        }

        public static FlowDocument Build(Invoice invoice)
        {
            bool a5 = Database.GetSetting("PrintPaper", "A4") == "A5";
            double pageWidth = a5 ? 419.5 : 793.7;
            double pageHeight = a5 ? 595.3 : 1122.5;
            double margin = Number(Database.GetSetting("PrintMarginMm", "12"), 12) * 96d / 25.4d;
            double fontSize = Number(Database.GetSetting("PrintFontSize", "10"), 10);
            double titleSize = Number(Database.GetSetting("PrintTitleFontSize", "19"), 19);
            double padding = Number(Database.GetSetting("PrintRowPadding", "5"), 5);
            bool showCount = SettingBool("PrintShowBasketCount", true);
            bool showGross = SettingBool("PrintShowGrossWeight", true);
            bool showPrice = SettingBool("PrintShowUnitPrice", true);
            bool showAmount = SettingBool("PrintShowAmount", true);
            bool showPayments = SettingBool("PrintShowPayments", true);
            bool showCustomerPhone = SettingBool("PrintShowCustomerPhone", true);
            bool showNotes = SettingBool("PrintShowNotes", true);
            bool showSignatures = SettingBool("PrintShowSignatures", true);
            string currency = Database.GetSetting("CurrencyUnit", "تومان");

            var document = new FlowDocument
            {
                PageWidth = pageWidth,
                PageHeight = pageHeight,
                PagePadding = new Thickness(margin),
                ColumnWidth = 10000,
                FontFamily = new FontFamily("Tahoma"),
                FontSize = fontSize,
                FlowDirection = FlowDirection.RightToLeft
            };

            AddParagraph(document, Database.GetSetting("IssuerName", "مازندشت"),
                titleSize, FontWeights.Bold, TextAlignment.Center, 2);
            AddParagraph(document, Database.GetSetting("IssuerSubtitle", "فاکتور فروش / خرید"),
                fontSize + 3, FontWeights.SemiBold, TextAlignment.Center, 3);

            string address = Database.GetSetting("IssuerAddress", "");
            string phone = Database.GetSetting("IssuerPhone", "");
            if (!string.IsNullOrWhiteSpace(address) || !string.IsNullOrWhiteSpace(phone))
                AddParagraph(document, address + (string.IsNullOrWhiteSpace(phone) ? "" : "    تلفن: " + phone),
                    fontSize - 1, FontWeights.Normal, TextAlignment.Center, 7);

            var meta = new Table { CellSpacing = 0 };
            meta.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
            meta.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
            var metaGroup = new TableRowGroup();
            var metaRow = new TableRow();
            AddCell(metaRow, "شماره فاکتور: " + invoice.InvoiceNumber, true, padding);
            AddCell(metaRow, "تاریخ: " + invoice.IssueDate.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture), true, padding);
            metaGroup.Rows.Add(metaRow);
            meta.RowGroups.Add(metaGroup);
            document.Blocks.Add(meta);

            string customerLine = "طرف حساب: " + invoice.CustomerName;
            if (showCustomerPhone && !string.IsNullOrWhiteSpace(invoice.CustomerPhone))
                customerLine += "    تلفن: " + invoice.CustomerPhone;
            AddParagraph(document, customerLine, fontSize, FontWeights.SemiBold, TextAlignment.Right, 8);

            double[] widths = ReadColumnWidths(a5);
            var columns = new List<PrintColumn>
            {
                new PrintColumn { Header = "ردیف", WidthIndex = 0, Value = (line) => "" },
                new PrintColumn { Header = "نوع محصول / بار", WidthIndex = 1, Value = line => line.ProductName + (string.IsNullOrWhiteSpace(line.BasketName) ? "" : " - " + line.BasketName) }
            };
            if (showCount)
                columns.Add(new PrintColumn { Header = "تعداد سبد", WidthIndex = 2, Value = line => line.BasketCount.ToString("N0") });
            if (showGross)
                columns.Add(new PrintColumn { Header = "وزن باسکول", WidthIndex = 3, Value = line => line.GrossWeight.ToString("N2") });
            columns.Add(new PrintColumn { Header = "وزن خالص", WidthIndex = 4, Value = line => line.BillableNetWeight.ToString("N2") });
            if (showPrice)
                columns.Add(new PrintColumn { Header = "فی", WidthIndex = 5, Value = line => line.Price.ToString("N0") });
            if (showAmount)
                columns.Add(new PrintColumn { Header = "مبلغ", WidthIndex = 6, Value = line => line.Amount.ToString("N0") });

            var table = new Table
            {
                CellSpacing = 0,
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(.6)
            };
            foreach (var column in columns)
                table.Columns.Add(new TableColumn { Width = new GridLength(widths[column.WidthIndex]) });

            var group = new TableRowGroup();
            table.RowGroups.Add(group);
            var header = new TableRow();
            foreach (var column in columns)
                AddCell(header, column.Header, true, padding);
            group.Rows.Add(header);

            int index = 1;
            foreach (var line in invoice.Lines.Where(x => !string.IsNullOrWhiteSpace(x.ProductName)))
            {
                var row = new TableRow();
                foreach (var column in columns)
                {
                    string value = column.WidthIndex == 0
                        ? index.ToString(CultureInfo.InvariantCulture)
                        : column.Value(line);
                    AddCell(row, value, false, padding);
                }
                group.Rows.Add(row);
                index++;
            }
            document.Blocks.Add(table);

            var totals = new Paragraph
            {
                Margin = new Thickness(0, 10, 0, 3),
                TextAlignment = TextAlignment.Left,
                FontSize = fontSize
            };
            totals.Inlines.Add(new Run("جمع وزن خالص: " + invoice.NetWeight.ToString("N2") + " کیلوگرم\n"));
            totals.Inlines.Add(new Run("جمع اقلام: " + invoice.Subtotal.ToString("N0") + " " + currency + "\n"));
            totals.Inlines.Add(new Run("تخفیف: " + invoice.DiscountAmount.ToString("N0") + " " + currency + "\n"));
            totals.Inlines.Add(new Run("هزینه اضافی: " + invoice.ExtraCost.ToString("N0") + " " + currency + "\n"));
            totals.Inlines.Add(new Run("مبلغ نهایی: " + invoice.Total.ToString("N0") + " " + currency + "\n"));
            totals.Inlines.Add(new Run("مجموع پرداخت: " + invoice.Paid.ToString("N0") + " " + currency + "\n"));
            totals.Inlines.Add(new Run("مانده: " + invoice.Balance.ToString("N0") + " " + currency));
            document.Blocks.Add(totals);

            if (showPayments && invoice.Payments.Count > 0)
            {
                AddParagraph(document, "جزئیات پرداخت", fontSize, FontWeights.Bold, TextAlignment.Right, 3);
                var paymentTable = new Table
                {
                    CellSpacing = 0,
                    BorderBrush = Brushes.Black,
                    BorderThickness = new Thickness(.5)
                };
                double[] paymentWidths = a5 ? new[] { 48d, 54d, 72d, 72d, 64d } : new[] { 70d, 90d, 100d, 100d, 90d };
                foreach (var width in paymentWidths)
                    paymentTable.Columns.Add(new TableColumn { Width = new GridLength(width) });

                var paymentGroup = new TableRowGroup();
                paymentTable.RowGroups.Add(paymentGroup);
                var paymentHeader = new TableRow();
                foreach (var text in new[] { "روش", "مبلغ", "تاریخ و ساعت", "بانک / چک", "شناسه پیگیری" })
                    AddCell(paymentHeader, text, true, padding);
                paymentGroup.Rows.Add(paymentHeader);

                foreach (var payment in invoice.Payments)
                {
                    var row = new TableRow();
                    AddCell(row, payment.Method, false, padding);
                    AddCell(row, payment.Amount.ToString("N0"), false, padding);
                    AddCell(row, payment.PaymentDate.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture), false, padding);
                    AddCell(row, (payment.Bank ?? "") + (string.IsNullOrWhiteSpace(payment.ChequeNumber) ? "" : " / " + payment.ChequeNumber), false, padding);
                    AddCell(row, payment.TrackingCode ?? "", false, padding);
                    paymentGroup.Rows.Add(row);
                }
                document.Blocks.Add(paymentTable);
            }

            if (showNotes && !string.IsNullOrWhiteSpace(invoice.Notes))
                AddParagraph(document, "توضیحات: " + invoice.Notes, fontSize, FontWeights.Normal, TextAlignment.Right, 8);

            string footer = Database.GetSetting("FooterText", "");
            if (!string.IsNullOrWhiteSpace(footer))
                AddParagraph(document, footer, fontSize - 1, FontWeights.Normal, TextAlignment.Center, 12);

            if (showSignatures)
                AddParagraph(document,
                    "امضای صادرکننده: ..............................                         امضای تحویل‌گیرنده: ..............................",
                    fontSize - 1, FontWeights.Normal, TextAlignment.Center, 24);

            return document;
        }

        private static bool SettingBool(string key, bool fallback)
        {
            bool value;
            return bool.TryParse(Database.GetSetting(key, fallback.ToString()), out value) ? value : fallback;
        }

        private static double[] ReadColumnWidths(bool a5)
        {
            string fallback = a5 ? "18,82,32,42,42,38,48" : "34,180,58,70,75,72,88";
            string[] parts = Database.GetSetting(a5 ? "PrintColumnWidthsA5" : "PrintColumnWidthsA4", fallback).Split(',');
            if (parts.Length != 7) parts = fallback.Split(',');
            var values = new double[7];
            for (int i = 0; i < values.Length; i++)
            {
                if (!double.TryParse(parts[i], NumberStyles.Number, CultureInfo.InvariantCulture, out values[i]) ||
                    values[i] < 12 || values[i] > 400)
                    return (a5 ? new[] { 18d, 82d, 32d, 42d, 42d, 38d, 48d } :
                        new[] { 34d, 180d, 58d, 70d, 75d, 72d, 88d });
            }
            return values;
        }

        private static void AddParagraph(FlowDocument document, string text, double size,
            FontWeight weight, TextAlignment alignment, double bottomMargin)
        {
            document.Blocks.Add(new Paragraph(new Run(text ?? ""))
            {
                FontSize = Math.Max(7, size),
                FontWeight = weight,
                TextAlignment = alignment,
                Margin = new Thickness(0, 0, 0, bottomMargin)
            });
        }

        private static void AddCell(TableRow row, string text, bool header, double padding)
        {
            row.Cells.Add(new TableCell(new Paragraph(new Run(text ?? "")))
            {
                Padding = new Thickness(padding),
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(.4),
                TextAlignment = TextAlignment.Center,
                FontWeight = header ? FontWeights.Bold : FontWeights.Normal
            });
        }

        private static double Number(string text, double fallback)
        {
            double value;
            return double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out value) ? value : fallback;
        }
    }
}

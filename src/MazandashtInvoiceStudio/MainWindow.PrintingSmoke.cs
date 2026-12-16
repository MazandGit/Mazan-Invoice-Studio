using System;
using System.Linq;
using System.Windows.Documents;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void RunManagementPrintDocumentsSmoke()
        {
            string previousSignatures = Database.GetSetting("PrintShowSignatures", "True");
            string previousPrintPayments = Database.GetSetting("PrintShowPayments", "True");
            try
            {
                Database.SetSetting("PrintShowSignatures", "True");
                Database.SetSetting("PrintShowPayments", "True");
                var internalInvoice = new Invoice
                {
                    InvoiceNumber = "MGMT-PRINT-TEST",
                    CustomerName = "فروشندهٔ آزمایشی",
                    CustomerCode = "MGMT-01",
                    Status = "صادرشده",
                    IssueDate = DateTime.Today,
                    Options = NewPolicy("purchase")
                };
                internalInvoice.Options.ShowPayments = true;
                internalInvoice.Options.CalculateDecimals = true;
                internalInvoice.Options.ShowDecimals = false;
                internalInvoice.Options.DiscountMode = "percent";
                internalInvoice.Options.DiscountValue = 5m;
                internalInvoice.Options.TaxEnabled = true;
                internalInvoice.Options.TaxPercent = 9m;
                internalInvoice.Options.TaxOnCharges = true;
                internalInvoice.Options.ExtraTreatment = "buyer";
                internalInvoice.Options.FreightTreatment = "buyer";
                internalInvoice.Options.MoneyRoundStep = 10m;
                internalInvoice.ExtraCost = 200m;
                internalInvoice.Options.Freight = 100m;
                internalInvoice.RoundingUnit = 1m;
                internalInvoice.RoundingDirection = "nearest";
                var line = new InvoiceLine
                {
                    ProductName = "بار آزمایشی مدیریت",
                    BasketName = "سبد معیار",
                    BasketCount = 5,
                    GrossWeight = 103.75m,
                    TarePerBasket = .3m,
                    LossPercent = 1.2m,
                    Price = 1234.56m,
                    WeighbridgeRecordId = "WB-PRINT-01"
                };
                internalInvoice.Lines.Add(line);
                internalInvoice.ApplyRounding();
                var confirmed = new Payment { Method = "نقدی", Amount = 50000m, PaymentDate = DateTime.Today, IsConfirmed = true, Bank = "بانک آزمایشی", TrackingCode = "PAY-PRINT-01" };
                var cheque = new Payment { Method = "چک", Amount = 12000m, ChequeNumber = "CHK-PRINT-02", Bank = "بانک نمونه", DueDate = DateTime.Today.AddDays(7), Notes = "در انتظار وصول" };
                var legacy = new Payment { Method = "نقدی", Amount = 0m, ConfirmationState = "legacy", Notes = "ردیف قدیمی برای تطبیق" };
                internalInvoice.Payments.Add(confirmed);
                internalInvoice.Payments.Add(cheque);
                internalInvoice.Payments.Add(legacy);
                internalInvoice.BankTransactionAllocations.Add(new BankTransactionAllocation
                {
                    AllocationId = 17,
                    TransactionId = "BANK-PRINT-17",
                    InvoiceUid = internalInvoice.Uid,
                    InvoiceNumber = internalInvoice.InvoiceNumber,
                    TransactionDate = DateTime.Today,
                    Direction = "debit",
                    Amount = 3000m,
                    Currency = internalInvoice.Options.Currency,
                    Bank = "بانک نمونه",
                    Reference = "REF-17",
                    ConfirmationState = "pending",
                    IsLinked = true
                });

                FlowDocument management = ManagementPrintDocument.Printable(internalInvoice);
                string managementText = new TextRange(management.ContentStart, management.ContentEnd).Text;
                Table[] managementTables = management.Blocks.OfType<Table>().ToArray();
                Table managementPayments = managementTables.FirstOrDefault(table => table.Columns.Count == 5);
                bool unifiedTableGeometry = managementTables.Length >= 8 && managementTables.All(table =>
                    Math.Abs(table.Margin.Left) < .01 && Math.Abs(table.Margin.Right) < .01 &&
                    Math.Abs(table.Margin.Top - 2) < .01 && Math.Abs(table.Margin.Bottom - 4) < .01) &&
                    managementTables.SelectMany(table => table.RowGroups.Cast<TableRowGroup>())
                        .SelectMany(group => group.Rows.Cast<TableRow>())
                        .SelectMany(row => row.Cells.Cast<TableCell>())
                        .All(cell => Math.Abs(cell.Padding.Left - 4) < .01 && Math.Abs(cell.Padding.Right - 4) < .01 &&
                                     Math.Abs(cell.Padding.Top - 3) < .01 && Math.Abs(cell.Padding.Bottom - 3) < .01 &&
                                     Math.Abs(cell.BorderThickness.Left - .45) < .01);
                if (!unifiedTableGeometry || managementPayments == null || managementPayments.RowGroups[0].Rows.Count < 3 ||
                    ReferenceEquals(managementPayments.RowGroups[0].Rows[1].Cells[0].Background,
                                    managementPayments.RowGroups[0].Rows[2].Cells[0].Background))
                    throw new InvalidOperationException("Management print tables do not share consistent spacing, cell geometry, and alternating payment rows.");
                if (!managementText.Contains("نسخهٔ داخلی مدیریت") || !managementText.Contains("تنظیمات محاسبهٔ اعمال‌شده") ||
                    !managementText.Contains("وزن خالص دقیق") || !managementText.Contains("تنظیم گردکردن وزن همین ردیف") || !managementText.Contains("فی مؤثر پس از تسهیم") ||
                    !managementText.Contains("اثر وزن قابل‌محاسبه بر مبلغ") || !managementText.Contains("اثر تنظیم اعشار در فی") || !managementText.Contains("اثر ثبت قدیمی در ماندهٔ فعلی") || !managementText.Contains("CHK-PRINT-۰۲") ||
                    !managementText.Contains("BANK-PRINT-۱۷") || !managementText.Contains("مدیر / مافوق حسابدار"))
                    throw new InvalidOperationException("Management print omitted internal calculations, payment rows, bank allocations, or reviewer signatures.");

                FlowDocument customer = InvoiceDocument.Printable(internalInvoice);
                string customerText = new TextRange(customer.ContentStart, customer.ContentEnd).Text;
                if (!customerText.Contains("مغایرت یا شرط متفاوت را پیش از امضا") || customerText.Contains("نسخهٔ داخلی مدیریت") || customerText.Contains("فی مؤثر پس از تسهیم"))
                    throw new InvalidOperationException("Customer print did not keep its separate customer wording and hide internal-only calculations.");
                Table customerTotals = customer.Blocks.OfType<Table>().Single(table =>
                    new TextRange(table.ContentStart, table.ContentEnd).Text.Contains("مبلغ قابل پرداخت"));
                TableRow[] totalRows = customerTotals.RowGroups[0].Rows.Cast<TableRow>().ToArray();
                Func<TableRow, string> rowText = row => string.Concat(row.Cells.Cast<TableCell>()
                    .Select(cell => new TextRange(cell.ContentStart, cell.ContentEnd).Text));
                TableRow payableRow = totalRows.Single(row => rowText(row).Contains("مبلغ قابل پرداخت"));
                TableRow balanceRow = totalRows.Single(row => rowText(row).Contains(InvoiceDocument.BalanceLabel(internalInvoice)));
                TableRow regularRow = totalRows.Single(row => rowText(row).Contains("تخفیف"));
                if (payableRow.Cells.Count != 3 || balanceRow.Cells.Count != 3 ||
                    payableRow.Cells.Cast<TableCell>().Any(cell => cell.Padding.Top <= regularRow.Cells[0].Padding.Top || cell.Padding.Bottom <= regularRow.Cells[0].Padding.Bottom) ||
                    balanceRow.Cells.Cast<TableCell>().Any(cell => cell.Padding.Top <= regularRow.Cells[0].Padding.Top || cell.Padding.Bottom <= regularRow.Cells[0].Padding.Bottom) ||
                    payableRow.Cells[2].FontSize <= regularRow.Cells[2].FontSize ||
                    balanceRow.Cells[2].FontSize <= regularRow.Cells[2].FontSize)
                    throw new InvalidOperationException("Customer payable amount and balance fields must be slightly larger and taller than ordinary total rows.");
                string signatureSetting = Database.GetSetting("PrintShowSignatures", "True");
                try
                {
                    Database.SetSetting("PrintShowSignatures", "False");
                    FlowDocument forcedSignatureDocument = InvoiceDocument.Printable(internalInvoice);
                    string issuedText = new TextRange(forcedSignatureDocument.ContentStart, forcedSignatureDocument.ContentEnd).Text;
                    if (!issuedText.Contains("امضای حسابدار / نمایندهٔ مجموعه") || !issuedText.Contains(internalInvoice.CustomerName))
                        throw new InvalidOperationException("Issued customer print hid the required accountant/customer signatures when optional signatures were disabled.");
                }
                finally { Database.SetSetting("PrintShowSignatures", signatureSetting); }

                FlowDocument paymentReceipt = PaymentReceiptDocument.Printable(internalInvoice, cheque);
                string paymentReceiptText = new TextRange(paymentReceipt.ContentStart, paymentReceipt.ContentEnd).Text;
                if (!paymentReceiptText.Contains("CHK-PRINT-۰۲") || !paymentReceiptText.Contains("برگهٔ ثبت چک در انتظار وصول") ||
                    !paymentReceiptText.Contains("وصول یا تسویه نیست") || !paymentReceiptText.Contains("تحویل‌دهندهٔ چک / سند") || !paymentReceiptText.Contains("مدرک معتبر و ثبت وضعیت تأییدشده"))
                    throw new InvalidOperationException("Pending cheque receipt did not identify the selected row or protect against implying settlement.");

                FlowDocument bankReceipt = PaymentReceiptDocument.Printable(internalInvoice, internalInvoice.BankTransactionAllocations.Single());
                string bankReceiptText = new TextRange(bankReceipt.ContentStart, bankReceipt.ContentEnd).Text;
                if (!bankReceiptText.Contains("BANK-PRINT-۱۷") || !bankReceiptText.Contains("این مبلغ در پرداخت قطعی منظور نمی‌شود"))
                    throw new InvalidOperationException("Bank allocation receipt omitted its transaction identifier or pending status.");

                FlowDocument legacyReceipt = PaymentReceiptDocument.Printable(internalInvoice, legacy);
                string legacyReceiptText = new TextRange(legacyReceipt.ContentStart, legacyReceipt.ContentEnd).Text;
                if (!legacyReceiptText.Contains("برگهٔ بازبینی ردیف مالی قدیمی") || !legacyReceiptText.Contains("رسید قطعی پرداخت محسوب نمی‌شود") || !legacyReceiptText.Contains("ردیف قدیمی برای تطبیق") || !legacyReceiptText.Contains("تطبیق با مدرک اولیه لازم است"))
                    throw new InvalidOperationException("A legacy zero-value row did not produce a clearly non-final audit sheet.");

                var saleInvoice = new Invoice
                {
                    InvoiceNumber = "SALE-RECEIPT-TEST",
                    CustomerName = "خریدار آزمایشی",
                    Status = "صادرشده",
                    Options = NewPolicy("sale")
                };
                saleInvoice.Payments.Add(new Payment { Method = "نقدی", Amount = 3210.5m, PaymentDate = DateTime.Today, IsConfirmed = true });
                FlowDocument saleReceipt = PaymentReceiptDocument.Printable(saleInvoice, saleInvoice.Payments.Single());
                string saleReceiptText = new TextRange(saleReceipt.ContentStart, saleReceipt.ContentEnd).Text;
                if (!saleReceiptText.Contains("رسید دریافت وجه") || !saleReceiptText.Contains("خریدار آزمایشی") || !saleReceiptText.Contains("دریافت‌کنندهٔ وجه / سند"))
                    throw new InvalidOperationException("Sale payment receipt did not identify customer and receiving-party roles.");
            }
            finally
            {
                Database.SetSetting("PrintShowSignatures", previousSignatures);
                Database.SetSetting("PrintShowPayments", previousPrintPayments);
            }
        }
    }
}

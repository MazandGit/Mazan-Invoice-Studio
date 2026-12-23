using System;
using System.Globalization;
using System.Linq;
using System.Windows.Documents;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private static void RunPrintPaperSizeSmoke()
        {
            string previousPaper = Database.GetSetting("PrintPaper", "A4");
            string previousOrientation = Database.GetSetting("PrintOrientation", "Portrait");
            string previousWidth = Database.GetSetting("PrintWidthMm", "210");
            string previousHeight = Database.GetSetting("PrintHeightMm", "297");
            var previousProfileOrientations = new[] { "A4", "A5", "A3", "Letter", "Custom" }
                .ToDictionary(paper => PrintColumnLayout.PaperProfileSettingKey("PrintOrientation", paper),
                    key => Database.GetSetting(key, ""), StringComparer.OrdinalIgnoreCase);
            try
            {
                var papers = new[]
                {
                    Tuple.Create("A4", 210d, 297d),
                    Tuple.Create("A5", 148d, 210d),
                    Tuple.Create("A3", 297d, 420d),
                    Tuple.Create("Letter", 215.9d, 279.4d),
                    Tuple.Create("Custom", 250d, 350d)
                };
                foreach (var paper in papers)
                {
                    Database.SetSetting("PrintPaper", paper.Item1);
                    if (paper.Item1 == "Custom")
                    {
                        Database.SetSetting("PrintWidthMm", paper.Item2.ToString(CultureInfo.InvariantCulture));
                        Database.SetSetting("PrintHeightMm", paper.Item3.ToString(CultureInfo.InvariantCulture));
                    }
                    foreach (string orientation in new[] { "Portrait", "Landscape" })
                    {
                        string profileKey = PrintColumnLayout.PaperProfileSettingKey("PrintOrientation", paper.Item1);
                        Database.SetSetting(profileKey, orientation);
                        Database.SetSetting("PrintOrientation", orientation == "Landscape" ? "Portrait" : "Landscape");
                        var size = PrintLayout.Paper();
                        double expectedWidth = orientation == "Landscape" ? paper.Item3 : paper.Item2;
                        double expectedHeight = orientation == "Landscape" ? paper.Item2 : paper.Item3;
                        if (Math.Abs(size.Width * 25.4 / 96 - expectedWidth) > .01 ||
                            Math.Abs(size.Height * 25.4 / 96 - expectedHeight) > .01 ||
                            !PrintLayout.PaperDescription().Contains(paper.Item1 == "Custom" ? "سفارشی" : paper.Item1))
                            throw new InvalidOperationException("Paper size, orientation, or preview label did not match " + paper.Item1 + " / " + orientation + ".");
                    }
                }
                Database.SetSetting("PrintPaper", "Custom");
                Database.SetSetting("PrintWidthMm", "70");
                bool rejectedInvalidPaper = false;
                try { PrintLayout.Paper(); }
                catch (ArgumentException) { rejectedInvalidPaper = true; }
                if (!rejectedInvalidPaper) throw new InvalidOperationException("An out-of-range custom paper width was accepted.");
            }
            finally
            {
                Database.SetSetting("PrintPaper", previousPaper);
                Database.SetSetting("PrintOrientation", previousOrientation);
                Database.SetSetting("PrintWidthMm", previousWidth);
                Database.SetSetting("PrintHeightMm", previousHeight);
                foreach (var profile in previousProfileOrientations) Database.SetSetting(profile.Key, profile.Value);
            }
        }

        private static void RunPrintColumnProfileSmoke()
        {
            string previousPaper = Database.GetSetting("PrintPaper", "A4");
            string[] papers = {"A4", "A5", "A3", "Letter", "Custom"};
            var previousProfiles = papers.ToDictionary(paper => PrintColumnLayout.SettingKey(paper),
                paper => Database.GetSetting(PrintColumnLayout.SettingKey(paper), ""));
            var profiles = new[]
            {
                Tuple.Create("A4", new double[] {24,160,32,45,52,66,84}),
                Tuple.Create("A5", new double[] {22,90,28,36,44,50,62}),
                Tuple.Create("A3", new double[] {30,210,40,50,60,70,80}),
                Tuple.Create("Letter", new double[] {25,145,34,46,58,69,83}),
                Tuple.Create("Custom", new double[] {28,190,38,48,56,68,82})
            };
            try
            {
                var invoice = new Invoice {InvoiceNumber = "PRINT-PROFILE-SMOKE", CustomerName = "آزمون چیدمان چاپ"};
                invoice.Lines.Add(new InvoiceLine {ProductName = "قلم نمونه", GrossWeight = 12m, Price = 100m});
                foreach (var profile in profiles)
                {
                    Database.SetSetting("PrintPaper", profile.Item1);
                    Database.SetSetting(PrintColumnLayout.SettingKey(profile.Item1),
                        string.Join(",", profile.Item2.Select(value => value.ToString(CultureInfo.InvariantCulture))));
                    var document = InvoiceDocument.Build(invoice);
                    var items = document.Blocks.OfType<Table>().Skip(2).First();
                    double actual = items.Columns[1].Width.Value / items.Columns[0].Width.Value;
                    double expected = profile.Item2[1] / profile.Item2[0];
                    if (Math.Abs(actual - expected) > .001)
                        throw new InvalidOperationException("The " + profile.Item1 + " print page did not use its own column-width profile.");
                }

                Database.SetSetting("PrintPaper", "A4");
                Database.SetSetting(PrintColumnLayout.SettingKey("A4"), "");
                var defaults = PrintColumnLayout.DefaultWidths("A4");
                var defaultDocument = InvoiceDocument.Build(invoice);
                var defaultItems = defaultDocument.Blocks.OfType<Table>().Skip(2).First();
                double defaultRatio = defaultItems.Columns[1].Width.Value / defaultItems.Columns[0].Width.Value;
                if (Math.Abs(defaultRatio - defaults[1] / defaults[0]) > .001)
                    throw new InvalidOperationException("The settings fallback does not match the printed default column widths.");
            }
            finally
            {
                Database.SetSetting("PrintPaper", previousPaper);
                foreach (var profile in previousProfiles)
                    Database.SetSetting(profile.Key, profile.Value);
            }
        }

        private void RunManagementPrintDocumentsSmoke()
        {
            RunPrintPaperSizeSmoke();
            RunPrintColumnProfileSmoke();
            string previousSignatures = Database.GetSetting("PrintShowSignatures", "True");
            try
            {
                Database.SetSetting("PrintShowSignatures", "True");
                var internalInvoice = new Invoice
                {
                    InvoiceNumber = "MGMT-PRINT-TEST",
                    CustomerName = "فروشندهٔ آزمایشی",
                    CustomerCode = "MGMT-" + Guid.NewGuid().ToString("N"),
                    Status = "صادرشده",
                    IssueDate = DateTime.Today,
                    Options = NewPolicy("purchase")
                };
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

                var historicalInvoice = new Invoice
                {
                    InvoiceNumber = "MGMT-HIST-" + Guid.NewGuid().ToString("N").Substring(0, 8),
                    CustomerName = internalInvoice.CustomerName,
                    CustomerCode = internalInvoice.CustomerCode,
                    CustomerPhone = internalInvoice.CustomerPhone,
                    Status = "صادرشده",
                    IssueDate = DateTime.Today.AddDays(-10),
                    Options = NewPolicy("purchase")
                };
                historicalInvoice.Lines.Add(new InvoiceLine { ProductName = "کالای سابقهٔ تطبیق", BasketName = "سبد معیار", BasketCount = 2, GrossWeight = 20m, TarePerBasket = .5m, Price = 1000m });
                historicalInvoice.Payments.Add(new Payment { Method = "نقدی", Amount = 500m, PaymentDate = DateTime.Today.AddDays(-9), IsConfirmed = true });
                string counterpartyAnalysis = CounterpartyPrintAnalysis.Build(internalInvoice, new[] { historicalInvoice });

                FlowDocument management = ManagementPrintDocument.Printable(internalInvoice);
                string managementText = new TextRange(management.ContentStart, management.ContentEnd).Text;
                if (!managementText.Contains("نسخهٔ داخلی مدیریت") || !managementText.Contains("تنظیمات محاسبهٔ اعمال‌شده") ||
                    !managementText.Contains("ریز کامل هر ردیف فاکتور") || !managementText.Contains("وزن خالص دقیق") || !managementText.Contains("قاعدهٔ گردکردن") || !managementText.Contains("فی مؤثر پس از تسهیم") ||
                    !managementText.Contains("اثر وزن قابل‌محاسبه بر مبلغ") || !managementText.Contains("اثر تنظیم اعشار در فی") || !managementText.Contains("اثر ثبت قدیمی در ماندهٔ فعلی") || !managementText.Contains("CHK-PRINT-۰۲") ||
                    !managementText.Contains("BANK-PRINT-۱۷") || !managementText.Contains("تحلیل تطبیقی اسناد طرف‌حساب") || !managementText.Contains("تعداد سبد") || !counterpartyAnalysis.Contains("میانگین ۱ فاکتور پیشین") || !managementText.Contains("مدیر / مافوق حسابدار"))
                    throw new InvalidOperationException("Management print omitted one-row line details, counterparty analysis, payment rows, bank allocations, or reviewer signatures.");
                var detailedLineTables = management.Blocks.OfType<Table>()
                    .Where(table => new TextRange(table.ContentStart, table.ContentEnd).Text.Contains("بار آزمایشی مدیریت"))
                    .ToArray();
                if (detailedLineTables.Length != 1 || detailedLineTables[0].Columns.Count != 5 ||
                    detailedLineTables[0].RowGroups.Sum(group => group.Rows.Count) != 2)
                    throw new InvalidOperationException("Management print did not keep all calculations for one invoice line in a single five-cell row.");

                FlowDocument customer = InvoiceDocument.Printable(internalInvoice);
                string customerText = new TextRange(customer.ContentStart, customer.ContentEnd).Text;
                if (!customerText.Contains("مغایرت یا شرط متفاوت را پیش از امضا") || customerText.Contains("نسخهٔ داخلی مدیریت") ||
                    customerText.Contains("فی مؤثر پس از تسهیم") || !customerText.Contains("نوع سبد: سبد معیار"))
                    throw new InvalidOperationException("Customer print did not keep its separate wording, show the saved basket type, and hide internal-only calculations.");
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
                saleInvoice.Payments.Add(new Payment { Method = "نقدی", Amount = 450m, PaymentDate = DateTime.Today, ConfirmationState = "legacy" });
                saleInvoice.ManualNetAmount = 6000m;
                saleInvoice.InvoiceAmountSnapshot = 6000m;
                FlowDocument saleReceipt = PaymentReceiptDocument.Printable(saleInvoice, saleInvoice.Payments.First());
                string saleReceiptText = new TextRange(saleReceipt.ContentStart, saleReceipt.ContentEnd).Text;
                if (!saleReceiptText.Contains("رسید دریافت وجه") || !saleReceiptText.Contains("خریدار آزمایشی") || !saleReceiptText.Contains("دریافت‌کنندهٔ وجه / سند"))
                    throw new InvalidOperationException("Sale payment receipt did not identify customer and receiving-party roles.");
            }
            finally { Database.SetSetting("PrintShowSignatures", previousSignatures); }
        }
    }
}

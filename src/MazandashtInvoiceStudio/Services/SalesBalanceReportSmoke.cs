using System;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class SalesBalanceReportSmoke
    {
        private static void Assert(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        private static void AddCustomer(string code, string name)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO Customers(Code,Name,Phone,PartyRole) VALUES(@code,@name,'','هر دو')";
                command.Parameters.AddWithValue("@code", code);
                command.Parameters.AddWithValue("@name", name);
                command.ExecuteNonQuery();
            }
        }

        private static Invoice NewSale(string number, string code, string name, DateTime issueDate,
            decimal linePrice, decimal? manualAmount, string currency = "تومان")
        {
            var invoice = new Invoice
            {
                InvoiceNumber = number,
                IssueDate = issueDate.Date,
                CustomerCode = code,
                CustomerName = name,
                Status = "صادرشده",
                ManualNetAmount = manualAmount,
                Options = new InvoiceOptions { Kind = "sale", Currency = currency }
            };
            invoice.Lines.Add(new InvoiceLine { ProductName = "قلم مستقل مبلغ فروش", GrossWeight = 1m, Price = linePrice });
            return invoice;
        }

        private static void AddBankTransaction(string code, string name, DateTime date, decimal amount, string state, string currency = "تومان")
        {
            BankTransactionLedgerService.Save(new BankTransaction
            {
                CustomerCode = code, CustomerName = name, TransactionDate = date.Date,
                Direction = "credit", Amount = amount, AmountExact = amount.ToString(CultureInfo.InvariantCulture), Currency = currency,
                Bank = "بانک آزمون مانده فروش", Reference = "REPORT-" + Guid.NewGuid().ToString("N"),
                ConfirmationState = state
            });
        }

        private static void AddRawPayment(string invoiceUid, string method, decimal amount, DateTime? paymentDate,
            DateTime? dueDate, string state)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"INSERT INTO Payments
(InvoiceUid,Method,Amount,AmountExact,PaymentDate,Bank,TrackingCode,ChequeNumber,DueDate,Notes,ConfirmationState,EvidenceKey)
VALUES(@uid,@method,@amount,@exact,@date,'','','',@due,'',@state,@key)";
                command.Parameters.AddWithValue("@uid", invoiceUid);
                command.Parameters.AddWithValue("@method", method);
                command.Parameters.AddWithValue("@amount", amount);
                command.Parameters.AddWithValue("@exact", amount.ToString(CultureInfo.InvariantCulture));
                command.Parameters.AddWithValue("@date", paymentDate.HasValue
                    ? (object)paymentDate.Value.ToString("s", CultureInfo.InvariantCulture) : DBNull.Value);
                command.Parameters.AddWithValue("@due", dueDate.HasValue
                    ? (object)dueDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : DBNull.Value);
                command.Parameters.AddWithValue("@state", state);
                command.Parameters.AddWithValue("@key", Guid.NewGuid().ToString("N"));
                command.ExecuteNonQuery();
            }
        }

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            string testDirectory = Path.Combine(Path.GetTempPath(), "Mazan-Sales-Balance-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDirectory);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", testDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                Database.Initialize();
                const string code = "SALES-BALANCE-SMOKE";
                const string name = "حساب آزمون ماندهٔ تجمیعی";
                AddCustomer(code, name);
                DateTime today = DateTime.Today;
                DateTime from = today.AddDays(-5);
                DateTime before = from.AddDays(-2);
                DateTime during = from.AddDays(2);
                DateTime dueDuring = from.AddDays(4);
                DateTime dueAfter = today.AddDays(2);

                Invoice openingSale = NewSale("SALES-BALANCE-OPEN", code, name, before, 1000m, 100m);
                openingSale.Payments.Add(new Payment { Method = "نقدی", Amount = 10m, PaymentDate = before });
                openingSale.Payments.Add(new Payment { Method = "نقدی", Amount = 6m, PaymentDate = before, ConfirmationState = "legacy" });
                openingSale.Payments.Add(new Payment { Method = "نقدی", Amount = 7m, PaymentDate = null, ConfirmationState = "legacy" });
                Database.SaveInvoice(openingSale);
                Invoice loadedOpeningSale = Database.LoadInvoiceByUid(openingSale.Uid);
                Assert(loadedOpeningSale.Total == 100m && loadedOpeningSale.InvoiceAmountSnapshot == 100m &&
                    loadedOpeningSale.Lines.Sum(line => line.Amount) == 1000m,
                    "The issued sale amount was recalculated from lines instead of using its independent snapshot.");

                Invoice legacySale = NewSale("SALES-BALANCE-LEGACY", code, name, before, 50m, null);
                legacySale.Status = "پیش‌نویس";
                legacySale.Options.SaleMode = "settlement";
                legacySale.Options.CommissionPercent = 10m;
                legacySale.Options.Freight = 7m;
                legacySale.ExtraCost = 5m;
                Database.SaveInvoice(legacySale);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "UPDATE Invoices SET Status='صادرشده' WHERE Uid=@uid";
                    command.Parameters.AddWithValue("@uid", legacySale.Uid);
                    command.ExecuteNonQuery();
                }

                Invoice periodSale = NewSale("SALES-BALANCE-PERIOD", code, name, during, 2000m, 200m);
                periodSale.Payments.Add(new Payment { Method = "انتقال بانکی", Amount = 15m, PaymentDate = during });
                periodSale.Payments.Add(new Payment { Method = "چک", Amount = 25m, ChequeNumber = "SALES-BALANCE-CHK-01", DueDate = dueDuring, ConfirmationState = "pending" });
                periodSale.Payments.Add(new Payment { Method = "چک", Amount = 40m, ChequeNumber = "SALES-BALANCE-CHK-02", DueDate = dueAfter, ConfirmationState = "pending" });
                periodSale.Payments.Add(new Payment { Method = "انتقال بانکی", Amount = 999m, ConfirmationState = "pending" });
                Database.SaveInvoice(periodSale);
                Invoice loadedPeriodSale = Database.LoadInvoiceByUid(periodSale.Uid);
                Assert(loadedPeriodSale.Total == 200m && loadedPeriodSale.InvoiceAmountSnapshot == 200m,
                    "The period sale did not load its issuance snapshot.");
                loadedPeriodSale.ManualNetAmount = 201m;
                bool snapshotEditRejected = false;
                try { Database.SaveInvoice(loadedPeriodSale); }
                catch (InvalidOperationException) { snapshotEditRejected = true; }
                Assert(snapshotEditRejected && Database.LoadInvoiceByUid(periodSale.Uid).InvoiceAmountSnapshot == 200m,
                    "An issued sale's independent amount or snapshot was editable.");
                AddRawPayment(periodSale.Uid, "نقدی", 9m, null, null, "confirmed");
                AddRawPayment(periodSale.Uid, "چک", 11m, null, null, "pending");
                AddRawPayment(periodSale.Uid, "انتقال بانکی", 77m, today.AddDays(1), null, "confirmed");

                Invoice rialSale = NewSale("SALES-BALANCE-RIAL", code, name, during, 500m, 300m, "ریال");
                Database.SaveInvoice(rialSale);
                Invoice futureSale = NewSale("SALES-BALANCE-FUTURE", code, name, today.AddDays(1), 9000m, 8000m);
                Database.SaveInvoice(futureSale);

                var legacyPurchase = new Invoice
                {
                    InvoiceNumber = "PURCHASE-LEGACY-POLICY",
                    IssueDate = during,
                    CustomerCode = code,
                    CustomerName = name,
                    Status = "صادرشده",
                    Options = new InvoiceOptions { Kind = "purchase", Currency = "تومان" }
                };
                legacyPurchase.Lines.Add(new InvoiceLine { ProductName = "خرید برای آزمون حفظ Legacy", GrossWeight = 1m, Price = 20m });
                legacyPurchase.Payments.Add(new Payment { Method = "نقدی", Amount = 8m, PaymentDate = during, ConfirmationState = "legacy" });
                Database.SaveInvoice(legacyPurchase);

                AddBankTransaction(code, name, before, 20m, "confirmed");
                AddBankTransaction(code, name, during, 30m, "confirmed");
                AddBankTransaction(code, name, during, 999m, "pending");
                AddBankTransaction(code, name, during, 120m, "confirmed", "ریال");

                Database.SetSetting("CurrencyUnit", "ریال");
                DataTable report = SalesBalanceReportService.Build(from, today);
                DataRow account = report.Rows.Cast<DataRow>().Single(row =>
                    Convert.ToString(row["کد حساب"], CultureInfo.InvariantCulture) == code &&
                    Convert.ToString(row["واحد پول"], CultureInfo.InvariantCulture) == "تومان");
                DataRow rialAccount = report.Rows.Cast<DataRow>().Single(row =>
                    Convert.ToString(row["کد حساب"], CultureInfo.InvariantCulture) == code &&
                    Convert.ToString(row["واحد پول"], CultureInfo.InvariantCulture) == "ریال");
                Assert(report.Rows.Count == 2 &&
                    (decimal)account["فروش کل تا پایان بازه"] == 355m &&
                    (decimal)account["از فروش تا پایان بازه · Legacy محاسباتی"] == 55m &&
                    (int)account["تعداد فاکتور Legacy تا پایان بازه"] == 1 &&
                    (decimal)rialAccount["فروش کل تا پایان بازه"] == 300m &&
                    (decimal)rialAccount["از فروش تا پایان بازه · Legacy محاسباتی"] == 0m,
                    "The independent sales-balance report did not preserve its account-plus-recorded-currency grouping and separate Snapshot/Legacy sales.");
                Assert((decimal)account["دریافت فاکتوری قطعی تا پایان بازه"] == 25m &&
                    (decimal)account["واریزی بانکی قطعی تا پایان بازه"] == 50m &&
                    (decimal)rialAccount["دریافت فاکتوری قطعی تا پایان بازه"] == 0m &&
                    (decimal)rialAccount["واریزی بانکی قطعی تا پایان بازه"] == 120m,
                    "Confirmed invoice receipts or bank credits were not kept within their recorded-currency account groups.");
                Assert((decimal)account["مانده قطعی ابتدای بازه"] == 125m &&
                    (decimal)account["فروش کل بازه"] == 200m &&
                    (decimal)account["دریافت فاکتوری قطعی در بازه"] == 15m &&
                    (decimal)account["واریزی بانکی قطعی در بازه"] == 30m &&
                    (decimal)account["خالص گردش قطعی بازه"] == 155m &&
                    (decimal)account["مانده قطعی پایان بازه"] == 280m &&
                    (decimal)account["مانده قطعی تا تاریخ گزارش"] == 280m &&
                    (decimal)rialAccount["مانده قطعی ابتدای بازه"] == 0m &&
                    (decimal)rialAccount["فروش کل بازه"] == 300m &&
                    (decimal)rialAccount["واریزی بانکی قطعی در بازه"] == 120m &&
                    (decimal)rialAccount["خالص گردش قطعی بازه"] == 180m &&
                    (decimal)rialAccount["مانده قطعی پایان بازه"] == 180m,
                    "Opening balance, interval movement, and closing balances did not reconcile independently by recorded currency.");
                Assert((decimal)account["چک pending سررسید در بازه"] == 25m &&
                    (decimal)account["چک pending سررسید تا پایان بازه"] == 25m &&
                    (decimal)account["مانده پیش‌بینی‌شده پایان بازه"] == 255m &&
                    (decimal)account["چک pending بدون سررسید معتبر · خارج از پیش‌بینی"] == 11m &&
                    (decimal)rialAccount["چک pending سررسید تا پایان بازه"] == 0m &&
                    (decimal)rialAccount["مانده پیش‌بینی‌شده پایان بازه"] == 180m,
                    "Pending cheques were not forecast separately by due date within their recorded-currency groups.");
                Assert((decimal)account["دریافت فاکتوری Legacy با تاریخ تا پایان بازه · غیرقطعی"] == 6m &&
                    (decimal)account["دریافت فاکتوری Legacy با تاریخ در بازه · غیرقطعی"] == 0m &&
                    (decimal)account["دریافت فاکتوری Legacy بدون تاریخ معتبر · خارج از مانده قطعی"] == 7m &&
                    (int)account["تعداد ردیف‌های پرداخت Legacy تا پایان بازه"] == 1 &&
                    (int)account["تعداد ردیف‌های پرداخت Legacy بدون تاریخ معتبر"] == 1 &&
                    (decimal)account["دریافت فاکتوری تأییدشده بدون تاریخ واقعی · خارج از مانده قطعی"] == 9m,
                    "Legacy or date-less invoice payment evidence was silently dropped or mixed into the confirmed balance.");
                DataTable invoiceList = Database.LoadInvoices();
                DataRow openingListRow = invoiceList.Rows.Cast<DataRow>().Single(row => Convert.ToString(row["شناسه یکتا"], CultureInfo.InvariantCulture) == openingSale.Uid);
                DataRow periodListRow = invoiceList.Rows.Cast<DataRow>().Single(row => Convert.ToString(row["شناسه یکتا"], CultureInfo.InvariantCulture) == periodSale.Uid);
                Assert((decimal)openingListRow["مبلغ"] == 100m && (decimal)openingListRow["پرداخت"] == 10m &&
                    (decimal)openingListRow["مانده"] == 90m &&
                    (decimal)periodListRow["مبلغ"] == 200m && (decimal)periodListRow["پرداخت"] == 15m &&
                    (decimal)periodListRow["مانده"] == 185m,
                    "The invoice list counted a legacy, undated, future-dated, or pending sale receipt that the account report excludes.");

                OperationalSnapshot operational = OperationalLedger.Read(true, true);
                DashboardData dashboard = DashboardData.Build(operational, "تومان", from, today, asOf: today);
                Assert(dashboard.Sales == 500m && dashboard.Received == 15m && dashboard.Receivables == 485m &&
                    dashboard.Purchases == 20m && dashboard.Paid == 8m && dashboard.Payables == 12m,
                    "The dashboard split Rial-base sales by a document display label or did not preserve confirmed receipts and the historical purchase Legacy balance.");
                decimal dashboardPendingSale = dashboard.Pending.Rows.Cast<DataRow>()
                    .Where(row => Convert.ToString(row["شناسه"], CultureInfo.InvariantCulture) == periodSale.Uid)
                    .Sum(row => (decimal)row["مبلغ"]);
                Assert(dashboardPendingSale == 1161m && dashboard.Pending.Rows.Cast<DataRow>().Any(row =>
                    Convert.ToString(row["شناسه"], CultureInfo.InvariantCulture) == periodSale.Uid &&
                    Convert.ToString(row["وضعیت"], CultureInfo.InvariantCulture).Contains("تاریخ واقعی ثبت نشده")),
                    "The dashboard did not keep undated/future/legacy sales payment evidence visible outside firm receipts.");

                DataTable journal = PaymentJournal.Load(false);
                string[] saleUids = { openingSale.Uid, periodSale.Uid, legacySale.Uid, rialSale.Uid, futureSale.Uid };
                var salePaymentRows = journal.Rows.Cast<DataRow>().Where(row =>
                    Convert.ToString(row["شناسه رجیستر مبدأ"], CultureInfo.InvariantCulture) == "INVOICE_PAYMENT" &&
                    saleUids.Contains(Convert.ToString(row["شناسه سند"], CultureInfo.InvariantCulture))).ToList();
                Assert(salePaymentRows.Sum(row => (decimal)row["بستانکار"]) == 25m &&
                    salePaymentRows.Sum(row => (decimal)row["بدهکار"]) == 0m &&
                    salePaymentRows.Sum(row => (decimal)row["مبلغ در انتظار"]) == 1174m,
                    "The payment journal posted legacy, undated, future-dated or pending sale receipts as firm credits instead of separating them.");
                var purchasePaymentRow = journal.Rows.Cast<DataRow>().Single(row =>
                    Convert.ToString(row["شناسه رجیستر مبدأ"], CultureInfo.InvariantCulture) == "INVOICE_PAYMENT" &&
                    Convert.ToString(row["شناسه سند"], CultureInfo.InvariantCulture) == legacyPurchase.Uid);
                Assert((decimal)purchasePaymentRow["بدهکار"] == 8m && (decimal)purchasePaymentRow["مبلغ در انتظار"] == 0m,
                    "The sales receipt rule changed the historical effective treatment of a purchase Legacy payment.");

                Invoice missingAmount = NewSale("SALES-BALANCE-MISSING", code, name, today, 10m, null);
                bool missingAmountRejected = false;
                try { Database.SaveInvoice(missingAmount); }
                catch (InvalidOperationException) { missingAmountRejected = true; }
                Assert(missingAmountRejected, "Issuance accepted a new sale without an independent net amount.");

                File.WriteAllText(Path.Combine(Database.DataDirectory, "sales-balance-smoke.log"),
                    "PASS v23 independent net amount / issuance snapshot; immutable issued amount; no line recalculation; account-code aggregation in the shared Rial base; dated confirmed invoice receipts plus confirmed bank credits; invoice-list/dashboard/report receipt policy agrees; payment journal excludes Legacy, undated, future-dated and pending sales receipts; historical purchase Legacy balance remains effective; as-of and interval balances; legacy sales use the old formula and are labelled; legacy/date-less receipts stay separate; pending checks forecast by due date only.");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                Database.Initialize();
                try { if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, true); }
                catch { }
            }
        }
    }
}

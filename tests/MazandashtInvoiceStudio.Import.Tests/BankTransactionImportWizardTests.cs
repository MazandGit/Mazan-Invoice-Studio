using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MazandashtInvoiceStudio.Import.Tests
{
    [TestClass]
    public class BankTransactionImportWizardTests
    {
        private static readonly string[] Headers =
        {
            "وضعیت تأیید", "ردیف", "بانک", "تاریخ", "ساعت", "عملیات", "کد طرف حساب", "نام طرف حساب",
            "گروه", "زیرگروه", "واریز", "برداشت", "مانده", "توضیحات", "کارمزد", "شناسه تراکنش",
            "وضعیت تطبیق چک", "نوع تراکنش منبع", "اطلاعات منبع", "کد گروه", "کد زیرگروه", "کد عملیات", "کمکی", "کمکی"
        };

        private static DataTable Statement(params string[][] rows)
        {
            var table = new DataTable();
            foreach (string header in Headers)
            {
                string unique = header;
                int suffix = 2;
                while (table.Columns.Contains(unique)) unique = header + " (" + (suffix++) + ")";
                table.Columns.Add(unique);
            }
            foreach (string[] row in rows) table.Rows.Add((object[])row);
            return table;
        }

        private static string[] CompleteRow()
        {
            return new[]
            {
                "تأیید شده", "۱", "بانک ملی", "۱۴۰۵/۰۱/۰۱", "۰۸:۳۰:۱۵", "واریز به حساب",
                "C-001", "طرف حساب آزمون", "دریافت", "فروش", "۱٬۲۳۴٫۵۶", "", "-۹۹٫۲۵",
                "شرح اصلی", "۱۲٫۵", "TX-001", "تطبیق شد", "انتقال", "سند مرجع", "G-01", "SG-01", "OP-01", "", ""
            };
        }

        private static string[] BankTemplateRow()
        {
            var row = new string[Headers.Length];
            for (int index = 0; index < row.Length; index++) row[index] = "";
            row[0] = "تأیید نشده";
            row[1] = "۱۱۹";
            row[2] = "بانک ملی";
            row[12] = "۱۲۳٬۴۵۶";
            row[16] = "وضعیت کمکی قالب";
            row[19] = "کد گروه فرمولی";
            row[20] = "کد زیرگروه فرمولی";
            row[21] = "کد عملیات فرمولی";
            row[22] = "خروجی کمکی قالب";
            row[23] = "خروجی کمکی قالب";
            return row;
        }

        [TestMethod]
        public void MapsStatementThroughBalanceAndRetainsEveryUnmappedColumnInDescription()
        {
            DataTable source = Statement(CompleteRow());
            var mapping = BankTransactionImportWizard.SuggestMapping(source);
            var plan = BankTransactionImportWizard.BuildPreview(source, "statement.xlsx", "گردش", 4, "تومان", mapping);
            BankTransaction transaction = plan.Rows[0].Transaction;
            transaction.IsPartyRegistered = true;

            Assert.AreEqual(1, plan.Rows.Count);
            Assert.AreEqual("۱", transaction.SourceRecordNumber);
            Assert.AreEqual(5, transaction.SourceRowNumber);
            Assert.AreEqual("C-001", transaction.CustomerCode);
            Assert.AreEqual("تومان", transaction.Currency);
            Assert.AreEqual("credit", transaction.Direction);
            Assert.AreEqual(1234.56m, transaction.Amount);
            Assert.AreEqual("1234.56", transaction.AmountExact);
            Assert.AreEqual("1234.56", transaction.DepositExact);
            Assert.AreEqual("", transaction.WithdrawalExact);
            Assert.AreEqual("-99.25", transaction.SourceBalanceExact);
            Assert.AreEqual("بانک ملی", transaction.Bank);
            Assert.AreEqual("08:30:15", transaction.TransactionTime);
            Assert.AreEqual("confirmed", transaction.ConfirmationState);
            StringAssert.Contains(transaction.Description, "وضعیت تأیید مبدأ: تأیید شده");
            Assert.IsFalse(transaction.IsIncomplete, transaction.CompletionLabel);
            StringAssert.Contains(transaction.Description, "کارمزد: ۱۲٫۵");
            StringAssert.Contains(transaction.Description, "وضعیت تطبیق چک: تطبیق شد");
            StringAssert.Contains(transaction.Description, "کد گروه: G-01");
            StringAssert.Contains(transaction.Description, "کد زیرگروه: SG-01");
            StringAssert.Contains(transaction.Description, "کد عملیات: OP-01");
            Assert.AreEqual("-۹۹٫۲۵", plan.Preview.Rows[0]["مانده حساب"]);
        }

        [TestMethod]
        public void KnownBankWorkbookTemplateRowsAreSkippedButIncompleteEventsRemainReviewable()
        {
            string[] incompleteEvent = CompleteRow();
            incompleteEvent[5] = "کارمزد";
            incompleteEvent[10] = "";
            incompleteEvent[11] = "";
            incompleteEvent[15] = "";

            var plan = BankTransactionImportWizard.BuildPreview(
                Statement(BankTemplateRow(), CompleteRow(), incompleteEvent),
                "bank-template.xlsx", "سپه", 7, "تومان");

            Assert.AreEqual(2, plan.Rows.Count, "A transaction-like incomplete row must stay available for review.");
            Assert.AreEqual(1, plan.SkippedTemplateRows, "Status, display row, bank, formula balance and helper/code fields alone are not transaction evidence.");
            Assert.AreEqual(9, plan.Rows[0].Transaction.SourceRowNumber, "Filtered rows must not shift physical source-row metadata.");
            Assert.IsTrue(plan.Rows[1].Transaction.IsIncomplete);
            Assert.AreEqual("کارمزد", plan.Rows[1].Transaction.OperationType);
        }

        [TestMethod]
        public void NineBankSourceRowCountsReduceToTheAuditedTransactionCounts()
        {
            // Aggregate inventory only; fixtures are synthetic and contain no bank/customer records.
            Tuple<string, int, int>[] sources =
            {
                Tuple.Create("صادرات 9009.xlsx", 1000, 355),
                Tuple.Create("صادرات 2006.xlsx", 1001, 178),
                Tuple.Create("کشاورزی6268.xlsx", 1000, 234),
                Tuple.Create("کشاورزی 1520.xlsx", 127, 127),
                Tuple.Create("مهر ایران.xlsx", 837, 177),
                Tuple.Create("ملت.xlsx", 1000, 15),
                Tuple.Create("سپه.xlsx", 1000, 23),
                Tuple.Create("پست بانک.xlsx", 999, 117),
                Tuple.Create("قرض الحسنه باغدشت.xlsx", 1000, 21)
            };

            foreach (Tuple<string, int, int> source in sources)
            {
                var rows = new string[source.Item2][];
                for (int index = 0; index < rows.Length; index++)
                {
                    rows[index] = index < source.Item3 ? CompleteRow() : BankTemplateRow();
                    if (index < source.Item3) rows[index][15] = source.Item1 + "-TX-" + index.ToString(CultureInfo.InvariantCulture);
                }

                var plan = BankTransactionImportWizard.BuildPreview(
                    Statement(rows), source.Item1, Path.GetFileNameWithoutExtension(source.Item1), 7, "تومان");

                Assert.AreEqual(source.Item3, plan.Rows.Count, source.Item1 + " transaction count");
                Assert.AreEqual(source.Item2 - source.Item3, plan.SkippedTemplateRows, source.Item1 + " skipped template count");
            }
        }

        [TestMethod]
        public void RepeatedExternalIdsWithinOneBankSheetUseStableSourceRowsWithoutLosingRawIds()
        {
            string[] first = CompleteRow();
            string[] second = CompleteRow();
            second[1] = "۲";
            second[5] = "برداشت از حساب";
            second[10] = "";
            second[11] = "۲٬۰۰۰";

            var plan = BankTransactionImportWizard.BuildPreview(
                Statement(first, second), "bank.xlsx", "سپه", 1, "تومان");

            Assert.AreEqual(2, plan.Rows.Count);
            Assert.AreEqual(2, plan.DuplicateExternalIdRows);
            Assert.AreEqual(1, plan.DuplicateExternalIdGroups);
            Assert.AreEqual("TX-001", plan.Rows[0].Transaction.ExternalTransactionId);
            Assert.AreEqual("TX-001", plan.Rows[1].Transaction.ExternalTransactionId);
            StringAssert.Contains(Convert.ToString(plan.Preview.Rows[0]["هشدار واردسازی"]), "شناسهٔ بیرونی");
            StringAssert.Contains(Convert.ToString(plan.Preview.Rows[1]["هشدار واردسازی"]), "شناسهٔ بیرونی");
            var firstOnly = BankTransactionImportWizard.BuildPreview(
                Statement(first), "bank.xlsx", "سپه", 1, "تومان");
            Assert.AreEqual(firstOnly.Rows[0].SourceKey, plan.Rows[0].SourceKey,
                "The first duplicate keeps its legacy external key so prior imports remain recognizable.");
            Assert.AreNotEqual(plan.Rows[0].SourceKey, plan.Rows[1].SourceKey,
                "Rows sharing an external id must not collapse into one imported record.");
        }

        [TestMethod]
        public void SmsKeyCanSupplyAnExternalIdentityAndRawSourceInformationRemainsVisible()
        {
            string[] row = CompleteRow();
            row[15] = "";
            row[18] = "پیامک بانکی؛ SMSKEY=SMS-7001";

            var plan = BankTransactionImportWizard.BuildPreview(
                Statement(row), "sms.xlsx", "ملت", 1, "تومان");

            Assert.AreEqual("SMS-7001", plan.Rows[0].Transaction.ExternalTransactionId);
            StringAssert.Contains(plan.Rows[0].Transaction.Description, "اطلاعات منبع: پیامک بانکی؛ SMSKEY=SMS-7001");
        }

        [TestMethod]
        public void SourceSpecificUnconfirmedStatusesStayPendingAndArePreserved()
        {
            foreach (string rawStatus in new[] { "تأیید نشده", "جدید بانکی", "نیازمند بررسی", "مغایرت بانکی" })
            {
                string[] row = CompleteRow();
                row[0] = rawStatus;
                var plan = BankTransactionImportWizard.BuildPreview(
                    Statement(row), "status.xlsx", "بانک ملی", 1, "تومان");

                Assert.AreEqual("pending", plan.Rows[0].Transaction.ConfirmationState, rawStatus);
                StringAssert.Contains(plan.Rows[0].Transaction.Description, "وضعیت تأیید مبدأ: " + rawStatus);
            }
        }

        [TestMethod]
        public void PreviewIsCappedAtThreeHundredRowsWhilePlanKeepsEveryTransaction()
        {
            var rows = new string[ImportPreviewRows.MaximumDisplayedRows + 1][];
            for (int index = 0; index < rows.Length; index++)
            {
                rows[index] = CompleteRow();
                rows[index][1] = (index + 1).ToString(CultureInfo.InvariantCulture);
            }

            var plan = BankTransactionImportWizard.BuildPreview(
                Statement(rows), "large-statement.csv", "", 1, "تومان");

            Assert.AreEqual(rows.Length, plan.Rows.Count, "All records must remain available for analysis and import.");
            Assert.AreEqual(ImportPreviewRows.MaximumDisplayedRows, plan.Preview.Rows.Count,
                "Only the display-only preview should be capped.");
        }

        [TestMethod]
        public void MissingAndInvalidFieldsStayEmptyAndRemainImportableWithSeparateIncompleteLabel()
        {
            string[] row = CompleteRow();
            row[0] = "وضعیت ناشناخته";
            row[2] = "";
            row[3] = "تاریخ نامعتبر";
            row[4] = "";
            row[5] = "";
            row[6] = "";
            row[7] = "";
            row[8] = "";
            row[9] = "";
            row[10] = "عدد خراب";
            row[11] = "";
            row[12] = "";
            row[13] = "شرح موجود";

            var plan = BankTransactionImportWizard.BuildPreview(Statement(row), "partial.csv", "", 1, "", null);
            BankTransaction transaction = plan.Rows[0].Transaction;

            Assert.AreEqual(1, plan.Rows.Count, "Incomplete source rows remain available for import.");
            Assert.IsNull(transaction.TransactionDate);
            Assert.AreEqual("", transaction.TransactionTime);
            Assert.AreEqual("", transaction.OperationType);
            Assert.AreEqual("", transaction.CustomerCode);
            Assert.AreEqual("", transaction.CustomerName);
            Assert.AreEqual("", transaction.Direction);
            Assert.AreEqual(0m, transaction.Amount);
            Assert.AreEqual("", transaction.AmountExact);
            Assert.AreEqual("", transaction.DepositExact);
            Assert.AreEqual("", transaction.SourceBalanceExact);
            Assert.AreEqual("", transaction.Currency);
            Assert.AreEqual("", transaction.ConfirmationState);
            Assert.AreEqual("نامشخص", transaction.ConfirmationLabel);
            Assert.IsTrue(transaction.IsIncomplete);
            StringAssert.StartsWith(transaction.CompletionLabel, "ناقص");
            StringAssert.Contains(transaction.Description, "تاریخ (مقدار نامعتبر): تاریخ نامعتبر");
            StringAssert.Contains(transaction.Description, "وضعیت تأیید (مقدار نامعتبر): وضعیت ناشناخته");
            StringAssert.Contains(transaction.Description, "شرح موجود");
            StringAssert.Contains(transaction.ImportWarnings, "فیلد مقصد خالی نگه داشته شد");
        }

        [TestMethod]
        public void CsvReaderSupportsSemicolonDelimitedBankStatements()
        {
            string directory = Path.Combine(Path.GetTempPath(), "MazanBankCsvDelimiter-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "statement.csv");
            try
            {
                File.WriteAllText(path, "Date;Amount\r\n2026-03-21;10");
                DataTable source = CatalogWorkbook.Read(path, delimiter: ';');
                var plan = BankTransactionImportWizard.BuildPreview(source, path, "", 1, "تومان");
                Assert.AreEqual(1, plan.Rows.Count);
                Assert.AreEqual(new DateTime(2026, 3, 21), plan.Rows[0].Transaction.TransactionDate.Value);
                Assert.AreEqual(10m, plan.Rows[0].Transaction.Amount);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [TestMethod]
        public void SourceCurrencyOverridesFileFallbackAndUnknownCurrencyStaysBlank()
        {
            var source = new DataTable();
            source.Columns.Add("Currency");
            source.Columns.Add("Deposit");
            source.Rows.Add("IRR", "10");
            source.Rows.Add("EUR", "20");
            var plan = BankTransactionImportWizard.BuildPreview(source, "currency.csv", "", 1, "تومان");
            Assert.AreEqual("ریال", plan.Rows[0].Transaction.Currency);
            Assert.AreEqual("", plan.Rows[1].Transaction.Currency);
            StringAssert.Contains(plan.Rows[1].Transaction.Description, "Currency (مقدار نامعتبر): EUR");
            Assert.IsTrue(plan.Rows[1].Transaction.IsIncomplete);
        }

        [TestMethod]
        public void EuropeanDecimalStyleKeepsThousandsAndFractionalDigitsExact()
        {
            var source = new DataTable();
            source.Columns.Add("Deposit");
            source.Columns.Add("Balance");
            source.Rows.Add("1.234,56", "−9.876,54");
            source.Rows.Add("1.234", "1.23");
            source.Rows.Add("۱٬۲۳۴٫۵۶", "0");
            var plan = BankTransactionImportWizard.BuildPreview(source, "european.csv", "", 1, "تومان",
                numberFormat: BankTransactionImportWizard.NumberFormatEuropean);
            BankTransaction transaction = plan.Rows[0].Transaction;
            Assert.AreEqual(1234.56m, transaction.Amount);
            Assert.AreEqual("1234.56", transaction.AmountExact);
            Assert.AreEqual("-9876.54", transaction.SourceBalanceExact);
            Assert.AreEqual("1234", plan.Rows[1].Transaction.DepositExact);
            Assert.AreEqual("", plan.Rows[1].Transaction.SourceBalanceExact,
                "A malformed European group must remain blank instead of being reinterpreted as a dot-decimal number.");
            StringAssert.Contains(plan.Rows[1].Transaction.ImportWarnings, "معتبر نبود");
            Assert.AreEqual("1234.56", plan.Rows[2].Transaction.DepositExact);
        }

        [TestMethod]
        public void LocalizedDecimalStyleUsesPointDecimalsAndRejectsMalformedCommaGroups()
        {
            var source = new DataTable();
            source.Columns.Add("Deposit");
            source.Rows.Add("1.234");
            source.Rows.Add("1,234.56");
            source.Rows.Add("1234,567");
            source.Rows.Add("1,23");
            source.Rows.Add("−0.125");
            var plan = BankTransactionImportWizard.BuildPreview(source, "localized.csv", "", 1, "تومان");
            Assert.AreEqual("1.234", plan.Rows[0].Transaction.DepositExact);
            Assert.AreEqual("1234.56", plan.Rows[1].Transaction.DepositExact);
            Assert.AreEqual("", plan.Rows[2].Transaction.DepositExact);
            Assert.AreEqual("", plan.Rows[3].Transaction.DepositExact);
            Assert.AreEqual("", plan.Rows[4].Transaction.DepositExact,
                "A negative deposit is invalid and must not be converted to a positive transaction.");
            StringAssert.Contains(plan.Rows[2].Transaction.Description, "1234,567");
            StringAssert.Contains(plan.Rows[4].Transaction.ImportWarnings, "مقدار نامعتبر");
        }

        [TestMethod]
        public void ParsesYearFirstAndDayFirstGregorianAndPersianStatementDates()
        {
            var source = new DataTable();
            source.Columns.Add("Date");
            source.Rows.Add("2026-03-21");
            source.Rows.Add("21.03.2026");
            source.Rows.Add("۰۱/۰۱/۱۴۰۵");
            source.Rows.Add("03/21/2026");
            source.Rows.Add("2026//03/21");
            var plan = BankTransactionImportWizard.BuildPreview(source, "dates.csv", "", 1, "تومان");
            Assert.AreEqual(new DateTime(2026, 3, 21), plan.Rows[0].Transaction.TransactionDate.Value);
            Assert.AreEqual(new DateTime(2026, 3, 21), plan.Rows[1].Transaction.TransactionDate.Value);
            Assert.AreEqual(new DateTime(2026, 3, 21), plan.Rows[2].Transaction.TransactionDate.Value);
            Assert.AreEqual(new DateTime(2026, 3, 21), plan.Rows[3].Transaction.TransactionDate.Value,
                "An unambiguous month-first Gregorian date is supported.");
            Assert.IsNull(plan.Rows[4].Transaction.TransactionDate,
                "Malformed repeated separators must not be collapsed into a valid date.");
        }

        [TestMethod]
        public void DirectAmountCanBePreservedWithoutInventingDirection()
        {
            var source = new DataTable();
            source.Columns.Add("Amount");
            source.Columns.Add("Direction");
            source.Rows.Add("۷۵۰", "");
            var plan = BankTransactionImportWizard.BuildPreview(source, "direct.csv", "", 1, "ریال");
            BankTransaction transaction = plan.Rows[0].Transaction;

            Assert.AreEqual(750m, transaction.Amount);
            Assert.AreEqual("750", transaction.AmountExact);
            Assert.AreEqual("", transaction.Direction);
            Assert.IsTrue(transaction.IsIncomplete);
        }

        [TestMethod]
        public void SimultaneousDepositAndWithdrawalAreKeptButNotNetGuessed()
        {
            var source = new DataTable();
            source.Columns.Add("Deposit");
            source.Columns.Add("Withdrawal");
            source.Rows.Add("100", "40");
            var plan = BankTransactionImportWizard.BuildPreview(source, "ambiguous.csv", "", 1, "تومان");
            BankTransaction transaction = plan.Rows[0].Transaction;

            Assert.AreEqual("100", transaction.DepositExact);
            Assert.AreEqual("40", transaction.WithdrawalExact);
            Assert.AreEqual(0m, transaction.Amount);
            Assert.AreEqual("", transaction.Direction);
            Assert.IsTrue(transaction.IsIncomplete);
            StringAssert.Contains(transaction.ImportWarnings, "واریز و برداشت هم‌زمان");
        }

        [TestMethod]
        public void ExcelDateTimeAndRawNumbersSurviveWorkbookReadingAndMapping()
        {
            string directory = Path.Combine(Path.GetTempPath(), "MazanBankImport-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "statement.xlsx");
            try
            {
                using (var workbook = new XLWorkbook())
                {
                    var sheet = workbook.AddWorksheet("گردش حساب");
                    sheet.Cell(1, 1).Value = "صورت‌حساب آزمایشی";
                    string[] headers = { "تاریخ", "ساعت", "عملیات", "کد طرف حساب", "نام طرف حساب", "گروه", "زیرگروه", "بانک", "واریز", "برداشت", "مانده", "شماره چک / مرجع", "کارمزد" };
                    for (int i = 0; i < headers.Length; i++) sheet.Cell(2, i + 1).Value = headers[i];
                    sheet.Cell(3, 1).Value = new DateTime(2026, 3, 21);
                    sheet.Cell(3, 1).Style.DateFormat.Format = "yyyy-mm-dd";
                    sheet.Cell(3, 2).Value = new DateTime(2026, 3, 21, 8, 30, 0);
                    sheet.Cell(3, 2).Style.DateFormat.Format = "hh:mm";
                    sheet.Cell(3, 3).Value = "انتقال";
                    sheet.Cell(3, 4).Value = "C-001";
                    sheet.Cell(3, 5).Value = "طرف حساب آزمون";
                    sheet.Cell(3, 6).Value = "گروه";
                    sheet.Cell(3, 7).Value = "زیرگروه";
                    sheet.Cell(3, 8).Value = "بانک ملی";
                    sheet.Cell(3, 9).Value = 1234.567891;
                    sheet.Cell(3, 9).Style.NumberFormat.Format = "#,##0.00";
                    sheet.Cell(3, 10).Value = "";
                    sheet.Cell(3, 11).Value = -99.876543;
                    sheet.Cell(3, 11).Style.NumberFormat.Format = "#,##0.00";
                    sheet.Cell(3, 12).Value = "REF-01";
                    sheet.Cell(3, 13).Value = 12.3456;
                    sheet.Cell(3, 13).Style.NumberFormat.Format = "0.0";
                    workbook.SaveAs(path);
                }

                Assert.AreEqual(2, BankTransactionImportWizard.DetectHeaderRow(path, "گردش حساب"));
                DataTable source = CatalogWorkbook.Read(path, "گردش حساب", skipRows: 1);
                var plan = BankTransactionImportWizard.BuildPreview(source, path, "گردش حساب", 2, "تومان",
                    numberFormat: BankTransactionImportWizard.NumberFormatEuropean);
                BankTransaction transaction = plan.Rows[0].Transaction;
                Assert.AreEqual(3, transaction.SourceRowNumber);
                Assert.AreEqual(new DateTime(2026, 3, 21), transaction.TransactionDate.Value);
                Assert.AreEqual("08:30", transaction.TransactionTime);
                Assert.AreEqual("1234.567891", transaction.DepositExact);
                Assert.AreEqual("-99.876543", transaction.SourceBalanceExact);
                StringAssert.Contains(transaction.Description, "کارمزد: 12.3 (مقدار دقیق عددی مبدأ: 12.3456)");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [TestMethod]
        public void CsvBlankRowsDoNotShiftPhysicalSourceRowMetadata()
        {
            string directory = Path.Combine(Path.GetTempPath(), "MazanBankCsvRows-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "statement.csv");
            try
            {
                File.WriteAllText(path, "Date,Amount\r\n2026-03-21,10\r\n\r\n2026-03-22,20");
                DataTable source = CatalogWorkbook.Read(path);
                var plan = BankTransactionImportWizard.BuildPreview(source, path, "", 1, "تومان");
                Assert.AreEqual(2, plan.Rows.Count);
                Assert.AreEqual(2, plan.Rows[0].Transaction.SourceRowNumber);
                Assert.AreEqual(4, plan.Rows[1].Transaction.SourceRowNumber);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [TestMethod]
        public void PreviewRequiresAFileIdentityForSafeIdempotentImport()
        {
            var source = new DataTable();
            source.Columns.Add("Deposit");
            source.Rows.Add("10");
            Assert.ThrowsException<FormatException>(() =>
                BankTransactionImportWizard.BuildPreview(source, "", "", 1, "تومان"));
        }

        [TestMethod]
        public void MultipleSourceColumnsCanFeedOneDestinationWithoutDiscardingConflictingValues()
        {
            var source = new DataTable();
            source.Columns.Add("Deposit");
            source.Columns.Add("Credit");
            source.Rows.Add("100", "125");
            var mapping = BankTransactionImportWizard.SuggestMapping(source);
            mapping["Credit"] = BankTransactionImportWizard.DepositKey;

            BankTransaction transaction = BankTransactionImportWizard.BuildPreview(
                source, "duplicate.csv", "", 1, "تومان", mapping).Rows.Single().Transaction;

            Assert.AreEqual("100", transaction.DepositExact, "The leftmost nonblank source is deterministic for a typed destination.");
            StringAssert.Contains(transaction.Description, "Credit: 125");
            StringAssert.Contains(transaction.ImportWarnings, "چند ستون مبدأ");
            Assert.IsTrue(transaction.IsIncomplete, "Conflicting source values must remain visible for review.");
        }

        [TestMethod]
        public void ASourceColumnMayBePlacedIntoMoreThanOneDestination()
        {
            var source = new DataTable();
            source.Columns.Add("Event data");
            source.Rows.Add("2026-03-21");
            var destinationSources = new Dictionary<string, List<string>>
            {
                [BankTransactionImportWizard.DateKey] = new List<string> { "Event data" },
                [BankTransactionImportWizard.DescriptionKey] = new List<string> { "Event data" }
            };

            BankTransaction transaction = BankTransactionImportWizard.BuildPreviewWithMultipleSources(
                source, "reuse.csv", "", 1, "تومان", destinationSources).Rows.Single().Transaction;

            Assert.AreEqual(new DateTime(2026, 3, 21), transaction.TransactionDate);
            Assert.AreEqual("2026-03-21", transaction.Description);
        }

        [TestMethod]
        public void UserSelectedReviewFieldsCanAddARequiredOptionalField()
        {
            DataTable source = Statement(CompleteRow());
            var destinationSources = new Dictionary<string, List<string>>();
            foreach (KeyValuePair<string, string> suggestion in BankTransactionImportWizard.SuggestMapping(source))
            {
                if (suggestion.Value == BankTransactionImportWizard.ExtraFieldKey) continue;
                if (!destinationSources.TryGetValue(suggestion.Value, out List<string> headers))
                    destinationSources[suggestion.Value] = headers = new List<string>();
                headers.Add(suggestion.Key);
            }

            BankTransaction transaction = BankTransactionImportWizard.BuildPreviewWithMultipleSources(
                source, "required.csv", "", 1, "تومان", destinationSources,
                requiredReviewTargets: new[] { BankTransactionImportWizard.ReferenceKey }).Rows.Single().Transaction;
            transaction.IsPartyRegistered = true;

            Assert.AreEqual("1234.56", transaction.DepositExact);
            StringAssert.Contains(transaction.ImportWarnings, "شماره مرجع");
            Assert.IsTrue(transaction.IsIncomplete, "An explicitly required optional field must remain reviewable even on an otherwise complete row.");
        }
    }
}

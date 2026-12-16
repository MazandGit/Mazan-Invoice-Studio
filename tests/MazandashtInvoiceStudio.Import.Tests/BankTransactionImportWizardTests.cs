using System;
using System.Data;
using System.Globalization;
using System.IO;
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
            "وضعیت تطبیق چک", "نوع تراکنش منبع", "اطلاعات منبع", "کد گروه", "کد زیرگروه", "کد عملیات"
        };

        private static DataTable Statement(params string[][] rows)
        {
            var table = new DataTable();
            foreach (string header in Headers) table.Columns.Add(header);
            foreach (string[] row in rows) table.Rows.Add((object[])row);
            return table;
        }

        private static string[] CompleteRow()
        {
            return new[]
            {
                "تأیید شده", "۱", "بانک ملی", "۱۴۰۵/۰۱/۰۱", "۰۸:۳۰:۱۵", "واریز به حساب",
                "C-001", "طرف حساب آزمون", "دریافت", "فروش", "۱٬۲۳۴٫۵۶", "", "-۹۹٫۲۵",
                "شرح اصلی", "۱۲٫۵", "TX-001", "تطبیق شد", "انتقال", "سند مرجع", "G-01", "SG-01", "OP-01"
            };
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
            Assert.IsFalse(transaction.IsIncomplete, transaction.CompletionLabel);
            StringAssert.Contains(transaction.Description, "کارمزد: ۱۲٫۵");
            StringAssert.Contains(transaction.Description, "وضعیت تطبیق چک: تطبیق شد");
            StringAssert.Contains(transaction.Description, "کد گروه: G-01");
            StringAssert.Contains(transaction.Description, "کد زیرگروه: SG-01");
            StringAssert.Contains(transaction.Description, "کد عملیات: OP-01");
            Assert.AreEqual("-۹۹٫۲۵", plan.Preview.Rows[0]["مانده حساب"]);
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
        public void ExcelFormulaInMappedAmountIsPreviewedAsAnExplicitIncompleteRowInsteadOfClearingTheSheet()
        {
            string directory = Path.Combine(Path.GetTempPath(), "MazanBankFormula-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "formula.xlsx");
            try
            {
                using (var workbook = new XLWorkbook())
                {
                    var sheet = workbook.AddWorksheet("گردش");
                    string[] headers = { "تاریخ", "ساعت", "عملیات", "کد طرف حساب", "نام طرف حساب", "گروه", "زیرگروه", "بانک", "واریز", "مانده" };
                    for (int i = 0; i < headers.Length; i++) sheet.Cell(1, i + 1).Value = headers[i];
                    sheet.Cell(2, 1).Value = "2026-03-21"; sheet.Cell(2, 2).Value = "08:30"; sheet.Cell(2, 3).Value = "واریز";
                    sheet.Cell(2, 4).Value = "C-001"; sheet.Cell(2, 5).Value = "طرف حساب"; sheet.Cell(2, 6).Value = "گروه";
                    sheet.Cell(2, 7).Value = "زیرگروه"; sheet.Cell(2, 8).Value = "بانک"; sheet.Cell(2, 9).FormulaA1 = "1+1";
                    sheet.Cell(2, 10).Value = "0"; workbook.SaveAs(path);
                }
                DataTable source = CatalogWorkbook.Read(path, "گردش");
                var plan = BankTransactionImportWizard.BuildPreview(source, path, "گردش", 1, "تومان");
                var transaction = plan.Rows[0].Transaction;
                Assert.AreEqual(1, plan.Rows.Count);
                Assert.AreEqual("", transaction.DepositExact);
                Assert.AreEqual(0m, transaction.Amount);
                Assert.IsTrue(transaction.IsIncomplete);
                StringAssert.Contains(transaction.ImportWarnings, "فرمول ستون «واریز»");
                StringAssert.Contains(transaction.Description, "=1+1");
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
        public void ConflictingManualMappingsAreRejectedInsteadOfSilentlyDroppingColumns()
        {
            var source = new DataTable();
            source.Columns.Add("Deposit");
            source.Columns.Add("Credit");
            var mapping = BankTransactionImportWizard.SuggestMapping(source);
            mapping["Credit"] = BankTransactionImportWizard.DepositKey;
            Assert.ThrowsException<FormatException>(() => BankTransactionImportWizard.BuildPreview(source, "duplicate.csv", "", 1, "تومان", mapping));
        }
    }
}

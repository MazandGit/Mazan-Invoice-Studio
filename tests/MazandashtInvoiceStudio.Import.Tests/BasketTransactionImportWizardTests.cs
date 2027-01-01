using System;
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
    public class BasketTransactionImportWizardTests
    {
        private static DataTable Sample()
        {
            var table = new DataTable { Locale = CultureInfo.InvariantCulture };
            foreach (string header in new[]
            {
                "No.", "Date", "Type", "Doc / Bank", "Qty", "Unit Price", "Deposit", "Purchase", "Balance", "Notes", "Unmapped Audit"
            }) table.Columns.Add(header);
            table.Rows.Add("1", "1405/02/03", "تحویل سبد به شخص", "رسید ۳۱", "12", "1,234.50", "", "2500", "4,500", "یادداشت اصلی", "کد منبع X");
            return table;
        }

        [TestMethod]
        public void SourceQuantityAndMoneyRemainNeutralWithoutExplicitUnitsOrOperationSemantics()
        {
            DataTable source = Sample();
            var plan = BasketTransactionImportWizard.BuildPreview(source, "EntryBasket.xlsx", "Sheet1", 1,
                numberFormat: BasketTransactionImportWizard.NumberFormatLocalized);
            BasketLedgerEntry entry = plan.Rows[0].Entry;

            Assert.AreEqual(1, plan.Rows.Count);
            Assert.AreEqual("1", entry.SourceRecordNumber);
            Assert.AreEqual("1405/02/03", entry.EventDateFA);
            Assert.AreEqual("تحویل سبد به شخص", entry.OperationType);
            Assert.AreEqual("12", entry.QuantityExact);
            Assert.AreEqual("", entry.QuantityUnit, "Qty is not silently assumed to be baskets or weight.");
            Assert.AreEqual("1234.5", entry.UnitPriceExact);
            Assert.AreEqual("2500", entry.PurchaseExact);
            Assert.AreEqual("4500", entry.SourceBalanceExact);
            Assert.AreEqual("", entry.AmountExact);
            Assert.AreEqual("", entry.Currency);
            Assert.IsFalse(entry.IsCountMovement, "An unknown quantity unit must never affect basket counts.");
            Assert.IsTrue(plan.Rows[0].IsIncomplete, "Missing account/unit/currency must be flagged for review.");
            StringAssert.Contains(BasketTransactionImportWizard.FormatExtraFields(
                BasketTransactionImportWizard.DeserializeValues(entry.ExtraFieldsJson)), "Unmapped Audit: کد منبع X");
            var raw = BasketTransactionImportWizard.DeserializeValues(entry.RawSourceJson);
            Assert.AreEqual("کد منبع X", raw["Unmapped Audit"]);
            Assert.AreEqual("4,500", raw["Balance"]);
        }

        [TestMethod]
        public void PreviewIsCappedAtThreeHundredRowsWhilePlanKeepsEveryTransaction()
        {
            DataTable source = Sample();
            for (int rowNumber = 2; rowNumber <= ImportPreviewRows.MaximumDisplayedRows + 1; rowNumber++)
            {
                object[] values = source.Rows[0].ItemArray;
                values[0] = rowNumber.ToString(CultureInfo.InvariantCulture);
                source.Rows.Add(values);
            }

            BasketTransactionImportPlan plan = BasketTransactionImportWizard.BuildPreview(
                source, "large-basket-statement.csv", "", 1,
                numberFormat: BasketTransactionImportWizard.NumberFormatLocalized);

            Assert.AreEqual(source.Rows.Count, plan.Rows.Count, "All records must remain available for analysis and import.");
            Assert.AreEqual(ImportPreviewRows.MaximumDisplayedRows, plan.Preview.Rows.Count,
                "Only the display-only preview should be capped.");
        }

        [TestMethod]
        public void AmbiguousDateAndNumberGroupingsAreRetainedRatherThanGuessed()
        {
            var table = new DataTable { Locale = CultureInfo.InvariantCulture };
            foreach (string header in new[] { "Date", "Qty", "Quantity Unit", "Amount", "Currency", "Account Code", "Type" }) table.Columns.Add(header);
            table.Rows.Add("03/04/2025", "1,234", "سبد", "1,234.56", "تومان", "P-1", "تحویل سبد به شخص");
            var unknown = BasketTransactionImportWizard.BuildPreview(table, "ambiguous.csv", "", 1,
                numberFormat: BasketTransactionImportWizard.NumberFormatUnknown);
            BasketLedgerEntry unresolved = unknown.Rows[0].Entry;
            Assert.AreEqual("", unresolved.EventDateFA);
            Assert.AreEqual("1,234", unresolved.QuantityExact);
            Assert.AreEqual("1,234.56", unresolved.AmountExact);
            Assert.IsTrue(unresolved.ImportWarnings.Contains("تاریخ"));
            Assert.IsTrue(unresolved.ImportWarnings.Contains("عدد ستون"));
            Assert.IsTrue(unknown.Rows[0].IsIncomplete);
            Assert.IsFalse(unresolved.IsCountMovement);

            Assert.IsFalse(BasketTransactionImportWizard.TryParseDate("2025/03/04", out _),
                "A four-digit Gregorian year followed by slash is intentionally not guessed as a date format.");
            Assert.IsFalse(BasketTransactionImportWizard.TryParseDate("03.04.2025", out _));
            Assert.IsTrue(BasketTransactionImportWizard.TryParseDate("1405.02.03", out _),
                "An explicit four-digit Jalali year remains supported.");
        }

        [TestMethod]
        public void DeclaredNumberFormatNormalizesDigitsButRowIdentitySurvivesSourceEdits()
        {
            DataTable source = Sample();
            var first = BasketTransactionImportWizard.BuildPreview(source, "EntryBasket.xlsx", "Sheet1", 1,
                numberFormat: BasketTransactionImportWizard.NumberFormatLocalized);
            source.Rows[0]["Deposit"] = "۱٬۲۳۴٫۵۶";
            var changed = BasketTransactionImportWizard.BuildPreview(source, "EntryBasket.xlsx", "Sheet1", 1,
                numberFormat: BasketTransactionImportWizard.NumberFormatLocalized);

            Assert.AreEqual("1234.56", changed.Rows[0].Entry.DepositExact);
            Assert.AreEqual(first.Rows[0].SourceKey, changed.Rows[0].SourceKey,
                "A source row's idempotency key must remain stable if its contents change.");
            Assert.AreNotEqual(first.Rows[0].PayloadHash, changed.Rows[0].PayloadHash,
                "Changed content under a stable source row key must be detected as a conflict.");
        }

        [TestMethod]
        public void FormulaAmountsAndPersianTextAreAvailableToTheBasketLedgerPreview()
        {
            string directory = Path.Combine(Path.GetTempPath(), "MazanBasketFormula-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "basket-formula.xlsx");
            try
            {
                using (var book = new XLWorkbook())
                {
                    var sheet = book.AddWorksheet("گردش سبد");
                    string[] headers = { "Date", "Type", "Account Code", "Account Name", "Qty", "Quantity Unit", "Deposit", "Currency", "Notes" };
                    for (int column = 0; column < headers.Length; column++) sheet.Cell(1, column + 1).Value = headers[column];
                    sheet.Cell(2, 1).Value = "۱۴۰۵/۰۲/۰۳";
                    sheet.Cell(2, 2).Value = "تحویل سبد به شخص";
                    sheet.Cell(2, 3).Value = "P-فارسی";
                    sheet.Cell(2, 4).Value = "طرف حساب فارسی";
                    sheet.Cell(2, 5).Value = 2;
                    sheet.Cell(2, 6).Value = "سبد";
                    sheet.Cell(2, 7).FormulaA1 = "1000*2.5";
                    sheet.Cell(2, 8).Value = "تومان";
                    sheet.Cell(2, 9).Value = "شرح فارسی";
                    book.SaveAs(path);
                }

                DataTable source = CatalogWorkbook.Read(path, "گردش سبد", evaluateFormulas: true);
                BasketTransactionImportPlan plan = BasketTransactionImportWizard.BuildPreview(source, path, "گردش سبد", 1,
                    numberFormat: BasketTransactionImportWizard.NumberFormatLocalized);

                Assert.AreEqual("2500", plan.Rows[0].Entry.DepositExact);
                Assert.AreEqual("طرف حساب فارسی", plan.Rows[0].Entry.AccountNameSnapshot);
                Assert.AreEqual("شرح فارسی", plan.Rows[0].Entry.Description);
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [TestMethod]
        public void ManualEntryFieldsAreSpecificToEachBasketOperation()
        {
            CollectionAssert.AreEqual(
                new[] { BasketTransactionImportWizard.ManualBasketNameField, BasketTransactionImportWizard.ManualQuantityField },
                BasketTransactionImportWizard.RequiredManualFields(BasketTransactionImportWizard.DeliverOperation).ToArray());
            CollectionAssert.AreEqual(
                new[] { BasketTransactionImportWizard.ManualBasketNameField, BasketTransactionImportWizard.ManualQuantityField },
                BasketTransactionImportWizard.RequiredManualFields(BasketTransactionImportWizard.ReturnOperation).ToArray());
            CollectionAssert.AreEqual(
                new[] { BasketTransactionImportWizard.ManualBasketNameField, BasketTransactionImportWizard.ManualQuantityField, BasketTransactionImportWizard.ManualUnitPriceField },
                BasketTransactionImportWizard.RequiredManualFields(BasketTransactionImportWizard.BuyOperation).ToArray());
            CollectionAssert.AreEqual(
                new[] { BasketTransactionImportWizard.ManualAmountField, BasketTransactionImportWizard.ManualCurrencyField },
                BasketTransactionImportWizard.RequiredManualFields(BasketTransactionImportWizard.TipOperation).ToArray());
            Assert.AreEqual(0, BasketTransactionImportWizard.RequiredManualFields(BasketTransactionImportWizard.OtherOperation).Count,
                "A custom or review-only operation should expose only the base fields and let the operator add row-specific custom columns.");
        }

        [TestMethod]
        public void ExplicitWholeBasketDeliveriesAreTheOnlyCountableMovement()
        {
            var entry = new BasketLedgerEntry
            {
                EventDateFA = "1405/02/03", OperationType = BasketTransactionImportWizard.DeliverOperation,
                AccountCode = "P-1", BasketNameSnapshot = "سبد سبز", QuantityExact = "4", QuantityUnit = "سبد"
            };
            Assert.IsTrue(BasketTransactionImportWizard.IsCountMovement(entry));
            Assert.AreEqual("+۴ سبد", entry.MovementLabel);
            entry.OperationType = BasketTransactionImportWizard.BuyOperation;
            entry.UnitPriceExact = "2500";
            Assert.IsTrue(BasketTransactionImportWizard.IsCountMovement(entry), "An actual basket purchase is a positive basket movement, unlike fruit transported in a weighbridge purchase.");
            Assert.AreEqual("+۴ سبد", entry.MovementLabel);
            entry.OperationType = BasketTransactionImportWizard.ReturnOperation;
            Assert.IsTrue(BasketTransactionImportWizard.IsCountMovement(entry));
            Assert.AreEqual("−۴ سبد", entry.MovementLabel);
            entry.OperationType = BasketTransactionImportWizard.DeliverOperation;
            entry.QuantityExact = "4.5";
            Assert.IsFalse(BasketTransactionImportWizard.IsCountMovement(entry));
            entry.QuantityExact = "4";
            entry.ImportWarnings = "واحد نیازمند بررسی";
            Assert.IsFalse(BasketTransactionImportWizard.IsCountMovement(entry));
            entry.ImportWarnings = "";
            entry.QuantityUnit = "عدد";
            Assert.IsFalse(BasketTransactionImportWizard.IsCountMovement(entry));
        }
    }
}

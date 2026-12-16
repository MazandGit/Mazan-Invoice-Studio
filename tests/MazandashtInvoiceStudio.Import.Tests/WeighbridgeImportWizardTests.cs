using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.IO;
using ClosedXML.Excel;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MazandashtInvoiceStudio.Import.Tests
{
    [TestClass]
    public class WeighbridgeImportWizardTests
    {
        private static DataTable StandardRows(params string[][] rows)
        {
            var table = new DataTable();
            foreach (string header in new[] { "Date", "Time", "Operation", "Account Code", "Account Name", "Citrus Type", "Basket Count", "Scale Weight", "Notes", "Driver" })
                table.Columns.Add(header);
            foreach (string[] values in rows) table.Rows.Add(values.Cast<object>().ToArray());
            return table;
        }

        private static string[] ValidRow(string notes = "", string driver = "") =>
            new[] { "۱۴۰۵/۰۱/۰۱", "۰۸:۳۰", "ورودی بار", "C-۰۰۱", "نمونه", "پرتقال", "۳", "۱۰۰٫۱۲۵۰۰۱", notes, driver };

        private static string Column(string key) => WeighbridgeImportWizard.PreviewColumnName(key);

        [TestMethod]
        public void CompletionCriteriaRequiresTheOperationalFieldsBeforeApproval()
        {
            var payload = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["WEIGH.EVENT_DATE"] = "1405/01/01",
                ["WEIGH.EVENT_TIME"] = "08:30",
                ["WEIGH.OPERATION_DISPLAY"] = "خرید",
                ["WEIGH.ACCOUNT_CODE"] = "C-001",
                ["WEIGH.PRODUCT_DISPLAY"] = "پرتقال",
                ["WEIGH.BASKET_COUNT"] = "۳",
                ["WEIGH.GROSS_WEIGHT_KG"] = "۱۰۰٫۱۲۵"
            };
            Assert.IsTrue(WeighbridgeCompletionCriteria.IsComplete(payload));

            payload["WEIGH.PRODUCT_DISPLAY"] = "";
            payload["WEIGH.BASKET_COUNT"] = "";
            payload["WEIGH.GROSS_WEIGHT_KG"] = "";
            string[] missing = WeighbridgeCompletionCriteria.MissingFields(payload);
            Assert.AreEqual(3, missing.Length);
            StringAssert.Contains(string.Join("، ", missing), "نوع محصول");
            StringAssert.Contains(string.Join("، ", missing), "تعداد سبد");
            StringAssert.Contains(string.Join("، ", missing), "وزن باسکول");
        }

        [TestMethod]
        public void IranianVehiclePlateIsNormalizedAndMalformedPlatesAreRejected()
        {
            Assert.AreEqual("12 ب 345 67", WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate("۱۲ ب ۳۴۵ ایران ۶۷"));
            Assert.AreEqual("12 ب 345 67", WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate("12-ب-345-67"));
            Assert.AreEqual("", WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate("  "));
            Assert.ThrowsException<FormatException>(() => WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate("12 ب 34 67"));
        }

        [TestMethod]
        public void MappedVehiclePlateIsValidatedAndStoredInCanonicalIranianFormat()
        {
            var sourceWithoutPlate = StandardRows(ValidRow());
            var withoutPlate = WeighbridgeImportWizard.BuildPreview(sourceWithoutPlate,
                WeighbridgeImportWizard.SuggestMapping(sourceWithoutPlate));
            Assert.IsFalse(withoutPlate.HasErrors);
            Assert.AreEqual(0, withoutPlate.IncompleteRows, "A vehicle plate is optional for operational completeness.");

            var source=StandardRows(ValidRow());
            source.Columns.Add("Plate");source.Rows[0]["Plate"]="۱۲ ب ۳۴۵ ایران ۶۷";
            var mapping=WeighbridgeImportWizard.SuggestMapping(source);
            var plan=WeighbridgeImportWizard.BuildPreview(source,mapping);
            Assert.IsFalse(plan.HasErrors);
            Assert.AreEqual("12 ب 345 67",plan.ResolvedRows.Rows[0][Column("WEIGH.VEHICLE_PLATE")]);

            source.Rows[0]["Plate"]="12 ب 34 67";
            plan=WeighbridgeImportWizard.BuildPreview(source,mapping);
            Assert.IsTrue(plan.HasErrors);
            StringAssert.Contains(Convert.ToString(plan.Preview.Rows[0][WeighbridgeImportWizard.IssuesColumn]),"پلاک");
        }

        [TestMethod]
        public void PersianAndEnglishBaskolHeadersMapToCanonicalFieldsAndKeepUnknownColumns()
        {
            var source = new DataTable();
            foreach (string header in WeighbridgeColumnCatalog.ModelBaskolPersianHeaders) source.Columns.Add(header);
            source.Columns.Add("شناسه راننده");
            var mapping = WeighbridgeImportWizard.SuggestMapping(source);
            string[] expected =
            {
                "WEIGH.ROW_NO", "WEIGH.EVENT_DATE", "WEIGH.EVENT_TIME", "WEIGH.RECEIPT_NUMBER",
                "WEIGH.OPERATION_DISPLAY", "WEIGH.DIRECTION_DISPLAY", "WEIGH.ACCOUNT_CODE",
                "WEIGH.ACCOUNT_DISPLAY", "WEIGH.PRODUCT_SUBGROUP_DISPLAY", "WEIGH.PRODUCT_DISPLAY",
                "WEIGH.GROSS_WEIGHT_KG", "WEIGH.BASKET_COUNT", "WEIGH.NET_AFTER_TARE_KG",
                "WEIGH.AMOUNT_IRR", "WEIGH.DESCRIPTION"
            };
            for (int index = 0; index < expected.Length; index++)
                Assert.AreEqual(expected[index], mapping[WeighbridgeColumnCatalog.ModelBaskolPersianHeaders[index]]);
            Assert.AreEqual(WeighbridgeImportWizard.ExtraFieldKey, mapping["شناسه راننده"]);

            var english = new DataTable();
            foreach (string header in WeighbridgeColumnCatalog.ModelBaskolEnglishHeaders) english.Columns.Add(header);
            var englishMapping = WeighbridgeImportWizard.SuggestMapping(english);
            for (int index = 0; index < expected.Length; index++)
                Assert.AreEqual(expected[index], englishMapping[WeighbridgeColumnCatalog.ModelBaskolEnglishHeaders[index]]);
        }

        [TestMethod]
        public void PersianValuesAreNormalizedAndExactDecimalsAreNotRounded()
        {
            var source = StandardRows(ValidRow("", "راننده الف"));
            var plan = WeighbridgeImportWizard.BuildPreview(source, WeighbridgeImportWizard.SuggestMapping(source));

            Assert.IsFalse(plan.HasErrors, string.Join(" | ", plan.GlobalErrors.Concat(plan.Preview.Rows.Cast<DataRow>().Select(row => Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn])))));
            Assert.AreEqual(1, plan.ValidRows);
            Assert.AreEqual("1405/01/01", plan.Preview.Rows[0][Column("WEIGH.EVENT_DATE")]);
            Assert.AreEqual("08:30", plan.Preview.Rows[0][Column("WEIGH.EVENT_TIME")]);
            Assert.AreEqual("خرید", plan.Preview.Rows[0][Column("WEIGH.OPERATION_DISPLAY")]);
            Assert.AreEqual("100.125001", plan.Preview.Rows[0][Column("WEIGH.GROSS_WEIGHT_KG")]);
            Assert.AreEqual("3", plan.Preview.Rows[0][Column("WEIGH.BASKET_COUNT")]);
            DataColumn extra = plan.Preview.Columns.Cast<DataColumn>().Single(column => column.ExtendedProperties["ExtraField"] as bool? == true);
            Assert.AreEqual("فیلد اضافی · Driver", extra.Caption);
            Assert.AreEqual("راننده الف", plan.ResolvedRows.Rows[0][extra.ColumnName]);
        }

        [TestMethod]
        public void OriginalSourceRowNumberSurvivesWorkbooksWithSkippedRows()
        {
            var source = StandardRows(ValidRow());
            source.ExtendedProperties["SourceRowNumbers"] = new[] { 23 };
            var plan = WeighbridgeImportWizard.BuildPreview(source, WeighbridgeImportWizard.SuggestMapping(source));
            Assert.AreEqual(23, plan.Preview.Rows[0][WeighbridgeImportWizard.SourceRowColumn]);
            Assert.AreEqual("23", plan.ResolvedRows.Rows[0][WeighbridgeImportWizard.ResolvedSourceRowsColumn]);
        }

        [TestMethod]
        public void FormulaInMappedWeighbridgeFieldAppearsInPreviewAndBlocksOnlyThatRow()
        {
            string directory = Path.Combine(Path.GetTempPath(), "MazanWeighbridgeFormula-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "formula.xlsx");
            try
            {
                using (var workbook = new XLWorkbook())
                {
                    var sheet = workbook.AddWorksheet("توزین");
                    string[] headers = { "Date", "Time", "Operation", "Account Code", "Account Name", "Citrus Type", "Basket Count", "Scale Weight" };
                    for (int i = 0; i < headers.Length; i++) sheet.Cell(1, i + 1).Value = headers[i];
                    string[] values = { "1405/01/01", "08:30", "خرید", "C-001", "طرف حساب", "پرتقال", "3", "" };
                    for (int i = 0; i < values.Length; i++) if (i != 7) sheet.Cell(2, i + 1).Value = values[i];
                    sheet.Cell(2, 8).FormulaA1 = "1+1"; workbook.SaveAs(path);
                }
                DataTable source = CatalogWorkbook.Read(path, "توزین");
                var plan = WeighbridgeImportWizard.BuildPreview(source, WeighbridgeImportWizard.SuggestMapping(source));
                Assert.IsTrue(plan.HasErrors);
                Assert.AreEqual("=1+1", Convert.ToString(plan.Preview.Rows[0][Column("WEIGH.GROSS_WEIGHT_KG")]));
                StringAssert.Contains(Convert.ToString(plan.Preview.Rows[0][WeighbridgeImportWizard.IssuesColumn]), "فرمول");
                Assert.AreEqual(0, plan.ValidRows);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [TestMethod]
        public void InvalidDateTimeOperationAndWeightAreReportedBeforeAnyImportCanProceed()
        {
            string[] invalid = ValidRow();
            invalid[0] = "۱۴۰۵/۱۳/۴۰";
            invalid[1] = "۲۵:۷۰";
            invalid[2] = "عملیات نامشخص";
            invalid[7] = "-۱";
            var source = StandardRows(invalid);
            var plan = WeighbridgeImportWizard.BuildPreview(source, WeighbridgeImportWizard.SuggestMapping(source));
            string issues = Convert.ToString(plan.Preview.Rows[0][WeighbridgeImportWizard.IssuesColumn]);

            Assert.IsTrue(plan.HasErrors);
            StringAssert.Contains(issues, "تاریخ");
            StringAssert.Contains(issues, "ساعت");
            StringAssert.Contains(issues, "عملیات");
            StringAssert.Contains(issues, "وزن باسکول");
            Assert.AreEqual(0, plan.ValidRows);
        }

        [TestMethod]
        public void UnresolvedDuplicatesBlockPreviewAndMergeCanRetainMissingOptionalData()
        {
            var source = StandardRows(ValidRow("", ""), ValidRow("شرح پیوست", "راننده ب"));
            var plan = WeighbridgeImportWizard.BuildPreview(source, WeighbridgeImportWizard.SuggestMapping(source));
            Assert.IsTrue(plan.HasErrors);
            Assert.AreEqual(1, plan.DuplicateRows);
            Assert.AreEqual(1, plan.ValidRows);
            Assert.AreEqual(0, plan.MergedRows);

            plan.Preview.Rows[1][WeighbridgeImportWizard.DuplicateActionColumn] = WeighbridgeImportWizard.MergeDuplicateAction;
            plan = WeighbridgeImportWizard.Validate(plan.Preview);
            Assert.IsFalse(plan.HasErrors, string.Join(" | ", plan.Preview.Rows.Cast<DataRow>().Select(row => Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn]))));
            Assert.AreEqual(1, plan.ValidRows);
            Assert.AreEqual(1, plan.MergedRows);
            Assert.AreEqual("شرح پیوست", plan.ResolvedRows.Rows[0][Column("WEIGH.DESCRIPTION")]);
            Assert.AreEqual("راننده ب", plan.ResolvedRows.Rows[0]["EXTRA_1"]);
            Assert.AreEqual("1, 2", plan.ResolvedRows.Rows[0][WeighbridgeImportWizard.ResolvedSourceRowsColumn]);
        }

        [TestMethod]
        public void DateAndTimeAloneDefineAnInFileDuplicateRegardlessOfOtherFields()
        {
            string[] first = ValidRow("شرح اول", "راننده الف");
            string[] second = ValidRow("شرح دوم", "راننده ب");
            second[2] = "فروش";
            second[3] = "C-۰۰۲";
            second[5] = "نارنگی";
            second[6] = "۴";
            second[7] = "۱۲۰٫۵";
            var source = StandardRows(first, second);
            var plan = WeighbridgeImportWizard.BuildPreview(source, WeighbridgeImportWizard.SuggestMapping(source));

            Assert.AreEqual(1, plan.DuplicateRows, "A matching date/time must be shown even when other row data differs.");
            Assert.IsTrue(plan.HasErrors, "The import must wait for an explicit resolution.");
            Assert.AreEqual("خرید", plan.Preview.Rows[0][Column("WEIGH.OPERATION_DISPLAY")]);
            Assert.AreEqual("فروش", plan.Preview.Rows[1][Column("WEIGH.OPERATION_DISPLAY")]);
            Assert.AreEqual("C-۰۰۱", plan.Preview.Rows[0][Column("WEIGH.ACCOUNT_CODE")]);
            Assert.AreEqual("C-۰۰۲", plan.Preview.Rows[1][Column("WEIGH.ACCOUNT_CODE")]);
            Assert.AreEqual("پرتقال", plan.Preview.Rows[0][Column("WEIGH.PRODUCT_DISPLAY")]);
            Assert.AreEqual("نارنگی", plan.Preview.Rows[1][Column("WEIGH.PRODUCT_DISPLAY")]);
            Assert.AreEqual("100.125001", plan.Preview.Rows[0][Column("WEIGH.GROSS_WEIGHT_KG")]);
            Assert.AreEqual("120.5", plan.Preview.Rows[1][Column("WEIGH.GROSS_WEIGHT_KG")]);
            plan.Preview.Rows[1][WeighbridgeImportWizard.DuplicateActionColumn] = WeighbridgeImportWizard.MergeDuplicateAction;
            plan = WeighbridgeImportWizard.Validate(plan.Preview);
            Assert.IsTrue(plan.HasErrors, "Merge must not silently overwrite conflicting operation/account/product/weight values.");
            StringAssert.Contains(Convert.ToString(plan.Preview.Rows[1][WeighbridgeImportWizard.IssuesColumn]), "تعارض");
            Assert.AreEqual("تطبیق با دیتابیس · تاریخ + ساعت", plan.Preview.Columns[WeighbridgeImportWizard.DatabaseMatchColumn].Caption);
        }

        [TestMethod]
        public void ConflictingMergeRequiresExplicitReplacementAndReplacementUsesSelectedRow()
        {
            var source = StandardRows(ValidRow("شرح ردیف اول"), ValidRow("شرح ردیف دوم"));
            var plan = WeighbridgeImportWizard.BuildPreview(source, WeighbridgeImportWizard.SuggestMapping(source));
            plan.Preview.Rows[1][WeighbridgeImportWizard.DuplicateActionColumn] = WeighbridgeImportWizard.MergeDuplicateAction;
            plan = WeighbridgeImportWizard.Validate(plan.Preview);
            Assert.IsTrue(plan.HasErrors);
            StringAssert.Contains(Convert.ToString(plan.Preview.Rows[1][WeighbridgeImportWizard.IssuesColumn]), "تعارض");

            plan.Preview.Rows[1][WeighbridgeImportWizard.DuplicateActionColumn] = WeighbridgeImportWizard.ReplaceDuplicateAction;
            plan = WeighbridgeImportWizard.Validate(plan.Preview);
            Assert.IsFalse(plan.HasErrors);
            Assert.AreEqual(1, plan.ReplacedRows);
            Assert.AreEqual("شرح ردیف دوم", plan.ResolvedRows.Rows[0][Column("WEIGH.DESCRIPTION")]);
        }

        [TestMethod]
        public void RejectingDuplicateIsExplicitAndDoesNotCreateAnotherResolvedRow()
        {
            var source = StandardRows(ValidRow(), ValidRow("تکراری"));
            var plan = WeighbridgeImportWizard.BuildPreview(source, WeighbridgeImportWizard.SuggestMapping(source));
            plan.Preview.Rows[1][WeighbridgeImportWizard.DuplicateActionColumn] = WeighbridgeImportWizard.RejectDuplicateAction;
            plan = WeighbridgeImportWizard.Validate(plan.Preview);

            Assert.IsFalse(plan.HasErrors);
            Assert.AreEqual(1, plan.ValidRows);
            Assert.AreEqual(1, plan.RejectedRows);
            Assert.AreEqual("رد شد به انتخاب کاربر", plan.Preview.Rows[1][WeighbridgeImportWizard.StatusColumn]);
        }

        [TestMethod]
        public void UnknownSourceHeaderCanBeManuallyMappedToCanonicalField()
        {
            var source = StandardRows(ValidRow());
            source.Columns.Add("محصول ثبت‌شده در باسکول");
            source.Rows[0]["محصول ثبت‌شده در باسکول"] = "نارنگی";
            var mapping = WeighbridgeImportWizard.SuggestMapping(source);
            mapping["Citrus Type"] = "";
            mapping["محصول ثبت‌شده در باسکول"] = "WEIGH.PRODUCT_DISPLAY";

            var plan = WeighbridgeImportWizard.BuildPreview(source, mapping);
            Assert.IsFalse(plan.HasErrors, string.Join(" | ", plan.GlobalErrors.Concat(plan.Preview.Rows.Cast<DataRow>().Select(row => Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn])))));
            Assert.AreEqual("نارنگی", plan.ResolvedRows.Rows[0][Column("WEIGH.PRODUCT_DISPLAY")]);
        }

        [TestMethod]
        public void EditablePreviewValuesAreRevalidatedAndMappedTargetsCannotCollide()
        {
            var source = StandardRows(ValidRow());
            var mapping = WeighbridgeImportWizard.SuggestMapping(source);
            var plan = WeighbridgeImportWizard.BuildPreview(source, mapping);
            plan.Preview.Rows[0][Column("WEIGH.GROSS_WEIGHT_KG")] = "۱۰٫۰۰۰۱۲۵";
            plan = WeighbridgeImportWizard.Validate(plan.Preview);
            Assert.IsFalse(plan.HasErrors);
            Assert.AreEqual("10.000125", plan.ResolvedRows.Rows[0][Column("WEIGH.GROSS_WEIGHT_KG")]);

            mapping["Notes"] = "WEIGH.GROSS_WEIGHT_KG";
            Assert.ThrowsException<FormatException>(() => WeighbridgeImportWizard.BuildPreview(source, mapping));
        }

        [TestMethod]
        public void SparseRowWithDateTimeCanBeSavedAsIncompleteAndCompletedInUnmappedPreviewFields()
        {
            var source = new DataTable();
            source.Columns.Add("Date");
            source.Columns.Add("Time");
            source.Rows.Add("۱۴۰۵/۰۱/۰۲", "۰۹:۰۵");

            var plan = WeighbridgeImportWizard.BuildPreview(source, WeighbridgeImportWizard.SuggestMapping(source));
            Assert.IsFalse(plan.HasErrors, string.Join(" | ", plan.Preview.Rows.Cast<DataRow>()
                .Select(row => Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn]))));
            Assert.AreEqual(1, plan.ValidRows);
            Assert.AreEqual(1, plan.IncompleteRows);
            StringAssert.Contains(Convert.ToString(plan.Preview.Rows[0][WeighbridgeImportWizard.StatusColumn]), "در حال بررسی");
            Assert.AreEqual("", Convert.ToString(plan.ResolvedRows.Rows[0][Column("WEIGH.GROSS_WEIGHT_KG")]));

            // These canonical columns were absent from the source sheet; an operator can
            // fill them in the preview and the same validator normalizes those edits.
            plan.Preview.Rows[0][Column("WEIGH.OPERATION_DISPLAY")] = "purchase";
            plan.Preview.Rows[0][Column("WEIGH.ACCOUNT_DISPLAY")] = "حساب نمونه";
            plan.Preview.Rows[0][Column("WEIGH.PRODUCT_DISPLAY")] = "پرتقال";
            plan.Preview.Rows[0][Column("WEIGH.BASKET_COUNT")] = "۰";
            plan.Preview.Rows[0][Column("WEIGH.GROSS_WEIGHT_KG")] = "۱۰۰٫۲۵";
            plan = WeighbridgeImportWizard.Validate(plan.Preview);

            Assert.IsFalse(plan.HasErrors, string.Join(" | ", plan.Preview.Rows.Cast<DataRow>()
                .Select(row => Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn]))));
            Assert.AreEqual(0, plan.IncompleteRows);
            Assert.AreEqual("خرید", plan.ResolvedRows.Rows[0][Column("WEIGH.OPERATION_DISPLAY")]);
            Assert.AreEqual("0", plan.ResolvedRows.Rows[0][Column("WEIGH.BASKET_COUNT")]);
            Assert.AreEqual("100.25", plan.ResolvedRows.Rows[0][Column("WEIGH.GROSS_WEIGHT_KG")]);
        }

        [TestMethod]
        public void IncompleteDateTimeCannotBePersistedAndInvalidUnmappedValuesAreRejected()
        {
            var source = new DataTable();
            source.Columns.Add("Date");
            source.Columns.Add("Time");
            source.Rows.Add("۱۴۰۵/۰۱/۰۲", "");
            var plan = WeighbridgeImportWizard.BuildPreview(source, WeighbridgeImportWizard.SuggestMapping(source));
            Assert.IsTrue(plan.HasErrors, "The unique date+time key must remain mandatory for persistence.");
            Assert.AreEqual(0, plan.ValidRows);
            StringAssert.Contains(Convert.ToString(plan.Preview.Rows[0][WeighbridgeImportWizard.IssuesColumn]), "ساعت");

            source.Rows[0]["Time"] = "۰۹:۰۵";
            plan = WeighbridgeImportWizard.BuildPreview(source, WeighbridgeImportWizard.SuggestMapping(source));
            plan.Preview.Rows[0][Column("WEIGH.GROSS_WEIGHT_KG")] = "وزن نامعتبر";
            plan = WeighbridgeImportWizard.Validate(plan.Preview);
            Assert.IsTrue(plan.HasErrors, "Malformed edits in unmapped canonical fields must not be stored as incomplete text.");
            StringAssert.Contains(Convert.ToString(plan.Preview.Rows[0][WeighbridgeImportWizard.IssuesColumn]), "وزن باسکول");
        }

        [TestMethod]
        public void ExcelDateTimeAndFormattedNumericCellsKeepExactImportValues()
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MazanWeighImport-" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                using (var workbook = new XLWorkbook())
                {
                    var sheet = workbook.AddWorksheet("Baskol");
                    string[] headers = { "Date", "Time", "Operation", "Account Name", "Citrus Type", "Scale Weight", "Basket Count" };
                    for (int index = 0; index < headers.Length; index++) sheet.Cell(1, index + 1).Value = headers[index];
                    sheet.Cell(2, 1).Value = new DateTime(2026, 3, 21);
                    sheet.Cell(2, 1).Style.DateFormat.Format = "yyyy-MM-dd";
                    sheet.Cell(2, 2).Value = new DateTime(1899, 12, 30, 8, 30, 0);
                    sheet.Cell(2, 2).Style.DateFormat.Format = "hh:mm";
                    sheet.Cell(2, 3).Value = "purchase";
                    sheet.Cell(2, 4).Value = "نمونه";
                    sheet.Cell(2, 5).Value = "پرتقال";
                    sheet.Cell(2, 6).Value = 100.125001;
                    sheet.Cell(2, 6).Style.NumberFormat.Format = "0.0";
                    sheet.Cell(2, 7).Value = 3;
                    for (int index = 1; index <= headers.Length; index++) sheet.Cell(3, index).Value = sheet.Cell(2, index).Value;
                    sheet.Cell(3, 1).Value = new DateTime(2026, 3, 22).ToOADate();
                    sheet.Cell(3, 1).Style.NumberFormat.Format = "General";
                    workbook.SaveAs(path);
                }

                DataTable source = CatalogWorkbook.Read(path, "Baskol");
                var mapping = WeighbridgeImportWizard.SuggestMapping(source);
                DataTable exact = CatalogWorkbook.MappedData(source, mapping);
                var plan = WeighbridgeImportWizard.BuildPreview(exact, mapping);
                Assert.IsFalse(plan.HasErrors, string.Join(" | ", plan.GlobalErrors.Concat(plan.Preview.Rows.Cast<DataRow>().Select(row => Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn])))));
                Assert.AreEqual("08:30", plan.ResolvedRows.Rows[0][Column("WEIGH.EVENT_TIME")]);
                Assert.AreEqual(JalaliDate.Format(new DateTime(2026, 3, 21)), plan.ResolvedRows.Rows[0][Column("WEIGH.EVENT_DATE")]);
                Assert.AreEqual("100.125001", plan.ResolvedRows.Rows[0][Column("WEIGH.GROSS_WEIGHT_KG")]);
                Assert.AreEqual(JalaliDate.Format(new DateTime(2026, 3, 22)), plan.ResolvedRows.Rows[1][Column("WEIGH.EVENT_DATE")],
                    "An Excel date stored as an unformatted OLE Automation number must still import as a date.");
            }
            finally
            {
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            }
        }
    }
}

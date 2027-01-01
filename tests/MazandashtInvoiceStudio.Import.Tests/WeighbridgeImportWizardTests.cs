using System;
using System.Data;
using System.Globalization;
using System.Linq;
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
            Assert.AreEqual("راننده الف", plan.ResolvedRows.Rows[0][Column("WEIGH.DRIVER_NAME")]);
        }

        [TestMethod]
        public void DriverNameAndMobileAreOptionalCanonicalRowFields()
        {
            var source = StandardRows(ValidRow(driver: "راننده الف"));
            source.Columns.Add("Driver Phone");
            source.Rows[0]["Driver Phone"] = "";
            var mapping = WeighbridgeImportWizard.SuggestMapping(source);
            var plan = WeighbridgeImportWizard.BuildPreview(source, mapping);

            Assert.IsFalse(plan.HasErrors, string.Join(" | ", plan.GlobalErrors.Concat(plan.Preview.Rows.Cast<DataRow>()
                .Select(row => Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn])))));
            Assert.AreEqual("راننده الف", plan.ResolvedRows.Rows[0][Column("WEIGH.DRIVER_NAME")]);
            Assert.AreEqual("", plan.ResolvedRows.Rows[0][Column("WEIGH.DRIVER_PHONE")]);

            source.Rows[0]["Driver Phone"] = "+98 912 123 4567";
            plan = WeighbridgeImportWizard.BuildPreview(source, mapping);
            Assert.IsFalse(plan.HasErrors, string.Join(" | ", plan.GlobalErrors.Concat(plan.Preview.Rows.Cast<DataRow>()
                .Select(row => Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn])))));
            Assert.AreEqual("09121234567", plan.ResolvedRows.Rows[0][Column("WEIGH.DRIVER_PHONE")]);

            source.Rows[0]["Driver Phone"] = "123";
            plan = WeighbridgeImportWizard.BuildPreview(source, mapping);
            Assert.IsTrue(plan.HasErrors, "A non-empty driver mobile must be validated even though the field is optional.");
            StringAssert.Contains(Convert.ToString(plan.Preview.Rows[0][WeighbridgeImportWizard.IssuesColumn]), "موبایل");
        }

        [TestMethod]
        public void BasketTypeAndManualTareAreMappedAndInvalidTareIsRejected()
        {
            var source = StandardRows(ValidRow());
            source.Columns.Add("Basket Type");
            source.Columns.Add("ManualTareKg");
            source.Rows[0]["Basket Type"] = "سبد آبی";
            source.Rows[0]["ManualTareKg"] = "۰٫۶۲۵";
            var mapping = WeighbridgeImportWizard.SuggestMapping(source);
            var plan = WeighbridgeImportWizard.BuildPreview(source, mapping);

            Assert.IsFalse(plan.HasErrors, string.Join(" | ", plan.Preview.Rows.Cast<DataRow>()
                .Select(row => Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn]))));
            Assert.AreEqual("سبد آبی", plan.ResolvedRows.Rows[0][Column("WEIGH.BASKET_TYPE_DISPLAY")]);
            Assert.AreEqual("0.625", plan.ResolvedRows.Rows[0][Column("WEIGH.MANUAL_TARE_KG")]);

            source.Rows[0]["ManualTareKg"] = "-0.1";
            plan = WeighbridgeImportWizard.BuildPreview(source, mapping);
            Assert.IsTrue(plan.HasErrors, "A negative per-basket tare must never be accepted into a weighbridge record.");
            StringAssert.Contains(Convert.ToString(plan.Preview.Rows[0][WeighbridgeImportWizard.IssuesColumn]), "منفی");
        }

        [TestMethod]
        public void AmountIsAcceptedOnlyForIncomeAndTipOperations()
        {
            var income = StandardRows(ValidRow());
            income.Columns.Add("Amount");
            income.Rows[0]["Operation"] = "income";
            income.Rows[0]["Amount"] = "۱۲۵۰۰۰";
            var incomePlan = WeighbridgeImportWizard.BuildPreview(income, WeighbridgeImportWizard.SuggestMapping(income));
            Assert.IsFalse(incomePlan.HasErrors, string.Join(" | ", incomePlan.Preview.Rows.Cast<DataRow>().Select(row => Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn]))));
            Assert.AreEqual("درآمد", incomePlan.ResolvedRows.Rows[0][Column("WEIGH.OPERATION_DISPLAY")]);
            Assert.AreEqual("125000", incomePlan.ResolvedRows.Rows[0][Column("WEIGH.AMOUNT_IRR")]);

            var tip = StandardRows(ValidRow());
            tip.Columns.Add("Amount");
            tip.Rows[0]["Operation"] = "انعام";
            tip.Rows[0]["Amount"] = "۵۰۰۰";
            var tipPlan = WeighbridgeImportWizard.BuildPreview(tip, WeighbridgeImportWizard.SuggestMapping(tip));
            Assert.IsFalse(tipPlan.HasErrors, string.Join(" | ", tipPlan.Preview.Rows.Cast<DataRow>().Select(row => Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn]))));
            Assert.AreEqual("5000", tipPlan.ResolvedRows.Rows[0][Column("WEIGH.AMOUNT_IRR")]);

            var sale = StandardRows(ValidRow());
            sale.Columns.Add("Amount");
            sale.Rows[0]["Operation"] = "فروش";
            sale.Rows[0]["Amount"] = "۱۰۰۰۰";
            var salePlan = WeighbridgeImportWizard.BuildPreview(sale, WeighbridgeImportWizard.SuggestMapping(sale));
            Assert.IsTrue(salePlan.HasErrors);
            StringAssert.Contains(Convert.ToString(salePlan.Preview.Rows[0][WeighbridgeImportWizard.IssuesColumn]), "فقط برای عملیات");

            Assert.IsTrue(WeighbridgeColumnCatalog.AllowsAmountForOperation("درآمد"));
            Assert.IsTrue(WeighbridgeColumnCatalog.AllowsAmountForOperation("انعام"));
            Assert.IsFalse(WeighbridgeColumnCatalog.AllowsAmountForOperation("خرید"));
            Assert.IsFalse(WeighbridgeColumnCatalog.AllowsAmountForOperation("فروش"));
        }

        [TestMethod]
        public void RequiredFieldsFollowTheSelectedWeighbridgeOperation()
        {
            foreach (Tuple<string, string> alias in new[]
            {
                Tuple.Create("ورود بار", "خرید"),
                Tuple.Create("خروجی بار", "فروش")
            })
            {
                var aliasRows = StandardRows(ValidRow());
                aliasRows.Rows[0]["Operation"] = alias.Item1;
                var aliasPlan = WeighbridgeImportWizard.BuildPreview(aliasRows, WeighbridgeImportWizard.SuggestMapping(aliasRows));
                Assert.IsFalse(aliasPlan.HasErrors, "Configured cargo alias was rejected: " + alias.Item1);
                Assert.AreEqual(alias.Item2, aliasPlan.ResolvedRows.Rows[0][Column("WEIGH.OPERATION_DISPLAY")]);
            }

            var income = new DataTable();
            foreach (string header in new[] { "Date", "Time", "Operation", "Account Code", "Account Name", "Amount" }) income.Columns.Add(header);
            income.Rows.Add("۱۴۰۵/۰۱/۰۱", "۰۸:۳۰", "income", "C-001", "نمونه", "۱۲۵۰۰۰");
            var incomePlan = WeighbridgeImportWizard.BuildPreview(income, WeighbridgeImportWizard.SuggestMapping(income));
            Assert.IsFalse(incomePlan.HasErrors, string.Join(" | ", incomePlan.GlobalErrors.Concat(incomePlan.Preview.Rows.Cast<DataRow>().Select(row => Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn])))));

            income.Rows[0]["Amount"] = "";
            var missingAmountPlan = WeighbridgeImportWizard.BuildPreview(income, WeighbridgeImportWizard.SuggestMapping(income));
            Assert.IsTrue(missingAmountPlan.HasErrors);
            StringAssert.Contains(Convert.ToString(missingAmountPlan.Preview.Rows[0][WeighbridgeImportWizard.IssuesColumn]), "مبلغ");

            var sale = StandardRows(ValidRow());
            sale.Rows[0]["Operation"] = "فروش";
            sale.Rows[0]["Citrus Type"] = "";
            sale.Rows[0]["Basket Count"] = "";
            sale.Rows[0]["Scale Weight"] = "";
            var missingCargoPlan = WeighbridgeImportWizard.BuildPreview(sale, WeighbridgeImportWizard.SuggestMapping(sale));
            Assert.IsTrue(missingCargoPlan.HasErrors);
            string cargoIssues = Convert.ToString(missingCargoPlan.Preview.Rows[0][WeighbridgeImportWizard.IssuesColumn]);
            StringAssert.Contains(cargoIssues, "محصول");
            StringAssert.Contains(cargoIssues, "تعداد سبد");
            StringAssert.Contains(cargoIssues, "وزن باسکول");
        }

        [TestMethod]
        public void ConfiguredCustomOperationCanUseCommonFieldsAndItsOwnExtraColumns()
        {
            WeighbridgeColumnCatalog.SetConfiguredOperationTypes(new[] { "بازرسی سفارشی" });
            try
            {
                var source = new DataTable();
                foreach (string header in new[] { "Date", "Time", "Operation", "Account Code", "Account Name", "شماره پرونده" }) source.Columns.Add(header);
                source.Rows.Add("۱۴۰۵/۰۱/۰۱", "۰۸:۳۰", "بازرسی سفارشی", "C-001", "نمونه", "A-15");
                var plan = WeighbridgeImportWizard.BuildPreview(source, WeighbridgeImportWizard.SuggestMapping(source));
                Assert.IsFalse(plan.HasErrors, string.Join(" | ", plan.GlobalErrors.Concat(plan.Preview.Rows.Cast<DataRow>().Select(row => Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn])))));
                DataColumn extra = plan.Preview.Columns.Cast<DataColumn>().Single(column => column.ExtendedProperties["ExtraField"] as bool? == true);
                Assert.AreEqual("A-15", plan.ResolvedRows.Rows[0][extra.ColumnName]);

                var unconfiguredPurchase = StandardRows(ValidRow());
                unconfiguredPurchase.Rows[0]["Operation"] = "خرید";
                var rejectedPlan = WeighbridgeImportWizard.BuildPreview(unconfiguredPurchase, WeighbridgeImportWizard.SuggestMapping(unconfiguredPurchase));
                Assert.IsTrue(rejectedPlan.HasErrors, "Removing a standard operation from settings must also reject its Excel import alias.");

                WeighbridgeColumnCatalog.SetConfiguredOperationTypes(new[] { "ورودی بار" });
                var configuredAlias = StandardRows(ValidRow());
                configuredAlias.Rows[0]["Operation"] = "ورودی بار";
                var aliasPlan = WeighbridgeImportWizard.BuildPreview(configuredAlias, WeighbridgeImportWizard.SuggestMapping(configuredAlias));
                Assert.IsFalse(aliasPlan.HasErrors, "An explicitly configured cargo alias should remain a recognized cargo operation.");
                Assert.AreEqual("ورودی بار", aliasPlan.ResolvedRows.Rows[0][Column("WEIGH.OPERATION_DISPLAY")]);
            }
            finally { WeighbridgeColumnCatalog.SetConfiguredOperationTypes(new[] { "خرید", "فروش", "درآمد", "انعام" }); }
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
            Assert.AreEqual("راننده ب", plan.ResolvedRows.Rows[0][Column("WEIGH.DRIVER_NAME")]);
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
        public void WorkbookPreviewRetainsPhysicalSourceRowNumbersAfterSkippedRows()
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MazanWeighRows-" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                using (var workbook = new XLWorkbook())
                {
                    var sheet = workbook.AddWorksheet("Baskol");
                    sheet.Cell(1, 1).Value = "گزارش باسکول";
                    string[] headers = { "Date", "Time", "Operation", "Account Name", "Citrus Type", "Scale Weight", "Basket Count" };
                    string[] values = { "۱۴۰۵/۰۱/۰۱", "۰۸:۳۰", "ورودی بار", "نمونه", "پرتقال", "۱۰۰", "۳" };
                    for (int index = 0; index < headers.Length; index++)
                    {
                        sheet.Cell(2, index + 1).Value = headers[index];
                        sheet.Cell(3, index + 1).Value = values[index];
                    }
                    workbook.SaveAs(path);
                }

                DataTable source = CatalogWorkbook.Read(path, "Baskol", skipRows: 1);
                var plan = WeighbridgeImportWizard.BuildPreview(source, WeighbridgeImportWizard.SuggestMapping(source));
                Assert.AreEqual(3, Convert.ToInt32(plan.Preview.Rows[0][WeighbridgeImportWizard.SourceRowColumn]),
                    "The preview must report the actual worksheet row so errors beyond the first displayed rows can be found in Excel.");
            }
            finally
            {
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            }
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
                var plan = WeighbridgeImportWizard.BuildPreview(source, mapping);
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

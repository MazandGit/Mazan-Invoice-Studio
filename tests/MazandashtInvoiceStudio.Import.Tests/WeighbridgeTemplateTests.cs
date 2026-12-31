using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using MazandashtInvoiceStudio.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MazandashtInvoiceStudio.Import.Tests
{
    [TestClass]
    public class WeighbridgeTemplateTests
    {
        private string directory;
        private string FilePath(string name) => Path.Combine(directory, name);
        [TestInitialize] public void Setup() { directory = Path.Combine(Path.GetTempPath(), "MazanWeighbridge-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory); }
        [TestCleanup] public void Cleanup() { Directory.Delete(directory, true); }

        [TestMethod]
        public void ModelBaskolHeadersMapToCanonicalColumns()
        {
            string[] expectedPersian =
            {
                "WEIGH.ROW_NO", "WEIGH.EVENT_DATE", "WEIGH.EVENT_TIME", "WEIGH.RECEIPT_NUMBER",
                "WEIGH.OPERATION_DISPLAY", "WEIGH.DIRECTION_DISPLAY", "WEIGH.ACCOUNT_CODE",
                "WEIGH.ACCOUNT_DISPLAY", "WEIGH.PRODUCT_SUBGROUP_DISPLAY", "WEIGH.PRODUCT_DISPLAY",
                "WEIGH.GROSS_WEIGHT_KG", "WEIGH.BASKET_COUNT", "WEIGH.NET_AFTER_TARE_KG",
                "WEIGH.AMOUNT_IRR", "WEIGH.DESCRIPTION"
            };
            for (int i = 0; i < WeighbridgeColumnCatalog.ModelBaskolPersianHeaders.Length; i++)
            {
                WeighbridgeColumnDefinition definition = WeighbridgeColumnCatalog.Match(WeighbridgeColumnCatalog.ModelBaskolPersianHeaders[i]);
                Assert.IsNotNull(definition, "Persian model header was not mapped: " + WeighbridgeColumnCatalog.ModelBaskolPersianHeaders[i]);
                Assert.AreEqual(expectedPersian[i], definition.Key);
            }
            for (int i = 0; i < WeighbridgeColumnCatalog.ModelBaskolEnglishHeaders.Length; i++)
            {
                WeighbridgeColumnDefinition definition = WeighbridgeColumnCatalog.Match(WeighbridgeColumnCatalog.ModelBaskolEnglishHeaders[i]);
                Assert.IsNotNull(definition, "English model header was not mapped: " + WeighbridgeColumnCatalog.ModelBaskolEnglishHeaders[i]);
                Assert.AreEqual(expectedPersian[i], definition.Key);
            }
            Assert.AreEqual(WeighbridgeColumnCatalog.WeighbridgeSheetKeys.Length, WeighbridgeColumnCatalog.WeighbridgeSheetColumns.Count);
        }

        [TestMethod]
        public void DuplicateKeyUsesDateAndTimeOnlyAfterLocalizedNormalization()
        {
            var first = new Dictionary<string, string>
            {
                { "تاریخ", "۱۴۰۵/۰۱/۰۱" }, { "ساعت", "۰۸:۳۰" }, { "نوع عملیات", "خرید" },
                { "کد حساب", "C001" }, { "نام حساب (خودکار)", "نمونه" }, { "نوع مرکبات", "پرتقال" },
                { "وزن باسکول (kg)", "۱۰۰٫۵۰" }, { "تعداد سبد", "۱۰" }
            };
            var second = new Dictionary<string, string>
            {
                { "Date", "1405/01/01" }, { "Time", "08:30" }, { "Operation", "خرید" },
                { "Account Code", "C001" }, { "Account Name", "نمونه" }, { "Citrus Type", "پرتقال" },
                { "Scale Weight", "100.50" }, { "Basket Count", "10" }
            };
            Assert.AreEqual(WeighbridgeColumnCatalog.DuplicateKey(first), WeighbridgeColumnCatalog.DuplicateKey(second));
            second["Time"] = "08:30:00";
            second["Operation"] = "فروش";
            second["Account Code"] = "OTHER";
            second["Citrus Type"] = "نارنگی";
            second["Scale Weight"] = "1";
            second["Basket Count"] = "1";
            string duplicateKey = WeighbridgeColumnCatalog.DuplicateKey(first);
            Assert.AreEqual(duplicateKey, WeighbridgeColumnCatalog.DuplicateKey(second),
                "Rows sharing the same date and time must be surfaced for explicit user resolution even when details differ.");
            second["Time"] = "08:31";
            Assert.AreNotEqual(duplicateKey, WeighbridgeColumnCatalog.DuplicateKey(second),
                "A different event time must not match even when all other fields are ignored.");
            Assert.IsNull(WeighbridgeColumnCatalog.Match("ستون کاملا ناشناخته ۴۲"));
        }

        [TestMethod]
        public void TemplateUsesTheSuppliedEditableCompanyProfile()
        {
            string path = FilePath("weighbridge-current-company.xlsx");
            var profile = WeighbridgeColumnCatalog.CompanyFields.Select(field => new WeighbridgeCompanyField
            {
                Code = field.Code, Title = field.Title, Value = field.Value, Note = field.Note
            }).ToArray();
            profile.Single(field => field.Code == "CO05").Value = "شرکت آزمایشی قابل تغییر";
            WeighbridgeTemplate.Export(path, profile);
            using (var book = new XLWorkbook(path))
            {
                IXLWorksheet company = book.Worksheet("شرکت عامل");
                Assert.AreEqual("شرکت آزمایشی قابل تغییر", company.Cell(2, 3).GetString());
                Assert.AreEqual("قابل تغییر", company.Cell(2, 4).GetString());
            }
        }

        [TestMethod]
        public void TemplateCreatesFiveSheetsAndKeepsUniqueIdHidden()
        {
            string path = FilePath("weighbridge-template.xlsx");
            WeighbridgeTemplate.Export(path);
            using (var book = new XLWorkbook(path))
            {
                CollectionAssert.AreEqual(WeighbridgeTemplate.SheetNames, book.Worksheets.Select(s => s.Name).ToArray());
                IXLWorksheet weighbridge = book.Worksheet("دفتر باسکول");
                Assert.IsTrue(weighbridge.Column(1).IsHidden, "Hidden unique row id column is visible.");
                CollectionAssert.Contains(weighbridge.Row(1).Cells().Select(c => c.GetString()).ToArray(), "شناسه یکتای پنهان");
                string[] weighbridgeHeaders = weighbridge.Row(1).Cells().Select(c => c.GetString()).ToArray();
                CollectionAssert.Contains(weighbridgeHeaders, "وزن باسکول (kg)");
                CollectionAssert.Contains(weighbridgeHeaders, "نام راننده");
                CollectionAssert.Contains(weighbridgeHeaders, "موبایل راننده");
                IXLWorksheet company = book.Worksheet("شرکت عامل");
                CollectionAssert.Contains(company.Column(2).CellsUsed().Select(c => c.GetString()).ToArray(), "شناسه ملی");
                IXLWorksheet mapping = book.Worksheet("نگاشت ستونها");
                string[] mappingKeys = mapping.Column(2).CellsUsed().Select(c => c.GetString()).ToArray();
                CollectionAssert.Contains(mappingKeys, "WEIGH.RECORD_ID");
                CollectionAssert.Contains(mappingKeys, "WEIGH.DRIVER_NAME");
                CollectionAssert.Contains(mappingKeys, "WEIGH.DRIVER_PHONE");
                CollectionAssert.Contains(mappingKeys, "WEIGH.EXTRA_FIELD");
                IXLWorksheet events = book.Worksheet("رویدادها و تراکنشها");
                CollectionAssert.Contains(events.Row(1).Cells().Select(c => c.GetString()).ToArray(), "هشدار");
            }
        }
    }
}

using System;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MazandashtInvoiceStudio.Import.Tests
{
    [TestClass]
    public class CatalogWorkbookTests
    {
        private string directory;
        private string FilePath(string name) => Path.Combine(directory, name);
        [TestInitialize] public void Setup() { directory = Path.Combine(Path.GetTempPath(), "MazanWorkbook-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory); }
        [TestCleanup] public void Cleanup() { Directory.Delete(directory, true); }

        [TestMethod]
        public void StructuredAccountHeadersMapWithoutOverwritingLegacyFullName()
        {
            var table=new System.Data.DataTable();foreach(string column in new[]{"نام صاحب حساب","نام کوچک","نام خانوادگی","FirstName","NationalId","نشانی"})table.Columns.Add(column);
            var request=CatalogWorkbook.Automatic("Accounts",table);
            Assert.AreEqual("Name",request.Mapping["نام صاحب حساب"]);
            Assert.AreEqual("FirstName",request.Mapping["نام کوچک"]);
            Assert.AreEqual("FirstName",request.Mapping["FirstName"]);
            Assert.AreEqual("LastName",request.Mapping["نام خانوادگی"]);
            Assert.AreEqual("NationalId",request.Mapping["NationalId"]);
            Assert.AreEqual("Address",request.Mapping["نشانی"]);
        }

        [TestMethod]
        public void TemplateContainsSixEmptyGroupsAndPersianGuide()
        {
            string path = FilePath("template.xlsx"); CatalogWorkbook.ExportTemplate(path);
            using (var book = new XLWorkbook(path))
            {
                Assert.AreEqual(7, book.Worksheets.Count);
                foreach (var schema in CatalogDefinitions.Schemas)
                {
                    var sheet = book.Worksheet(schema.Key);
                    Assert.IsTrue(sheet.RightToLeft);
                    Assert.AreEqual(schema.Fields.Length, sheet.LastColumnUsed().ColumnNumber());
                    Assert.AreEqual(1, sheet.LastRowUsed().RowNumber());
                    Assert.AreEqual("@", sheet.Column(1).Style.NumberFormat.Format);
                }
            }
            Assert.ThrowsException<FormatException>(() => CatalogWorkbook.ReadPackage(path, "merge"));
        }

        [TestMethod]
        public void TemplateWithPersianSheetsReadsAllGroupsAndPreservesAccountCode()
        {
            string path = FilePath("package.xlsx"); CatalogWorkbook.ExportTemplate(path);
            using (var book = new XLWorkbook(path))
            {
                var accounts = book.Worksheet("Accounts"); accounts.Name = "طرف حساب‌ها";
                accounts.Cell(2, 1).Value = "0007"; accounts.Cell(2, 2).Value = "خریدار"; accounts.Cell(2, 3).Value = "طرف حساب آزمون";
                var cargo = book.Worksheet("Cargo"); cargo.Name = "انواع مركبات"; cargo.Cell(2, 1).Value = "تامسون";
                var baskets = book.Worksheet("Baskets"); baskets.Name = "سبدها"; baskets.Cell(2, 1).Value = "سبد آزمون"; baskets.Cell(2, 2).Value = "0.625";
                var products = book.Worksheet("CargoBaskets"); products.Name = "محصولات";
                products.Cell(2, 1).Value = "تامسون"; products.Cell(2, 2).Value = "سبد آزمون"; products.Cell(2, 3).Value = "0.625"; products.Cell(2, 4).Value = "تامسون ممتاز";
                book.Save();
            }
            var requests = CatalogWorkbook.ReadPackage(path, "merge");
            Assert.AreEqual(4, requests.Count); Assert.AreEqual("0007", requests.Single(r => r.Entity == "Accounts").Data.Rows[0][0]);
            Assert.AreEqual("ProductName", requests.Single(r => r.Entity == "CargoBaskets").Mapping["نام محصول"]);
        }

        [TestMethod]
        public void NumericFormattingDoesNotRoundImportedTareButCodeKeepsLeadingZeros()
        {
            string path = FilePath("precision.xlsx");
            using (var book = new XLWorkbook())
            {
                var sheet = book.AddWorksheet("Baskets"); sheet.Cell(1, 1).Value = "نام سبد"; sheet.Cell(1, 2).Value = "وزن خالی (کیلوگرم)";
                sheet.Cell(2, 1).Value = "سبد"; sheet.Cell(2, 2).Value = 0.625; sheet.Cell(2, 2).Style.NumberFormat.Format = "0.0";
                var accounts = book.AddWorksheet("Accounts"); accounts.Cell(1, 1).Value = "کد حساب";
                accounts.Cell(2, 1).Value = 7; accounts.Cell(2, 1).Style.NumberFormat.Format = "0000";
                book.SaveAs(path);
            }
            Assert.AreEqual("0.625", CatalogWorkbook.Read(path, "Baskets").Rows[0][1]);
            Assert.AreEqual("0007", CatalogWorkbook.Read(path, "Accounts").Rows[0][0]);
        }

        [TestMethod]
        public void ReaderRestoresCultureAndRejectsFormulasWithoutEvaluatingThem()
        {
            string path = FilePath("formula.xlsx");
            using (var book = new XLWorkbook())
            {
                var sheet = book.AddWorksheet("Cargo"); sheet.Cell(1, 1).Value = "نام مرکبات"; sheet.Cell(2, 1).FormulaA1 = "1+1"; book.SaveAs(path);
            }
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fa-IR");
                Assert.ThrowsException<FormatException>(() => CatalogWorkbook.Read(path));
                Assert.AreEqual("fa-IR", CultureInfo.CurrentCulture.Name);
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [TestMethod]
        public void UnknownSheetsAndColumnsBlockPackageInsteadOfSilentlyDroppingData()
        {
            string path = FilePath("unknown.xlsx"); CatalogWorkbook.ExportTemplate(path);
            using (var book = new XLWorkbook(path)) { book.AddWorksheet("Sales").Cell(1, 1).Value = "فاکتور"; book.Save(); }
            StringAssert.Contains(Assert.ThrowsException<FormatException>(() => CatalogWorkbook.ReadPackage(path, "merge")).Message, "Sales");
            using (var book = new XLWorkbook(path))
            {
                book.Worksheet("Sales").Delete(); var sheet = book.Worksheet("Cargo");
                sheet.Cell(1, 6).Value = "داده ناشناخته"; sheet.Cell(2, 1).Value = "تامسون"; sheet.Cell(2, 6).Value = "نباید حذف شود"; book.Save();
            }
            StringAssert.Contains(Assert.ThrowsException<FormatException>(() => CatalogWorkbook.ReadPackage(path, "merge")).Message, "داده ناشناخته");
        }

        [TestMethod]
        public void DuplicateAliasesForOneEntityAreRejected()
        {
            string path = FilePath("duplicate.xlsx");
            using (var book = new XLWorkbook()) { book.AddWorksheet("Cargo"); book.AddWorksheet("مرکبات"); book.SaveAs(path); }
            StringAssert.Contains(Assert.ThrowsException<FormatException>(() => CatalogWorkbook.ReadPackage(path, "merge")).Message, "بیش از یک شیت");
        }

        [TestMethod]
        public void AliasesNormalizeHeadersOnlyAndKeepValuesUntouched()
        {
            var table = new DataTable(); table.Columns.Add("كد طرف حساب"); table.Columns.Add("نام طرف حساب"); table.Columns.Add("شماره تماس");
            table.Rows.Add("۰۰۰۱", "نام اصلی", "۰۹۱۱۰۰۰۰۰۰۰");
            var request = CatalogWorkbook.Automatic("Accounts", table);
            Assert.AreEqual("Code", request.Mapping["كد طرف حساب"]); Assert.AreEqual("Phone", request.Mapping["شماره تماس"]);
            Assert.AreEqual("۰۰۰۱", request.Data.Rows[0][0]);
        }

        [TestMethod]
        public void RejectsOversizedWorkbookBeforeOpeningArchive()
        {
            string path = FilePath("oversized.xlsx"); using (var file = File.Create(path)) file.SetLength(20L * 1024 * 1024 + 1);
            Assert.ThrowsException<FormatException>(() => CatalogWorkbook.Worksheets(path));
        }
    }
}

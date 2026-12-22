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
        public void ExcelDateCellsUseUnambiguousGregorianValueAfterMapping()
        {
            string path=FilePath("date.xlsx");using(var book=new XLWorkbook()){var ws=book.AddWorksheet("Dates");ws.Cell(1,1).Value="تاریخ مبدا";ws.Cell(2,1).Value=new DateTime(2026,3,21);ws.Cell(2,1).Style.DateFormat.Format="d-m-yy";book.SaveAs(path);}
            var source=CatalogWorkbook.Read(path);var mapped=CatalogWorkbook.MappedData(source,new System.Collections.Generic.Dictionary<string,string>{{"تاریخ مبدا","IssueDate"}});
            Assert.AreEqual("2026-03-21",mapped.Rows[0][0]);
        }

        [TestMethod]
        public void ArbitraryHeadersUseRawNumbersOnlyAfterNumericMapping()
        {
            string path=FilePath("arbitrary.xlsx");
            using(var book=new XLWorkbook())
            {
                var ws=book.AddWorksheet("روز اول");ws.Cell(1,1).Value="گزارش روزانه";
                ws.Cell(2,1).Value="شناسه خارجی";ws.Cell(2,2).Value="وزن ظرف من";ws.Cell(2,3).Value="شرح";
                ws.Cell(3,1).Value=7;ws.Cell(3,1).Style.NumberFormat.Format="0000";
                ws.Cell(3,2).Value=0.625;ws.Cell(3,2).Style.NumberFormat.Format="0.0";ws.Cell(3,3).Value="توضیح فارسی";book.SaveAs(path);
            }
            var source=CatalogWorkbook.Read(path,"روز اول",skipRows:1);
            var mapping=new System.Collections.Generic.Dictionary<string,string>{{"شناسه خارجی","Code"},{"وزن ظرف من","TareExact"}};
            var mapped=CatalogWorkbook.MappedData(source,mapping);
            Assert.AreEqual("0007",mapped.Rows[0][0]);Assert.AreEqual("0.625",mapped.Rows[0][1]);
            Assert.AreEqual("0007",CatalogWorkbook.MappedText(source,0,"شناسه خارجی","Code"),
                "Mapped identifiers must preserve their formatted text, including leading zeros.");
            Assert.AreEqual("0.625",CatalogWorkbook.MappedText(source,0,"وزن ظرف من","TareExact"),
                "Mapped numeric values must use the exact source value without copying the source table.");
            Assert.IsTrue(CatalogWorkbook.TryGetRawValue(source,0,"وزن ظرف من",out string exactWeight));
            Assert.AreEqual("0.625",exactWeight);
            Assert.IsFalse(CatalogWorkbook.TryGetRawValue(source,0,"شرح",out _),
                "Text columns should not consume storage in the sparse raw-number side channel.");
            Assert.AreNotEqual("0.625",source.Rows[0][1],"Preview formatting should remain unchanged.");
        }

        [TestMethod]
        public void HtmlTableSelectionDoesNotCombineUnrelatedSchemas()
        {
            string path=FilePath("tables.html");File.WriteAllText(path,"<html><table><tr><th>سبد</th></tr><tr><td>یک</td></tr></table><table><tr><th>مرکبات</th><th>فی</th></tr><tr><td>دو</td><td>12.75</td></tr></table></html>");
            Assert.AreEqual(2,CatalogWorkbook.Worksheets(path).Length);
            var table=CatalogWorkbook.Read(path,"جدول 2");Assert.AreEqual(2,table.Columns.Count);Assert.AreEqual(1,table.Rows.Count);Assert.AreEqual("دو",table.Rows[0][0]);Assert.AreEqual("12.75",table.Rows[0][1]);
        }

        [TestMethod]
        public void CsvSkipRowsAndHeaderlessImportPreserveQuotedFields()
        {
            string path=FilePath("skip.csv");File.WriteAllText(path,"گزارش\r\n\"نام، با ویرگول\",0.625\r\nدوم,1.25");
            var table=CatalogWorkbook.Read(path,header:false,skipRows:1);Assert.AreEqual(2,table.Rows.Count);Assert.AreEqual("نام، با ویرگول",table.Rows[0][0]);Assert.AreEqual("0.625",table.Rows[0][1]);
            Assert.IsNull(table.ExtendedProperties["RawNumbers"],"Text input has no Excel display precision to preserve, so do not allocate a parallel raw-value table.");
            Assert.ThrowsException<FormatException>(()=>CatalogWorkbook.Read(path,skipRows:-1));
        }

        [TestMethod]
        public void TabSeparatedTextUsesTabAsTheColumnDelimiter()
        {
            string path=FilePath("statement.tsv");File.WriteAllText(path,"تاریخ\tمبلغ\tشرح\r\n۱۴۰۵/۰۲/۰۳\t۱۲۵۰۰\tواریز آزمون");
            var table=CatalogWorkbook.Read(path,delimiter:'\t');
            Assert.AreEqual(3,table.Columns.Count);Assert.AreEqual(1,table.Rows.Count);
            Assert.AreEqual("۱۲۵۰۰",table.Rows[0]["مبلغ"]);Assert.AreEqual("واریز آزمون",table.Rows[0]["شرح"]);
        }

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
        public void ReaderEvaluatesFormulaValuesAndRestoresCulture()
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
                var source = CatalogWorkbook.Read(path, evaluateFormulas: true);
                Assert.AreEqual("2", source.Rows[0][0]);
                Assert.AreEqual("fa-IR", CultureInfo.CurrentCulture.Name);
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [TestMethod]
        public void FormulaResultsKeepPersianTextAndExactNumericValuesForLedgerMappings()
        {
            string path = FilePath("formula-ledger-values.xlsx");
            using (var book = new XLWorkbook())
            {
                var sheet = book.AddWorksheet("گردش");
                sheet.Cell(1, 1).Value = "واریز";
                sheet.Cell(1, 2).Value = "توضیحات";
                sheet.Cell(2, 1).FormulaA1 = "1234.567+0.008";
                sheet.Cell(2, 1).Style.NumberFormat.Format = "#,##0.00";
                sheet.Cell(2, 2).FormulaA1 = "\"پرداخت فارسی\"";
                book.SaveAs(path);
            }

            DataTable source = CatalogWorkbook.Read(path, "گردش", evaluateFormulas: true);
            var mapping = new System.Collections.Generic.Dictionary<string, string>
            {
                ["واریز"] = "BANK.DEPOSIT"
            };
            DataTable mapped = CatalogWorkbook.MappedData(source, mapping);
            var bankPreview = BankTransactionImportWizard.BuildPreview(source, path, "گردش", 1, "ریال");

            Assert.AreEqual("1234.575", mapped.Rows[0]["واریز"].ToString(), "The unrounded formula result is preserved for numeric destinations.");
            Assert.AreEqual("1234.575", bankPreview.Rows[0].Transaction.DepositExact);
            Assert.AreEqual("پرداخت فارسی", source.Rows[0]["توضیحات"], "Formula text must retain its Persian characters.");
            Assert.AreEqual("پرداخت فارسی", bankPreview.Rows[0].Transaction.Description);
        }

        [TestMethod]
        public void Utf8CsvRetainsPersianDescriptionsAndPersianNumberDigits()
        {
            string path = FilePath("persian-utf8.csv");
            File.WriteAllText(path, "توضیحات,واریز\r\nواریز بابت فروش,۱۲٬۳۴۵٫۶۷");

            DataTable source = CatalogWorkbook.Read(path);
            var plan = BankTransactionImportWizard.BuildPreview(source, path, "", 1, "ریال");

            Assert.AreEqual("واریز بابت فروش", plan.Rows[0].Transaction.Description);
            Assert.AreEqual("12345.67", plan.Rows[0].Transaction.DepositExact);
        }

        [TestMethod]
        public void ReaderRejectsFormulaErrorsWithTheCellLocation()
        {
            string path = FilePath("formula-error.xlsx");
            using (var book = new XLWorkbook())
            {
                var sheet = book.AddWorksheet("Cargo");
                sheet.Cell(1, 1).Value = "نام مرکبات";
                sheet.Cell(2, 1).FormulaA1 = "1/0";
                book.SaveAs(path);
            }
            var error = Assert.ThrowsException<FormatException>(() => CatalogWorkbook.Read(path, evaluateFormulas: true));
            StringAssert.Contains(error.Message, "A2");
        }

        [TestMethod]
        public void GenericImportRejectsFormulaCellsUnlessEvaluationIsExplicitlyEnabled()
        {
            string path = FilePath("formula-opt-in.xlsx");
            using (var book = new XLWorkbook())
            {
                var sheet = book.AddWorksheet("Cargo");
                sheet.Cell(1, 1).Value = "نام مرکبات";
                sheet.Cell(2, 1).FormulaA1 = "1+1";
                book.SaveAs(path);
            }
            Assert.ThrowsException<FormatException>(() => CatalogWorkbook.Read(path));
            Assert.AreEqual("2", CatalogWorkbook.Read(path, evaluateFormulas: true).Rows[0][0]);
        }

        [TestMethod]
        public void PackageImportCanEvaluateFormulaResultsWhenExplicitlyEnabled()
        {
            string path = FilePath("formula-package.xlsx");
            CatalogWorkbook.ExportTemplate(path);
            using (var book = new XLWorkbook(path))
            {
                book.Worksheet("Cargo").Cell(2, 1).FormulaA1 = "\"تامسون\"";
                book.Save();
            }

            Assert.ThrowsException<FormatException>(() => CatalogWorkbook.ReadPackage(path, "merge"));
            var requests = CatalogWorkbook.ReadPackage(path, "merge", evaluateFormulas: true);
            ImportRequest cargo = requests.Single(request => request.Entity == "Cargo");
            Assert.AreEqual("تامسون", cargo.Data.Rows[0]["نام مرکبات"]);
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
        public void RejectsWorkbookWithExcessiveUsedCellArea()
        {
            string path=FilePath("wide-workbook.xlsx");
            using(var book=new XLWorkbook())
            {
                var sheet=book.AddWorksheet("Large");
                sheet.Cell(1,1).Value="Header";
                sheet.Cell(10003,100).Value="Edge";
                book.SaveAs(path);
            }
            StringAssert.Contains(Assert.ThrowsException<FormatException>(()=>CatalogWorkbook.Read(path)).Message,"یک میلیون خانه");
        }

        [TestMethod]
        public void RejectsOversizedWorkbookBeforeOpeningArchive()
        {
            string path = FilePath("oversized.xlsx"); using (var file = File.Create(path)) file.SetLength(20L * 1024 * 1024 + 1);
            Assert.ThrowsException<FormatException>(() => CatalogWorkbook.Worksheets(path));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using ClosedXML.Excel;
namespace MazandashtInvoiceStudio.Services
{
    internal static class TransferSmoke
    {
        private static void Assert(bool value,string message){if(!value)throw new InvalidOperationException(message);}
        private static DataTable Rows(string[] columns,params string[][] rows){var t=new DataTable();foreach(string c in columns)t.Columns.Add(c);foreach(var row in rows)t.Rows.Add(row.Cast<object>().ToArray());return t;}
        private static ImportRequest Request(string entity,DataTable table,string policy="merge")=>CatalogTransfer.Automatic(entity,table,policy);
        private static void Sql(string sql){using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText=sql;q.ExecuteNonQuery();}}
        internal static void Run()
        {
            string original=Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR"),parent=Database.DataDirectory;
            try
            {
                string dir=Path.Combine(parent,"transfer-fixture");Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",dir);Database.Initialize();
                string csv=Path.Combine(dir,"source.csv");File.WriteAllText(csv,"کد,نقش,عنوان,تماس\r\n0001,خریدار,\"رضا، آزمایشی\",09110000001\r\n0002,فروشنده,\"=1+1\",09110000002",new UTF8Encoding(true));
                var request=new ImportRequest {Entity="Accounts",Data=CatalogTransfer.Read(csv),Mapping=new Dictionary<string,string>{{"کد","Code"},{"نقش","PartyRole"},{"عنوان","Name"},{"تماس","Phone"}}};
                var plan=CatalogTransfer.Prepare(new[]{request});Assert(!plan.HasErrors && plan.Added==2 && CatalogTransfer.Load("Accounts").Rows.Count==0 && plan.Preview.Rows.Cast<DataRow>().Select(row=>Convert.ToString(row["ردیف"])).SequenceEqual(new[]{"2","3"}),"Preview mutated data, lost original source row numbers or mapping failed.");string backup=CatalogTransfer.Commit(plan);Assert(File.Exists(backup),"Import backup missing.");var accounts=CatalogTransfer.Load("Accounts");long id=Convert.ToInt64(accounts.Rows[0]["Id"]);Assert(Convert.ToString(accounts.Rows[0]["Code"])=="0001" && Convert.ToString(accounts.Rows[1]["PartyRole"])=="فروشنده","Account code/role lost.");
                var invalid=Request("Accounts",Rows(new[]{"Code","PartyRole","Name"},new[]{"0003","خریدار","valid"},new[]{"0004","invalid-role","bad"}));plan=CatalogTransfer.Prepare(new[]{invalid});Assert(plan.HasErrors,"Invalid role accepted.");bool rejected=false;try{CatalogTransfer.Commit(plan);}catch(InvalidOperationException){rejected=true;}Assert(rejected && CatalogTransfer.Load("Accounts").Rows.Count==2,"Invalid mixed batch partially committed.");
                var duplicate=Request("Accounts",Rows(new[]{"Code","PartyRole","Name"},new[]{"0003","خریدار","a"},new[]{"0003","فروشنده","b"}));Assert(CatalogTransfer.Prepare(new[]{duplicate}).HasErrors,"Duplicate batch key accepted.");
                var merge=Request("Accounts",Rows(new[]{"Code","Name","Phone"},new[]{"0001","","999"}));CatalogTransfer.Commit(CatalogTransfer.Prepare(new[]{merge}));accounts=CatalogTransfer.Load("Accounts");Assert(Convert.ToInt64(accounts.Rows[0]["Id"])==id && Convert.ToString(accounts.Rows[0]["Name"])=="رضا، آزمایشی" && Convert.ToString(accounts.Rows[0]["Phone"])=="999","Merge changed ID or blank overwrote name.");
                var onlyNew=Request("Accounts",Rows(new[]{"Code","PartyRole","Name"},new[]{"0001","فروشنده","overwrite"}),"new");Assert(CatalogTransfer.Prepare(new[]{onlyNew}).Unchanged==1,"Only-new policy overwrites records.");
                plan=CatalogTransfer.Prepare(new[]{merge});Sql("UPDATE Customers SET Phone='222' WHERE Code='0001'");rejected=false;try{CatalogTransfer.Commit(plan);}catch(InvalidOperationException){rejected=true;}Assert(rejected,"Stale preview was accepted.");
                var rollback=Request("Accounts",Rows(new[]{"Code","PartyRole","Name"},new[]{"0003","خریدار","a"},new[]{"0004","فروشنده","b"}));plan=CatalogTransfer.Prepare(new[]{rollback});Sql("CREATE TRIGGER RejectFixture BEFORE INSERT ON Customers WHEN NEW.Code='0004' BEGIN SELECT RAISE(ABORT,'fixture'); END");rejected=false;try{CatalogTransfer.Commit(plan);}catch(Exception){rejected=true;}Sql("DROP TRIGGER RejectFixture");Assert(rejected && CatalogTransfer.Load("Accounts").Rows.Count==2,"SQL failure did not roll back complete import.");
                foreach(string extension in new[]{"csv","html","xlsx"}){string path=Path.Combine(dir,"roundtrip."+extension);CatalogTransfer.Export(path,"Accounts");var imported=CatalogTransfer.Read(path);var check=CatalogTransfer.Prepare(new[]{Request("Accounts",imported)});Assert(!check.HasErrors && check.Unchanged==2,"Export/import roundtrip failed: "+extension);}
                string formatted=Path.Combine(dir,"formatted.xlsx");using(var book=new XLWorkbook()){var ws=book.AddWorksheet("Input");ws.Cell(1,1).Value="کد حساب";ws.Cell(1,2).Value="نوع حساب";ws.Cell(1,3).Value="نام صاحب حساب";ws.Cell(2,1).Value=1;ws.Cell(2,1).Style.NumberFormat.Format="0000";ws.Cell(2,2).Value="خریدار";ws.Cell(2,3).Value="name";book.SaveAs(formatted);}Assert(Convert.ToString(CatalogTransfer.Read(formatted).Rows[0][0])=="0001","Excel number format lost leading zeros.");
                using(var book=new XLWorkbook(formatted)){book.Worksheet(1).Cell(2,3).FormulaA1="1+1";book.Save();}
                var formulaPlan=CatalogTransfer.Prepare(new[]{Request("Accounts",CatalogTransfer.Read(formatted))});
                Assert(formulaPlan.HasErrors&&formulaPlan.Preview.Rows.Cast<DataRow>().Any(row=>Convert.ToString(row["جزئیات تغییر یا خطا"]).Contains("فرمول")),"Formula input was not preserved in the preview and blocked before commit.");
                var baskets=Request("Baskets",Rows(new[]{"Name","TareExact"},new[]{"سبد آزمایشی","۰٫۵۰"}));var cargo=Request("Cargo",Rows(new[]{"Name","LossExact","PriceExact"},new[]{"پرتقال آزمایشی","۲","1000"}));var relation=Request("CargoBaskets",Rows(new[]{"CargoName","BasketName","TareExact"},new[]{"پرتقال آزمایشی","سبد آزمایشی","0.5"}));plan=CatalogTransfer.Prepare(new[]{relation,cargo,baskets});Assert(!plan.HasErrors,"Cross-sheet references could not be staged.");CatalogTransfer.Commit(plan);
                string template=Path.Combine(dir,"import-template.xlsx");CatalogTransfer.ExportTemplate(template);
                using(var book=new XLWorkbook(template))
                {
                    var a=book.Worksheet("Accounts");a.Name="طرف حساب‌ها";a.Cell(2,1).Value="0099";a.Cell(2,2).Value="هر دو";a.Cell(2,3).Value="طرف حساب بسته آزمایشی";
                    var ct=book.Worksheet("Cargo");ct.Name="مرکبات";ct.Cell(2,1).Value="مرکبات بسته";
                    var bt=book.Worksheet("Baskets");bt.Name="سبدها";bt.Cell(2,1).Value="سبد بسته";bt.Cell(2,2).Value=0.625;bt.Cell(2,2).Style.NumberFormat.Format="0.0";
                    var pt=book.Worksheet("CargoBaskets");pt.Name="محصولات";pt.Cell(2,1).Value="مرکبات بسته";pt.Cell(2,2).Value="سبد بسته";pt.Cell(2,3).Value="0.625";pt.Cell(2,4).Value="محصول نام‌گذاری‌شده بسته";
                    book.Save();
                }
                plan=CatalogTransfer.Prepare(CatalogTransfer.ReadPackage(template,"merge"));
                Assert(!plan.HasErrors && plan.Added==4,"Multi-sheet template did not stage all four dependent groups.");
                CatalogTransfer.Commit(plan);
                var importedProduct=Catalog.Products().Single(p=>p.Name=="محصول نام‌گذاری‌شده بسته");
                Assert(importedProduct.TareKg==0.625m && importedProduct.CargoName=="مرکبات بسته" && importedProduct.BasketName=="سبد بسته","Package lost exact tare or selected pair identity.");
                Catalog.SaveBasket(importedProduct.BasketName,importedProduct.TareKg,importedProduct.BasketId,isActive:false);
                Assert(!Catalog.Products().Any(p=>p.CargoId==importedProduct.CargoId && p.BasketId==importedProduct.BasketId),"Inactive basket leaked into invoice product choices.");
                Catalog.SaveBasket(importedProduct.BasketName,importedProduct.TareKg,importedProduct.BasketId,isActive:true);
                plan=CatalogTransfer.Prepare(CatalogTransfer.ReadPackage(template,"merge"));
                Assert(!plan.HasErrors && plan.Added==0 && plan.Updated==0,"Template import is not idempotent.");
                string package=Path.Combine(dir,"all.xlsx");CatalogTransfer.Export(package);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",Path.Combine(parent,"transfer-target"));Database.Initialize();plan=CatalogTransfer.Prepare(CatalogTransfer.ReadPackage(package,"merge"));Assert(!plan.HasErrors,"Full package preview failed.");CatalogTransfer.Commit(plan);Assert(CatalogTransfer.Load("Accounts").Rows.Count==3 && CatalogTransfer.Load("CargoBaskets").Rows.Count==2,"Full package lost accounts or relations.");plan=CatalogTransfer.Prepare(CatalogTransfer.ReadPackage(package,"merge"));Assert(!plan.HasErrors && plan.Added==0 && plan.Updated==0,"Package import is not idempotent.");
            }finally{Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",original);Database.Initialize();}
        }
    }
}

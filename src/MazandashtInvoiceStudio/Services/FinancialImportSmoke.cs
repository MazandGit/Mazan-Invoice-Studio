using System;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using MazandashtInvoiceStudio.Models;
namespace MazandashtInvoiceStudio.Services
{
    internal static class FinancialImportSmoke
    {
        private static void Assert(bool value,string message){if(!value)throw new InvalidOperationException(message);}
        private static void Sql(string sql){using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText=sql;q.ExecuteNonQuery();}}
        private static ImportRequest Request(string entity,params string[][] rows)
        {
            var schema=FinancialImport.Schemas.Single(s=>s.Key==entity);var table=new DataTable();foreach(var f in schema.Fields)table.Columns.Add(f.Key);
            foreach(var row in rows){var data=table.NewRow();for(int i=0;i<row.Length;i++)data[i]=row[i];table.Rows.Add(data);}
            var request=new ImportRequest{Entity=entity,Data=table};foreach(var f in schema.Fields)request.Mapping[f.Key]=f.Key;return request;
        }
        private static string[] InvoiceRow(string number,string code,string product)=>new[]{number,"1405/01/01",code,product,"گرید آزمون","100.125","10","1000.25","2.75","","100.50","10","ملاحظات آزمون"};
        internal static void Run()
        {
            string original=Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string testDirectory=Path.Combine(Path.GetTempPath(),"Mazan-Financial-Import-Smoke-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDirectory);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",testDirectory);Database.Initialize();
                Sql("INSERT INTO Customers(Code,Name,Phone,PartyRole) VALUES('0007','طرف حساب آزمون','09110000007','هر دو')");
                int cargo=Catalog.SaveCargo("مرکبات آزمون مالی",0,0),basket=Catalog.SaveBasket("سبد آزمون مالی",0.625m);Catalog.SaveProductCombination(cargo,basket,"محصول آزمون مالی");
                var invoiceRequest=Request("PurchaseInvoices",InvoiceRow("FI-001","0007","محصول آزمون مالی"),InvoiceRow("FI-002","0007","محصول آزمون مالی"));
                var paymentRequest=Request("Payments",new[]{"source-0001","FI-001","نقدی","1000.125","confirmed",DateTime.Today.ToString("yyyy-MM-dd"),"","","","007","آزمون"});
                var plan=FinancialImport.Prepare(new[]{invoiceRequest,paymentRequest},"تومان");
                Assert(!plan.HasErrors&&plan.Invoices.Count==2&&plan.Payments.Count==1&&Database.LoadInvoices().Rows.Count==0,"Financial preview mutated DB or did not keep each row independent: "+string.Join(";",plan.Preview.Rows.Cast<DataRow>().Select(r=>r["شرح"])));
                var repeatedNumber=Request("PurchaseInvoices",InvoiceRow("DUP-ROW","0007","محصول آزمون مالی"),InvoiceRow("DUP-ROW","0007","محصول آزمون مالی"));
                Assert(FinancialImport.Prepare(new[]{repeatedNumber},"تومان").HasErrors,"Rows with a repeated invoice number were silently grouped.");
                string backup=FinancialImport.Commit(plan);Assert(File.Exists(backup),"Financial import omitted backup.");
                var saved=Database.LoadInvoiceByUid(plan.Invoices.Single(invoice=>invoice.InvoiceNumber=="FI-001").Uid);
                Assert(saved.Status=="پیش‌نویس"&&saved.Lines.Count==1&&saved.Lines[0].CargoNameSnapshot=="مرکبات آزمون مالی"&&saved.Lines[0].GradeSnapshot=="گرید آزمون"&&saved.Lines[0].GrossWeight==100.125m&&saved.Lines[0].TarePerBasket==0.625m&&saved.Lines[0].LossPercent==2.75m&&saved.Paid==1000.125m&&saved.DiscountAmount==100.50m&&saved.Options.TaxPercent==10m&&saved.Payments.Count==1&&!string.IsNullOrWhiteSpace(saved.Payments[0].EvidenceKey),"Imported single-row invoice snapshots or the stable payment evidence key were lost.");
                OperationalProductLine reportLine=OperationalLedger.Read(true,true).ProductLines.Single(line=>line.InvoiceUid==saved.Uid);
                Assert(reportLine.ProductTypeName=="مرکبات آزمون مالی"&&reportLine.GradeSnapshot=="گرید آزمون"&&reportLine.PackagingName=="سبد آزمون مالی"&&reportLine.UnitPrice==1000.25m&&reportLine.BasketCount==10&&reportLine.NetWeightKg==saved.Lines[0].BillableNetWeight,"Operational ledger did not read the persisted product type, explicit grade, packaging or exact sale metrics.");
                var duplicate=FinancialImport.Prepare(new[]{invoiceRequest,paymentRequest},"تومان");Assert(!duplicate.HasErrors&&duplicate.Keys.Count==0,"Repeat import duplicated financial records.");
                var changedGrade=Request("PurchaseInvoices",InvoiceRow("FI-001","0007","محصول آزمون مالی"));changedGrade.Data.Rows[0]["GradeSnapshot"]="گرید متفاوت";
                Assert(FinancialImport.Prepare(new[]{changedGrade},"تومان").HasErrors,"Changing an imported grade did not change the idempotency payload.");
                var blankGrade=Request("PurchaseInvoices",InvoiceRow("OPTIONAL-GRADE","0007","محصول آزمون مالی"));blankGrade.Data.Rows[0]["GradeSnapshot"]="";
                var blankGradePlan=FinancialImport.Prepare(new[]{blankGrade},"تومان");
                Assert(!blankGradePlan.HasErrors&&blankGradePlan.Invoices.Single().Lines[0].GradeSnapshot==""&&blankGradePlan.Invoices.Single().Lines[0].CargoNameSnapshot=="مرکبات آزمون مالی","An optional blank Grade was inferred from the product name or rejected.");
                paymentRequest.Data.Rows[0]["Amount"]="1001";Assert(FinancialImport.Prepare(new[]{paymentRequest},"تومان").HasErrors,"Changed existing payment identifier was overwritten.");paymentRequest.Data.Rows[0]["Amount"]="1000.125";
                var conflict=Request("SaleInvoices",InvoiceRow("FI-001","0007","محصول آزمون مالی"));Assert(FinancialImport.Prepare(new[]{conflict},"تومان").HasErrors,"Existing purchase was rewritten as sale.");
                Assert(FinancialImport.Prepare(new[]{Request("PurchaseInvoices",InvoiceRow("BAD-ACCOUNT","missing","محصول آزمون مالی"))},"تومان").HasErrors,"Missing account was guessed.");
                var broken=InvoiceRow("BAD-DATE","0007","محصول آزمون مالی");broken[1]="5/1";Assert(FinancialImport.Prepare(new[]{Request("PurchaseInvoices",broken)},"تومان").HasErrors,"Partial date was guessed.");
                var staged=FinancialImport.Prepare(new[]{Request("PurchaseInvoices",InvoiceRow("STALE","0007","محصول آزمون مالی"))},"تومان");Sql("UPDATE Customers SET Phone='09112223344' WHERE Code='0007'");bool rejected=false;try{FinancialImport.Commit(staged);}catch(InvalidOperationException){rejected=true;}Assert(rejected&&Database.LoadInvoices().Rows.Count==2,"Stale financial preview committed.");
                var blocked=FinancialImport.Prepare(new[]{Request("PurchaseInvoices",InvoiceRow("NO-BACKUP","0007","محصول آزمون مالی"))},"تومان");
                string backupDir=DatabaseBackupService.BackupDirectory,moved=backupDir+"-fixture";Directory.Move(backupDir,moved);File.WriteAllText(backupDir,"block backup creation");
                try{rejected=false;try{FinancialImport.Commit(blocked);}catch{rejected=true;}Assert(rejected&&Database.LoadInvoices().Rows.Count==2,"Backup failure allowed financial mutation.");}
                finally{File.Delete(backupDir);Directory.Move(moved,backupDir);}
                var rollback=FinancialImport.Prepare(new[]{Request("PurchaseInvoices",InvoiceRow("ROLLBACK","0007","محصول آزمون مالی")),Request("Payments",new[]{"rollback-payment","ROLLBACK","نقدی","20","confirmed",DateTime.Today.ToString("yyyy-MM-dd")})},"تومان");
                Sql("CREATE TRIGGER RejectFinancialPayment BEFORE INSERT ON Payments WHEN NEW.AmountExact='20' BEGIN SELECT RAISE(ABORT,'fixture payment failure'); END");rejected=false;try{FinancialImport.Commit(rollback);}catch{rejected=true;}Sql("DROP TRIGGER RejectFinancialPayment");
                Assert(rejected&&Database.LoadInvoices().Rows.Count==2,"Payment failure did not roll back invoice and keys atomically.");
                FinancialImport.Commit(FinancialImport.Prepare(new[]{Request("PurchaseInvoices",InvoiceRow("ROLLBACK","0007","محصول آزمون مالی")),Request("Payments",new[]{"rollback-payment","ROLLBACK","نقدی","20","confirmed",DateTime.Today.ToString("yyyy-MM-dd")})},"تومان"));
                Assert(Database.LoadInvoices().Rows.Count==3,"Rolled-back external keys were not retryable.");
                saved=Database.LoadInvoiceByUid(saved.Uid);saved.Status="صادرشده";Database.SaveInvoice(saved);
                string oldOptions=saved.Options.ToJson();decimal oldAmount=saved.Lines[0].Amount;
                var cheque=Request("Payments",new[]{"cheque-001","FI-001","چک","500.5","pending","","1406/01/01","00123","بانک آزمون"});
                FinancialImport.Commit(FinancialImport.Prepare(new[]{cheque},"تومان"));var after=Database.LoadInvoiceByUid(saved.Uid);
                Assert(after.Paid==saved.Paid&&after.Payments.Count==2&&after.Options.ToJson()==oldOptions&&after.Lines[0].Amount==oldAmount,"Pending cheque changed paid balance or historic snapshot.");
                rejected=false;try{Database.SaveInvoice(saved);}catch(InvalidOperationException){rejected=true;}Assert(rejected,"Stale invoice save erased imported settlement.");
                var journal=PaymentJournal.Load();Assert(journal.Rows.Cast<DataRow>().Any(r=>Convert.ToString(r["رویداد"])=="تخفیف خرید")&&journal.Rows.Cast<DataRow>().Sum(r=>(decimal)r["مبلغ در انتظار"])==500.5m,"Journal omitted purchase discount or pending cheque.");
                decimal debit=journal.Rows.Cast<DataRow>().Sum(r=>(decimal)r["بدهکار"]),credit=journal.Rows.Cast<DataRow>().Sum(r=>(decimal)r["بستانکار"]);
                Assert(credit-debit==after.Balance,"Purchase journal party balance disagrees with invoice.");
                var sale=new Invoice
                {
                    InvoiceNumber="FI-SALE-001",CustomerCode="0007",CustomerName="طرف حساب آزمون",
                    Status="صادرشده",DiscountAmount=100m,ManualNetAmount=9000m,
                    Options=new InvoiceOptions {Kind="sale",Currency="تومان"}
                };
                sale.Lines.Add(new InvoiceLine {ProductName="محصول آزمون مالی",GrossWeight=10m,Price=1000m});
                sale.Payments.Add(new Payment {Method="نقدی",Amount=20m,PaymentDate=DateTime.Today,ConfirmationState="confirmed"});
                Database.SaveInvoice(sale);
                journal=PaymentJournal.Load();
                var saleRows=journal.Rows.Cast<DataRow>().Where(r=>Convert.ToString(r["شناسه سند"])==sale.Uid).ToList();
                debit=saleRows.Sum(r=>(decimal)r["بدهکار"]);credit=saleRows.Sum(r=>(decimal)r["بستانکار"]);
                Assert(debit-credit==sale.Balance&&saleRows.Any(r=>Convert.ToString(r["رویداد"])=="تخفیف فروش"),"Sale journal signs are incorrect.");
                var unclassified=new Invoice
                {
                    InvoiceNumber="FI-UNKNOWN-001",CustomerCode="0007",CustomerName="طرف حساب آزمون",
                    Status="صادرشده",Options=new InvoiceOptions {Kind="sale",KindUnconfirmed=true,Currency="تومان"}
                };
                unclassified.Lines.Add(new InvoiceLine {ProductName="قلم نوع نامشخص",GrossWeight=1m,Price=1m});
                Database.SaveInvoice(unclassified);
                journal=PaymentJournal.Load();
                var unknownRows=journal.Rows.Cast<DataRow>().Where(r=>Convert.ToString(r["شناسه سند"])==unclassified.Uid).ToList();
                Assert(unknownRows.Count==1&&Convert.ToString(unknownRows[0]["رویداد"])=="نوع نامشخص"&&
                    (decimal)unknownRows[0]["بدهکار"]==0&&(decimal)unknownRows[0]["بستانکار"]==0,
                    "Unknown legacy invoice kind was guessed in the journal.");
                // A failed migration leaves its schema marker absent and is safely retryable.
                Sql("DROP TRIGGER IF EXISTS TR_MiscPurchaseBankAllocations_InsertGuard; DROP TRIGGER IF EXISTS TR_MiscPurchaseBankAllocations_RelinkGuard; DROP TRIGGER IF EXISTS TR_BankTransactions_AllocatedIdentityGuard; DROP TRIGGER IF EXISTS TR_BankTransactionAllocations_InsertGuard; DROP TRIGGER IF EXISTS TR_BankTransactionAllocations_RelinkGuard; DROP TABLE IF EXISTS MiscPurchaseBankAllocations; DROP TABLE IF EXISTS MiscellaneousPurchasePayments; DROP TABLE IF EXISTS MiscellaneousPurchaseDocuments; DROP TABLE WeighbridgeSettlementLines; DROP TABLE EvidenceAttachments; DROP INDEX UX_Payments_EvidenceKey; ALTER TABLE Payments DROP COLUMN EvidenceKey; DROP TABLE BankTransactionAllocations; DROP TABLE BankTransactions; DROP TABLE WeighbridgeRows; DROP TABLE OperationEvents; DROP TABLE FinancialImportKeys; DROP TABLE IF EXISTS RegisterColumnAliases; DROP TABLE IF EXISTS RegisterColumns; DELETE FROM SchemaMigrations WHERE Version>=10; CREATE TABLE FinancialImportKeys(Fixture TEXT)");rejected=false;try{FinancialImport.Migrate();}catch{rejected=true;}Assert(rejected,"Conflicting financial migration was ignored.");
                using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText="SELECT MAX(Version) FROM SchemaMigrations";Assert(Convert.ToInt32(q.ExecuteScalar())==9,"Failed financial migration advanced schema.");}
                Sql("DROP TABLE FinancialImportKeys");FinancialImport.Migrate();FinancialImport.Migrate();
                string template=Path.Combine(Database.DataDirectory,"financial-template.xlsx");FinancialImport.ExportTemplate(template);Assert(CatalogWorkbook.Worksheets(template).Length==4,"Financial template missing groups.");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",original);
                Database.Initialize();
                try{if(Directory.Exists(testDirectory))Directory.Delete(testDirectory,true);}catch{}
            }
        }
    }
}

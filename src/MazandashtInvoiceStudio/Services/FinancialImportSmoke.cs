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
        private static string[] InvoiceRow(string number,string code,string product)=>new[]{number,"1405/01/01",code,product,"100.125","10","1000.25","2.75","","100.50","10","ملاحظات آزمون"};
        internal static void Run()
        {
            string original=Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR"),parent=Database.DataDirectory;
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",Path.Combine(parent,"financial-import-fixture"));Database.Initialize();
                Sql("INSERT INTO Customers(Code,Name,Phone,PartyRole) VALUES('0007','طرف حساب آزمون','09110000007','هر دو')");
                int cargo=Catalog.SaveCargo("مرکبات آزمون مالی",0,0),basket=Catalog.SaveBasket("سبد آزمون مالی",0.625m);Catalog.SaveProductCombination(cargo,basket,"محصول آزمون مالی");
                var invoiceRequest=Request("PurchaseInvoices",InvoiceRow("FI-001","0007","محصول آزمون مالی"),InvoiceRow("FI-001","0007","محصول آزمون مالی"));
                var paymentRequest=Request("Payments",new[]{"source-0001","FI-001","نقدی","1000.125","confirmed",DateTime.Today.ToString("yyyy-MM-dd"),"","","","007","آزمون"});
                var plan=FinancialImport.Prepare(new[]{invoiceRequest,paymentRequest},"ریال");
                Assert(!plan.HasErrors&&plan.Invoices.Count==1&&plan.Payments.Count==1&&Database.LoadInvoices().Rows.Count==0,"Financial preview mutated DB or failed: "+string.Join(";",plan.Preview.Rows.Cast<DataRow>().Select(r=>r["شرح"])));
                string backup=FinancialImport.Commit(plan);Assert(File.Exists(backup),"Financial import omitted backup.");
                var saved=Database.LoadInvoiceByUid(plan.Invoices[0].Uid);
                Assert(saved.Status=="پیش‌نویس"&&saved.Lines.Count==2&&saved.Lines[0].GrossWeight==100.125m&&saved.Lines[0].TarePerBasket==0.625m&&saved.Lines[0].LossPercent==2.75m&&saved.Paid==1000.125m&&saved.DiscountAmount==100.50m&&saved.Options.TaxPercent==10m,"Imported financial exact snapshots lost.");
                var duplicate=FinancialImport.Prepare(new[]{invoiceRequest,paymentRequest},"ریال");Assert(!duplicate.HasErrors&&duplicate.Keys.Count==0,"Repeat import duplicated financial records.");
                paymentRequest.Data.Rows[0]["Amount"]="1001";Assert(FinancialImport.Prepare(new[]{paymentRequest},"ریال").HasErrors,"Changed existing payment identifier was overwritten.");paymentRequest.Data.Rows[0]["Amount"]="1000.125";
                var conflict=Request("SaleInvoices",InvoiceRow("FI-001","0007","محصول آزمون مالی"));Assert(FinancialImport.Prepare(new[]{conflict},"ریال").HasErrors,"Existing purchase was rewritten as sale.");
                Assert(FinancialImport.Prepare(new[]{Request("PurchaseInvoices",InvoiceRow("BAD-ACCOUNT","missing","محصول آزمون مالی"))},"ریال").HasErrors,"Missing account was guessed.");
                var broken=InvoiceRow("BAD-DATE","0007","محصول آزمون مالی");broken[1]="5/1";Assert(FinancialImport.Prepare(new[]{Request("PurchaseInvoices",broken)},"ریال").HasErrors,"Partial date was guessed.");
                var staged=FinancialImport.Prepare(new[]{Request("PurchaseInvoices",InvoiceRow("STALE","0007","محصول آزمون مالی"))},"ریال");Sql("UPDATE Customers SET Phone='09112223344' WHERE Code='0007'");bool rejected=false;try{FinancialImport.Commit(staged);}catch(InvalidOperationException){rejected=true;}Assert(rejected&&Database.LoadInvoices().Rows.Count==1,"Stale financial preview committed.");
                var blocked=FinancialImport.Prepare(new[]{Request("PurchaseInvoices",InvoiceRow("NO-BACKUP","0007","محصول آزمون مالی"))},"ریال");
                string backupDir=DatabaseBackupService.BackupDirectory,moved=backupDir+"-fixture";Directory.Move(backupDir,moved);File.WriteAllText(backupDir,"block backup creation");
                try{rejected=false;try{FinancialImport.Commit(blocked);}catch{rejected=true;}Assert(rejected&&Database.LoadInvoices().Rows.Count==1,"Backup failure allowed financial mutation.");}
                finally{File.Delete(backupDir);Directory.Move(moved,backupDir);}
                var rollback=FinancialImport.Prepare(new[]{Request("PurchaseInvoices",InvoiceRow("ROLLBACK","0007","محصول آزمون مالی")),Request("Payments",new[]{"rollback-payment","ROLLBACK","نقدی","20","confirmed",DateTime.Today.ToString("yyyy-MM-dd")})},"ریال");
                Sql("CREATE TRIGGER RejectFinancialPayment BEFORE INSERT ON Payments WHEN NEW.AmountExact='20' BEGIN SELECT RAISE(ABORT,'fixture payment failure'); END");rejected=false;try{FinancialImport.Commit(rollback);}catch{rejected=true;}Sql("DROP TRIGGER RejectFinancialPayment");
                Assert(rejected&&Database.LoadInvoices().Rows.Count==1,"Payment failure did not roll back invoice and keys atomically.");
                FinancialImport.Commit(FinancialImport.Prepare(new[]{Request("PurchaseInvoices",InvoiceRow("ROLLBACK","0007","محصول آزمون مالی")),Request("Payments",new[]{"rollback-payment","ROLLBACK","نقدی","20","confirmed",DateTime.Today.ToString("yyyy-MM-dd")})},"ریال"));
                Assert(Database.LoadInvoices().Rows.Count==2,"Rolled-back external keys were not retryable.");
                saved=Database.LoadInvoiceByUid(saved.Uid);saved.Status="صادرشده";Database.SaveInvoice(saved);
                string oldOptions=saved.Options.ToJson();decimal oldAmount=saved.Lines[0].Amount;
                var cheque=Request("Payments",new[]{"cheque-001","FI-001","چک","500.5","pending","","1406/01/01","00123","بانک آزمون"});
                FinancialImport.Commit(FinancialImport.Prepare(new[]{cheque},"ریال"));var after=Database.LoadInvoiceByUid(saved.Uid);
                Assert(after.Paid==saved.Paid&&after.Payments.Count==2&&after.Options.ToJson()==oldOptions&&after.Lines[0].Amount==oldAmount,"Pending cheque changed paid balance or historic snapshot.");
                rejected=false;try{Database.SaveInvoice(saved);}catch(InvalidOperationException){rejected=true;}Assert(rejected,"Stale invoice save erased imported settlement.");
                var journal=PaymentJournal.Load();Assert(journal.Rows.Cast<DataRow>().Any(r=>Convert.ToString(r["رویداد"])=="تخفیف خرید")&&journal.Rows.Cast<DataRow>().Sum(r=>(decimal)r["مبلغ در انتظار"])==500.5m,"Journal omitted purchase discount or pending cheque.");
                decimal debit=journal.Rows.Cast<DataRow>().Sum(r=>(decimal)r["بدهکار"]),credit=journal.Rows.Cast<DataRow>().Sum(r=>(decimal)r["بستانکار"]);
                Assert(credit-debit==after.Balance,"Purchase journal party balance disagrees with invoice.");
                after.Options.Kind="sale";Database.SaveInvoice(after);journal=PaymentJournal.Load();debit=journal.Rows.Cast<DataRow>().Sum(r=>(decimal)r["بدهکار"]);credit=journal.Rows.Cast<DataRow>().Sum(r=>(decimal)r["بستانکار"]);Assert(debit-credit==after.Balance&&journal.Rows.Cast<DataRow>().Any(r=>Convert.ToString(r["رویداد"])=="تخفیف فروش"),"Sale journal signs are incorrect.");
                var unclassified=Database.LoadInvoiceByUid(after.Uid);unclassified.Options.KindUnconfirmed=true;Database.SaveInvoice(unclassified);
                journal=PaymentJournal.Load();Assert(journal.Rows.Count==1&&Convert.ToString(journal.Rows[0]["رویداد"])=="نوع نامشخص"&&(decimal)journal.Rows[0]["بدهکار"]==0&&(decimal)journal.Rows[0]["بستانکار"]==0,"Unknown legacy invoice kind was guessed in the journal.");
                // A failed migration leaves its schema marker absent and is safely retryable.
                Sql("DROP TABLE FinancialImportKeys; DELETE FROM SchemaMigrations WHERE Version IN (10,11,12); CREATE TABLE FinancialImportKeys(Fixture TEXT)");rejected=false;try{FinancialImport.Migrate();}catch{rejected=true;}Assert(rejected,"Conflicting financial migration was ignored.");
                using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText="SELECT MAX(Version) FROM SchemaMigrations";Assert(Convert.ToInt32(q.ExecuteScalar())==9,"Failed financial migration advanced schema.");}
                Sql("DROP TABLE FinancialImportKeys");FinancialImport.Migrate();FinancialImport.Migrate();OperationalFinanceUpgrade.Migrate();
                var tomanInvoice=Request("PurchaseInvoices",InvoiceRow("FI-TOMAN","0007","محصول آزمون مالی"));
                var tomanPayment=Request("Payments",new[]{"toman-payment-001","FI-TOMAN","نقدی","2.5","confirmed",DateTime.Today.ToString("yyyy-MM-dd")});
                var tomanPlan=FinancialImport.Prepare(new[]{tomanInvoice,tomanPayment},"تومان");
                Assert(!tomanPlan.HasErrors&&tomanPlan.SourceCurrencyCode=="TOMAN"&&tomanPlan.AmountFactorToRial==10m&&tomanPlan.Invoices[0].Options.Currency=="ریال"&&tomanPlan.Invoices[0].Lines[0].Price==10002.5m&&tomanPlan.Payments[0].Item2.Amount==25m,
                    "Toman import was not normalized to rial in the preview.");
                FinancialImport.Commit(tomanPlan);
                var tomanSaved=Database.LoadInvoiceByUid(tomanPlan.Invoices[0].Uid);
                Assert(tomanSaved.Lines[0].Price==10002.5m&&tomanSaved.Payments[0].Amount==25m&&tomanSaved.DiscountAmount==1005m,
                    "Toman import was not persisted in rial.");
                using(var c=Database.Open())using(var q=c.CreateCommand())
                {
                    q.CommandText="SELECT AfterJson FROM AuditEvents WHERE EntityType='FinancialImportBatch' AND EntityUid=@uid";
                    q.Parameters.AddWithValue("@uid",tomanPlan.BatchUid);string audit=Convert.ToString(q.ExecuteScalar());
                    Assert(audit.Contains("\"sourceCurrencyCode\":\"TOMAN\"")&&audit.Contains("\"targetCurrencyCode\":\"IRR\"")&&audit.Contains("\"amountFactorToRial\":\"10\""),
                        "Financial import did not audit the source unit and rial conversion factor.");
                }
                Sql("INSERT OR REPLACE INTO ExchangeRates(FromCurrencyCode,ToCurrencyCode,RateToRialExact,EffectiveAt,Source,Notes,CreatedAt) VALUES('USD','IRR','650000','"+DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)+"','manual','smoke rate','"+DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)+"')");
                var usdRequest=Request("PurchaseInvoices",InvoiceRow("FI-USD-001","0007","محصول آزمون مالی"));
                var usdPlan=FinancialImport.Prepare(new[]{usdRequest},"دلار");
                Assert(!usdPlan.HasErrors&&usdPlan.SourceCurrencyCode=="USD"&&usdPlan.AmountFactorToRial==650000m&&usdPlan.Invoices[0].Lines[0].Price==650162500m,
                    "USD import did not use the configured rial exchange rate.");
                FinancialImport.Commit(usdPlan);
                var usdSaved=Database.LoadInvoiceByUid(usdPlan.Invoices[0].Uid);
                Assert(usdSaved.Options.Currency=="ریال"&&usdSaved.Lines[0].Price==650162500m&&usdSaved.DiscountAmount==65325000m,
                    "USD import did not persist converted rial amounts.");
                var usdDuplicate=FinancialImport.Prepare(new[]{usdRequest},"USD");
                Assert(!usdDuplicate.HasErrors&&usdDuplicate.Keys.Count==0,"Repeated USD import at the same rate was not idempotent.");
                Sql("UPDATE ExchangeRates SET RateToRialExact='660000' WHERE FromCurrencyCode='USD' AND ToCurrencyCode='IRR'");
                Assert(FinancialImport.Prepare(new[]{usdRequest},"USD").HasErrors,
                    "An existing source key was silently accepted after its applied exchange rate changed.");
                var cargoSchema=CatalogTransfer.Schema("Cargo");var cargoTable=new DataTable();foreach(var field in cargoSchema.Fields)cargoTable.Columns.Add(field.Key);
                var cargoRow=cargoTable.NewRow();cargoRow["Name"]="مرکبات قیمت‌دار وارداتی";cargoRow["LossExact"]="0";cargoRow["PriceExact"]="125";cargoRow["IsActive"]="1";cargoTable.Rows.Add(cargoRow);
                var cargoRequest=new ImportRequest{Entity="Cargo",Data=cargoTable};foreach(var field in cargoSchema.Fields)cargoRequest.Mapping[field.Key]=field.Key;
                var catalogPlan=CatalogTransfer.Prepare(new[]{cargoRequest},"تومان");
                Assert(!catalogPlan.HasErrors&&catalogPlan.HasMonetaryValues&&catalogPlan.SourceCurrencyCode=="TOMAN"&&catalogPlan.AmountFactorToRial==10m,
                    "Catalog price import did not capture the declared Toman source unit.");
                CatalogTransfer.Commit(catalogPlan);
                using(var c=Database.Open())using(var q=c.CreateCommand())
                {
                    q.CommandText="SELECT PriceExact FROM CargoTypes WHERE Name='مرکبات قیمت‌دار وارداتی'";
                    Assert(Convert.ToDecimal(q.ExecuteScalar(),CultureInfo.InvariantCulture)==1250m,"Catalog price was not converted and persisted in rial.");
                    q.CommandText="SELECT AfterJson FROM AuditEvents WHERE EntityType='CatalogImportBatch' AND EntityUid=@uid";q.Parameters.Clear();q.Parameters.AddWithValue("@uid",catalogPlan.BatchUid);
                    string audit=Convert.ToString(q.ExecuteScalar());
                    Assert(audit.Contains("\\"sourceCurrencyCode\\":\\"TOMAN\\"")&&audit.Contains("\\"amountFactorToRial\\":\\"10\\""),
                        "Catalog import did not audit the source unit and conversion factor.");
                }
                string template=Path.Combine(Database.DataDirectory,"financial-template.xlsx");FinancialImport.ExportTemplate(template);Assert(CatalogWorkbook.Worksheets(template).Length==4,"Financial template missing groups.");
            }
            finally{Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",original);Database.Initialize();}
        }
    }
}

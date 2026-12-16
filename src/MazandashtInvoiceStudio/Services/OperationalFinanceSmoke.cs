using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class OperationalFinanceSmoke
    {
        private static void Assert(bool value,string message)
        {
            if(!value)throw new InvalidOperationException("Operational finance schema smoke test failed: "+message);
        }

        private static void Execute(string sql,params (string,object)[] values)
        {
            using(var c=Database.Open())
            using(var q=c.CreateCommand())
            {
                q.CommandText=sql;
                foreach(var value in values)q.Parameters.AddWithValue(value.Item1,value.Item2??DBNull.Value);
                q.ExecuteNonQuery();
            }
        }

        private static object Scalar(string sql,params (string,object)[] values)
        {
            using(var c=Database.Open())
            using(var q=c.CreateCommand())
            {
                q.CommandText=sql;
                foreach(var value in values)q.Parameters.AddWithValue(value.Item1,value.Item2??DBNull.Value);
                return q.ExecuteScalar();
            }
        }

        internal static void Run()
        {
            string original=Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkip=Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            string root=string.IsNullOrWhiteSpace(original)?Path.Combine(Path.GetTempPath(),"Mazan-Operational-Finance-Smoke"):Path.Combine(original,"OperationalFinanceSmoke");
            string dir=Path.Combine(root,Guid.NewGuid().ToString("N"));
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",dir);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG","1");
                Database.Initialize();
                Assert(Convert.ToInt32(Scalar("SELECT MAX(Version) FROM SchemaMigrations"),CultureInfo.InvariantCulture)==12,"schema version is not 12");
                string[] required={"BankAccounts","BankTransactions","ImportProfiles","ImportBatches","ImportRows","DuplicateCandidates","WeighbridgeEntries","Transfers","OperationalEntries","EntityFieldDefinitions","EntityFieldValues","AccountingAccounts","JournalEntries","JournalLines","ExchangeRates","AuditEvents"};
                foreach(string table in required)
                    Assert(Convert.ToInt32(Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@name",("@name",table)),CultureInfo.InvariantCulture)==1,"missing table "+table);

                OperationalFinanceUpgrade.Migrate();
                Assert(Convert.ToInt32(Scalar("SELECT MAX(Version) FROM SchemaMigrations"),CultureInfo.InvariantCulture)==12,"migration is not idempotent");
                Execute("UPDATE Settings SET Value='USD' WHERE Key='DisplayCurrencyCode'");
                Execute("UPDATE Settings SET Value='دلار' WHERE Key='DisplayCurrencySymbol'");
                Execute("UPDATE Settings SET Value='2' WHERE Key='DisplayCurrencyDecimals'");
                Execute("DELETE FROM SchemaMigrations WHERE Version=12");
                OperationalFinanceUpgrade.Migrate();
                Assert(Convert.ToString(Scalar("SELECT Value FROM Settings WHERE Key='DisplayCurrencyCode'"))=="USD"&&
                    Convert.ToString(Scalar("SELECT Value FROM Settings WHERE Key='DisplayCurrencySymbol'"))=="دلار"&&
                    Convert.ToString(Scalar("SELECT Value FROM Settings WHERE Key='CurrencyUnit'"))=="ریال"&&
                    Convert.ToString(Scalar("SELECT Value FROM Settings WHERE Key='BaseCurrencyCode'"))=="IRR",
                    "database migration did not preserve the display preference while keeping the base currency rial.");

                Execute("INSERT INTO Customers(Code,Name,PartyRole) VALUES('WB-FROM','طرف حساب مبدأ','هر دو'),('WB-TO','طرف حساب مقصد','هر دو')");
                long fromParty=Convert.ToInt64(Scalar("SELECT Id FROM Customers WHERE Code='WB-FROM'"),CultureInfo.InvariantCulture);
                long toParty=Convert.ToInt64(Scalar("SELECT Id FROM Customers WHERE Code='WB-TO'"),CultureInfo.InvariantCulture);
                string scaleDebt=OperationalEntryService.PostFinancialOperation("scale_debt",fromParty,12500m,new DateTime(2026,1,2,12,0,0),null,"بدهی خدمات باسکول");
                Assert(OperationalEntryService.GetPartyBalance(fromParty)==12500m,"scale debt did not increase party receivable balance");
                string gratuity=OperationalEntryService.PostFinancialOperation("gratuity",fromParty,2500m,new DateTime(2026,1,2,12,5,0),null,"انعام");
                Assert(OperationalEntryService.GetPartyBalance(fromParty)==10000m&&OperationalEntryService.LoadPartyLedger(fromParty).Rows.Count==2,
                    "gratuity did not create party payable and ledger rows");
                var paired=WeighbridgeService.CreateGoodsTransfer(fromParty,toParty,new DateTime(2026,1,2,9,15,0),"ایران ۱۲ الف ۳۴۵",null,null,"محصول انتقالی","مرکبات","درجه یک",10,1000m,0.5m,"انتقال آزمایشی");
                Assert(Convert.ToInt32(Scalar("SELECT COUNT(*) FROM WeighbridgeEntries WHERE TransferUid=@uid",("@uid",paired.TransferUid)),CultureInfo.InvariantCulture)==2,
                    "goods transfer did not create paired weighbridge entries");
                Assert(Convert.ToInt32(Scalar("SELECT COUNT(*) FROM OperationalEntries WHERE TransferUid=@uid AND OperationType='transfer'",("@uid",paired.TransferUid)),CultureInfo.InvariantCulture)==2,
                    "goods transfer did not create paired operational rows");
                Assert(Convert.ToString(Scalar("SELECT Direction FROM WeighbridgeEntries WHERE Uid=@uid",("@uid",paired.SourceWeighbridgeUid)))=="out"&&
                    Convert.ToString(Scalar("SELECT Direction FROM WeighbridgeEntries WHERE Uid=@uid",("@uid",paired.DestinationWeighbridgeUid)))=="in",
                    "goods transfer directions are not mirrored");
                var manualScale=new WeighbridgeEntryDraft{At=new DateTime(2026,1,3,10,0,0),OperationType="purchase",Direction="in",PartyId=fromParty,
                    ProductName="محصول دستی",GroupName="مرکبات",SubgroupName="درجه دو",BasketCount=4,GrossWeightKg=500m,TarePerBasketKg=0.5m,Notes="ثبت دستی"};
                string scaleUid=WeighbridgeService.Create(manualScale);
                Assert(Convert.ToDecimal(Scalar("SELECT NetWeightExact FROM WeighbridgeEntries WHERE Uid=@uid",("@uid",scaleUid)),CultureInfo.InvariantCulture)==498m,
                    "manual weighbridge net weight calculation is incorrect");
                manualScale.GrossWeightKg=510m;WeighbridgeService.Update(scaleUid,manualScale,"اصلاح وزن باسکول");
                Assert(Convert.ToDecimal(Scalar("SELECT GrossWeightExact FROM WeighbridgeEntries WHERE Uid=@uid",("@uid",scaleUid)),CultureInfo.InvariantCulture)==510m,
                    "weighbridge update did not update the linked source row");
                WeighbridgeService.SetStatus(scaleUid,"review","نیازمند بررسی");
                WeighbridgeService.SetStatus(scaleUid,"voided","ردیف تکراری");
                Assert(Convert.ToString(Scalar("SELECT Status FROM OperationalEntries WHERE WeighbridgeUid=@uid",("@uid",scaleUid)))=="voided",
                    "voiding weighbridge did not synchronize the operational ledger");
                bool voidEditRejected=false;try{WeighbridgeService.Update(scaleUid,manualScale,"نباید ویرایش شود");}catch(InvalidOperationException){voidEditRejected=true;}
                Assert(voidEditRejected,"voided weighbridge entry remained editable");

                // Simulate legacy v1.4 data whose amounts were entered in Toman.
                Database.SetSetting("CurrencyUnit","تومان");
                Execute(@"INSERT INTO Products(Name,BasketName,BasketTareKg,DefaultLossPercent,DefaultPrice,BasketTareKgExact,DefaultLossPercentExact,DefaultPriceExact)
VALUES('محصول قدیمی','سبد',0,0,100,'0','0','100');
INSERT INTO CargoTypes(Name,LossExact,PriceExact,IsActive) VALUES('محصول قدیمی','0','100',1)");
                var legacy=new Invoice{InvoiceNumber=Database.ReserveNextInvoiceNumber(new DateTime(2026,1,1)),CustomerName="حساب قدیمی",Status="پیش‌نویس",
                    DiscountAmount=20m,ExtraCost=30m,Options=new InvoiceOptions{Currency="تومان",Freight=40m,DefaultExtra=50m,MoneyRoundStep=10m,DiscountMode="amount",DiscountValue=15m}};
                legacy.Lines.Add(new InvoiceLine{ProductName="محصول قدیمی",BasketName="سبد",GrossWeight=1m,Price=100m});
                legacy.Payments.Add(new Payment{Method="نقدی",Amount=25m,PaymentDate=new DateTime(2026,1,1)});
                Database.SaveInvoice(legacy);
                using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
                {OperationalFinanceUpgrade.ConvertLegacyAmountsToRial(c,tx);tx.Commit();}
                var rialLegacy=Database.LoadInvoiceByUid(legacy.Uid);
                Assert(rialLegacy.DiscountAmount==200m&&rialLegacy.ExtraCost==300m&&rialLegacy.Lines[0].Price==1000m&&rialLegacy.Lines[0].Amount==1000m&&rialLegacy.Payments[0].Amount==250m,
                    "legacy invoice and payment amounts were not migrated to rial");
                Assert(rialLegacy.Options.Currency=="ریال"&&rialLegacy.Options.Freight==400m&&rialLegacy.Options.DefaultExtra==500m&&rialLegacy.Options.MoneyRoundStep==100m&&rialLegacy.Options.DiscountValue==150m,
                    "legacy invoice policy amounts were not migrated to rial");
                Assert(Convert.ToString(Scalar("SELECT DefaultPriceExact FROM Products WHERE Name='محصول قدیمی'"))=="1000"&&
                    Convert.ToString(Scalar("SELECT PriceExact FROM CargoTypes WHERE Name='محصول قدیمی'"))=="1000"&&
                    Database.GetSetting("CurrencyUnit")=="ریال","legacy catalog prices were not migrated to rial");
                using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
                {OperationalFinanceUpgrade.ConvertLegacyAmountsToRial(c,tx);tx.Commit();}
                rialLegacy=Database.LoadInvoiceByUid(legacy.Uid);
                Assert(rialLegacy.Lines[0].Price==1000m&&rialLegacy.Lines[0].Amount==1000m&&rialLegacy.Payments[0].Amount==250m&&rialLegacy.DiscountAmount==200m&&rialLegacy.ExtraCost==300m&&rialLegacy.Options.Freight==400m&&rialLegacy.Options.DefaultExtra==500m&&rialLegacy.Options.MoneyRoundStep==100m&&rialLegacy.Options.DiscountValue==150m,"rial migration changed already-normalized invoice, payment or policy amounts on a second pass");

                string now=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
                Execute(@"INSERT INTO BankAccounts(Code,BankName,AccountTitle,AccountNumber,Iban,CurrencyCode,OpeningBalanceRialExact,OpeningBalanceDate,CreatedAt,UpdatedAt)
VALUES('BANK-001','بانک آزمایشی','حساب اول','123','IR0001','IRR','1000000','2026-01-01',@now,@now),
('BANK-002','بانک آزمایشی','حساب دوم','456','IR0002','IRR','250000','2026-01-01',@now,@now)",("@now",now));
                long first=Convert.ToInt64(Scalar("SELECT Id FROM BankAccounts WHERE Code='BANK-001'"),CultureInfo.InvariantCulture);
                long second=Convert.ToInt64(Scalar("SELECT Id FROM BankAccounts WHERE Code='BANK-002'"),CultureInfo.InvariantCulture);
                string transfer=FinancialLedgerService.PostBankTransfer(first,second,new DateTime(2026,1,2,10,0,0),500000m,1000m,"TR-001","انتقال آزمایشی");
                Assert(Convert.ToString(Scalar("SELECT AmountRialExact FROM BankTransactions WHERE BankAccountId=@id AND Direction='out' AND TransactionType='internal_transfer'",("@id",first)))=="500000","bank transfer amount changed");
                Assert(Convert.ToInt32(Scalar("SELECT COUNT(*) FROM BankTransactions WHERE TransferUid=@uid",("@uid",transfer)),CultureInfo.InvariantCulture)==3,"bank transfer and fee did not create expected ledger rows");
                Assert(FinancialLedgerService.GetBankBookBalance(first)==499000m,"source bank book balance is incorrect");
                Assert(FinancialLedgerService.GetBankBookBalance(second)==750000m,"destination bank book balance is incorrect");
                OperationalEntryService.PostFinancialOperation("income",null,5000m,new DateTime(2026,1,3,8,0,0),first,"درآمد واریزشده به بانک");
                Assert(FinancialLedgerService.GetBankBookBalance(first)==504000m,"income bank deposit did not update its independent bank book");
                var bankRows=BankBookService.LoadStatement(first,new DateTime(2026,1,1),new DateTime(2026,1,3));
                Assert(bankRows.Rows.Count==3&&Convert.ToDecimal(bankRows.ExtendedProperties["OpeningBalanceRial"],CultureInfo.InvariantCulture)==1000000m,
                    "bank statement did not return all transactions and the correct opening balance");
                var ids=bankRows.Rows.Cast<DataRow>().Select(row=>Convert.ToInt64(row["Id"],CultureInfo.InvariantCulture)).ToList();
                string reconciliation=BankBookService.Reconcile(first,new DateTime(2026,1,1),new DateTime(2026,1,3),1000000m,504000m,ids,"تطبیق آزمایشی");
                Assert(Convert.ToString(Scalar("SELECT Status FROM BankReconciliations WHERE Uid=@uid",("@uid",reconciliation)))=="balanced"&&
                    Convert.ToInt32(Scalar("SELECT COUNT(*) FROM BankReconciliationItems WHERE ReconciliationUid=@uid",("@uid",reconciliation)),CultureInfo.InvariantCulture)==3,
                    "bank statement reconciliation did not persist a balanced matched session");
                Assert(BankBookService.LoadStatement(first,new DateTime(2026,1,1),new DateTime(2026,1,3),true).Rows.Count==0,
                    "reconciled bank transactions were still included in the unmatched queue");
                bool rematchRejected=false;
                try{BankBookService.Reconcile(first,new DateTime(2026,1,1),new DateTime(2026,1,3),1000000m,504000m,ids,"تطبیق تکراری");}
                catch(InvalidOperationException){rematchRejected=true;}
                Assert(rematchRejected,"bank transaction was allowed to be reconciled more than once");
                var trialBalance=BankBookService.TrialBalance(new DateTime(2026,1,1),new DateTime(2026,1,31));
                decimal trialDebit=trialBalance.Rows.Cast<DataRow>().Sum(row=>Convert.ToDecimal(row["بدهکار ریال"],CultureInfo.InvariantCulture));
                decimal trialCredit=trialBalance.Rows.Cast<DataRow>().Sum(row=>Convert.ToDecimal(row["بستانکار ریال"],CultureInfo.InvariantCulture));
                Assert(trialDebit==trialCredit&&trialDebit>0m,"trial balance does not balance for posted journal entries");

                string duplicateSource="SRC-UNIQUE-001";
                Execute(@"INSERT INTO BankTransactions(Uid,BankAccountId,TransactionDate,Direction,TransactionType,AmountRialExact,SourceKey,CreatedAt)
VALUES(@uid,@account,'2026-01-03','in','deposit','125.75',@key,@now)",
                    ("@uid",Guid.NewGuid().ToString("N")),("@account",first),("@key",duplicateSource),("@now",now));
                bool duplicateRejected=false;
                try
                {
                    Execute(@"INSERT INTO BankTransactions(Uid,BankAccountId,TransactionDate,Direction,TransactionType,AmountRialExact,SourceKey,CreatedAt)
VALUES(@uid,@account,'2026-01-03','in','deposit','125.75',@key,@now)",
                        ("@uid",Guid.NewGuid().ToString("N")),("@account",first),("@key",duplicateSource),("@now",now));
                }
                catch(SQLiteException){duplicateRejected=true;}
                Assert(duplicateRejected,"duplicate source key was accepted for the same bank account");

                string scale=Guid.NewGuid().ToString("N");
                Execute(@"INSERT INTO WeighbridgeEntries(Uid,EntryDate,EntryTime,OperationType,Direction,PlateNumber,BasketCount,GrossWeightExact,TarePerBasketExact,NetWeightExact,Status,CreatedAt,UpdatedAt)
VALUES(@uid,'2026-01-04','11:30','purchase','in','ایران ۱۲ الف ۳۴۵',10,'1000.125','0.5','995.125','uncomputed',@now,@now)",
                    ("@uid",scale),("@now",now));
                Assert(Convert.ToString(Scalar("SELECT NetWeightExact FROM WeighbridgeEntries WHERE Uid=@uid",("@uid",scale)))=="995.125","exact weighbridge decimal was not retained");

                Execute(@"INSERT INTO ImportBatches(Uid,FileName,FileSha256,EntityType,StartedAt,Status,TotalRows)
VALUES('BATCH-1','bank.xlsx','HASH-1','BankTransactions',@now,'preview',1);
INSERT INTO ImportRows(BatchUid,SourceRowNumber,PayloadHash,RawJson,NormalizedJson,Decision)
VALUES('BATCH-1',2,'ROW-HASH','{}','{}','review');
INSERT INTO DuplicateCandidates(ImportRowId,CandidateEntityType,CandidateEntityUid,MatchScore,MatchReason)
VALUES((SELECT Id FROM ImportRows WHERE BatchUid='BATCH-1' AND SourceRowNumber=2),'BankTransaction','existing-uid',82,'date+amount+direction')",("@now",now));
                Assert(Convert.ToInt32(Scalar("SELECT COUNT(*) FROM DuplicateCandidates WHERE Resolution='pending'"),CultureInfo.InvariantCulture)==1,"duplicate review queue was not retained");

                Execute(@"INSERT INTO EntityFieldDefinitions(EntityType,FieldKey,Label,DataType,IsRequired)
VALUES('Weighbridge','DriverName','نام راننده','text',0)",("@now",now));
                Assert(Convert.ToInt32(Scalar("SELECT COUNT(*) FROM EntityFieldDefinitions WHERE FieldKey='DriverName'"),CultureInfo.InvariantCulture)==1,"custom field definition failed");

                Execute(@"INSERT INTO ExchangeRates(FromCurrencyCode,ToCurrencyCode,RateToRialExact,EffectiveAt,Source,CreatedAt)
VALUES('USD','IRR','650000','2026-01-01','manual',@now)",("@now",now));
                Execute("UPDATE Settings SET Value='USD' WHERE Key='DisplayCurrencyCode'");
                Assert(InvoiceDocument.DisplayCurrencyCode()=="USD"&&InvoiceDocument.DisplayCurrencyLabel()=="دلار",
                    "selected display currency was not applied to invoice rendering");
                var displayDate=new DateTime(2026,1,2);
                Assert(FinancialLedgerService.ConvertRialForDisplay(6500000m,"USD",displayDate)==10m&&
                    FinancialLedgerService.ConvertDisplayToRial(10m,"USD",displayDate)==6500000m,
                    "USD display conversion did not round-trip against the effective rial rate");
                var displayInvoice=new Invoice{Options=new InvoiceOptions{ShowDecimals=true}};
                Assert(InvoiceDocument.Money(displayInvoice,6500000m)=="۱۰.۰۰",
                    "invoice print formatting did not use the selected foreign currency precision");
                var displayConverter=new RialDisplayConverter();
                Assert(Convert.ToString(displayConverter.Convert(6500000m,typeof(string),null,CultureInfo.InvariantCulture))=="۱۰.۰۰"&&
                    Convert.ToDecimal(displayConverter.ConvertBack("۱۰.۰۰",typeof(decimal),null,CultureInfo.InvariantCulture),CultureInfo.InvariantCulture)==6500000m,
                    "editable grid currency converter did not round-trip from display currency to rial storage");
                Assert(FinancialLedgerService.ConvertRialForDisplay(1000m,"TOMAN",displayDate)==100m&&
                    FinancialLedgerService.ConvertRialForDisplay(1000m,"IRR",displayDate)==1000m,
                    "rial/toman display conversion is incorrect");
                decimal bankAmountBefore=Convert.ToDecimal(Scalar("SELECT AmountRialExact FROM BankTransactions WHERE SourceKey=@key",("@key",duplicateSource)),CultureInfo.InvariantCulture);
                decimal bankAmountShown=FinancialLedgerService.ConvertRialForDisplay(bankAmountBefore,"USD",displayDate);
                Assert(bankAmountShown==bankAmountBefore/650000m&&
                    Convert.ToString(Scalar("SELECT AmountRialExact FROM BankTransactions WHERE SourceKey=@key",("@key",duplicateSource)))=="125.75",
                    "display conversion mutated a persisted rial bank transaction");

                string journal=FinancialLedgerService.PostJournal(new DateTime(2026,1,5),"سند درآمد آزمایشی","smoke","S-1",new[]{
                    new JournalLineDraft{AccountCode="1000",DebitRial=1000m,Description="دریافت"},
                    new JournalLineDraft{AccountCode="4000",CreditRial=1000m,Description="درآمد"}
                },"تست تراز سند");
                decimal debit=Convert.ToDecimal(Scalar("SELECT SUM(CAST(DebitRialExact AS NUMERIC)) FROM JournalLines WHERE JournalUid=@uid",("@uid",journal)),CultureInfo.InvariantCulture);
                decimal credit=Convert.ToDecimal(Scalar("SELECT SUM(CAST(CreditRialExact AS NUMERIC)) FROM JournalLines WHERE JournalUid=@uid",("@uid",journal)),CultureInfo.InvariantCulture);
                Assert(debit==credit && debit==1000m,"balanced journal fixture did not persist");
                bool unbalancedRejected=false;
                try{FinancialLedgerService.PostJournal(new DateTime(2026,1,6),"سند نامتوازن","smoke","S-UNBALANCED",new[]{
                    new JournalLineDraft{AccountCode="1000",DebitRial=100m},
                    new JournalLineDraft{AccountCode="4000",CreditRial=90m}
                });}catch(InvalidOperationException){unbalancedRejected=true;}
                Assert(unbalancedRejected && Convert.ToInt32(Scalar("SELECT COUNT(*) FROM JournalEntries WHERE SourceUid='S-UNBALANCED'"),CultureInfo.InvariantCulture)==0,"unbalanced journal was persisted");
                var pnl=FinancialLedgerService.GetProfitAndLoss(new DateTime(2026,1,1),new DateTime(2026,1,31));
                Assert(pnl.Income==18500m && pnl.Expense==3500m && pnl.NetProfit==15000m,"profit and loss did not separate bank-transfer fee from income");
                Assert(FinancialLedgerService.ConvertDisplayToRial(100000m,"TOMAN",new DateTime(2026,1,5))==1000000m,"Toman source import conversion is incorrect");
                Assert(FinancialLedgerService.ConvertDisplayToRial(1m,"USD",new DateTime(2026,1,5))==650000m,"foreign source import conversion is incorrect");
                Assert(Convert.ToString(Scalar("SELECT AmountRialExact FROM BankTransactions WHERE SourceKey=@key",("@key",duplicateSource)))=="125.75","display conversion changed persisted rial values");

                Assert(Convert.ToInt32(Scalar("SELECT COUNT(*) FROM BankAccounts"),CultureInfo.InvariantCulture)==2,"independent bank books were not retained");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",original);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG",originalSkip);
                try{if(Directory.Exists(dir))Directory.Delete(dir,true);}catch{}
            }
        }
    }
}
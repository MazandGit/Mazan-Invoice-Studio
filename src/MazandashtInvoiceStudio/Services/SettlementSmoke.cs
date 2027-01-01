using System;
using System.IO;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class SettlementSmoke
    {
        private static void Assert(bool value,string message) { if(!value)throw new InvalidOperationException(message); }
        internal static void Run()
        {
            string original=Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string testDirectory=Path.Combine(Path.GetTempPath(),"Mazan-Settlement-Smoke-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDirectory);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",testDirectory);Database.Initialize();
                var invoice=new Invoice {InvoiceNumber="SETTLEMENT-001",CustomerName="طرف حساب آزمون",Status="صادرشده",Options=new InvoiceOptions {Kind="purchase"}};
                invoice.Lines.Add(new InvoiceLine {ProductName="نام دلخواه محصول",GrossWeight=100m,BasketCount=10,TarePerBasket=.5m,LossPercent=2.75m,Price=1000m});
                invoice.Payments.Add(new Payment {Method="نقدی",Amount=100m});Database.SaveInvoice(invoice);

                var draftCheque = new Invoice
                {
                    InvoiceNumber = "SETTLEMENT-CHECK-DRAFT",
                    CustomerName = "طرف حساب آزمون",
                    Status = "پیش‌نویس",
                    Options = new InvoiceOptions { Kind = "purchase" }
                };
                draftCheque.Payments.Add(new Payment
                {
                    Method = "چک", Amount = 50m, DueDate = DateTime.Today.AddDays(7),
                    ConfirmationState = "pending", PaymentDate = null
                });
                bool draftChequeNumberRejected = false;
                try { Database.SaveInvoice(draftCheque); }
                catch (ArgumentException) { draftChequeNumberRejected = true; }
                Assert(draftChequeNumberRejected, "A draft cheque with no cheque number bypassed the database validation boundary.");
                draftCheque.Payments[0].ChequeNumber = "DRAFT-CHECK-001";
                Database.SaveInvoice(draftCheque);
                Assert(Database.LoadInvoiceByUid(draftCheque.Uid)?.Payments.Single().ChequeNumber == "DRAFT-CHECK-001",
                    "A valid pending cheque number was not persisted with a draft.");

                decimal originalLine=invoice.Lines[0].Amount;
                var first=PaymentSettlementService.Load(invoice.Uid);
                first.Invoice.Payments.Add(new Payment {Method="چک",Amount=500m,ChequeNumber="001",DueDate=DateTime.Today.AddDays(10)});
                string backup=PaymentSettlementService.Save(first);Assert(File.Exists(backup),"Settlement backup missing.");
                var stored=Database.LoadInvoiceByUid(invoice.Uid);
                Assert(stored.Paid==100m && stored.Payments.Last().PaymentDate==null,"Pending cheque changed paid balance or invented payment date.");
                var stale=PaymentSettlementService.Load(invoice.Uid);
                var reviewed=PaymentSettlementService.Load(invoice.Uid);
                reviewed.Invoice.Payments.Last().PaymentDate=DateTime.Today;
                reviewed.Invoice.Payments.Last().IsConfirmed=true;
                PaymentSettlementService.Save(reviewed);
                stored=Database.LoadInvoiceByUid(invoice.Uid);
                Assert(stored.Paid==600m && stored.Lines[0].Amount==originalLine && stored.Lines[0].LossPercent==2.75m && stored.Lines[0].ProductName=="نام دلخواه محصول","Confirmation altered invoice snapshots or failed to update settlement.");
                Assert(stored.SettlementRevision>0 && stored.Status=="صادرشده","Settlement was not versioned or changed invoice issuance state.");
                bool rejected=false;try{PaymentSettlementService.Save(stale);}catch(InvalidOperationException){rejected=true;}Assert(rejected,"Concurrent stale settlement was accepted.");
                var rollback=PaymentSettlementService.Load(invoice.Uid);rollback.Invoice.Payments[0].Amount=200m;
                using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText="CREATE TRIGGER FailSettlement BEFORE INSERT ON Payments BEGIN SELECT RAISE(ABORT,'rollback fixture'); END";q.ExecuteNonQuery();}
                rejected=false;try{PaymentSettlementService.Save(rollback);}catch(Exception){rejected=true;}
                using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText="DROP TRIGGER FailSettlement";q.ExecuteNonQuery();}
                Assert(rejected && Database.LoadInvoiceByUid(invoice.Uid).Paid==600m,"Settlement failure did not roll back payment deletion and changes.");
                using(var c=Database.Open())using(var q=c.CreateCommand())
                {
                    q.CommandText="SELECT Details FROM InvoiceHistory WHERE InvoiceUid=@uid AND Event='SETTLEMENT_UPDATE' ORDER BY Id DESC LIMIT 1";q.Parameters.AddWithValue("@uid",invoice.Uid);
                    string audit=Convert.ToString(q.ExecuteScalar());Assert(audit.Contains("BEFORE") && audit.Contains("AFTER") && audit.Contains("ConfirmationState"),"Settlement audit lost previous payment state.");
                }
                // Verify a real v6 schema upgrade preserves prior paid amounts, including old cheques.
                using(var c=Database.Open())using(var q=c.CreateCommand())
                {
                    q.CommandText = @"
DROP TRIGGER IF EXISTS TR_MiscPurchaseBankAllocations_InsertGuard;
DROP TRIGGER IF EXISTS TR_MiscPurchaseBankAllocations_RelinkGuard;
DROP TRIGGER IF EXISTS TR_BankTransactions_AllocatedIdentityGuard;
DROP TRIGGER IF EXISTS TR_BankTransactionAllocations_InsertGuard;
DROP TRIGGER IF EXISTS TR_BankTransactionAllocations_RelinkGuard;
DROP TRIGGER IF EXISTS TR_Invoices_SaleAllocationGuard;
DROP INDEX IF EXISTS UX_InvoiceLines_LineUid;
DROP TABLE IF EXISTS InvoiceWeighbridgeSources;
DROP TABLE IF EXISTS MiscellaneousPurchaseLines;
DROP TABLE IF EXISTS EmployeeLedgerPayments;
DROP TABLE IF EXISTS EmployeeWorkEntries;
DROP TABLE IF EXISTS EmployeeWorkGroups;
DROP TABLE IF EXISTS EmployeeWorkEvents;
ALTER TABLE InvoiceLines DROP COLUMN LineUid;
DROP TABLE IF EXISTS MiscPurchaseBankAllocations;
DROP TABLE IF EXISTS MiscellaneousPurchasePayments;
DROP TABLE IF EXISTS MiscellaneousPurchaseDocuments;
DROP TABLE IF EXISTS LocalUserAudit;
DROP TABLE IF EXISTS LocalUsers;
DROP TABLE IF EXISTS BasketTransactions;
DROP INDEX IF EXISTS IX_Invoices_SalesBalance_Date;
DROP INDEX IF EXISTS IX_Payments_SalesBalance;
DROP INDEX IF EXISTS IX_BankTransactions_SalesBalance;
ALTER TABLE Invoices DROP COLUMN InvoiceAmountSnapshotExact;
ALTER TABLE Invoices DROP COLUMN ManualNetAmountExact;
ALTER TABLE Invoices DROP COLUMN InvoiceKind;
ALTER TABLE Payments DROP COLUMN ConfirmationState;
DROP INDEX UX_Payments_EvidenceKey;
ALTER TABLE Payments DROP COLUMN EvidenceKey;
ALTER TABLE Customers DROP COLUMN FirstName;
ALTER TABLE Customers DROP COLUMN LastName;
ALTER TABLE Customers DROP COLUMN NationalId;
ALTER TABLE Customers DROP COLUMN Address;
DROP TABLE AccountSequence;
ALTER TABLE InvoiceLines DROP COLUMN AbsoluteLossExact;
DROP TABLE BankTransactionAllocations;
DROP TABLE BankTransactions;
DROP TABLE WeighbridgeSettlementLines;
DROP TABLE EvidenceAttachments;
DROP TABLE FinancialImportKeys;
DROP TABLE WeighbridgeRows;
DROP TABLE OperationEvents;
DROP TABLE IF EXISTS RegisterColumnAliases;
DROP TABLE IF EXISTS RegisterColumns;
DROP INDEX IF EXISTS IX_ContactDirectory_Name;
DROP INDEX IF EXISTS IX_ContactDirectory_Phone;
DROP TABLE IF EXISTS ContactDirectory;
DROP TABLE IF EXISTS VehicleDriverHistory;
DROP TABLE IF EXISTS VehicleDrivers;
DELETE FROM SchemaMigrations WHERE Version>=7;";
                    q.ExecuteNonQuery();
                }
                Database.Initialize();stored=Database.LoadInvoiceByUid(invoice.Uid);
                Assert(stored.Paid==600m && stored.Payments.All(p=>p.ConfirmationState=="legacy"),"v7 migration reclassified historical paid amounts.");
                int backups=Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeSettlement-v7-*.db").Length;
                Database.Initialize();Assert(Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeSettlement-v7-*.db").Length==backups,"v7 migration was not idempotent.");
                // Backup creation failure must stop settlement before any payment mutation.
                var noBackup=PaymentSettlementService.Load(invoice.Uid);noBackup.Invoice.Payments[0].Amount=999m;
                string backupDir=DatabaseBackupService.BackupDirectory,savedDir=backupDir+"-fixture";
                Directory.Move(backupDir,savedDir);File.WriteAllText(backupDir,"block backup creation");
                try { rejected=false;try{PaymentSettlementService.Save(noBackup);}catch(Exception){rejected=true;}Assert(rejected && Database.LoadInvoiceByUid(invoice.Uid).Paid==600m,"Backup failure allowed settlement mutation."); }
                finally {File.Delete(backupDir);Directory.Move(savedDir,backupDir);}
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

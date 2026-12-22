using System;
using System.IO;
using System.Linq;
namespace MazandashtInvoiceStudio.Services
{
    internal static class UpgradeCheck
    {
        internal static void Run(bool fromV08=false)
        {
            var table = Database.LoadInvoices();
            if (table.Rows.Count != 3)
                throw new InvalidOperationException("Expected the three original v0.6 smoke invoices after upgrade.");

            bool exact = false;
            bool normal = false;
            foreach (System.Data.DataRow row in table.Rows)
            {
                var invoice = Database.LoadInvoiceByUid(Convert.ToString(row["شناسه یکتا"]));
                if (invoice.Lines.Count == 2)
                {
                    if (invoice.Lines[0].TarePerBasket != 0.5m ||
                        !invoice.Lines[0].BasketId.HasValue ||
                        invoice.Options.TaxPercent != 7 ||
                        invoice.Options.Freight != 123)
                        throw new InvalidOperationException("v0.6 invoice snapshot mismatch: number=" + invoice.InvoiceNumber +
                            "; tare=" + invoice.Lines[0].TarePerBasket.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                            "; basketId=" + (invoice.Lines[0].BasketId.HasValue ? invoice.Lines[0].BasketId.Value.ToString() : "null") +
                            "; tax=" + invoice.Options.TaxPercent.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                            "; freight=" + invoice.Options.Freight.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                            "; lines=" + invoice.Lines.Count);
                    continue;
                }
                if (invoice.Lines.Count != 1)
                    throw new InvalidOperationException("Upgrade changed original invoice line counts.");

                var line = invoice.Lines[0];
                if (line.Amount == 0.02m && line.TarePerBasket == 0.1m && line.GrossWeight == 0.3m) exact = true;
                if (line.Amount == 93000m && invoice.Balance == 82500m && line.TarePerBasket == 0.5m) normal = true;
                if (line.BasketId.HasValue || line.CargoId.HasValue)
                    throw new InvalidOperationException("Upgrade guessed historical catalog references.");
            }

            foreach(System.Data.DataRow row in table.Rows)
            {
                var old=Database.LoadInvoiceByUid(Convert.ToString(row["شناسه یکتا"]));
                if(old.Payments.Any(payment=>payment.ConfirmationState!=(fromV08?"confirmed":"legacy")))throw new InvalidOperationException("Upgrade invented confirmation for an old payment.");
            }
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeSettlement-v7-*.db").Any())throw new InvalidOperationException("Settlement migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeWeighbridgeMigration-v11-*.db").Any())throw new InvalidOperationException("Weighbridge schema migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeBankLedgerMigration-v13-*.db").Any())throw new InvalidOperationException("Bank ledger migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeLocalEvidenceMigration-v14-*.db").Any())throw new InvalidOperationException("Local evidence migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeBankTransactionImport-v15-*.db").Any())throw new InvalidOperationException("Bank transaction import migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeBasketLedger-v16-*.db").Any())throw new InvalidOperationException("Basket-ledger migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeMiscPurchaseLedger-v17-*.db").Any())throw new InvalidOperationException("Miscellaneous-purchase migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeEmployeeDirectory-v18-*.db").Any())throw new InvalidOperationException("Employee-directory migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeSalesProductReport-v19-*.db").Any())throw new InvalidOperationException("Sales product report migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeBusinessOperations-v20-*.db").Any())throw new InvalidOperationException("Business operations migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeOperationalRegisterCatalog-v21-*.db").Any())throw new InvalidOperationException("Operational register catalog migration backup is missing.");
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText="SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";if(Convert.ToInt32(q.ExecuteScalar())!=Database.CurrentSchemaVersion || Database.CurrentSchemaVersion!=OperationalRegisterUpgrade.Version)throw new InvalidOperationException("The schema migration did not reach the current v21 version.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('BankTransactions','BankTransactionAllocations','EvidenceAttachments','WeighbridgeSettlementLines','BasketTransactions','LocalUsers','LocalUserAudit','MiscellaneousPurchaseDocuments','MiscellaneousPurchasePayments','MiscPurchaseBankAllocations','Employees','EmployeeSequence','EmployeeEvents','InvoiceWeighbridgeSources','MiscellaneousPurchaseLines','EmployeeWorkGroups','EmployeeWorkEntries','EmployeeLedgerPayments','EmployeeWorkEvents','RegisterColumns','RegisterColumnAliases')";if(Convert.ToInt32(q.ExecuteScalar())!=21)throw new InvalidOperationException("Independent bank, basket, employee, miscellaneous-purchase, v20 work-ledger, v21 register catalog, local-user or evidence tables are missing.");
                q.CommandText="PRAGMA table_info(InvoiceLines)";bool hasCargoSnapshot=false,hasGradeSnapshot=false,hasLineUid=false;using(var columns=q.ExecuteReader())while(columns.Read()){string name=Convert.ToString(columns["name"]);if(name=="CargoNameSnapshot")hasCargoSnapshot=true;if(name=="GradeSnapshot")hasGradeSnapshot=true;if(name=="LineUid")hasLineUid=true;}if(!hasCargoSnapshot||!hasGradeSnapshot||!hasLineUid)throw new InvalidOperationException("Invoice-line product type, grade snapshot or stable line ID is missing after upgrade.");
                q.CommandText="SELECT COUNT(*) FROM InvoiceLines WHERE length(trim(LineUid))=0";if(Convert.ToInt32(q.ExecuteScalar())!=0)throw new InvalidOperationException("One or more invoice lines are missing their stable v20 identity.");
                q.CommandText="SELECT COUNT(*) FROM (SELECT InvoiceUid,LineUid FROM InvoiceLines GROUP BY InvoiceUid,LineUid HAVING COUNT(*)>1)";if(Convert.ToInt32(q.ExecuteScalar())!=0)throw new InvalidOperationException("Invoice-line v20 identities are not unique within each invoice.");
                q.CommandText="PRAGMA table_info(Customers)";bool hasEmail=false;using(var columns=q.ExecuteReader())while(columns.Read())if(Convert.ToString(columns["name"])=="Email")hasEmail=true;if(!hasEmail)throw new InvalidOperationException("Account email column is missing after upgrade.");
                q.CommandText="SELECT COUNT(*) FROM Payments WHERE length(trim(EvidenceKey))=0";if(Convert.ToInt32(q.ExecuteScalar())!=0)throw new InvalidOperationException("The v14 migration did not assign stable evidence keys to legacy payments.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='UX_BankTransactions_SourceKey'";if(Convert.ToInt32(q.ExecuteScalar())!=1)throw new InvalidOperationException("The v15 bank import idempotency index is missing.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='UX_BasketTransactions_SourceKey'";if(Convert.ToInt32(q.ExecuteScalar())!=1)throw new InvalidOperationException("The v16 basket import idempotency index is missing.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name IN ('UX_InvoiceLines_LineUid','IX_InvoiceWeighbridgeSources_InvoiceSort','IX_MiscPurchaseLines_DocumentSort','IX_EmployeeWorkGroups_ForemanActive','IX_EmployeeWorkEntries_PeriodForeman','IX_EmployeeWorkEntries_GroupDate','IX_EmployeeLedgerPayments_PeriodForeman','IX_EmployeeWorkEvents_EntityDate','IX_RegisterColumns_RegisterCodeOrder','IX_RegisterColumns_CommonField','IX_RegisterColumnAliases_Normalized')";if(Convert.ToInt32(q.ExecuteScalar())!=11)throw new InvalidOperationException("One or more v20/v21 operational register indexes are missing.");
                q.CommandText="SELECT COUNT(*) FROM RegisterColumns WHERE RegisterId IN ('WEIGH.EVENT_DATE','WEIGH.EVENT_TIME','BANK.DATE','BANK.TIME','BASKET.DATE','BASKET.TIME','INVOICE.DATE','JOURNAL.DATE') AND length(trim(CommonFieldId))>0";if(Convert.ToInt32(q.ExecuteScalar())!=8)throw new InvalidOperationException("The shared date/time Register IDs are incomplete.");
                q.CommandText="SELECT COUNT(*) FROM RegisterColumns WHERE RegisterCode='JOURNAL' AND JournalVisible=1";if(Convert.ToInt32(q.ExecuteScalar())<10)throw new InvalidOperationException("The journal column layout is not registered.");
            }
            var smokeCargo = Catalog.Loads().FirstOrDefault(item => item.Name == "UI smoke cargo");
            var product = smokeCargo == null ? null : Catalog.Baskets(smokeCargo.Id).FirstOrDefault();
            bool v6Backup = Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeCatalogProducts-v6-*.db").Length > 0;
            if (!exact || !normal || !v6Backup || product == null ||
                string.IsNullOrWhiteSpace(product.ProductName) || product.ColorHex != "#D8E1E8")
                throw new InvalidOperationException("Upgrade did not preserve v0.6 invoices and migrate basket color/product definitions.");

            File.WriteAllText(Path.Combine(Database.DataDirectory, "upgrade-test.log"),
                "PASS previous installation to v0.8; invoices, exact decimals, catalog products, basket color, snapshots, legacy settlement, independent bank ledger, v14 local evidence, v16 basket ledger/local users, v17 miscellaneous purchases, v18 employee registry/account email, v19 invoice product-type/grade snapshots, v20 business-operation/work ledgers and v21 stable register-column IDs/journal layout, payment keys and migration backups preserved");
        }
    }
}

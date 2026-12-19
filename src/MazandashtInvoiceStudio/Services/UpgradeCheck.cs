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
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText="SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";if(Convert.ToInt32(q.ExecuteScalar())<Database.CurrentSchemaVersion)throw new InvalidOperationException("The schema migration did not reach the current v18 version.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('BankTransactions','BankTransactionAllocations','EvidenceAttachments','WeighbridgeSettlementLines','BasketTransactions','LocalUsers','LocalUserAudit','MiscellaneousPurchaseDocuments','MiscellaneousPurchasePayments','MiscPurchaseBankAllocations','Employees','EmployeeSequence','EmployeeEvents')";if(Convert.ToInt32(q.ExecuteScalar())!=13)throw new InvalidOperationException("Independent bank, basket, employee, miscellaneous-purchase, local-user or evidence tables are missing.");
                q.CommandText="PRAGMA table_info(Customers)";bool hasEmail=false;using(var columns=q.ExecuteReader())while(columns.Read())if(Convert.ToString(columns["name"])=="Email")hasEmail=true;if(!hasEmail)throw new InvalidOperationException("Account email column is missing after upgrade.");
                q.CommandText="SELECT COUNT(*) FROM Payments WHERE length(trim(EvidenceKey))=0";if(Convert.ToInt32(q.ExecuteScalar())!=0)throw new InvalidOperationException("The v14 migration did not assign stable evidence keys to legacy payments.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='UX_BankTransactions_SourceKey'";if(Convert.ToInt32(q.ExecuteScalar())!=1)throw new InvalidOperationException("The v15 bank import idempotency index is missing.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='UX_BasketTransactions_SourceKey'";if(Convert.ToInt32(q.ExecuteScalar())!=1)throw new InvalidOperationException("The v16 basket import idempotency index is missing.");
            }
            var smokeCargo = Catalog.Loads().FirstOrDefault(item => item.Name == "UI smoke cargo");
            var product = smokeCargo == null ? null : Catalog.Baskets(smokeCargo.Id).FirstOrDefault();
            bool v6Backup = Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeCatalogProducts-v6-*.db").Length > 0;
            if (!exact || !normal || !v6Backup || product == null ||
                string.IsNullOrWhiteSpace(product.ProductName) || product.ColorHex != "#D8E1E8")
                throw new InvalidOperationException("Upgrade did not preserve v0.6 invoices and migrate basket color/product definitions.");

            File.WriteAllText(Path.Combine(Database.DataDirectory, "upgrade-test.log"),
                "PASS previous installation to v0.8; invoices, exact decimals, catalog products, basket color, snapshots, legacy settlement, independent bank ledger, v14 local evidence, v16 basket ledger/local users, v17 miscellaneous purchases, v18 employee registry/account email, payment keys and migration backups preserved");
        }
    }
}

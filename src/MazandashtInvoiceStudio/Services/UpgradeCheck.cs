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
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeMiscPurchasePaymentEvidence-v22-*.db").Any())throw new InvalidOperationException("Miscellaneous-purchase payment evidence migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeSalesInvoiceNetAmount-v23-*.db").Any())throw new InvalidOperationException("Sales net amount / allocation-policy migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeWeighbridgeInvoiceRows-v24-*.db").Any())throw new InvalidOperationException("Multi-line weighbridge invoice migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeContactDirectory-v25-*.db").Any())throw new InvalidOperationException("Unified contact-directory migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeVehicleDriverHistory-v26-*.db").Any())throw new InvalidOperationException("Append-only vehicle-driver history migration backup is missing.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeInvoiceLineEventDate-v27-*.db").Any())throw new InvalidOperationException("Invoice-line weighbridge event-date snapshot migration backup is missing.");
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText="SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";if(Convert.ToInt32(q.ExecuteScalar())!=Database.CurrentSchemaVersion || Database.CurrentSchemaVersion!=InvoiceLineEventDateUpgrade.Version)throw new InvalidOperationException("The schema migration did not reach v27 weighbridge event-date snapshots after the v26 vehicle-driver history upgrade.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('BankTransactions','BankTransactionAllocations','EvidenceAttachments','WeighbridgeSettlementLines','BasketTransactions','LocalUsers','LocalUserAudit','MiscellaneousPurchaseDocuments','MiscellaneousPurchasePayments','MiscPurchaseBankAllocations','Employees','EmployeeSequence','EmployeeEvents','InvoiceWeighbridgeSources','MiscellaneousPurchaseLines','EmployeeWorkGroups','EmployeeWorkEntries','EmployeeLedgerPayments','EmployeeWorkEvents','RegisterColumns','RegisterColumnAliases','ContactDirectory','VehicleDrivers','VehicleDriverHistory')";if(Convert.ToInt32(q.ExecuteScalar())!=24)throw new InvalidOperationException("Independent bank, basket, employee, miscellaneous-purchase, register, contact-directory, vehicle-driver history or evidence tables are missing.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='IX_VehicleDriverHistory_Latest'";if(Convert.ToInt32(q.ExecuteScalar())!=1)throw new InvalidOperationException("The v26 latest plate/driver history index is missing.");
                q.CommandText="SELECT COUNT(*) FROM SchemaMigrations WHERE Version=26";if(Convert.ToInt32(q.ExecuteScalar())!=1)throw new InvalidOperationException("The v26 vehicle-driver history migration marker is missing.");
                q.CommandText="SELECT COUNT(*) FROM SchemaMigrations WHERE Version=27";if(Convert.ToInt32(q.ExecuteScalar())!=1)throw new InvalidOperationException("The v27 invoice-line event-date snapshot migration marker is missing.");
                q.CommandText="PRAGMA table_info(InvoiceLines)";bool hasCargoSnapshot=false,hasGradeSnapshot=false,hasLineUid=false,hasEventDateSnapshot=false;using(var columns=q.ExecuteReader())while(columns.Read()){string name=Convert.ToString(columns["name"]);if(name=="CargoNameSnapshot")hasCargoSnapshot=true;if(name=="GradeSnapshot")hasGradeSnapshot=true;if(name=="LineUid")hasLineUid=true;if(name=="WeighbridgeEventDateFA")hasEventDateSnapshot=true;}if(!hasCargoSnapshot||!hasGradeSnapshot||!hasLineUid||!hasEventDateSnapshot)throw new InvalidOperationException("Invoice-line product, grade, stable identity or weighbridge event-date snapshot column is missing after upgrade.");
                q.CommandText="SELECT COUNT(*) FROM InvoiceLines l JOIN WeighbridgeRows w ON w.RecordID=l.WeighbridgeRecordId WHERE length(trim(COALESCE(l.WeighbridgeEventDateFA,'')))=0";if(Convert.ToInt32(q.ExecuteScalar())!=0)throw new InvalidOperationException("One or more linked invoice lines are missing their persisted weighbridge event-date snapshot.");
                q.CommandText="SELECT COUNT(*) FROM InvoiceLines WHERE length(trim(LineUid))=0";if(Convert.ToInt32(q.ExecuteScalar())!=0)throw new InvalidOperationException("One or more invoice lines are missing their stable v20 identity.");
                q.CommandText="SELECT COUNT(*) FROM (SELECT InvoiceUid,LineUid FROM InvoiceLines GROUP BY InvoiceUid,LineUid HAVING COUNT(*)>1)";if(Convert.ToInt32(q.ExecuteScalar())!=0)throw new InvalidOperationException("Invoice-line v20 identities are not unique within each invoice.");
                q.CommandText="PRAGMA table_info(Customers)";bool hasEmail=false;using(var columns=q.ExecuteReader())while(columns.Read())if(Convert.ToString(columns["name"])=="Email")hasEmail=true;if(!hasEmail)throw new InvalidOperationException("Account email column is missing after upgrade.");
                q.CommandText="SELECT COUNT(*) FROM Payments WHERE length(trim(EvidenceKey))=0";if(Convert.ToInt32(q.ExecuteScalar())!=0)throw new InvalidOperationException("The v14 migration did not assign stable evidence keys to legacy payments.");
                q.CommandText="SELECT COUNT(*) FROM MiscellaneousPurchasePayments WHERE length(trim(EvidenceKey))=0";if(Convert.ToInt32(q.ExecuteScalar())!=0)throw new InvalidOperationException("The v22 migration did not assign stable receipt keys to miscellaneous-purchase payments.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='UX_MiscPurchasePayments_EvidenceKey'";if(Convert.ToInt32(q.ExecuteScalar())!=1)throw new InvalidOperationException("The v22 miscellaneous-purchase receipt-key index is missing.");
                q.CommandText="PRAGMA table_info(Invoices)";bool hasInvoiceKind=false,hasManualNetAmount=false,hasInvoiceAmountSnapshot=false;using(var columns=q.ExecuteReader())while(columns.Read()){string name=Convert.ToString(columns["name"]);if(name=="InvoiceKind")hasInvoiceKind=true;if(name=="ManualNetAmountExact")hasManualNetAmount=true;if(name=="InvoiceAmountSnapshotExact")hasInvoiceAmountSnapshot=true;}if(!hasInvoiceKind||!hasManualNetAmount||!hasInvoiceAmountSnapshot)throw new InvalidOperationException("The v23 invoice-kind, independent net amount or amount snapshot column is missing.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='trigger' AND name IN ('TR_BankTransactionAllocations_InsertGuard','TR_BankTransactionAllocations_RelinkGuard','TR_Invoices_SaleAllocationGuard')";if(Convert.ToInt32(q.ExecuteScalar())!=3)throw new InvalidOperationException("The v23 bank-allocation guards are incomplete.");
                q.CommandText="SELECT COUNT(*) FROM BankTransactionAllocations a JOIN Invoices i ON i.Uid=a.InvoiceUid WHERE i.InvoiceKind='sale' AND a.IsLinked=1";if(Convert.ToInt32(q.ExecuteScalar())!=0)throw new InvalidOperationException("The v23 migration left a live direct bank allocation on a sales invoice.");
                q.CommandText="SELECT sql FROM sqlite_master WHERE type='table' AND name='EvidenceAttachments'";if((Convert.ToString(q.ExecuteScalar())??"").IndexOf("MISC_PURCHASE_PAYMENT",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("The v22 local evidence table does not recognize miscellaneous-purchase payment receipts.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='UX_BankTransactions_SourceKey'";if(Convert.ToInt32(q.ExecuteScalar())!=1)throw new InvalidOperationException("The v15 bank import idempotency index is missing.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='UX_BasketTransactions_SourceKey'";if(Convert.ToInt32(q.ExecuteScalar())!=1)throw new InvalidOperationException("The v16 basket import idempotency index is missing.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name IN ('UX_InvoiceLines_LineUid','IX_InvoiceWeighbridgeSources_InvoiceSort','IX_MiscPurchaseLines_DocumentSort','IX_EmployeeWorkGroups_ForemanActive','IX_EmployeeWorkEntries_PeriodForeman','IX_EmployeeWorkEntries_GroupDate','IX_EmployeeLedgerPayments_PeriodForeman','IX_EmployeeWorkEvents_EntityDate','IX_RegisterColumns_RegisterCodeOrder','IX_RegisterColumns_CommonField','IX_RegisterColumnAliases_Normalized')";if(Convert.ToInt32(q.ExecuteScalar())!=11)throw new InvalidOperationException("One or more v20/v21 operational register indexes are missing.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='UX_InvoiceLines_WeighbridgeInvoiceUid'";if(Convert.ToInt32(q.ExecuteScalar())!=0)throw new InvalidOperationException("The v24 migration still restricts each invoice to one weighbridge row.");
                q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name IN ('UX_InvoiceLines_WeighbridgeRecordId','UX_WeighbridgeRows_EventDateTime')";if(Convert.ToInt32(q.ExecuteScalar())!=2)throw new InvalidOperationException("The v24 per-row weighbridge uniqueness guards are missing.");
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
                "PASS previous installation to v0.8; invoices, exact decimals, catalog products, basket color, snapshots, legacy settlement, independent bank ledger, v14 local evidence, v16 basket ledger/local users, v17 miscellaneous purchases, v18 employee registry/account email, v19 invoice product-type/grade snapshots, v20 business-operation/work ledgers, v21 stable register-column IDs/journal layout, v22 miscellaneous-payment receipt categories, v23 independent sales net amount/snapshot and sales allocation guard, v24 multi-row invoice/weighbridge links, v25 unified contacts, v26 append-only vehicle/driver history with latest-combination lookup, v27 stable invoice-line event-date snapshots, payment keys and migration backups preserved");
        }
    }
}

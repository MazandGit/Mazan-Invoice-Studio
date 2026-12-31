using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class BasketLedgerSmoke
    {
        private static void Assert(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            AuthenticatedUserSession originalSession = UserSecurityService.CurrentSession;
            string fixture = Path.Combine(Path.GetTempPath(), "Mazan-Basket-Ledger-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", fixture);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                Database.Initialize();
                UserSecurityService.Initialize();
                UserCredentialResult preservedAdministrator = UserSecurityService.CreateFirstAdministrator(
                    UserSecurityService.DeveloperAdministratorUsername, UserSecurityService.DeveloperAdministratorDisplayName, "LedgerOwner12!");
                UserSecurityService.ActivateSession(new AuthenticatedUserSession
                {
                    UserId = "basket-ledger-smoke-admin", Username = "basket-smoke", DisplayName = "آزمون دفتر سبد", Role = "administrator", IsTestSession = true
                });
                Assert(SchemaVersion() == Database.CurrentSchemaVersion, "Fresh database did not migrate to the current schema.");
                AddCustomer("BASKET-KEEP", "طرف حساب حفظ مهاجرت");
                SeedCatalogBasket();

                var invoice = new Invoice { InvoiceNumber = "BASKET-KEEP-001", CustomerName = "فاکتور حفظ مهاجرت", Status = "پیش‌نویس" };
                invoice.Lines.Add(new InvoiceLine { ProductName = "قلم حفظ مهاجرت", GrossWeight = 3m, Price = 10m });
                Database.SaveInvoice(invoice);
                var bank = new BankTransaction
                {
                    CustomerCode = "BASKET-KEEP", TransactionDate = DateTime.Today, Direction = "credit",
                    Amount = 75.25m, Currency = "تومان", Bank = "بانک حفظ مهاجرت", Reference = "KEEP-001", ConfirmationState = "confirmed"
                };
                BankTransactionLedgerService.Save(bank);
                Assert(BankTransactionLedgerService.LoadAll().Any(row => row.TransactionId == bank.TransactionId),
                    "Could not create the independent bank preservation fixture.");

                RollBackToV15();
                int beforeMigrationBackups = BasketBackupCount();
                BasketLedgerUpgrade.Migrate();
                Assert(SchemaVersion() == 16 && BasketBackupCount() == beforeMigrationBackups + 1,
                    "v16 migration did not commit exactly once with a pre-migration backup.");
                Assert(File.Exists(Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeBasketLedger-v16-*.db").Last()),
                    "The v16 basket-ledger migration backup is missing.");
                Assert(InvoiceLineAmount(invoice.Uid) == 30m,
                    "v16 migration changed a pre-existing invoice.");
                Assert(BankTransactionAmount(bank.TransactionId) == 75.25m,
                    "v16 migration changed an existing independent bank-ledger row.");
                string loginError;
                AuthenticatedUserSession migratedAdministrator = UserSecurityService.Authenticate(UserSecurityService.DeveloperAdministratorUsername, "LedgerOwner12!", out loginError);
                Assert(migratedAdministrator != null && migratedAdministrator.UserId == preservedAdministrator.Session.UserId,
                    "v16 migration did not preserve a local administrator created by the pre-v16 account setup.");
                BasketLedgerUpgrade.Migrate();
                Assert(BasketBackupCount() == beforeMigrationBackups + 1, "A repeat v16 migration created an unnecessary backup.");

                VerifyV16Rollback();
                Assert(SchemaVersion() == Database.CurrentSchemaVersion, "v16-v27 migrations did not recover after the injected rollback tests.");
                Assert(Database.LoadInvoiceByUid(invoice.Uid) != null && BankTransactionAmount(bank.TransactionId) > 0m,
                    "The rolled-back and recovered v16 migration damaged existing application or bank records.");

                VerifyManualRowsAndOptimisticConcurrency();
                VerifyReviewedImportDuplicatesConflictsAndIsolation();
                VerifyPermissionBoundaries();
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM Payments";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0,
                        "The independent basket ledger unexpectedly created invoice payment rows.");
                    command.CommandText = "SELECT COUNT(*) FROM BankTransactions";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1,
                        "Basket ledger actions changed or created bank transactions.");
                    command.CommandText = "PRAGMA foreign_key_check";
                    using (var reader = command.ExecuteReader()) Assert(!reader.Read(), "Basket-ledger migration/import left a broken foreign key.");
                    command.CommandText = "SELECT COUNT(*) FROM OperationEvents WHERE Module='BasketLedger'";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) >= 4,
                        "Manual and imported basket-ledger changes were not audited.");
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                try { Database.Initialize(); UserSecurityService.Initialize(); } catch { }
                if (originalSession != null) UserSecurityService.ActivateSession(originalSession);
                else UserSecurityService.ClearSession();
                try { if (Directory.Exists(fixture)) Directory.Delete(fixture, true); } catch { }
            }
        }

        private static void VerifyManualRowsAndOptimisticConcurrency()
        {
            Basket basket = Catalog.BasketsForManagement().Single(item => item.Name == "Smoke Basket");
            var entry = new BasketLedgerEntry
            {
                EventDateFA = "۱۴۰۵/۰۲/۰۳", OperationType = BasketTransactionImportWizard.DeliverOperation,
                AccountCode = "BASKET-KEEP", AccountNameSnapshot = "طرف حساب حفظ مهاجرت", BasketId = basket.Id,
                BasketNameSnapshot = basket.Name, QuantityExact = "۲", QuantityUnit = "سبد", Description = "ثبت دستی آزمون"
            };
            string backup = BasketLedgerService.SaveEntry(entry);
            Assert(File.Exists(backup) && !string.IsNullOrWhiteSpace(entry.TransactionId), "Manual basket row was not backed up and assigned a stable ID.");
            BasketLedgerEntry stored = BasketLedgerService.LoadRows().Single(row => row.TransactionId == entry.TransactionId);
            Assert(stored.EventDateFA == "1405/02/03" && stored.IsCountMovement && stored.MovementLabel == "+۲ سبد",
                "Explicit whole-basket circulation did not normalize or count correctly.");

            BasketLedgerEntry stale = Clone(stored);
            stored.Description = "نسخهٔ نخست ویرایش";
            BasketLedgerService.SaveEntry(stored);
            stale.Description = "بازنویسی قدیمی";
            bool rejected = false;
            try { BasketLedgerService.SaveEntry(stale); }
            catch (InvalidOperationException) { rejected = true; }
            Assert(rejected && BasketLedgerService.LoadRows().Single(row => row.TransactionId == entry.TransactionId).Description == "نسخهٔ نخست ویرایش",
                "A stale manual edit overwrote the latest ledger row.");

            var actualBasketPurchase = new BasketLedgerEntry
            {
                EventDateFA = "1405/02/04", OperationType = BasketTransactionImportWizard.BuyOperation,
                AccountCode = "BASKET-KEEP", AccountNameSnapshot = "فروشندهٔ سبد", BasketId = basket.Id,
                BasketNameSnapshot = basket.Name, QuantityExact = "5", QuantityUnit = "سبد", UnitPriceExact = "2500"
            };
            BasketLedgerService.SaveEntry(actualBasketPurchase);
            Assert(actualBasketPurchase.IsCountMovement && actualBasketPurchase.MovementLabel == "+۵ سبد" &&
                actualBasketPurchase.UnitPriceExact == "2500",
                "An explicitly recorded physical basket purchase should increase the basket count; fruit purchased in transport baskets is not this event.");

            BasketLedgerEntry invalid = new BasketLedgerEntry
            {
                EventDateFA = "1405/02/03", OperationType = BasketTransactionImportWizard.DeliverOperation,
                AccountCode = "BASKET-KEEP", BasketNameSnapshot = basket.Name, QuantityExact = "1,234", QuantityUnit = "سبد"
            };
            BasketLedgerService.SaveEntry(invalid);
            Assert(!string.IsNullOrWhiteSpace(invalid.ImportWarnings) && !invalid.IsCountMovement && invalid.QuantityExact == "1,234",
                "An ambiguously grouped manual number was altered or incorrectly counted.");
        }

        private static void VerifyReviewedImportDuplicatesConflictsAndIsolation()
        {
            DataTable source = BasketSource();
            BasketTransactionImportPlan first = BasketTransactionImportWizard.BuildPreview(source, "basket-statement.csv", "", 1,
                numberFormat: BasketTransactionImportWizard.NumberFormatLocalized);
            string previewHash = BasketLedgerService.AnalyzeBatch(new[] { first });
            Assert(first.NewRows == 1 && first.ConflictingRows == 0, "A new basket row was not marked ready in the preview.");
            BasketTransactionImportResult imported = BasketLedgerService.CommitBatch(new[] { first }, previewHash);
            Assert(imported.InsertedRows == 1 && imported.IncompleteRows == 0 && File.Exists(imported.BackupPath),
                "The reviewed basket batch did not commit with one verified backup.");

            BasketTransactionImportPlan repeated = BasketTransactionImportWizard.BuildPreview(BasketSource(), "basket-statement.csv", "", 1,
                numberFormat: BasketTransactionImportWizard.NumberFormatLocalized);
            string duplicateHash = BasketLedgerService.AnalyzeBatch(new[] { repeated });
            Assert(repeated.DuplicateRows == 1 && repeated.NewRows == 0, "An identical source row was not classified as an idempotent duplicate.");
            BasketTransactionImportResult duplicate = BasketLedgerService.CommitBatch(new[] { repeated }, duplicateHash);
            Assert(duplicate.InsertedRows == 0 && duplicate.AlreadyImportedRows == 1 && string.IsNullOrEmpty(duplicate.BackupPath),
                "Identical reimport wrote a duplicate or created an unnecessary backup.");

            DataTable changedSource = BasketSource();
            changedSource.Rows[0]["Amount"] = "150.50";
            BasketTransactionImportPlan conflictPlan = BasketTransactionImportWizard.BuildPreview(changedSource, "basket-statement.csv", "", 1,
                numberFormat: BasketTransactionImportWizard.NumberFormatLocalized);
            string conflictHash = BasketLedgerService.AnalyzeBatch(new[] { conflictPlan });
            Assert(conflictPlan.ConflictingRows == 1 && conflictPlan.NewRows == 0,
                "Changed content under a stable source ID was not blocked as a conflict.");
            BasketTransactionImportResult conflict = BasketLedgerService.CommitBatch(new[] { conflictPlan }, conflictHash);
            Assert(conflict.InsertedRows == 0 && conflict.ConflictingRows == 1 && string.IsNullOrEmpty(conflict.BackupPath),
                "A conflict overwrote existing basket data or made a backup without a write.");
            Assert(BasketLedgerService.LoadRows().Single(row => row.ExternalTransactionId == "BASKET-EXT-001").AmountExact == "125.5",
                "A changed import silently overwrote the original basket event.");

            var queuedDuplicates = BasketTransactionImportWizard.BuildPreview(
                BasketSource(identicalRows: true), "queue-check.csv", "", 1,
                numberFormat: BasketTransactionImportWizard.NumberFormatLocalized);
            string queueHash = BasketLedgerService.AnalyzeBatch(new[] { queuedDuplicates });
            Assert(queuedDuplicates.NewRows == 1 && queuedDuplicates.DuplicateRows == 1,
                "Identical rows inside the staged queue were not reduced to one source event.");
            BasketTransactionImportResult queueResult = BasketLedgerService.CommitBatch(new[] { queuedDuplicates }, queueHash);
            Assert(queueResult.InsertedRows == 1 && queueResult.AlreadyImportedRows == 1,
                "The staged queue inserted its identical source row more than once.");

            BasketTransactionImportPlan malformedQueue = BasketTransactionImportWizard.BuildPreview(
                BasketSource(), "malformed-queue.csv", "", 1,
                numberFormat: BasketTransactionImportWizard.NumberFormatLocalized);
            BasketTransactionImportRecord malformed = malformedQueue.Rows[0];
            malformedQueue.Rows.Add(new BasketTransactionImportRecord
            {
                Entry = malformed.Entry,
                SourceKey = "tampered-source-key",
                PayloadHash = malformed.PayloadHash
            });
            string malformedHash = BasketLedgerService.AnalyzeBatch(new[] { malformedQueue });
            int rowsBeforeMalformedCommit = BasketLedgerService.LoadRows().Count;
            bool malformedRejected = false;
            try { BasketLedgerService.CommitBatch(new[] { malformedQueue }, malformedHash); }
            catch (InvalidOperationException) { malformedRejected = true; }
            Assert(malformedRejected && BasketLedgerService.LoadRows().Count == rowsBeforeMalformedCommit,
                "A malformed row allowed a valid sibling to be partially committed from the same queue.");

            var importedEntry = BasketLedgerService.LoadRows().Single(row =>
                row.ExternalTransactionId == "BASKET-EXT-001" && row.SourceFileName == "basket-statement.csv");
            importedEntry.SourceFileName = "replacement.csv";
            bool immutableSourceRejected = false;
            try { BasketLedgerService.SaveEntry(importedEntry); }
            catch (InvalidOperationException) { immutableSourceRejected = true; }
            Assert(immutableSourceRejected, "Manual edit changed immutable source-tracking identity.");
        }

        private static void VerifyPermissionBoundaries()
        {
            UserSecurityService.ActivateSession(new AuthenticatedUserSession
            {
                UserId = "basket-ledger-smoke-operator", Username = "operator", DisplayName = "اپراتور آزمون", Role = "operator", IsTestSession = true
            });
            Assert(UserSecurityService.HasPermission(AppPermission.ViewBasketLedger) &&
                UserSecurityService.HasPermission(AppPermission.EditBasketLedger) &&
                !UserSecurityService.HasPermission(AppPermission.ImportBasketLedger),
                "Operator basket-ledger permissions are not separated from file-import permissions.");
            var draft = new BasketLedgerEntry
            {
                EventDateFA = "1405/02/03", OperationType = BasketTransactionImportWizard.OtherOperation,
                Description = "مجوز اپراتور"
            };
            BasketLedgerService.SaveEntry(draft);
            bool importRejected = false;
            try { BasketLedgerService.AnalyzeBatch(new[] { BasketTransactionImportWizard.BuildPreview(
                BasketSource(), "permission.csv", "", 1, numberFormat: BasketTransactionImportWizard.NumberFormatLocalized) }); }
            catch (UnauthorizedAccessException) { importRejected = true; }
            Assert(importRejected, "An operator without import permission analyzed a file import.");

            UserSecurityService.ActivateSession(new AuthenticatedUserSession
            {
                UserId = "basket-ledger-smoke-viewer", Username = "viewer", DisplayName = "مشاهده‌گر آزمون", Role = "viewer", IsTestSession = true
            });
            Assert(UserSecurityService.HasPermission(AppPermission.ViewBasketLedger) &&
                !UserSecurityService.HasPermission(AppPermission.EditBasketLedger), "View-only basket permissions were not enforced.");
            bool editRejected = false;
            try { BasketLedgerService.SaveEntry(new BasketLedgerEntry { Description = "بدون دسترسی" }); }
            catch (UnauthorizedAccessException) { editRejected = true; }
            Assert(editRejected, "A view-only user edited the basket ledger.");
            Assert(BasketLedgerService.LoadRows().Count >= 4, "View-only users could not read the basket ledger.");

            UserSecurityService.ActivateSession(new AuthenticatedUserSession
            {
                UserId = "basket-ledger-smoke-admin", Username = "basket-smoke", DisplayName = "آزمون دفتر سبد", Role = "administrator", IsTestSession = true
            });
        }

        private static DataTable BasketSource(bool identicalRows = false)
        {
            var source = new DataTable { Locale = CultureInfo.InvariantCulture };
            foreach (string header in new[]
            {
                "Date", "Type", "Account Code", "Account Name", "Basket", "Qty", "Quantity Unit", "Amount", "Currency", "External Id", "Notes", "Balance"
            }) source.Columns.Add(header);
            object[] row = { "1405/02/03", BasketTransactionImportWizard.ReturnOperation, "BASKET-KEEP", "طرف حساب حفظ مهاجرت",
                "Smoke Basket", "3", "سبد", "125.50", "تومان", "BASKET-EXT-001", "صورت‌حساب سبد", "4500" };
            source.Rows.Add(row);
            if (identicalRows) source.Rows.Add((object[])row.Clone());
            return source;
        }

        private static void VerifyV16Rollback()
        {
            RollBackToV15();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"CREATE TRIGGER FailBasketLedgerV16
BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=16
BEGIN SELECT RAISE(ABORT,'synthetic basket ledger rollback'); END";
                command.ExecuteNonQuery();
            }
            bool failed = false;
            try { BasketLedgerUpgrade.Migrate(); }
            catch (Exception) { failed = true; }
            Assert(failed, "Injected v16 migration failure unexpectedly succeeded.");
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 15,
                    "Failed v16 migration advanced the schema version.");
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='BasketTransactions'";
                Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0,
                    "Failed v16 migration left a partial basket-ledger table.");
                command.CommandText = "SELECT COUNT(*) FROM LocalUsers WHERE Username='majideisapour'";
                Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1,
                    "Failed v16 migration changed an existing local user table.");
                command.CommandText = "DROP TRIGGER FailBasketLedgerV16";
                command.ExecuteNonQuery();
            }
            BasketLedgerUpgrade.Migrate();
            BasketLedgerUpgrade.Migrate();
            Assert(SchemaVersion() == 16, "v16 migration could not recover after rollback or was not idempotent.");
            MiscellaneousPurchaseUpgrade.Migrate();
            EmployeeDirectoryUpgrade.Migrate();
            SalesProductReportUpgrade.Migrate();
            BusinessOperationsUpgrade.Migrate();
            OperationalRegisterUpgrade.Migrate();
            MiscellaneousPurchaseEvidenceUpgrade.Migrate();
            SalesInvoiceNetAmountUpgrade.Migrate();
            WeighbridgeInvoiceLinkUpgrade.Migrate();
            ContactBookUpgrade.Migrate();
            VehicleDriverHistoryUpgrade.Migrate();
            InvoiceLineEventDateUpgrade.Migrate();
            Assert(SchemaVersion() == Database.CurrentSchemaVersion, "The v17-v27 migrations could not recover after the v16 rollback test.");
        }

        private static void RollBackToV15()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"DROP TRIGGER IF EXISTS TR_MiscPurchaseBankAllocations_InsertGuard;
DROP TRIGGER IF EXISTS TR_MiscPurchaseBankAllocations_RelinkGuard;
DROP TRIGGER IF EXISTS TR_BankTransactions_AllocatedIdentityGuard;
DROP TRIGGER IF EXISTS TR_BankTransactionAllocations_InsertGuard;
DROP TRIGGER IF EXISTS TR_BankTransactionAllocations_RelinkGuard;
DROP TRIGGER IF EXISTS TR_Invoices_SaleAllocationGuard;
DROP INDEX IF EXISTS IX_Invoices_SalesBalance_Date;
DROP INDEX IF EXISTS IX_Payments_SalesBalance;
DROP INDEX IF EXISTS IX_BankTransactions_SalesBalance;
DROP INDEX IF EXISTS UX_InvoiceLines_LineUid;
DROP TABLE IF EXISTS InvoiceWeighbridgeSources;
DROP TABLE IF EXISTS MiscellaneousPurchaseLines;
DROP TABLE IF EXISTS EmployeeLedgerPayments;
DROP TABLE IF EXISTS EmployeeWorkEntries;
DROP TABLE IF EXISTS EmployeeWorkGroups;
DROP TABLE IF EXISTS EmployeeWorkEvents;
DROP TABLE IF EXISTS EmployeeEvents;
DROP TABLE IF EXISTS EmployeeSequence;
DROP TABLE IF EXISTS Employees;
DROP TABLE IF EXISTS MiscPurchaseBankAllocations;
DROP TABLE IF EXISTS MiscellaneousPurchasePayments;
DROP TABLE IF EXISTS MiscellaneousPurchaseDocuments;
DROP TABLE IF EXISTS BasketTransactions;
DROP TABLE IF EXISTS RegisterColumnAliases;
DROP TABLE IF EXISTS RegisterColumns;
DROP INDEX IF EXISTS IX_ContactDirectory_Name;
DROP INDEX IF EXISTS IX_ContactDirectory_Phone;
DROP TABLE IF EXISTS ContactDirectory;
DROP TABLE IF EXISTS VehicleDriverHistory;
DROP TABLE IF EXISTS VehicleDrivers;
DELETE FROM SchemaMigrations WHERE Version>=16";
                command.ExecuteNonQuery();
            }
            DropColumnIfExists("Customers", "Email");
            DropColumnIfExists("InvoiceLines", "LineUid");
            DropColumnIfExists("Invoices", "InvoiceAmountSnapshotExact");
            DropColumnIfExists("Invoices", "ManualNetAmountExact");
            DropColumnIfExists("Invoices", "InvoiceKind");
            Assert(SchemaVersion() == 15, "Test fixture could not reproduce a pre-basket v15 database.");
        }

        private static void SeedCatalogBasket()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO Baskets(Name,TareExact,ColorHex,IsActive) VALUES('Smoke Basket','0.5','#D8E1E8',1)";
                command.ExecuteNonQuery();
            }
        }

        private static void AddCustomer(string code, string name)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO Customers(Code,Name,Phone,PartyRole) VALUES(@code,@name,'','هر دو')";
                command.Parameters.AddWithValue("@code", code);
                command.Parameters.AddWithValue("@name", name);
                command.ExecuteNonQuery();
            }
        }

        private static void DropColumnIfExists(string table, string column)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA table_info(" + table + ")";
                bool exists = false;
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        exists |= string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture), column, StringComparison.OrdinalIgnoreCase);
                if (!exists) return;
                command.CommandText = "ALTER TABLE " + table + " DROP COLUMN " + column;
                command.ExecuteNonQuery();
            }
        }

        private static int SchemaVersion()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        private static decimal InvoiceLineAmount(string invoiceUid)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT AmountExact FROM InvoiceLines WHERE InvoiceUid=@uid ORDER BY SortOrder LIMIT 1";
                command.Parameters.AddWithValue("@uid", invoiceUid);
                object value = command.ExecuteScalar();
                return value == null || value == DBNull.Value ? 0m : decimal.Parse(Convert.ToString(value, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            }
        }

        private static decimal BankTransactionAmount(string id)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT AmountExact FROM BankTransactions WHERE TransactionId=@id";
                command.Parameters.AddWithValue("@id", id);
                object value = command.ExecuteScalar();
                return value == null || value == DBNull.Value ? 0m : decimal.Parse(Convert.ToString(value, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            }
        }

        private static int BasketBackupCount() => Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeBasketLedger-v16-*.db").Length;

        private static BasketLedgerEntry Clone(BasketLedgerEntry value) => new BasketLedgerEntry
        {
            TransactionId=value.TransactionId,EventDateFA=value.EventDateFA,EventTime=value.EventTime,OperationType=value.OperationType,
            AccountCode=value.AccountCode,AccountNameSnapshot=value.AccountNameSnapshot,BasketId=value.BasketId,BasketNameSnapshot=value.BasketNameSnapshot,
            QuantityExact=value.QuantityExact,QuantityUnit=value.QuantityUnit,AmountExact=value.AmountExact,UnitPriceExact=value.UnitPriceExact,
            DepositExact=value.DepositExact,PurchaseExact=value.PurchaseExact,SourceBalanceExact=value.SourceBalanceExact,Currency=value.Currency,
            Reference=value.Reference,Description=value.Description,ExtraFieldsJson=value.ExtraFieldsJson,RawSourceJson=value.RawSourceJson,
            ImportWarnings=value.ImportWarnings,SourceFileName=value.SourceFileName,SourceSheet=value.SourceSheet,SourceRowNumber=value.SourceRowNumber,
            SourceRecordNumber=value.SourceRecordNumber,ExternalTransactionId=value.ExternalTransactionId,SourceKey=value.SourceKey,
            PayloadHash=value.PayloadHash,CreatedAt=value.CreatedAt,UpdatedAt=value.UpdatedAt
        };
    }
}

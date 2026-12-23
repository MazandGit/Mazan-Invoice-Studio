using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class BankTransactionImportSmoke
    {
        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            string testDirectory = Path.Combine(Path.GetTempPath(), "Mazan-Bank-Import-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDirectory);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", testDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                Database.Initialize();
                Assert(SchemaVersion() == Database.CurrentSchemaVersion, "The isolated import smoke database did not reach the current schema.");

                AddCustomer("BANK-MIGRATION-SMOKE", "حساب حفظ مهاجرت");
                AddCustomer("BANK-IMPORT-SMOKE", "حساب واردسازی");
                AddCustomer("UNKNOWN-PARTY", "حساب واردشده ناقص");
                var manual = new BankTransaction
                {
                    CustomerCode = "BANK-MIGRATION-SMOKE",
                    CustomerName = "حساب حفظ مهاجرت",
                    TransactionDate = DateTime.Today,
                    Direction = "debit",
                    Amount = 50.25m,
                    Currency = "تومان",
                    Bank = "بانک مهاجرت",
                    Reference = "V14-KEEP",
                    ConfirmationState = "confirmed"
                };
                BankTransactionLedgerService.Save(manual);
                var migrationInvoice = new Invoice
                {
                    InvoiceNumber = "BANK-IMPORT-MIGRATION-SMOKE",
                    CustomerCode = manual.CustomerCode,
                    CustomerName = manual.CustomerName,
                    Status = "پیش‌نویس",
                    Options = new InvoiceOptions { Kind = "purchase", Currency = "تومان" }
                };
                migrationInvoice.Lines.Add(new InvoiceLine { ProductName = "تراکنش مهاجرت", GrossWeight = 1m, Price = 1m });
                Database.SaveInvoice(migrationInvoice);
                var incompleteInvoice = new Invoice
                {
                    InvoiceNumber = "BANK-IMPORT-INCOMPLETE-SMOKE",
                    CustomerCode = "UNKNOWN-PARTY",
                    CustomerName = "حساب واردشده ناقص",
                    Status = "پیش‌نویس",
                    Options = new InvoiceOptions { Kind = "purchase", Currency = "تومان" }
                };
                incompleteInvoice.Lines.Add(new InvoiceLine { ProductName = "تراکنش ناقص", GrossWeight = 1m, Price = 1m });
                Database.SaveInvoice(incompleteInvoice);
                BankTransactionLedgerService.Allocate(manual.TransactionId, migrationInvoice.Uid, 10.25m);
                VerifyV15RollbackAndIdempotence(testDirectory, manual.TransactionId, migrationInvoice.Uid);

                BankTransaction preserved = BankTransactionLedgerService.LoadAll().Single(row => row.TransactionId == manual.TransactionId);
                Assert(preserved.Amount == 50.25m && preserved.AmountExact == "50.25" && preserved.CustomerCode == "BANK-MIGRATION-SMOKE",
                    "The v15 table rebuild did not preserve an existing manual bank transaction.");

                DataTable source = CreateStatement();
                var plan = BankTransactionImportWizard.BuildPreview(source, "statement-smoke.xlsx", "گردش حساب", 1, "تومان");
                BankTransactionImportService.Analyze(plan);
                Assert(plan.Rows.Count == 2, "The statement importer dropped a physical row.");
                Assert(!plan.Rows[0].Transaction.IsIncomplete, "A known and registered statement row was incorrectly marked incomplete.");
                Assert(plan.Rows[1].Transaction.IsIncomplete, "A row with unknown data was not marked incomplete.");
                StringAssertContains(plan.Rows[0].Transaction.Description, "Fee: 10");
                StringAssertContains(plan.Rows[0].Transaction.Description, "Check Match Status: matched");

                BankTransactionImportResult saved = BankTransactionImportService.SaveImportedRows(plan);
                Assert(saved.InsertedRows == 2 && saved.IncompleteRows == 1 && File.Exists(saved.BackupPath),
                    "The import batch did not safely save complete and incomplete rows with one backup.");
                Assert(BankTransactionLedgerService.LoadAll().Count == 3, "The imported rows did not appear alongside the manual ledger row.");

                BankTransaction complete = BankTransactionLedgerService.LoadAll()
                    .Single(row => row.ExternalTransactionId == "EXT-001");
                BankTransaction incomplete = BankTransactionLedgerService.LoadAll()
                    .Single(row => row.ExternalTransactionId == "EXT-002");
                Assert(!complete.IsIncomplete && complete.CanAllocate && complete.SourceBalanceExact == "1000",
                    "The complete row lost its source balance or allocation eligibility.");
                Assert(incomplete.IsIncomplete && incomplete.TransactionDate == null && incomplete.Amount == 0m &&
                    incomplete.Direction == "" && incomplete.ConfirmationState == "" && incomplete.ConfirmationLabel == "نامشخص",
                    "Unknown imported values were filled in or conflated with confirmation state.");
                StringAssertContains(incomplete.CompletionLabel, "ناقص");
                Assert(BankTransactionLedgerService.LoadEligible("BANK-IMPORT-SMOKE", "تومان", "purchase", "")
                    .Select(row => row.TransactionId).SequenceEqual(new[] { complete.TransactionId }),
                    "An incomplete row was offered for invoice allocation.");
                Assert(BankTransactionLedgerService.LoadEligible("UNKNOWN-PARTY", "تومان", "purchase", incompleteInvoice.Uid)
                    .All(row => row.TransactionId != incomplete.TransactionId),
                    "An incomplete imported row was offered to its matching registered party.");
                bool databaseGuardRejectedIncompleteAllocation = false;
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"INSERT INTO BankTransactionAllocations
(TransactionId,InvoiceUid,Amount,AmountExact,IsLinked,CreatedAt,UpdatedAt)
VALUES(@transaction,@invoice,1,'1',1,@now,@now)";
                    command.Parameters.AddWithValue("@transaction", incomplete.TransactionId);
                    command.Parameters.AddWithValue("@invoice", incompleteInvoice.Uid);
                    command.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    try { command.ExecuteNonQuery(); }
                    catch (SQLiteException) { databaseGuardRejectedIncompleteAllocation = true; }
                }
                Assert(databaseGuardRejectedIncompleteAllocation,
                    "The v15 database guard accepted a direct allocation of an incomplete imported row.");
                bool manualEditRejected = false;
                try { BankTransactionLedgerService.Save(complete); }
                catch (InvalidOperationException) { manualEditRejected = true; }
                Assert(manualEditRejected, "The manual editor was allowed to strip imported-source metadata.");

                BankTransactionImportResult repeated = BankTransactionImportService.SaveImportedRows(plan);
                Assert(repeated.InsertedRows == 0 && repeated.AlreadyImportedRows == 2 && string.IsNullOrEmpty(repeated.BackupPath),
                    "Reimporting an identical statement created duplicate rows or an unnecessary backup.");

                DataTable changedSource = CreateStatement();
                changedSource.Rows[0]["Deposit"] = "126";
                var changedPlan = BankTransactionImportWizard.BuildPreview(changedSource, "statement-smoke.xlsx", "گردش حساب", 1, "تومان");
                BankTransactionImportService.Analyze(changedPlan);
                Assert(changedPlan.Rows[0].HasConflict, "Changed source content under the same transaction ID was not flagged as a conflict.");
                BankTransactionImportResult conflict = BankTransactionImportService.SaveImportedRows(changedPlan);
                Assert(conflict.InsertedRows == 0 && conflict.ConflictingRows == 1,
                    "A source-ID conflict overwrote or duplicated the existing bank row.");
                Assert(BankTransactionLedgerService.LoadAll().Single(row => row.ExternalTransactionId == "EXT-001").Amount == 125m,
                    "A changed statement silently replaced the originally imported amount.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM Payments";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0,
                        "A bank statement import created invoice-owned payment records.");
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                try { if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, true); }
                catch { }
            }
        }

        private static void VerifyV15RollbackAndIdempotence(string root, string manualTransactionId, string invoiceUid)
        {
            string sourceBackup = DatabaseBackupService.CreateBackup();
            string fixture = Path.Combine(root, "v14-bank-import-migration");
            Directory.CreateDirectory(fixture);
            File.Copy(sourceBackup, Path.Combine(fixture, "invoices.db"));
            string original = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", fixture);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"PRAGMA foreign_keys=OFF;
DROP INDEX UX_BankTransactions_SourceKey;
DROP TRIGGER TR_BankTransactions_AllocatedIdentityGuard;
DROP TRIGGER IF EXISTS TR_MiscPurchaseBankAllocations_InsertGuard;
DROP TRIGGER IF EXISTS TR_MiscPurchaseBankAllocations_RelinkGuard;
CREATE TABLE BankTransactionsV14(
    TransactionId TEXT PRIMARY KEY NOT NULL,
    CustomerCode TEXT NOT NULL,
    CustomerName TEXT NOT NULL DEFAULT '',
    TransactionDate TEXT NOT NULL,
    Direction TEXT NOT NULL CHECK(Direction IN ('credit','debit')),
    Amount REAL NOT NULL,
    AmountExact TEXT NOT NULL,
    Currency TEXT NOT NULL CHECK(Currency IN ('تومان','ریال')),
    Bank TEXT NOT NULL DEFAULT '',
    Reference TEXT NOT NULL DEFAULT '',
    Description TEXT NOT NULL DEFAULT '',
    ConfirmationState TEXT NOT NULL DEFAULT 'pending' CHECK(ConfirmationState IN ('pending','confirmed')),
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    CHECK(length(trim(CustomerCode))>0), CHECK(Amount>0)
);
INSERT INTO BankTransactionsV14(TransactionId,CustomerCode,CustomerName,TransactionDate,Direction,Amount,AmountExact,Currency,Bank,Reference,Description,ConfirmationState,CreatedAt,UpdatedAt)
SELECT TransactionId,CustomerCode,CustomerName,TransactionDate,Direction,Amount,AmountExact,Currency,Bank,Reference,Description,ConfirmationState,CreatedAt,UpdatedAt FROM BankTransactions;
DROP TRIGGER TR_BankTransactionAllocations_InsertGuard;
DROP TRIGGER TR_BankTransactionAllocations_RelinkGuard;
DROP TABLE BankTransactions;
ALTER TABLE BankTransactionsV14 RENAME TO BankTransactions;
CREATE INDEX IX_BankTransactions_CustomerDate ON BankTransactions(CustomerCode,TransactionDate);
CREATE INDEX IX_BankTransactions_CurrencyDirection ON BankTransactions(Currency,Direction,ConfirmationState);
CREATE TRIGGER TR_BankTransactionAllocations_InsertGuard
BEFORE INSERT ON BankTransactionAllocations WHEN NEW.IsLinked=1
BEGIN
    SELECT CASE WHEN NOT EXISTS(
        SELECT 1 FROM BankTransactions t JOIN Invoices i ON i.Uid=NEW.InvoiceUid
        WHERE t.TransactionId=NEW.TransactionId AND i.Status='پیش‌نویس' AND t.CustomerCode=i.CustomerCode
    ) THEN RAISE(ABORT,'bank allocation requires a draft invoice with the same customer code') END;
END;
CREATE TRIGGER TR_BankTransactionAllocations_RelinkGuard
BEFORE UPDATE OF IsLinked,TransactionId,InvoiceUid ON BankTransactionAllocations WHEN NEW.IsLinked=1 AND (OLD.IsLinked=0 OR NEW.TransactionId<>OLD.TransactionId OR NEW.InvoiceUid<>OLD.InvoiceUid)
BEGIN
    SELECT CASE WHEN NOT EXISTS(
        SELECT 1 FROM BankTransactions t JOIN Invoices i ON i.Uid=NEW.InvoiceUid
        WHERE t.TransactionId=NEW.TransactionId AND i.Status='پیش‌نویس' AND t.CustomerCode=i.CustomerCode
    ) THEN RAISE(ABORT,'bank allocation requires a draft invoice with the same customer code') END;
END;
CREATE TRIGGER TR_BankTransactions_AllocatedIdentityGuard
BEFORE UPDATE OF CustomerCode,CustomerName,TransactionDate,Direction,Amount,AmountExact,Currency ON BankTransactions
WHEN EXISTS(SELECT 1 FROM BankTransactionAllocations a WHERE a.TransactionId=OLD.TransactionId)
BEGIN SELECT RAISE(ABORT,'allocated bank transaction identity is immutable'); END;
DROP TABLE IF EXISTS RegisterColumnAliases;
DROP TABLE IF EXISTS RegisterColumns;
DELETE FROM SchemaMigrations WHERE Version>=15;
CREATE TRIGGER FailBankImportV15 BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=15
BEGIN SELECT RAISE(ABORT,'synthetic bank import migration rollback'); END;
PRAGMA foreign_keys=ON;";
                    command.ExecuteNonQuery();
                }

                bool rolledBack = false;
                try { BankTransactionImportUpgrade.Migrate(); }
                catch (Exception) { rolledBack = true; }
                Assert(rolledBack && SchemaVersion() == 14,
                    "A failed v15 import migration advanced the schema or committed partial DDL.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT AmountExact FROM BankTransactions WHERE TransactionId=@id";
                    command.Parameters.AddWithValue("@id", manualTransactionId);
                    Assert(Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture) == "50.25",
                        "The v15 rollback changed an existing transaction amount.");
                    command.Parameters.Clear();
                    command.CommandText = "PRAGMA foreign_key_check";
                    using (var reader = command.ExecuteReader())
                        Assert(!reader.Read(), "The failed v15 migration left a broken bank allocation foreign key.");
                    command.CommandText = "DROP TRIGGER FailBankImportV15";
                    command.ExecuteNonQuery();
                }

                BankTransactionImportUpgrade.Migrate();
                BankTransactionImportUpgrade.Migrate();
                Assert(SchemaVersion() == 15, "The v15 bank import migration did not recover and remain idempotent.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT AmountExact,CustomerCode,SourceFileName FROM BankTransactions WHERE TransactionId=@id";
                    command.Parameters.AddWithValue("@id", manualTransactionId);
                    using (var reader = command.ExecuteReader())
                    {
                        Assert(reader.Read() && reader.GetString(0) == "50.25" && reader.GetString(1) == "BANK-MIGRATION-SMOKE" &&
                            (reader.IsDBNull(2) || reader.GetString(2) == ""),
                            "The recovered v15 migration did not preserve the existing bank transaction.");
                    }
                    command.Parameters.Clear();
                    command.CommandText = "SELECT TransactionId,AmountExact,IsLinked FROM BankTransactionAllocations WHERE InvoiceUid=@uid";
                    command.Parameters.AddWithValue("@uid", invoiceUid);
                    using (var reader = command.ExecuteReader())
                    {
                        Assert(reader.Read() && reader.GetString(0) == manualTransactionId && reader.GetString(1) == "10.25" && reader.GetInt32(2) == 1,
                            "The v15 rebuild changed or detached an existing bank allocation.");
                        Assert(!reader.Read(), "The v15 migration duplicated an existing bank allocation.");
                    }
                }
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "PRAGMA foreign_key_check";
                    using (var reader = command.ExecuteReader())
                        Assert(!reader.Read(), "The v15 rebuild left a broken bank allocation foreign key.");
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", original);
                try { if (Directory.Exists(fixture)) Directory.Delete(fixture, true); }
                catch { }
            }
        }

        private static DataTable CreateStatement()
        {
            var source = new DataTable();
            foreach (string header in new[]
            {
                "Confirmation State", "Row", "Bank", "Date", "Time", "Operation", "Account Code", "Account Name",
                "Group", "Subgroup", "Deposit", "Withdrawal", "Balance", "Reference", "External Id", "Description",
                "Check Match Status", "Fee"
            }) source.Columns.Add(header);
            source.Rows.Add("confirmed", "1", "Smoke Bank", "2026-03-21", "08:30", "Transfer", "BANK-IMPORT-SMOKE",
                "حساب واردسازی", "Group A", "Subgroup A", "", "125", "1000", "REF-001", "EXT-001", "شرح کامل", "matched", "10");
            source.Rows.Add("", "2", "Smoke Bank", "تاریخ خراب", "", "", "UNKNOWN-PARTY", "", "", "", "عدد خراب", "",
                "", "REF-002", "EXT-002", "شرح ناقص", "", "");
            return source;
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

        private static int SchemaVersion()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        private static void StringAssertContains(string value, string expected)
        {
            if ((value ?? "").IndexOf(expected, StringComparison.Ordinal) < 0)
                throw new InvalidOperationException("Expected source text was not retained: " + expected);
        }
    }
}

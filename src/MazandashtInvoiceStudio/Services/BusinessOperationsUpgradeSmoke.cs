using System;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    internal static class BusinessOperationsUpgradeSmoke
    {
        private const string InvoiceUid = "v20-invoice-001";
        private const string MiscDocumentUid = "v20-misc-001";

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string root = Path.Combine(Path.GetTempPath(), "Mazan-Business-Operations-v20-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string backupFailureDirectory = Path.Combine(root, "backup-failure");
                UseDirectory(backupFailureDirectory);
                CreateVersion19Fixture();
                File.WriteAllText(DatabaseBackupService.BackupDirectory, "block synthetic backup creation");
                bool backupBlocked = false;
                try { BusinessOperationsUpgrade.Migrate(); }
                catch (InvalidOperationException) { backupBlocked = true; }
                Assert(backupBlocked, "The v20 migration proceeded without its required backup.");
                AssertVersion19Unchanged("The v20 migration changed the v19 fixture despite backup failure.");

                string rollbackDirectory = Path.Combine(root, "rollback");
                UseDirectory(rollbackDirectory);
                CreateVersion19Fixture();
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"CREATE TRIGGER FailBusinessOperationsV20
BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=20
BEGIN SELECT RAISE(ABORT,'synthetic business-operations migration rollback'); END";
                    command.ExecuteNonQuery();
                }
                bool rolledBack = false;
                try { BusinessOperationsUpgrade.Migrate(); }
                catch (Exception) { rolledBack = true; }
                if (!rolledBack)
                    throw new InvalidOperationException("The synthetic v20 rollback fixture unexpectedly succeeded.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "DROP TRIGGER FailBusinessOperationsV20";
                    command.ExecuteNonQuery();
                }
                AssertVersion19Unchanged("The failed v20 migration left schema objects, generated IDs or a version marker behind.");

                string successDirectory = Path.Combine(root, "success");
                UseDirectory(successDirectory);
                CreateVersion19Fixture();
                BusinessOperationsUpgrade.Migrate();
                AssertMigratedData();
                string[] backups = Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeBusinessOperations-v20-*.db");
                if (backups.Length != 1 || new FileInfo(backups[0]).Length == 0)
                    throw new InvalidOperationException("The v20 migration did not create exactly one usable backup.");
                BusinessOperationsUpgrade.Migrate();
                AssertMigratedData();
                if (Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeBusinessOperations-v20-*.db").Length != 1)
                    throw new InvalidOperationException("An idempotent v20 migration created an extra backup.");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                try { if (Directory.Exists(root)) Directory.Delete(root, true); }
                catch { }
            }
        }

        private static void UseDirectory(string path)
        {
            Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", path);
            Directory.CreateDirectory(Database.DataDirectory);
        }

        private static void CreateVersion19Fixture()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"CREATE TABLE SchemaMigrations(Version INTEGER PRIMARY KEY,AppliedAt TEXT NOT NULL,Description TEXT NOT NULL);
INSERT INTO SchemaMigrations VALUES(19,'2026-01-01T00:00:00Z','synthetic v19 business-operations fixture');
CREATE TABLE Invoices(Uid TEXT PRIMARY KEY);
INSERT INTO Invoices(Uid) VALUES('v20-invoice-001');
CREATE TABLE InvoiceLines(Id INTEGER PRIMARY KEY,InvoiceUid TEXT NOT NULL REFERENCES Invoices(Uid),ProductName TEXT NOT NULL);
INSERT INTO InvoiceLines(Id,InvoiceUid,ProductName) VALUES(1,'v20-invoice-001','قلم حفظ‌شده');
CREATE TABLE WeighbridgeRows(
    RecordID TEXT PRIMARY KEY,InvoiceUid TEXT REFERENCES Invoices(Uid),ProductDisplay TEXT NOT NULL,
    GrossWeightExact TEXT NOT NULL,PayloadHash TEXT NOT NULL,UpdatedAt TEXT NOT NULL);
INSERT INTO WeighbridgeRows(RecordID,InvoiceUid,ProductDisplay,GrossWeightExact,PayloadHash,UpdatedAt)
VALUES('WB-V20-001','v20-invoice-001','محصول باسکول','7.25','payload-v20','2026-01-01T00:00:00Z');
CREATE TABLE MiscellaneousPurchaseDocuments(
    Uid TEXT PRIMARY KEY,Description TEXT NOT NULL,Total REAL NOT NULL,TotalExact TEXT NOT NULL,CreatedAt TEXT NOT NULL,UpdatedAt TEXT NOT NULL);
INSERT INTO MiscellaneousPurchaseDocuments(Uid,Description,Total,TotalExact,CreatedAt,UpdatedAt)
VALUES('v20-misc-001','هزینهٔ تاریخی',123.45,'123.45','2026-01-01T00:00:00Z','2026-01-01T00:00:00Z');
CREATE TABLE Employees(Id INTEGER PRIMARY KEY,EmployeeCode TEXT NOT NULL,FirstName TEXT NOT NULL,LastName TEXT NOT NULL,IsActive INTEGER NOT NULL);
INSERT INTO Employees(Id,EmployeeCode,FirstName,LastName,IsActive) VALUES(1,'EMP-000001','سرپرست','آزمون',1);";
                command.ExecuteNonQuery();
            }
        }

        private static void AssertVersion19Unchanged(string failure)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 19, failure);

                command.CommandText = "PRAGMA table_info(InvoiceLines)";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture), "LineUid", StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException(failure);

                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('InvoiceWeighbridgeSources','MiscellaneousPurchaseLines','EmployeeWorkGroups','EmployeeWorkEntries','EmployeeLedgerPayments','EmployeeWorkEvents')";
                Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0, failure);
                command.CommandText = "SELECT ProductName FROM InvoiceLines WHERE Id=1";
                Assert(Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture) == "قلم حفظ‌شده", failure);
                command.CommandText = "SELECT TotalExact FROM MiscellaneousPurchaseDocuments WHERE Uid=@uid";
                command.Parameters.AddWithValue("@uid", MiscDocumentUid);
                Assert(Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture) == "123.45", failure);
            }
        }

        private static void AssertMigratedData()
        {
            Assert(BusinessOperationsUpgrade.Version == 20 && OperationalRegisterUpgrade.Version == 21 &&
                SalesInvoiceNetAmountUpgrade.Version == 23 && WeighbridgeInvoiceLinkUpgrade.Version == 24 &&
                Database.CurrentSchemaVersion == InvoiceLineEventDateUpgrade.Version,
                "The application schema-version chain does not retain v20/v21/v23/v24/v25/v26 and the current v27 invoice-line event-date snapshot upgrade.");
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == BusinessOperationsUpgrade.Version,
                    "The synthetic v19 fixture did not advance to schema v20.");

                command.CommandText = "SELECT LineUid,ProductName FROM InvoiceLines WHERE Id=1";
                using (var reader = command.ExecuteReader())
                    Assert(reader.Read() && !string.IsNullOrWhiteSpace(reader.GetString(0)) && reader.GetString(1) == "قلم حفظ‌شده" && !reader.Read(),
                        "The v20 migration did not assign a stable invoice-line ID while preserving the original line.");

                command.CommandText = @"SELECT s.InvoiceUid,s.RecordID,s.SortOrder,s.ProductDisplaySnapshot,s.GrossWeightExact,s.PayloadHash
FROM InvoiceWeighbridgeSources s";
                using (var reader = command.ExecuteReader())
                    Assert(reader.Read() && reader.GetString(0) == InvoiceUid && reader.GetString(1) == "WB-V20-001" &&
                        reader.GetInt32(2) == 0 && reader.GetString(3) == "محصول باسکول" && reader.GetString(4) == "7.25" &&
                        reader.GetString(5) == "payload-v20" && !reader.Read(),
                        "The v20 migration did not preserve the exact existing invoice-to-weighbridge source link.");

                command.CommandText = "SELECT DocumentUid,SortOrder,Category,Description,AmountExact FROM MiscellaneousPurchaseLines";
                using (var reader = command.ExecuteReader())
                    Assert(reader.Read() && reader.GetString(0) == MiscDocumentUid && reader.GetInt32(1) == 0 &&
                        reader.GetString(2) == "عمومی" && reader.GetString(3) == "هزینهٔ تاریخی" && reader.GetString(4) == "123.45" && !reader.Read(),
                        "The v20 migration did not preserve the existing miscellaneous-purchase total as one historical line.");

                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('InvoiceWeighbridgeSources','MiscellaneousPurchaseLines','EmployeeWorkGroups','EmployeeWorkEntries','EmployeeLedgerPayments','EmployeeWorkEvents')";
                Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 6,
                    "One or more v20 operational ledger tables are missing.");
                command.CommandText = "PRAGMA foreign_key_check";
                using (var reader = command.ExecuteReader())
                    Assert(!reader.Read(), "The v20 migration introduced a foreign-key violation.");
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}

using System;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    internal static class WeighbridgeMigrationSmoke
    {
        private const string FakeInvoiceUid = "WB-MIGRATION-SMOKE-001";
        private const string FakeRecordId = "WB-MIGRATION-SMOKE-ROW";

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string root = Path.Combine(Path.GetTempPath(), "Mazan-Weighbridge-Migration-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                string rollbackDirectory = Path.Combine(root, "rollback-v11");
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", rollbackDirectory);
                CreateVersion10Fixture();
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"CREATE TRIGGER FailWeighbridgeMigration
BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=11
BEGIN SELECT RAISE(ABORT,'synthetic weighbridge rollback fixture'); END";
                    command.ExecuteNonQuery();
                }

                bool rolledBack = false;
                try { WeighbridgeUpgrade.Migrate(); }
                catch (Exception) { rolledBack = true; }
                if (!rolledBack) throw new InvalidOperationException("Synthetic v11 rollback fixture unexpectedly succeeded.");
                AssertUnchangedV10("DDL or schema version survived the failed synthetic weighbridge migration.");

                string backupFailureDirectory = Path.Combine(root, "backup-failure");
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", backupFailureDirectory);
                CreateVersion10Fixture();
                File.WriteAllText(Path.Combine(backupFailureDirectory, "Backups"), "block synthetic backup creation");
                bool backupBlocked = false;
                try { WeighbridgeUpgrade.Migrate(); }
                catch (InvalidOperationException) { backupBlocked = true; }
                if (!backupBlocked) throw new InvalidOperationException("Synthetic weighbridge migration proceeded without its required backup.");
                AssertUnchangedV10("Synthetic weighbridge migration changed schema despite backup failure.");

                string invoiceRollbackDirectory = Path.Combine(root, "invoice-rollback-v12");
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", invoiceRollbackDirectory);
                CreateVersion11Fixture();
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"CREATE TRIGGER FailWeighbridgeInvoiceMigration
BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=12
BEGIN SELECT RAISE(ABORT,'synthetic weighbridge invoice rollback fixture'); END";
                    command.ExecuteNonQuery();
                }

                bool invoiceMigrationRolledBack = false;
                try { WeighbridgeUpgrade.Migrate(); }
                catch (Exception) { invoiceMigrationRolledBack = true; }
                if (!invoiceMigrationRolledBack)
                    throw new InvalidOperationException("Synthetic v12 invoice-link rollback fixture unexpectedly succeeded.");
                AssertUnchangedV11("The failed synthetic v12 invoice-link migration left DDL, indexes or data changes behind.");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                try { if (Directory.Exists(root)) Directory.Delete(root, true); }
                catch { }
            }
        }

        private static void CreateVersion10Fixture()
        {
            Directory.CreateDirectory(Database.DataDirectory);
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"CREATE TABLE SchemaMigrations(Version INTEGER PRIMARY KEY,AppliedAt TEXT NOT NULL,Description TEXT NOT NULL);
INSERT INTO SchemaMigrations VALUES(10,'2026-01-01T00:00:00Z','synthetic v10 rollback fixture');
CREATE TABLE Invoices(Uid TEXT PRIMARY KEY NOT NULL,Status TEXT NOT NULL DEFAULT 'پیش‌نویس');
CREATE TABLE InvoiceLines(Id INTEGER PRIMARY KEY,InvoiceUid TEXT NOT NULL REFERENCES Invoices(Uid),ProductName TEXT NOT NULL DEFAULT '');
INSERT INTO Invoices(Uid,Status) VALUES('WB-MIGRATION-SMOKE-001','پیش‌نویس');
INSERT INTO InvoiceLines(InvoiceUid,ProductName) VALUES('WB-MIGRATION-SMOKE-001','محصول آزمایشی');";
                command.ExecuteNonQuery();
            }
        }

        private static void CreateVersion11Fixture()
        {
            Directory.CreateDirectory(Database.DataDirectory);
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"CREATE TABLE SchemaMigrations(Version INTEGER PRIMARY KEY,AppliedAt TEXT NOT NULL,Description TEXT NOT NULL);
INSERT INTO SchemaMigrations VALUES(10,'2026-01-01T00:00:00Z','synthetic v10 fixture');
INSERT INTO SchemaMigrations VALUES(11,'2026-01-02T00:00:00Z','synthetic v11 fixture');
CREATE TABLE Invoices(Uid TEXT PRIMARY KEY NOT NULL,Status TEXT NOT NULL DEFAULT 'پیش‌نویس');
CREATE TABLE InvoiceLines(Id INTEGER PRIMARY KEY,InvoiceUid TEXT NOT NULL REFERENCES Invoices(Uid),ProductName TEXT NOT NULL DEFAULT '');
INSERT INTO Invoices(Uid,Status) VALUES('WB-MIGRATION-SMOKE-001','صادرشده');
INSERT INTO InvoiceLines(InvoiceUid,ProductName) VALUES('WB-MIGRATION-SMOKE-001','محصول آزمایشی');
CREATE TABLE WeighbridgeRows(
    RecordID TEXT PRIMARY KEY NOT NULL,
    InvoiceUid TEXT UNIQUE REFERENCES Invoices(Uid) ON DELETE SET NULL,
    WorkflowStatus TEXT NOT NULL DEFAULT 'محاسبه نشده'
);
INSERT INTO WeighbridgeRows(RecordID,InvoiceUid,WorkflowStatus)
VALUES('WB-MIGRATION-SMOKE-ROW','WB-MIGRATION-SMOKE-001','محاسبه نشده');
CREATE TABLE OperationEvents(EventID INTEGER PRIMARY KEY,EventType TEXT NOT NULL DEFAULT 'synthetic');";
                command.ExecuteNonQuery();
            }
        }

        private static void AssertUnchangedV10(string failure)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 10)
                    throw new InvalidOperationException(failure);
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('WeighbridgeRows','OperationEvents')";
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 0)
                    throw new InvalidOperationException(failure);
                command.CommandText = "SELECT COUNT(*) FROM InvoiceLines WHERE InvoiceUid=@uid AND ProductName='محصول آزمایشی'";
                command.Parameters.AddWithValue("@uid", FakeInvoiceUid);
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                    throw new InvalidOperationException(failure);
            }
        }

        private static void AssertUnchangedV11(string failure)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 11)
                    throw new InvalidOperationException(failure);
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name IN ('UX_InvoiceLines_WeighbridgeRecordId','UX_InvoiceLines_WeighbridgeInvoiceUid')";
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 0)
                    throw new InvalidOperationException(failure);
                command.CommandText = "PRAGMA table_info(InvoiceLines)";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture), "WeighbridgeRecordId", StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException(failure);
                command.CommandText = "SELECT WorkflowStatus,InvoiceUid FROM WeighbridgeRows WHERE RecordID=@id";
                command.Parameters.AddWithValue("@id", FakeRecordId);
                using (var reader = command.ExecuteReader())
                    if (!reader.Read() || reader.GetString(0) != "محاسبه نشده" || reader.GetString(1) != FakeInvoiceUid)
                        throw new InvalidOperationException(failure);
            }
        }
    }
}

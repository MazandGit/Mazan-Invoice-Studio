using System;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    internal static class SalesProductReportUpgradeSmoke
    {
        private const string HistoricalProductName = "تامسون درجه یک";
        private const string MigratedCargoName = "مرکبات تاریخی";

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string root = Path.Combine(Path.GetTempPath(), "Mazan-Sales-Report-Migration-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string backupFailureDirectory = Path.Combine(root, "backup-failure");
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", backupFailureDirectory);
                CreateVersion18Fixture();
                File.WriteAllText(Path.Combine(Database.DataDirectory, "Backups"), "block synthetic backup creation");
                bool backupBlocked = false;
                try { SalesProductReportUpgrade.Migrate(); }
                catch (InvalidOperationException) { backupBlocked = true; }
                if (!backupBlocked)
                    throw new InvalidOperationException("The synthetic v19 migration proceeded without its required backup.");
                AssertVersion18Unchanged("The v19 migration changed the v18 fixture despite backup failure.");

                string rollbackDirectory = Path.Combine(root, "rollback");
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", rollbackDirectory);
                CreateVersion18Fixture();
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"CREATE TRIGGER FailSalesProductReportMigration
BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=19
BEGIN SELECT RAISE(ABORT,'synthetic sales-product migration rollback fixture'); END";
                    command.ExecuteNonQuery();
                }
                bool rolledBack = false;
                try { SalesProductReportUpgrade.Migrate(); }
                catch (Exception) { rolledBack = true; }
                if (!rolledBack)
                    throw new InvalidOperationException("The synthetic v19 rollback fixture unexpectedly succeeded.");
                AssertVersion18Unchanged("The failed v19 migration left columns, backfill data or a version marker behind.");

                string successDirectory = Path.Combine(root, "success");
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", successDirectory);
                CreateVersion18Fixture();
                SalesProductReportUpgrade.Migrate();
                SalesProductReportUpgrade.Migrate();
                AssertMigratedData();
                string[] backups = Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeSalesProductReport-v19-*.db");
                if (backups.Length != 1 || new FileInfo(backups[0]).Length == 0)
                    throw new InvalidOperationException("The v19 migration did not create exactly one usable backup or was not idempotent.");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                try { if (Directory.Exists(root)) Directory.Delete(root, true); }
                catch { }
            }
        }

        private static void CreateVersion18Fixture()
        {
            Directory.CreateDirectory(Database.DataDirectory);
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"CREATE TABLE SchemaMigrations(Version INTEGER PRIMARY KEY,AppliedAt TEXT NOT NULL,Description TEXT NOT NULL);
INSERT INTO SchemaMigrations VALUES(18,'2026-01-01T00:00:00Z','synthetic v18 sales-report migration fixture');
CREATE TABLE CargoTypes(Id INTEGER PRIMARY KEY,Name TEXT NOT NULL);
INSERT INTO CargoTypes(Id,Name) VALUES(7,'مرکبات تاریخی');
CREATE TABLE InvoiceLines(
    Id INTEGER PRIMARY KEY,
    ProductName TEXT NOT NULL,
    CargoId INTEGER REFERENCES CargoTypes(Id));
INSERT INTO InvoiceLines(Id,ProductName,CargoId) VALUES(1,'تامسون نمایشی تغییرپذیر',7);
INSERT INTO InvoiceLines(Id,ProductName,CargoId) VALUES(2,'تامسون درجه یک',NULL);";
                command.ExecuteNonQuery();
            }
        }

        private static void AssertVersion18Unchanged(string failure)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 18)
                    throw new InvalidOperationException(failure);
                command.CommandText = "PRAGMA table_info(InvoiceLines)";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                    {
                        string name = Convert.ToString(reader["name"], CultureInfo.InvariantCulture);
                        if (string.Equals(name, "CargoNameSnapshot", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(name, "GradeSnapshot", StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException(failure);
                    }
                command.CommandText = "SELECT ProductName,CargoId FROM InvoiceLines ORDER BY Id";
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read() || reader.GetString(0) != "تامسون نمایشی تغییرپذیر" || reader.GetInt32(1) != 7 ||
                        !reader.Read() || reader.GetString(0) != HistoricalProductName || !reader.IsDBNull(1) || reader.Read())
                        throw new InvalidOperationException(failure);
                }
            }
        }

        private static void AssertMigratedData()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != SalesProductReportUpgrade.Version)
                    throw new InvalidOperationException("The synthetic v18 fixture did not advance to schema v19.");
                command.CommandText = "SELECT Id,ProductName,CargoNameSnapshot,GradeSnapshot FROM InvoiceLines ORDER BY Id";
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read() || reader.GetInt32(0) != 1 || reader.GetString(1) != "تامسون نمایشی تغییرپذیر" ||
                        reader.GetString(2) != MigratedCargoName || reader.GetString(3) != "" ||
                        !reader.Read() || reader.GetInt32(0) != 2 || reader.GetString(1) != HistoricalProductName ||
                        reader.GetString(2) != "" || reader.GetString(3) != "" || reader.Read())
                        throw new InvalidOperationException("The v19 backfill guessed a grade/product type or lost an existing invoice-line value.");
                }
                command.CommandText = "PRAGMA foreign_key_check";
                using (var reader = command.ExecuteReader())
                    if (reader.Read())
                        throw new InvalidOperationException("The v19 migration produced a foreign-key violation.");
            }
        }
    }
}

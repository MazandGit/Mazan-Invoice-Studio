using System;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    internal static class WeighbridgeMigrationSmoke
    {
        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string[] migrationBackups = Directory.GetFiles(DatabaseBackupService.BackupDirectory,
                "BeforeWeighbridgeMigration-v11-*.db");
            if (migrationBackups.Length == 0)
                throw new InvalidOperationException("Weighbridge v11 migration backup is missing.");
            string legacyDatabase = migrationBackups.OrderBy(path => path, StringComparer.Ordinal).Last();
            string root = Path.Combine(Database.DataDirectory, "weighbridge-migration-smoke");
            Directory.CreateDirectory(root);

            try
            {
                string rollbackDirectory = Path.Combine(root, "rollback");
                CopyDatabase(legacyDatabase, rollbackDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", rollbackDirectory);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"CREATE TRIGGER FailWeighbridgeMigration
BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=11
BEGIN SELECT RAISE(ABORT,'weighbridge rollback fixture'); END";
                    command.ExecuteNonQuery();
                }

                bool rolledBack = false;
                try { WeighbridgeUpgrade.Migrate(); }
                catch (Exception) { rolledBack = true; }
                if (!rolledBack) throw new InvalidOperationException("Weighbridge v11 rollback fixture unexpectedly succeeded.");
                AssertUnchangedV10("DDL or schema version survived the failed weighbridge migration.");

                string backupFailureDirectory = Path.Combine(root, "backup-failure");
                CopyDatabase(legacyDatabase, backupFailureDirectory);
                File.WriteAllText(Path.Combine(backupFailureDirectory, "Backups"), "block backup creation");
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", backupFailureDirectory);
                bool backupBlocked = false;
                try { WeighbridgeUpgrade.Migrate(); }
                catch (InvalidOperationException) { backupBlocked = true; }
                if (!backupBlocked) throw new InvalidOperationException("Weighbridge migration proceeded without its required backup.");
                AssertUnchangedV10("Weighbridge migration changed schema despite backup failure.");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
            }
        }

        private static void CopyDatabase(string source, string directory)
        {
            Directory.CreateDirectory(directory);
            File.Copy(source, Path.Combine(directory, "invoices.db"), true);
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
            }
        }
    }
}

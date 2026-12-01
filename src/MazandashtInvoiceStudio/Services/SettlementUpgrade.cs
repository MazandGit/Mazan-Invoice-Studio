using System;
using System.Data;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    internal static class SettlementUpgrade
    {
        internal static void Migrate()
        {
            using (var c = Database.Open())
            using (var q = c.CreateCommand())
            {
                q.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                if (Convert.ToInt32(q.ExecuteScalar(), CultureInfo.InvariantCulture) >= 7) return;
            }
            DatabaseBackupService.CreateBackup(Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeSettlement-v7-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff",CultureInfo.InvariantCulture) + ".db"));
            using (var c = Database.Open())
            using (var tx = c.BeginTransaction(IsolationLevel.Serializable))
            using (var q = c.CreateCommand())
            {
                q.Transaction = tx;
                q.CommandText = "ALTER TABLE Payments ADD COLUMN ConfirmationState TEXT NOT NULL DEFAULT 'legacy' CHECK(ConfirmationState IN ('legacy','pending','confirmed'));";
                q.ExecuteNonQuery();
                q.CommandText = "INSERT INTO SchemaMigrations(Version,AppliedAt,Description) VALUES(7,@date,'Explicit settlement confirmation; legacy balances preserved')";
                q.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("s",CultureInfo.InvariantCulture));
                q.ExecuteNonQuery(); tx.Commit();
            }
        }
    }
}

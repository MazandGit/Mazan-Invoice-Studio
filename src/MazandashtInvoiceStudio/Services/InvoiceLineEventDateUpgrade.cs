using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>v27 snapshots the source weighbridge event date on each linked invoice line.</summary>
    internal static class InvoiceLineEventDateUpgrade
    {
        internal const int Version = 27;

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > Database.CurrentSchemaVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخهٔ جدیدتری است؛ این نسخه اجازهٔ تغییر آن را ندارد.");
            if (version >= Version)
            {
                ValidateObjects();
                return;
            }
            if (version != VehicleDriverHistoryUpgrade.Version)
                throw new InvalidOperationException("برای ثبت تاریخ رویداد در قلم فاکتور، مهاجرت پایگاه داده باید در نسخهٔ ۲۶ باشد.");

            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeInvoiceLineEventDate-v27-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try { DatabaseBackupService.CreateBackup(backupPath); }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای افزودن Snapshot تاریخ رویداد باسکول، تهیهٔ پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
            }

            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                version = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                if (version > Database.CurrentSchemaVersion)
                    throw new InvalidOperationException("پایگاه داده هنگام مهاجرت به نسخهٔ جدیدتری تغییر کرد؛ این نسخه اجازهٔ تغییر آن را ندارد.");
                if (version >= Version)
                {
                    transaction.Commit();
                    ValidateObjects();
                    return;
                }
                if (version != VehicleDriverHistoryUpgrade.Version)
                    throw new InvalidOperationException("ساختار دفتر باسکول برای مهاجرت تاریخ قلم فاکتور آماده نیست.");

                bool hasColumn = false;
                command.CommandText = "PRAGMA table_info(InvoiceLines)";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture),
                            "WeighbridgeEventDateFA", StringComparison.OrdinalIgnoreCase))
                            hasColumn = true;

                if (!hasColumn)
                {
                    command.CommandText = "ALTER TABLE InvoiceLines ADD COLUMN WeighbridgeEventDateFA TEXT";
                    command.ExecuteNonQuery();
                }

                command.CommandText = @"UPDATE InvoiceLines
SET WeighbridgeEventDateFA=(SELECT w.EventDateFA FROM WeighbridgeRows w
                            WHERE w.RecordID=InvoiceLines.WeighbridgeRecordId)
WHERE COALESCE(WeighbridgeEventDateFA,'')=''
  AND COALESCE(WeighbridgeRecordId,'')<>''
  AND EXISTS(SELECT 1 FROM WeighbridgeRows w WHERE w.RecordID=InvoiceLines.WeighbridgeRecordId)";
                command.ExecuteNonQuery();

                command.CommandText = @"INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(27,@now,'Snapshot source weighbridge event date on invoice lines')";
                command.Parameters.Clear();
                command.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
                transaction.Commit();
            }
            ValidateObjects();
        }

        private static int ReadVersion()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        private static void ValidateObjects()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA table_info(InvoiceLines)";
                bool hasColumn = false;
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture),
                            "WeighbridgeEventDateFA", StringComparison.OrdinalIgnoreCase))
                            hasColumn = true;
                if (!hasColumn)
                    throw new InvalidOperationException("ستون Snapshot تاریخ رویداد برای قلم فاکتور ایجاد نشده است.");
                command.CommandText = "SELECT COUNT(*) FROM SchemaMigrations WHERE Version=27";
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                    throw new InvalidOperationException("نشانگر مهاجرت تاریخ رویداد قلم فاکتور ثبت نشده است.");
            }
        }
    }
}

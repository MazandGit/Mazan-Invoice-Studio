using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>v19 adds immutable product-type and grade snapshots to invoice lines.</summary>
    internal static class SalesProductReportUpgrade
    {
        internal const int Version = 19;

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > Database.CurrentSchemaVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخهٔ جدیدتری است؛ این نسخه اجازهٔ تغییر آن را ندارد.");
            if (version < 18)
                throw new InvalidOperationException("برای افزودن snapshot گرید فروش، مهاجرت‌های نسخهٔ ۱ تا ۱۸ باید کامل باشند.");
            if (version >= Version)
            {
                ValidateColumns();
                return;
            }

            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeSalesProductReport-v19-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try
            {
                DatabaseBackupService.CreateBackup(backupPath);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای افزودن snapshot نوع محصول و گرید فروش، تهیهٔ نسخهٔ پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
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
                    ValidateColumns();
                    return;
                }
                if (version != 18)
                    throw new InvalidOperationException("برای افزودن گزارش فروش، نسخهٔ ۱۸ باید کامل باشد.");

                EnsureColumn(connection, transaction, "CargoNameSnapshot", "TEXT NOT NULL DEFAULT ''");
                EnsureColumn(connection, transaction, "GradeSnapshot", "TEXT NOT NULL DEFAULT ''");
                command.CommandText = @"
UPDATE InvoiceLines
SET CargoNameSnapshot=COALESCE((SELECT Name FROM CargoTypes WHERE Id=InvoiceLines.CargoId),'')
WHERE length(trim(COALESCE(CargoNameSnapshot,'')))=0 AND CargoId IS NOT NULL;
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(19,@date,'Immutable invoice-line product-type and explicit grade snapshots for sales reporting');";
                command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
                ValidateColumns(connection, transaction);
                command.CommandText = "PRAGMA foreign_key_check";
                using (var reader = command.ExecuteReader())
                    if (reader.Read())
                        throw new InvalidOperationException("مهاجرت گزارش فروش پیوندهای پایگاه داده را حفظ نکرد؛ هیچ تغییری ثبت نشد.");
                transaction.Commit();
            }
            ValidateColumns();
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

        private static void EnsureColumn(SQLiteConnection connection, SQLiteTransaction transaction, string column, string definition)
        {
            bool found = false;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "PRAGMA table_info(InvoiceLines)";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture), column, StringComparison.OrdinalIgnoreCase))
                            found = true;
            }
            if (found) return;

            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "ALTER TABLE InvoiceLines ADD COLUMN " + column + " " + definition;
                command.ExecuteNonQuery();
            }
        }

        private static void ValidateColumns(SQLiteConnection connection = null, SQLiteTransaction transaction = null)
        {
            bool ownsConnection = connection == null;
            if (ownsConnection) connection = Database.Open();
            try
            {
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "PRAGMA table_info(InvoiceLines)";
                    bool productType = false, grade = false;
                    using (var reader = command.ExecuteReader())
                        while (reader.Read())
                        {
                            string name = Convert.ToString(reader["name"], CultureInfo.InvariantCulture);
                            if (string.Equals(name, "CargoNameSnapshot", StringComparison.OrdinalIgnoreCase)) productType = true;
                            if (string.Equals(name, "GradeSnapshot", StringComparison.OrdinalIgnoreCase)) grade = true;
                        }
                    if (!productType || !grade)
                        throw new InvalidOperationException("snapshot نوع محصول یا گرید فاکتور پس از مهاجرت پیدا نشد.");

                    command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) < Version)
                        throw new InvalidOperationException("نشانگر مهاجرت گزارش فروش ثبت نشده است.");
                }
            }
            finally
            {
                if (ownsConnection) connection.Dispose();
            }
        }
    }
}

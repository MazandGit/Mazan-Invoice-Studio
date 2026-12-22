using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>v21 registers stable field identities and persisted journal column placement metadata.</summary>
    internal static class OperationalRegisterUpgrade
    {
        internal const int Version = 21;

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > Database.CurrentSchemaVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخهٔ جدیدتری است؛ این نسخه اجازهٔ تغییر آن را ندارد.");
            if (version < BusinessOperationsUpgrade.Version)
                throw new InvalidOperationException("برای ثبت شناسه‌های ستون دفترها، مهاجرت‌های نسخهٔ ۱ تا ۲۰ باید کامل باشند.");

            if (version < Version)
                MigrateV21(version);
            else
            {
                ValidateObjects();
                RefreshPhysicalColumns();
            }
        }

        private static void MigrateV21(int expectedVersion)
        {
            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeOperationalRegisterCatalog-v21-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try { DatabaseBackupService.CreateBackup(backupPath); }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای افزودن فهرست شناسه‌های ستون و ترتیب دفتر روزنامه، تهیهٔ پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
            }

            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                int version = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                if (version > Database.CurrentSchemaVersion)
                    throw new InvalidOperationException("پایگاه داده هنگام مهاجرت به نسخهٔ جدیدتری تغییر کرد؛ این نسخه اجازهٔ تغییر آن را ندارد.");
                if (version >= Version)
                {
                    transaction.Commit();
                    ValidateObjects();
                    RefreshPhysicalColumns();
                    return;
                }
                if (version != expectedVersion || version != BusinessOperationsUpgrade.Version)
                    throw new InvalidOperationException("نسخهٔ پایگاه داده هنگام مهاجرت تغییر کرد؛ برنامه را دوباره اجرا کنید.");

                command.CommandText = @"
CREATE TABLE RegisterColumns(
    RegisterId TEXT PRIMARY KEY NOT NULL,
    RegisterCode TEXT NOT NULL,
    FieldKey TEXT NOT NULL,
    Title TEXT NOT NULL,
    DataType TEXT NOT NULL DEFAULT 'Text',
    CommonFieldId TEXT NOT NULL DEFAULT '',
    SourceTable TEXT NOT NULL DEFAULT '',
    SourceColumn TEXT NOT NULL DEFAULT '',
    OperationFilter TEXT NOT NULL DEFAULT '',
    JournalOrder INTEGER NOT NULL DEFAULT 10000,
    JournalVisible INTEGER NOT NULL DEFAULT 0 CHECK(JournalVisible IN (0,1)),
    IsComputed INTEGER NOT NULL DEFAULT 0 CHECK(IsComputed IN (0,1)),
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    UNIQUE(RegisterCode,FieldKey),
    CHECK(length(trim(RegisterId))>0),
    CHECK(length(trim(RegisterCode))>0),
    CHECK(length(trim(FieldKey))>0)
);
CREATE INDEX IX_RegisterColumns_RegisterCodeOrder ON RegisterColumns(RegisterCode,JournalOrder,RegisterId);
CREATE INDEX IX_RegisterColumns_CommonField ON RegisterColumns(CommonFieldId,RegisterCode);
CREATE TABLE RegisterColumnAliases(
    RegisterId TEXT NOT NULL REFERENCES RegisterColumns(RegisterId) ON DELETE CASCADE,
    Alias TEXT NOT NULL,
    NormalizedAlias TEXT NOT NULL DEFAULT '',
    PRIMARY KEY(RegisterId,Alias),
    CHECK(length(trim(Alias))>0)
);
CREATE INDEX IX_RegisterColumnAliases_Normalized ON RegisterColumnAliases(NormalizedAlias,RegisterId);
";
                command.ExecuteNonQuery();
                OperationalRegisterCatalog.EnsureSchemaColumns(connection, transaction,
                    DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.CommandText = @"
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(21,@date,'Stable register-column IDs, common-field mappings, import aliases and ordered journal layout');";
                command.Parameters.Clear();
                command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
                ValidateObjects(connection, transaction);
                using (var check = connection.CreateCommand())
                {
                    check.Transaction = transaction;
                    check.CommandText = "PRAGMA foreign_key_check";
                    using (var reader = check.ExecuteReader())
                        if (reader.Read()) throw new InvalidOperationException("مهاجرت فهرست شناسه‌های دفتر، پیوندهای موجود را حفظ نکرد؛ هیچ تغییری ثبت نشد.");
                }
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

        private static void RefreshPhysicalColumns()
        {
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                OperationalRegisterCatalog.EnsureSchemaColumns(connection, transaction,
                    DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                transaction.Commit();
            }
        }

        private static void ValidateObjects()
        {
            using (var connection = Database.Open()) ValidateObjects(connection, null);
        }

        private static void ValidateObjects(SQLiteConnection connection, SQLiteTransaction transaction)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('RegisterColumns','RegisterColumnAliases')";
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 2)
                    throw new InvalidOperationException("جداول شناسه‌های ستون دفترها ناقص هستند.");
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name IN ('IX_RegisterColumns_RegisterCodeOrder','IX_RegisterColumns_CommonField','IX_RegisterColumnAliases_Normalized')";
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 3)
                    throw new InvalidOperationException("نمایه‌های لازم برای فهرست شناسه‌های دفتر ناقص هستند.");
                command.CommandText = "SELECT COUNT(*) FROM RegisterColumns WHERE RegisterCode='JOURNAL' AND JournalVisible=1";
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) < 10)
                    throw new InvalidOperationException("ترتیب و ستون‌های نمایشی دفتر روزنامه ثبت نشده‌اند.");
                command.CommandText = "SELECT COUNT(*) FROM RegisterColumns WHERE RegisterId IN ('WEIGH.EVENT_DATE','WEIGH.EVENT_TIME','BANK.DATE','BANK.TIME','BASKET.DATE','BASKET.TIME','INVOICE.DATE','JOURNAL.DATE')";
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 8)
                    throw new InvalidOperationException("شناسهٔ مشترک تاریخ/ساعت در یک یا چند دفتر عملیاتی ثبت نشده است.");
                command.CommandText = "SELECT COUNT(*) FROM SchemaMigrations WHERE Version=" + Version.ToString(CultureInfo.InvariantCulture);
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                    throw new InvalidOperationException("نشانگر مهاجرت فهرست شناسه‌های دفتر ثبت نشده است.");
            }
        }
    }
}

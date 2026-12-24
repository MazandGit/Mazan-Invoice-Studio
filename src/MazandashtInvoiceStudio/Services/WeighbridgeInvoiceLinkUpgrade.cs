using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>v24 removes the one-row-per-invoice constraint while keeping each weighbridge row unique to one invoice line.</summary>
    internal static class WeighbridgeInvoiceLinkUpgrade
    {
        internal const int Version = 24;

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > Database.CurrentSchemaVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخهٔ جدیدتری است؛ این نسخه اجازهٔ تغییر آن را ندارد.");
            if (version < SalesInvoiceNetAmountUpgrade.Version)
                throw new InvalidOperationException("برای گسترش پیوند دفتر باسکول، مهاجرت نسخهٔ ۲۳ باید کامل باشد.");
            if (version < Version) MigrateV24(version);
            else ValidateObjects();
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

        private static void MigrateV24(int expectedVersion)
        {
            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeWeighbridgeInvoiceRows-v24-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try { DatabaseBackupService.CreateBackup(backupPath); }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای گسترش پیوندهای فاکتور با دفتر باسکول، تهیهٔ پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
            }

            using (var connection = Database.Open())
            {
                using (var foreignKeys = connection.CreateCommand())
                {
                    foreignKeys.CommandText = "PRAGMA foreign_keys=OFF";
                    foreignKeys.ExecuteNonQuery();
                }
                try
                {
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
                            ValidateObjects(connection);
                            return;
                        }
                        if (version != expectedVersion || version != SalesInvoiceNetAmountUpgrade.Version)
                            throw new InvalidOperationException("برای گسترش پیوند دفتر باسکول، نسخهٔ ۲۳ باید کامل باشد.");

                        command.CommandText = @"
DROP INDEX IF EXISTS UX_InvoiceLines_WeighbridgeInvoiceUid;
CREATE TABLE WeighbridgeRows_v24(
    RecordID TEXT PRIMARY KEY NOT NULL,
    EventDateFA TEXT NOT NULL,
    EventTime TEXT NOT NULL,
    OperationDisplay TEXT NOT NULL,
    AccountCode TEXT NOT NULL DEFAULT '',
    AccountDisplay TEXT NOT NULL DEFAULT '',
    ProductDisplay TEXT NOT NULL,
    BasketCountExact TEXT NOT NULL,
    GrossWeightExact TEXT NOT NULL,
    PayloadJson TEXT NOT NULL,
    PayloadHash TEXT NOT NULL,
    WorkflowStatus TEXT NOT NULL DEFAULT 'محاسبه نشده',
    InvoiceUid TEXT REFERENCES Invoices(Uid) ON DELETE SET NULL,
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    CHECK(length(trim(EventDateFA)) > 0),
    CHECK(length(trim(EventTime)) > 0)
);
INSERT INTO WeighbridgeRows_v24(
    RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,AccountDisplay,ProductDisplay,
    BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash,WorkflowStatus,InvoiceUid,CreatedAt,UpdatedAt)
SELECT RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,AccountDisplay,ProductDisplay,
       BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash,WorkflowStatus,InvoiceUid,CreatedAt,UpdatedAt
FROM WeighbridgeRows;
DROP TABLE WeighbridgeRows;
ALTER TABLE WeighbridgeRows_v24 RENAME TO WeighbridgeRows;
CREATE UNIQUE INDEX UX_WeighbridgeRows_EventDateTime ON WeighbridgeRows(EventDateFA,EventTime);
CREATE INDEX IX_WeighbridgeRows_AccountDateTime ON WeighbridgeRows(AccountCode,AccountDisplay,EventDateFA,EventTime);
CREATE INDEX IX_WeighbridgeRows_StatusDateTime ON WeighbridgeRows(WorkflowStatus,EventDateFA,EventTime);
CREATE UNIQUE INDEX IF NOT EXISTS UX_InvoiceLines_WeighbridgeRecordId
    ON InvoiceLines(WeighbridgeRecordId) WHERE WeighbridgeRecordId IS NOT NULL;
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(24,@date,'Remove invoice-level weighbridge uniqueness; retain one-to-one invoice-line row links');";
                        command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                        command.ExecuteNonQuery();
                        ValidateObjects(connection, transaction);
                        using (var check = connection.CreateCommand())
                        {
                            check.Transaction = transaction;
                            check.CommandText = "PRAGMA foreign_key_check";
                            using (var reader = check.ExecuteReader())
                                if (reader.Read())
                                    throw new InvalidOperationException("مهاجرت پیوند چندقلمه‌ای، پیوندهای موجود را حفظ نکرد؛ هیچ تغییری ثبت نشد.");
                        }
                        transaction.Commit();
                    }
                }
                finally
                {
                    using (var foreignKeys = connection.CreateCommand())
                    {
                        foreignKeys.CommandText = "PRAGMA foreign_keys=ON";
                        foreignKeys.ExecuteNonQuery();
                    }
                }
                ValidateObjects(connection);
                using (var check = connection.CreateCommand())
                {
                    check.CommandText = "PRAGMA foreign_key_check";
                    using (var reader = check.ExecuteReader())
                        if (reader.Read()) throw new InvalidOperationException("پس از مهاجرت، پیوند خارجی نامعتبر در پایگاه داده پیدا شد.");
                }
            }
        }

        private static void ValidateObjects()
        {
            using (var connection = Database.Open()) ValidateObjects(connection);
        }

        private static void ValidateObjects(SQLiteConnection connection)
        {
            ValidateObjects(connection, null);
        }

        private static void ValidateObjects(SQLiteConnection connection, SQLiteTransaction transaction)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT COUNT(*) FROM sqlite_master
WHERE (type='table' AND name='WeighbridgeRows')
   OR (type='index' AND name IN ('UX_WeighbridgeRows_EventDateTime','IX_WeighbridgeRows_AccountDateTime',
                                  'IX_WeighbridgeRows_StatusDateTime','UX_InvoiceLines_WeighbridgeRecordId'))";
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 5)
                    throw new InvalidOperationException("ساختار چندپیوندی دفتر باسکول یا شاخص‌های یکتایی آن کامل نیست.");

                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='UX_InvoiceLines_WeighbridgeInvoiceUid'";
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 0)
                    throw new InvalidOperationException("شاخص قدیمیِ محدودکنندهٔ یک ردیف باسکول برای هر فاکتور هنوز فعال است.");

                command.CommandText = "PRAGMA index_list(WeighbridgeRows)";
                var uniqueWeighbridgeIndexes = new List<string>();
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (Convert.ToInt32(reader["unique"], CultureInfo.InvariantCulture) == 1)
                            uniqueWeighbridgeIndexes.Add(Convert.ToString(reader["name"], CultureInfo.InvariantCulture));
                foreach (string indexName in uniqueWeighbridgeIndexes)
                {
                    command.CommandText = "PRAGMA index_info('" + (indexName ?? "").Replace("'", "''") + "')";
                    using (var reader = command.ExecuteReader())
                        while (reader.Read())
                            if (string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture), "InvoiceUid", StringComparison.OrdinalIgnoreCase))
                                throw new InvalidOperationException("ردیف باسکول هنوز با InvoiceUid یکتا شده و چندردیفی نیست.");
                }

                command.CommandText = "PRAGMA foreign_key_list(InvoiceLines)";
                bool hasLineLink = false;
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (string.Equals(Convert.ToString(reader["table"], CultureInfo.InvariantCulture), "WeighbridgeRows", StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(Convert.ToString(reader["from"], CultureInfo.InvariantCulture), "WeighbridgeRecordId", StringComparison.OrdinalIgnoreCase))
                            hasLineLink = true;
                if (!hasLineLink)
                    throw new InvalidOperationException("پیوند قلم فاکتور به ردیف باسکول پس از مهاجرت پیدا نشد.");
            }
        }
    }
}

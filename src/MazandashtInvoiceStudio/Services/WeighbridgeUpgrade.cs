using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    internal static class WeighbridgeUpgrade
    {
        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > Database.CurrentSchemaVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخه جدیدتری است؛ این نسخه اجازه تغییر آن را ندارد.");
            if (version < 10)
                throw new InvalidOperationException("برای مهاجرت باسکول، ابتدا مهاجرت‌های نسخه ۱ تا ۱۰ باید کامل باشند.");

            if (version == 10) MigrateV11();
            version = ReadVersion();
            if (version == 11) MigrateV12();
            else if (version < 12)
                throw new InvalidOperationException("نسخه پایگاه داده هنگام مهاجرت تغییر کرد؛ برنامه را دوباره اجرا کنید.");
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

        private static void MigrateV11()
        {
            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeWeighbridgeMigration-v11-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try
            {
                DatabaseBackupService.CreateBackup(backupPath);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای افزودن دفتر باسکول، تهیه نسخه پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
            }

            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                int version;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    version = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                }

                if (version > Database.CurrentSchemaVersion)
                    throw new InvalidOperationException("پایگاه داده هنگام مهاجرت به نسخه جدیدتری تغییر کرد؛ این نسخه اجازه تغییر آن را ندارد.");
                if (version >= 11)
                {
                    transaction.Commit();
                    return;
                }
                if (version != 10)
                    throw new InvalidOperationException("نسخه پایگاه داده هنگام مهاجرت تغییر کرد؛ برنامه را دوباره اجرا کنید.");

                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"
CREATE TABLE WeighbridgeRows(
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
    InvoiceUid TEXT UNIQUE REFERENCES Invoices(Uid) ON DELETE SET NULL,
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    CHECK(length(trim(EventDateFA)) > 0),
    CHECK(length(trim(EventTime)) > 0)
);
CREATE UNIQUE INDEX UX_WeighbridgeRows_EventDateTime ON WeighbridgeRows(EventDateFA,EventTime);
CREATE INDEX IX_WeighbridgeRows_AccountDateTime ON WeighbridgeRows(AccountCode,AccountDisplay,EventDateFA,EventTime);
CREATE INDEX IX_WeighbridgeRows_StatusDateTime ON WeighbridgeRows(WorkflowStatus,EventDateFA,EventTime);
CREATE TABLE OperationEvents(
    EventID INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedAt TEXT NOT NULL,
    EventType TEXT NOT NULL,
    Module TEXT NOT NULL,
    ReferenceType TEXT NOT NULL,
    ReferenceID TEXT NOT NULL,
    Actor TEXT NOT NULL DEFAULT '',
    Description TEXT NOT NULL,
    BeforeHash TEXT,
    AfterHash TEXT,
    Warning TEXT NOT NULL DEFAULT ''
);
CREATE INDEX IX_OperationEvents_Reference ON OperationEvents(Module,ReferenceType,ReferenceID,CreatedAt);
CREATE INDEX IX_OperationEvents_CreatedAt ON OperationEvents(CreatedAt);
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(11,@date,'Isolated weighbridge rows and atomic operation audit; invoice and financial records unchanged');";
                    command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    command.ExecuteNonQuery();
                }

                transaction.Commit();
            }
        }

        private static void MigrateV12()
        {
            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeWeighbridgeInvoiceMigration-v12-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try
            {
                DatabaseBackupService.CreateBackup(backupPath);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای اتصال یک‌به‌یک ردیف باسکول به قلم فاکتور، تهیه نسخه پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
            }

            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                int version;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    version = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                }

                if (version > Database.CurrentSchemaVersion)
                    throw new InvalidOperationException("پایگاه داده هنگام مهاجرت به نسخه جدیدتری تغییر کرد؛ این نسخه اجازه تغییر آن را ندارد.");
                if (version >= 12)
                {
                    transaction.Commit();
                    return;
                }
                if (version != 11)
                    throw new InvalidOperationException("برای اتصال باسکول به فاکتور، مهاجرت نسخه ۱۱ باید کامل باشد.");

                using (var ambiguity = connection.CreateCommand())
                {
                    ambiguity.Transaction = transaction;
                    ambiguity.CommandText = @"SELECT COUNT(*) FROM WeighbridgeRows w
WHERE w.InvoiceUid IS NOT NULL AND
      (SELECT COUNT(*) FROM InvoiceLines l WHERE l.InvoiceUid=w.InvoiceUid)<>1";
                    if (Convert.ToInt32(ambiguity.ExecuteScalar(), CultureInfo.InvariantCulture) > 0)
                        throw new InvalidOperationException("پایگاه دادهٔ نسخه ۱۱ پیوند باسکول به فاکتوری با صفر یا چند قلم دارد؛ برای جلوگیری از حدس در پیوند یک‌به‌یک، مهاجرت v12 متوقف شد و پشتیبان حفظ شده است.");
                }

                if (!HasColumn(connection, transaction, "InvoiceLines", "WeighbridgeRecordId"))
                {
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = "ALTER TABLE InvoiceLines ADD COLUMN WeighbridgeRecordId TEXT REFERENCES WeighbridgeRows(RecordID) ON DELETE SET NULL";
                        command.ExecuteNonQuery();
                    }
                }

                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"UPDATE InvoiceLines SET WeighbridgeRecordId=(
    SELECT RecordID FROM WeighbridgeRows WHERE InvoiceUid=InvoiceLines.InvoiceUid
)
WHERE WeighbridgeRecordId IS NULL AND InvoiceUid IN(
    SELECT InvoiceUid FROM WeighbridgeRows WHERE InvoiceUid IS NOT NULL
);
UPDATE WeighbridgeRows SET WorkflowStatus='تأییدشده/فاکتورشده'
WHERE InvoiceUid IN(SELECT Uid FROM Invoices WHERE Status IN('صادرشده','ارسال‌شده برای چاپ'))
  AND WorkflowStatus<>'تأییدشده/فاکتورشده'";
                    command.ExecuteNonQuery();
                }

                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"
CREATE UNIQUE INDEX IF NOT EXISTS UX_InvoiceLines_WeighbridgeRecordId
    ON InvoiceLines(WeighbridgeRecordId) WHERE WeighbridgeRecordId IS NOT NULL;
CREATE UNIQUE INDEX IF NOT EXISTS UX_InvoiceLines_WeighbridgeInvoiceUid
    ON InvoiceLines(InvoiceUid) WHERE WeighbridgeRecordId IS NOT NULL;
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(12,@date,'One-to-one invoice-line source link for weighbridge rows');";
                    command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    command.ExecuteNonQuery();
                }

                transaction.Commit();
            }
        }

        private static bool HasColumn(SQLiteConnection connection, SQLiteTransaction transaction, string table, string column)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "PRAGMA table_info(" + table + ")";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture), column, StringComparison.OrdinalIgnoreCase))
                            return true;
            }
            return false;
        }
    }
}

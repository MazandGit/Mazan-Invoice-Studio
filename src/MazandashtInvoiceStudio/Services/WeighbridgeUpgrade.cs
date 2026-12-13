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
            int version;
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                version = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }

            if (version > 11)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخه جدیدتری است؛ این نسخه اجازه تغییر آن را ندارد.");
            if (version >= 11) return;
            if (version != 10)
                throw new InvalidOperationException("برای مهاجرت باسکول، ابتدا مهاجرت‌های نسخه ۱ تا ۱۰ باید کامل باشند.");

            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeWeighbridgeMigration-v11-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try
            {
                DatabaseBackupService.CreateBackup(backupPath);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای افزودن دفتر باسکول، تهیه نسخه پشتیبان الزامی است؛ تغییری اعمال نشد.", ex);
            }

            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    version = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                }

                if (version > 11)
                    throw new InvalidOperationException("پایگاه داده هنگام مهاجرت به نسخه جدیدتری تغییر کرد؛ این نسخه اجازه تغییر آن را ندارد.");
                if (version == 11)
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
    }
}

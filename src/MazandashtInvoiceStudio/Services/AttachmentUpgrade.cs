using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    internal static class AttachmentUpgrade
    {
        internal const int CurrentVersion = Database.CurrentSchemaVersion;

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > CurrentVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخه جدیدتری است؛ این نسخه اجازه تغییر آن را ندارد.");
            if (version < 13)
                throw new InvalidOperationException("برای ثبت تصویرهای محلی، مهاجرت دفتر باسکول و دفتر بانکی باید کامل باشد.");
            if (version == 13) MigrateV14();
            else ValidateV14Objects();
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

        private static void MigrateV14()
        {
            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeLocalEvidenceMigration-v14-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try
            {
                DatabaseBackupService.CreateBackup(backupPath);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای افزودن پیوست‌ها و ردیف‌های صافی، تهیه نسخه پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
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
                if (version > CurrentVersion)
                    throw new InvalidOperationException("پایگاه داده هنگام مهاجرت به نسخه جدیدتری تغییر کرد؛ این نسخه اجازه تغییر آن را ندارد.");
                if (version >= 14)
                {
                    transaction.Commit();
                    ValidateV14Objects();
                    return;
                }
                if (version != 13)
                    throw new InvalidOperationException("برای افزودن تصویرهای اختیاری، مهاجرت نسخه ۱۳ باید کامل باشد.");

                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"
ALTER TABLE Payments ADD COLUMN EvidenceKey TEXT NOT NULL DEFAULT '';
UPDATE Payments SET EvidenceKey=lower(hex(randomblob(16))) WHERE length(trim(EvidenceKey))=0;
CREATE UNIQUE INDEX UX_Payments_EvidenceKey ON Payments(EvidenceKey);
CREATE TABLE EvidenceAttachments(
    AttachmentId TEXT PRIMARY KEY NOT NULL,
    OwnerType TEXT NOT NULL CHECK(OwnerType IN ('WEIGHBRIDGE','PAYMENT','BANK_TRANSACTION')),
    OwnerId TEXT NOT NULL,
    AttachmentKind TEXT NOT NULL CHECK(AttachmentKind IN ('SETTLEMENT','RECEIPT')),
    OriginalFileName TEXT NOT NULL,
    ContentType TEXT NOT NULL,
    SizeBytes INTEGER NOT NULL CHECK(SizeBytes>0),
    Sha256 TEXT NOT NULL,
    ImageData BLOB NOT NULL,
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    UNIQUE(OwnerType,OwnerId,AttachmentKind),
    CHECK((OwnerType='WEIGHBRIDGE' AND AttachmentKind='SETTLEMENT') OR
          (OwnerType IN ('PAYMENT','BANK_TRANSACTION') AND AttachmentKind='RECEIPT'))
);
CREATE INDEX IX_EvidenceAttachments_Owner ON EvidenceAttachments(OwnerType,OwnerId,AttachmentKind);
CREATE TABLE WeighbridgeSettlementLines(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    RecordID TEXT NOT NULL REFERENCES WeighbridgeRows(RecordID) ON DELETE CASCADE,
    SortOrder INTEGER NOT NULL,
    Grade TEXT NOT NULL,
    Packaging TEXT NOT NULL DEFAULT '',
    QuantityExact TEXT NOT NULL,
    WeightKgExact TEXT NOT NULL,
    PriceExact TEXT NOT NULL,
    RawOcrText TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    CHECK(length(trim(Grade))>0),
    CHECK(CAST(QuantityExact AS REAL)>=0),
    CHECK(CAST(WeightKgExact AS REAL)>0),
    CHECK(CAST(PriceExact AS REAL)>=0)
);
CREATE INDEX IX_WeighbridgeSettlementLines_RecordSort ON WeighbridgeSettlementLines(RecordID,SortOrder,Id);
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(14,@date,'Local image evidence and indexed settlement lines; payment identities survive invoice saves');";
                    command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    command.ExecuteNonQuery();
                }
                transaction.Commit();
            }
            ValidateV14Objects();
        }

        private static void ValidateV14Objects()
        {
            string[] required =
            {
                "table:EvidenceAttachments", "table:WeighbridgeSettlementLines",
                "index:IX_EvidenceAttachments_Owner", "index:IX_WeighbridgeSettlementLines_RecordSort",
                "index:UX_Payments_EvidenceKey"
            };
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type=@type AND name=@name";
                foreach (string item in required)
                {
                    string[] parts = item.Split(':');
                    command.Parameters.Clear();
                    command.Parameters.AddWithValue("@type", parts[0]);
                    command.Parameters.AddWithValue("@name", parts[1]);
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                        throw new InvalidOperationException("پایگاه داده نسخه ۱۴ ناقص است؛ جدول یا ایندکس پیوست‌ها پیدا نشد: " + parts[1] + ". نسخهٔ پشتیبان را بررسی کنید.");
                }
                command.Parameters.Clear();
                command.CommandText = "PRAGMA table_info(Payments)";
                bool hasEvidenceKey = false;
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture), "EvidenceKey", StringComparison.OrdinalIgnoreCase))
                            hasEvidenceKey = true;
                if (!hasEvidenceKey)
                    throw new InvalidOperationException("پایگاه داده نسخه ۱۴ ستون پیوند تصویر پرداخت را ندارد؛ نسخهٔ پشتیبان را بررسی کنید.");
            }
        }
    }
}

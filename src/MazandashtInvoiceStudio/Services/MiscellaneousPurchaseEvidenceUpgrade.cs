using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>v22 gives each miscellaneous-purchase payment a stable, typed local receipt attachment identity.</summary>
    internal static class MiscellaneousPurchaseEvidenceUpgrade
    {
        internal const int Version = 22;

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > Database.CurrentSchemaVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخهٔ جدیدتری است؛ این نسخه اجازهٔ تغییر آن را ندارد.");
            if (version < OperationalRegisterUpgrade.Version)
                throw new InvalidOperationException("برای افزودن رسید ردیف‌های پرداخت خرید متفرقه، مهاجرت نسخهٔ ۲۱ باید کامل باشد.");
            if (version < Version) MigrateV22(version);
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

        private static void MigrateV22(int expectedVersion)
        {
            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeMiscPurchasePaymentEvidence-v22-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try { DatabaseBackupService.CreateBackup(backupPath); }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای پیوند رسید محلی به هر ردیف پرداخت خرید متفرقه، تهیهٔ پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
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
                    return;
                }
                if (version != expectedVersion || version != OperationalRegisterUpgrade.Version)
                    throw new InvalidOperationException("نسخهٔ پایگاه داده هنگام مهاجرت رسیدهای خرید متفرقه تغییر کرد؛ برنامه را دوباره اجرا کنید.");

                command.CommandText = @"
ALTER TABLE MiscellaneousPurchasePayments ADD COLUMN EvidenceKey TEXT NOT NULL DEFAULT '';
UPDATE MiscellaneousPurchasePayments
SET EvidenceKey=lower(hex(randomblob(16)))
WHERE length(trim(EvidenceKey))=0;
CREATE UNIQUE INDEX UX_MiscPurchasePayments_EvidenceKey
    ON MiscellaneousPurchasePayments(EvidenceKey);
CREATE TABLE EvidenceAttachments_v22(
    AttachmentId TEXT PRIMARY KEY NOT NULL,
    OwnerType TEXT NOT NULL CHECK(OwnerType IN ('WEIGHBRIDGE','PAYMENT','BANK_TRANSACTION','MISC_PURCHASE_PAYMENT')),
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
          (OwnerType IN ('PAYMENT','BANK_TRANSACTION','MISC_PURCHASE_PAYMENT') AND AttachmentKind='RECEIPT'))
);
INSERT INTO EvidenceAttachments_v22
(AttachmentId,OwnerType,OwnerId,AttachmentKind,OriginalFileName,ContentType,SizeBytes,Sha256,ImageData,CreatedAt,UpdatedAt)
SELECT AttachmentId,OwnerType,OwnerId,AttachmentKind,OriginalFileName,ContentType,SizeBytes,Sha256,ImageData,CreatedAt,UpdatedAt
FROM EvidenceAttachments;
DROP INDEX IF EXISTS IX_EvidenceAttachments_Owner;
DROP TABLE EvidenceAttachments;
ALTER TABLE EvidenceAttachments_v22 RENAME TO EvidenceAttachments;
CREATE INDEX IX_EvidenceAttachments_Owner ON EvidenceAttachments(OwnerType,OwnerId,AttachmentKind);
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(22,@date,'Stable local receipt identities and typed image evidence for every miscellaneous-purchase payment row');";
                command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
                ValidateObjects(connection, transaction);
                command.CommandText = "PRAGMA foreign_key_check";
                using (var reader = command.ExecuteReader())
                    if (reader.Read()) throw new InvalidOperationException("مهاجرت رسیدهای خرید متفرقه پیوندهای پایگاه داده را حفظ نکرد؛ هیچ تغییری ثبت نشد.");
                transaction.Commit();
            }
            ValidateObjects();
        }

        private static void ValidateObjects(SQLiteConnection connection = null, SQLiteTransaction transaction = null)
        {
            bool ownsConnection = connection == null;
            if (ownsConnection) connection = Database.Open();
            try
            {
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='UX_MiscPurchasePayments_EvidenceKey'";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                        throw new InvalidOperationException("پایگاه دادهٔ نسخهٔ ۲۲ ناقص است؛ شاخص شناسهٔ رسید پرداخت خرید متفرقه پیدا نشد.");

                    bool evidenceKeyFound = false;
                    command.CommandText = "PRAGMA table_info('MiscellaneousPurchasePayments')";
                    using (var reader = command.ExecuteReader())
                        while (reader.Read())
                            if (string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture), "EvidenceKey", StringComparison.OrdinalIgnoreCase))
                                evidenceKeyFound = true;
                    if (!evidenceKeyFound)
                        throw new InvalidOperationException("پایگاه دادهٔ نسخهٔ ۲۲ ناقص است؛ شناسهٔ پایدار رسید در ردیف پرداخت وجود ندارد.");

                    command.CommandText = "SELECT sql FROM sqlite_master WHERE type='table' AND name='EvidenceAttachments'";
                    string evidenceSchema = Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture) ?? "";
                    if (evidenceSchema.IndexOf("MISC_PURCHASE_PAYMENT", StringComparison.OrdinalIgnoreCase) < 0)
                        throw new InvalidOperationException("پایگاه دادهٔ نسخهٔ ۲۲ نوع پیوست رسید پرداخت خرید متفرقه را نمی‌شناسد.");
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='IX_EvidenceAttachments_Owner'";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                        throw new InvalidOperationException("پایگاه دادهٔ نسخهٔ ۲۲ فاقد شاخص مالک پیوست‌هاست.");
                }
            }
            finally
            {
                if (ownsConnection) connection.Dispose();
            }
        }
    }
}

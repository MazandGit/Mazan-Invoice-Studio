using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>v16 adds an independent, auditable basket circulation and vendor statement ledger.</summary>
    internal static class BasketLedgerUpgrade
    {
        internal const int Version = 16;

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > Database.CurrentSchemaVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخهٔ جدیدتری است؛ این نسخه اجازهٔ تغییر آن را ندارد.");
            if (version < 15)
                throw new InvalidOperationException("برای افزودن دفتر گردش سبد، مهاجرت‌های نسخهٔ ۱ تا ۱۵ باید کامل باشند.");
            if (version == 15) MigrateV16();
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

        private static void MigrateV16()
        {
            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeBasketLedger-v16-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try
            {
                DatabaseBackupService.CreateBackup(backupPath);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای افزودن دفتر مستقل گردش سبد، تهیهٔ نسخهٔ پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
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
                if (version != 15)
                    throw new InvalidOperationException("برای ایجاد دفتر گردش سبد، نسخهٔ ۱۵ باید کامل باشد.");

                command.CommandText = @"
CREATE TABLE BasketTransactions(
    TransactionId TEXT PRIMARY KEY NOT NULL,
    EventDateFA TEXT NOT NULL DEFAULT '',
    EventTime TEXT NOT NULL DEFAULT '',
    OperationType TEXT NOT NULL DEFAULT '',
    AccountCode TEXT NOT NULL DEFAULT '',
    AccountNameSnapshot TEXT NOT NULL DEFAULT '',
    BasketId INTEGER REFERENCES Baskets(Id) ON DELETE RESTRICT,
    BasketNameSnapshot TEXT NOT NULL DEFAULT '',
    QuantityExact TEXT NOT NULL DEFAULT '',
    QuantityUnit TEXT NOT NULL DEFAULT '',
    AmountExact TEXT NOT NULL DEFAULT '',
    UnitPriceExact TEXT NOT NULL DEFAULT '',
    DepositExact TEXT NOT NULL DEFAULT '',
    PurchaseExact TEXT NOT NULL DEFAULT '',
    SourceBalanceExact TEXT NOT NULL DEFAULT '',
    Currency TEXT NOT NULL DEFAULT '',
    Reference TEXT NOT NULL DEFAULT '',
    Description TEXT NOT NULL DEFAULT '',
    ExtraFieldsJson TEXT NOT NULL DEFAULT '[]',
    RawSourceJson TEXT NOT NULL DEFAULT '[]',
    ImportWarnings TEXT NOT NULL DEFAULT '',
    SourceFileName TEXT NOT NULL DEFAULT '',
    SourceSheet TEXT NOT NULL DEFAULT '',
    SourceRowNumber INTEGER NOT NULL DEFAULT 0 CHECK(SourceRowNumber>=0),
    SourceRecordNumber TEXT NOT NULL DEFAULT '',
    ExternalTransactionId TEXT NOT NULL DEFAULT '',
    SourceKey TEXT NOT NULL DEFAULT '',
    PayloadHash TEXT NOT NULL,
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL
);
CREATE UNIQUE INDEX UX_BasketTransactions_SourceKey
    ON BasketTransactions(SourceKey) WHERE length(trim(SourceKey))>0;
CREATE INDEX IX_BasketTransactions_EventDateTime
    ON BasketTransactions(EventDateFA DESC,EventTime DESC,CreatedAt DESC,TransactionId DESC);
CREATE INDEX IX_BasketTransactions_AccountBasketDate
    ON BasketTransactions(AccountCode,BasketNameSnapshot,EventDateFA,EventTime);
CREATE TABLE IF NOT EXISTS LocalUsers(
    UserId TEXT PRIMARY KEY NOT NULL,
    Username TEXT NOT NULL COLLATE NOCASE UNIQUE,
    DisplayName TEXT NOT NULL,
    Role TEXT NOT NULL CHECK(Role IN ('administrator','accountant','operator','viewer')),
    PasswordSalt BLOB NOT NULL,
    PasswordHash BLOB NOT NULL,
    PasswordIterations INTEGER NOT NULL CHECK(PasswordIterations>=100000),
    RecoverySalt BLOB NOT NULL,
    RecoveryHash BLOB NOT NULL,
    IsActive INTEGER NOT NULL DEFAULT 1 CHECK(IsActive IN (0,1)),
    FailedLoginCount INTEGER NOT NULL DEFAULT 0 CHECK(FailedLoginCount>=0),
    LockedUntilUtc TEXT,
    CreatedAtUtc TEXT NOT NULL,
    UpdatedAtUtc TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_LocalUsers_RoleActive ON LocalUsers(Role,IsActive);
CREATE TABLE IF NOT EXISTS LocalUserAudit(
    EventId INTEGER PRIMARY KEY AUTOINCREMENT,
    UserId TEXT NOT NULL,
    EventType TEXT NOT NULL,
    ActorUserId TEXT NOT NULL DEFAULT '',
    CreatedAtUtc TEXT NOT NULL,
    Details TEXT NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS IX_LocalUserAudit_UserDate ON LocalUserAudit(UserId,CreatedAtUtc DESC);
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(16,@date,'Independent basket ledger with exact-source import; local account roles and basket-ledger permissions');";
                command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
                ValidateObjects(connection, transaction);
                transaction.Commit();
            }
            ValidateObjects();
        }

        private static void ValidateObjects()
        {
            using (var connection = Database.Open()) ValidateObjects(connection, null);
        }

        private static void ValidateObjects(SQLiteConnection connection, SQLiteTransaction transaction)
        {
            string[] requiredObjects =
            {
                "table:BasketTransactions",
                "index:UX_BasketTransactions_SourceKey",
                "index:IX_BasketTransactions_EventDateTime",
                "index:IX_BasketTransactions_AccountBasketDate",
                "table:LocalUsers",
                "index:IX_LocalUsers_RoleActive",
                "table:LocalUserAudit",
                "index:IX_LocalUserAudit_UserDate"
            };
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type=@type AND name=@name";
                foreach (string item in requiredObjects)
                {
                    string[] parts = item.Split(':');
                    command.Parameters.Clear();
                    command.Parameters.AddWithValue("@type", parts[0]);
                    command.Parameters.AddWithValue("@name", parts[1]);
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                        throw new InvalidOperationException("پایگاه دادهٔ نسخهٔ ۱۶ ناقص است؛ جزء دفتر گردش سبد پیدا نشد: " + parts[1] + ".");
                }
            }

            ValidateColumns(connection, transaction, "BasketTransactions",
                "TransactionId", "EventDateFA", "EventTime", "OperationType", "AccountCode", "AccountNameSnapshot",
                "BasketId", "BasketNameSnapshot", "QuantityExact", "QuantityUnit", "AmountExact", "UnitPriceExact",
                "DepositExact", "PurchaseExact", "SourceBalanceExact", "Currency", "Reference", "Description",
                "ExtraFieldsJson", "RawSourceJson", "ImportWarnings", "SourceFileName", "SourceSheet", "SourceRowNumber",
                "SourceRecordNumber", "ExternalTransactionId", "SourceKey", "PayloadHash", "CreatedAt", "UpdatedAt");
            ValidateColumns(connection, transaction, "LocalUsers", "UserId", "Username", "DisplayName", "Role", "PasswordSalt", "PasswordHash",
                "PasswordIterations", "RecoverySalt", "RecoveryHash", "IsActive", "FailedLoginCount", "LockedUntilUtc", "CreatedAtUtc", "UpdatedAtUtc");
            ValidateColumns(connection, transaction, "LocalUserAudit", "EventId", "UserId", "EventType", "ActorUserId", "CreatedAtUtc", "Details");
        }

        private static void ValidateColumns(SQLiteConnection connection, SQLiteTransaction transaction, string table, params string[] required)
        {
            var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "PRAGMA table_info(" + table + ")";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) columns.Add(Convert.ToString(reader["name"], CultureInfo.InvariantCulture));
            }
            foreach (string column in required)
                if (!columns.Contains(column))
                    throw new InvalidOperationException("ستون لازم در جدول «" + table + "» نسخهٔ ۱۶ پیدا نشد: " + column + ".");
        }
    }
}

using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// v15 keeps imported statement rows, including incomplete rows, in the independent bank ledger.
    /// Existing v13 ledger records are copied without changing their financial identity or allocations.
    /// </summary>
    internal static class BankTransactionImportUpgrade
    {
        internal const int CurrentVersion = Database.CurrentSchemaVersion;

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > CurrentVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخه جدیدتری است؛ این نسخه اجازه تغییر آن را ندارد.");
            if (version < 14)
                throw new InvalidOperationException("برای واردسازی تراکنش بانکی، مهاجرت نسخه ۱۴ باید کامل باشد.");
            if (version == 14) MigrateV15();
            else ValidateV15Objects();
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

        private static void MigrateV15()
        {
            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeBankTransactionImport-v15-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try
            {
                DatabaseBackupService.CreateBackup(backupPath);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای فعال‌کردن واردسازی امن تراکنش‌های بانکی، تهیه نسخه پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
            }

            using (var connection = Database.Open())
            {
                SetForeignKeys(connection, false);
                try
                {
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
                        if (version >= 15)
                        {
                            transaction.Commit();
                            ValidateV15Objects();
                            return;
                        }
                        if (version != 14)
                            throw new InvalidOperationException("برای واردسازی تراکنش بانکی، مهاجرت نسخه ۱۴ باید کامل باشد.");

                        using (var command = connection.CreateCommand())
                        {
                            command.Transaction = transaction;
                            command.CommandText = @"
CREATE TABLE BankTransactionsV15(
    TransactionId TEXT PRIMARY KEY NOT NULL,
    CustomerCode TEXT NOT NULL DEFAULT '',
    CustomerName TEXT NOT NULL DEFAULT '',
    TransactionDate TEXT,
    Direction TEXT NOT NULL DEFAULT '' CHECK(Direction IN ('','credit','debit')),
    Amount REAL NOT NULL DEFAULT 0 CHECK(Amount>=0),
    AmountExact TEXT NOT NULL DEFAULT '',
    Currency TEXT NOT NULL DEFAULT '' CHECK(Currency IN ('','تومان','ریال')),
    Bank TEXT NOT NULL DEFAULT '',
    Reference TEXT NOT NULL DEFAULT '',
    Description TEXT NOT NULL DEFAULT '',
    ConfirmationState TEXT NOT NULL DEFAULT '' CHECK(ConfirmationState IN ('','pending','confirmed')),
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    TransactionTime TEXT NOT NULL DEFAULT '',
    OperationType TEXT NOT NULL DEFAULT '',
    GroupName TEXT NOT NULL DEFAULT '',
    SubgroupName TEXT NOT NULL DEFAULT '',
    DepositExact TEXT NOT NULL DEFAULT '',
    WithdrawalExact TEXT NOT NULL DEFAULT '',
    SourceBalanceExact TEXT NOT NULL DEFAULT '',
    SourceFileName TEXT NOT NULL DEFAULT '',
    SourceSheet TEXT NOT NULL DEFAULT '',
    SourceRowNumber INTEGER NOT NULL DEFAULT 0 CHECK(SourceRowNumber>=0),
    SourceRecordNumber TEXT NOT NULL DEFAULT '',
    ExternalTransactionId TEXT NOT NULL DEFAULT '',
    SourceKey TEXT NOT NULL DEFAULT '',
    SourcePayloadHash TEXT NOT NULL DEFAULT '',
    ImportWarnings TEXT NOT NULL DEFAULT ''
);
INSERT INTO BankTransactionsV15(
    TransactionId,CustomerCode,CustomerName,TransactionDate,Direction,Amount,AmountExact,Currency,
    Bank,Reference,Description,ConfirmationState,CreatedAt,UpdatedAt)
SELECT TransactionId,COALESCE(CustomerCode,''),COALESCE(CustomerName,''),TransactionDate,Direction,
       Amount,COALESCE(AmountExact,''),Currency,COALESCE(Bank,''),COALESCE(Reference,''),
       COALESCE(Description,''),ConfirmationState,CreatedAt,UpdatedAt
FROM BankTransactions;
DROP TRIGGER IF EXISTS TR_BankTransactionAllocations_InsertGuard;
DROP TRIGGER IF EXISTS TR_BankTransactionAllocations_RelinkGuard;
DROP TRIGGER IF EXISTS TR_BankTransactions_AllocatedIdentityGuard;
DROP TABLE BankTransactions;
ALTER TABLE BankTransactionsV15 RENAME TO BankTransactions;
CREATE INDEX IX_BankTransactions_CustomerDate ON BankTransactions(CustomerCode,TransactionDate);
CREATE INDEX IX_BankTransactions_CurrencyDirection ON BankTransactions(Currency,Direction,ConfirmationState);
CREATE UNIQUE INDEX UX_BankTransactions_SourceKey ON BankTransactions(SourceKey) WHERE length(trim(SourceKey))>0;
CREATE TRIGGER TR_BankTransactionAllocations_InsertGuard
BEFORE INSERT ON BankTransactionAllocations WHEN NEW.IsLinked=1
BEGIN
    SELECT CASE WHEN NOT EXISTS(
        SELECT 1 FROM BankTransactions t
        JOIN Invoices i ON i.Uid=NEW.InvoiceUid
        JOIN Customers c ON c.Code=t.CustomerCode
        WHERE t.TransactionId=NEW.TransactionId AND i.Status='پیش‌نویس' AND t.CustomerCode=i.CustomerCode
          AND t.TransactionDate IS NOT NULL AND length(trim(t.CustomerCode))>0 AND length(trim(t.CustomerName))>0
          AND t.Direction IN ('credit','debit') AND t.Amount>0 AND t.Currency IN ('تومان','ریال')
          AND t.ConfirmationState IN ('pending','confirmed')
          AND (length(trim(t.SourceFileName))=0 OR (
              length(trim(t.Bank))>0 AND length(trim(t.TransactionTime)) IN (5,8)
              AND (t.TransactionTime GLOB '[0-2][0-9]:[0-5][0-9]'
                  OR t.TransactionTime GLOB '[0-2][0-9]:[0-5][0-9]:[0-5][0-9]')
              AND CAST(substr(t.TransactionTime,1,2) AS INTEGER)<24
              AND (length(t.TransactionTime)=5 OR CAST(substr(t.TransactionTime,7,2) AS INTEGER)<60)
              AND length(trim(t.OperationType))>0 AND length(trim(t.GroupName))>0
              AND length(trim(t.SubgroupName))>0 AND length(trim(t.SourceBalanceExact))>0
              AND length(trim(t.ImportWarnings))=0
          ))
    ) THEN RAISE(ABORT,'bank allocation requires a complete registered transaction') END;
END;
CREATE TRIGGER TR_BankTransactionAllocations_RelinkGuard
BEFORE UPDATE OF IsLinked,TransactionId,InvoiceUid ON BankTransactionAllocations
WHEN NEW.IsLinked=1 AND (OLD.IsLinked=0 OR NEW.TransactionId<>OLD.TransactionId OR NEW.InvoiceUid<>OLD.InvoiceUid)
BEGIN
    SELECT CASE WHEN NOT EXISTS(
        SELECT 1 FROM BankTransactions t
        JOIN Invoices i ON i.Uid=NEW.InvoiceUid
        JOIN Customers c ON c.Code=t.CustomerCode
        WHERE t.TransactionId=NEW.TransactionId AND i.Status='پیش‌نویس' AND t.CustomerCode=i.CustomerCode
          AND t.TransactionDate IS NOT NULL AND length(trim(t.CustomerCode))>0 AND length(trim(t.CustomerName))>0
          AND t.Direction IN ('credit','debit') AND t.Amount>0 AND t.Currency IN ('تومان','ریال')
          AND t.ConfirmationState IN ('pending','confirmed')
          AND (length(trim(t.SourceFileName))=0 OR (
              length(trim(t.Bank))>0 AND length(trim(t.TransactionTime)) IN (5,8)
              AND (t.TransactionTime GLOB '[0-2][0-9]:[0-5][0-9]'
                  OR t.TransactionTime GLOB '[0-2][0-9]:[0-5][0-9]:[0-5][0-9]')
              AND CAST(substr(t.TransactionTime,1,2) AS INTEGER)<24
              AND (length(t.TransactionTime)=5 OR CAST(substr(t.TransactionTime,7,2) AS INTEGER)<60)
              AND length(trim(t.OperationType))>0 AND length(trim(t.GroupName))>0
              AND length(trim(t.SubgroupName))>0 AND length(trim(t.SourceBalanceExact))>0
              AND length(trim(t.ImportWarnings))=0
          ))
    ) THEN RAISE(ABORT,'bank allocation requires a complete registered transaction') END;
END;
CREATE TRIGGER TR_BankTransactions_AllocatedIdentityGuard
BEFORE UPDATE OF CustomerCode,CustomerName,TransactionDate,Direction,Amount,AmountExact,Currency ON BankTransactions
WHEN EXISTS(SELECT 1 FROM BankTransactionAllocations a WHERE a.TransactionId=OLD.TransactionId)
BEGIN
    SELECT RAISE(ABORT,'allocated bank transaction identity is immutable');
END;
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(15,@date,'Independent bank statement import, source/idempotency metadata and incomplete-row support');";
                            command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                            command.ExecuteNonQuery();
                        }

                        using (var check = connection.CreateCommand())
                        {
                            check.Transaction = transaction;
                            check.CommandText = "PRAGMA foreign_key_check";
                            using (var reader = check.ExecuteReader())
                            {
                                if (reader.Read())
                                    throw new InvalidOperationException("مهاجرت دفتر بانکی پیوندهای موجود را حفظ نکرد؛ هیچ تغییری ثبت نشد.");
                            }
                        }
                        transaction.Commit();
                    }
                }
                finally
                {
                    SetForeignKeys(connection, true);
                }
            }
            ValidateV15Objects();
        }

        private static void SetForeignKeys(SQLiteConnection connection, bool enabled)
        {
            using (var command = connection.CreateCommand())
            {
                command.CommandText = enabled ? "PRAGMA foreign_keys=ON" : "PRAGMA foreign_keys=OFF";
                command.ExecuteNonQuery();
            }
        }

        private static void ValidateV15Objects()
        {
            var missingColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "TransactionId", "CustomerCode", "CustomerName", "TransactionDate", "Direction", "Amount",
                "AmountExact", "Currency", "Bank", "Reference", "Description", "ConfirmationState", "CreatedAt",
                "UpdatedAt", "TransactionTime", "OperationType", "GroupName", "SubgroupName", "DepositExact",
                "WithdrawalExact", "SourceBalanceExact", "SourceFileName", "SourceSheet", "SourceRowNumber",
                "SourceRecordNumber", "ExternalTransactionId", "SourceKey", "SourcePayloadHash", "ImportWarnings"
            };
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA table_info(BankTransactions)";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) missingColumns.Remove(Convert.ToString(reader["name"], CultureInfo.InvariantCulture));
                if (missingColumns.Count > 0)
                    throw new InvalidOperationException("پایگاه داده نسخه ۱۵ ناقص است؛ ستون‌های واردسازی دفتر بانکی پیدا نشد: " + string.Join("، ", missingColumns) + ". نسخهٔ پشتیبان را بررسی کنید.");

                string[] objects = { "index:IX_BankTransactions_CustomerDate", "index:IX_BankTransactions_CurrencyDirection",
                    "index:UX_BankTransactions_SourceKey", "trigger:TR_BankTransactions_AllocatedIdentityGuard",
                    "trigger:TR_BankTransactionAllocations_InsertGuard", "trigger:TR_BankTransactionAllocations_RelinkGuard" };
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type=@type AND name=@name";
                foreach (string item in objects)
                {
                    string[] parts = item.Split(':');
                    command.Parameters.Clear();
                    command.Parameters.AddWithValue("@type", parts[0]);
                    command.Parameters.AddWithValue("@name", parts[1]);
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                        throw new InvalidOperationException("پایگاه داده نسخه ۱۵ ناقص است؛ ایندکس یا محافظ دفتر بانکی پیدا نشد: " + parts[1] + ". نسخهٔ پشتیبان را بررسی کنید.");
                }
            }
        }
    }
}

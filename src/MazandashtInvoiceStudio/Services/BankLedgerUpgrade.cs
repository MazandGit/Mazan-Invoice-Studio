using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    internal static class BankLedgerUpgrade
    {
        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > Database.CurrentSchemaVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخه جدیدتری است؛ این نسخه اجازه تغییر آن را ندارد.");
            if (version < 12)
                throw new InvalidOperationException("برای مهاجرت دفتر بانکی، مهاجرت‌های نسخه ۱۱ و ۱۲ باید کامل باشند.");
            if (version == 12) MigrateV13();
            else ValidateV13Objects();
        }

        private static void ValidateV13Objects()
        {
            string[] required =
            {
                "table:BankTransactions", "table:BankTransactionAllocations",
                "index:IX_BankTransactions_CustomerDate", "index:IX_BankTransactions_CurrencyDirection",
                "index:IX_BankTransactionAllocations_Transaction", "index:IX_BankTransactionAllocations_Invoice",
                "trigger:TR_BankTransactionAllocations_InsertGuard", "trigger:TR_BankTransactionAllocations_RelinkGuard",
                "trigger:TR_BankTransactions_AllocatedIdentityGuard"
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
                        throw new InvalidOperationException("پایگاه داده نسخه ۱۳ ناقص است؛ یکی از جدول‌ها، ایندکس‌ها یا محافظ‌های دفتر بانکی پیدا نشد: " + parts[1] + ". نسخهٔ پشتیبان را بررسی کنید.");
                }
            }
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

        private static void MigrateV13()
        {
            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeBankLedgerMigration-v13-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try
            {
                DatabaseBackupService.CreateBackup(backupPath);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای افزودن دفتر تراکنش‌های بانکی، تهیه نسخه پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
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
                if (version >= 13)
                {
                    transaction.Commit();
                    return;
                }
                if (version != 12)
                    throw new InvalidOperationException("برای افزودن دفتر بانکی، مهاجرت نسخه ۱۲ باید کامل باشد.");

                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"
CREATE TABLE BankTransactions(
    TransactionId TEXT PRIMARY KEY NOT NULL,
    CustomerCode TEXT NOT NULL,
    CustomerName TEXT NOT NULL DEFAULT '',
    TransactionDate TEXT NOT NULL,
    Direction TEXT NOT NULL CHECK(Direction IN ('credit','debit')),
    Amount REAL NOT NULL,
    AmountExact TEXT NOT NULL,
    Currency TEXT NOT NULL CHECK(Currency IN ('تومان','ریال')),
    Bank TEXT NOT NULL DEFAULT '',
    Reference TEXT NOT NULL DEFAULT '',
    Description TEXT NOT NULL DEFAULT '',
    ConfirmationState TEXT NOT NULL DEFAULT 'pending' CHECK(ConfirmationState IN ('pending','confirmed')),
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    CHECK(length(trim(CustomerCode)) > 0),
    CHECK(Amount > 0)
);
CREATE INDEX IX_BankTransactions_CustomerDate ON BankTransactions(CustomerCode,TransactionDate);
CREATE INDEX IX_BankTransactions_CurrencyDirection ON BankTransactions(Currency,Direction,ConfirmationState);
CREATE TABLE BankTransactionAllocations(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    TransactionId TEXT NOT NULL REFERENCES BankTransactions(TransactionId) ON DELETE RESTRICT,
    InvoiceUid TEXT NOT NULL REFERENCES Invoices(Uid) ON DELETE RESTRICT,
    Amount REAL NOT NULL CHECK(Amount > 0),
    AmountExact TEXT NOT NULL,
    IsLinked INTEGER NOT NULL DEFAULT 1 CHECK(IsLinked IN (0,1)),
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    UnlinkedAt TEXT
);
CREATE INDEX IX_BankTransactionAllocations_Transaction ON BankTransactionAllocations(TransactionId,IsLinked);
CREATE INDEX IX_BankTransactionAllocations_Invoice ON BankTransactionAllocations(InvoiceUid,IsLinked);
CREATE TRIGGER TR_BankTransactionAllocations_InsertGuard
BEFORE INSERT ON BankTransactionAllocations WHEN NEW.IsLinked=1
BEGIN
    SELECT CASE WHEN NOT EXISTS(
        SELECT 1 FROM BankTransactions t JOIN Invoices i ON i.Uid=NEW.InvoiceUid
        WHERE t.TransactionId=NEW.TransactionId AND i.Status='پیش‌نویس' AND t.CustomerCode=i.CustomerCode
    ) THEN RAISE(ABORT,'bank allocation requires a draft invoice with the same customer code') END;
END;
CREATE TRIGGER TR_BankTransactionAllocations_RelinkGuard
BEFORE UPDATE OF IsLinked,TransactionId,InvoiceUid ON BankTransactionAllocations WHEN NEW.IsLinked=1 AND OLD.IsLinked=0
BEGIN
    SELECT CASE WHEN NOT EXISTS(
        SELECT 1 FROM BankTransactions t JOIN Invoices i ON i.Uid=NEW.InvoiceUid
        WHERE t.TransactionId=NEW.TransactionId AND i.Status='پیش‌نویس' AND t.CustomerCode=i.CustomerCode
    ) THEN RAISE(ABORT,'bank allocation requires a draft invoice with the same customer code') END;
END;
CREATE TRIGGER TR_BankTransactions_AllocatedIdentityGuard
BEFORE UPDATE OF CustomerCode,CustomerName,TransactionDate,Direction,Amount,AmountExact,Currency ON BankTransactions
WHEN EXISTS(SELECT 1 FROM BankTransactionAllocations a WHERE a.TransactionId=OLD.TransactionId)
BEGIN
    SELECT RAISE(ABORT,'allocated bank transaction identity is immutable');
END;
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(13,@date,'Independent bank transaction ledger and invoice-scoped split allocations');";
                    command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    command.ExecuteNonQuery();
                }

                transaction.Commit();
            }
        }
    }
}

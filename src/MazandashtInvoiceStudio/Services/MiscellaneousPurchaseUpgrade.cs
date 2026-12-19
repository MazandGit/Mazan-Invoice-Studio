using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>v17 adds single-total miscellaneous purchase documents and explicit bank allocations.</summary>
    internal static class MiscellaneousPurchaseUpgrade
    {
        internal const int Version = 17;

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > Database.CurrentSchemaVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخهٔ جدیدتری است؛ این نسخه اجازهٔ تغییر آن را ندارد.");
            if (version < 16)
                throw new InvalidOperationException("برای افزودن اسناد خرید متفرقه، مهاجرت دفتر سبد نسخهٔ ۱۶ باید کامل باشد.");
            if (version == 16) MigrateV17();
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

        private static void MigrateV17()
        {
            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeMiscPurchaseLedger-v17-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try
            {
                DatabaseBackupService.CreateBackup(backupPath);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای افزودن دفتر خرید متفرقه، تهیهٔ نسخهٔ پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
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
                if (version != 16)
                    throw new InvalidOperationException("برای ایجاد دفتر خرید متفرقه، مهاجرت نسخهٔ ۱۶ باید کامل باشد.");

                command.CommandText = @"
CREATE TABLE MiscellaneousPurchaseDocuments(
    Uid TEXT PRIMARY KEY NOT NULL,
    DocumentNumber TEXT NOT NULL UNIQUE,
    IssueDate TEXT NOT NULL,
    Description TEXT NOT NULL,
    Total REAL NOT NULL CHECK(Total>0),
    TotalExact TEXT NOT NULL CHECK(CAST(TotalExact AS REAL)>0),
    Currency TEXT NOT NULL CHECK(Currency IN ('تومان','ریال')),
    CustomerCode TEXT NOT NULL DEFAULT '',
    CustomerNameSnapshot TEXT NOT NULL DEFAULT '',
    Notes TEXT NOT NULL DEFAULT '',
    Status TEXT NOT NULL CHECK(Status IN ('پیش‌نویس','صادرشده')),
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    CHECK(length(trim(DocumentNumber))>0),
    CHECK(length(trim(Description))>0),
    CHECK(length(trim(IssueDate))=10)
);
CREATE INDEX IX_MiscellaneousPurchaseDocuments_StatusDate
    ON MiscellaneousPurchaseDocuments(Status,IssueDate DESC,DocumentNumber DESC);
CREATE INDEX IX_MiscellaneousPurchaseDocuments_CustomerDate
    ON MiscellaneousPurchaseDocuments(CustomerCode,IssueDate DESC);
CREATE TABLE MiscellaneousPurchasePayments(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    DocumentUid TEXT NOT NULL REFERENCES MiscellaneousPurchaseDocuments(Uid) ON DELETE CASCADE,
    Method TEXT NOT NULL,
    Amount REAL NOT NULL CHECK(Amount>0),
    AmountExact TEXT NOT NULL CHECK(CAST(AmountExact AS REAL)>0),
    PaymentDate TEXT,
    DueDate TEXT,
    Bank TEXT NOT NULL DEFAULT '',
    TrackingCode TEXT NOT NULL DEFAULT '',
    ChequeNumber TEXT NOT NULL DEFAULT '',
    Notes TEXT NOT NULL DEFAULT '',
    ConfirmationState TEXT NOT NULL CHECK(ConfirmationState IN ('pending','confirmed')),
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    CHECK(length(trim(Method))>0)
);
CREATE INDEX IX_MiscPurchasePayments_Document ON MiscellaneousPurchasePayments(DocumentUid,Id);
CREATE INDEX IX_MiscPurchasePayments_StateDate ON MiscellaneousPurchasePayments(ConfirmationState,PaymentDate,DueDate);
CREATE TABLE MiscPurchaseBankAllocations(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    TransactionId TEXT NOT NULL REFERENCES BankTransactions(TransactionId) ON DELETE RESTRICT,
    DocumentUid TEXT NOT NULL REFERENCES MiscellaneousPurchaseDocuments(Uid) ON DELETE RESTRICT,
    Amount REAL NOT NULL CHECK(Amount>0),
    AmountExact TEXT NOT NULL CHECK(CAST(AmountExact AS REAL)>0),
    IsLinked INTEGER NOT NULL DEFAULT 1 CHECK(IsLinked IN (0,1)),
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    UnlinkedAt TEXT
);
CREATE INDEX IX_MiscPurchaseBankAllocations_Transaction ON MiscPurchaseBankAllocations(TransactionId,IsLinked);
CREATE INDEX IX_MiscPurchaseBankAllocations_Document ON MiscPurchaseBankAllocations(DocumentUid,IsLinked);
DROP TRIGGER IF EXISTS TR_BankTransactionAllocations_InsertGuard;
DROP TRIGGER IF EXISTS TR_BankTransactionAllocations_RelinkGuard;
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
    SELECT CASE WHEN
        COALESCE((SELECT SUM(CAST(CASE WHEN length(trim(a.AmountExact))=0 THEN a.Amount ELSE a.AmountExact END AS REAL))
                  FROM BankTransactionAllocations a WHERE a.TransactionId=NEW.TransactionId AND a.IsLinked=1),0)+
        COALESCE((SELECT SUM(CAST(CASE WHEN length(trim(a.AmountExact))=0 THEN a.Amount ELSE a.AmountExact END AS REAL))
                  FROM MiscPurchaseBankAllocations a WHERE a.TransactionId=NEW.TransactionId AND a.IsLinked=1),0)+
        CAST(CASE WHEN length(trim(NEW.AmountExact))=0 THEN NEW.Amount ELSE NEW.AmountExact END AS REAL)>
        COALESCE((SELECT CAST(CASE WHEN length(trim(t.AmountExact))=0 THEN t.Amount ELSE t.AmountExact END AS REAL)
                  FROM BankTransactions t WHERE t.TransactionId=NEW.TransactionId),0)+0.00000001
    THEN RAISE(ABORT,'bank transaction allocation exceeds its free amount') END;
END;
CREATE TRIGGER TR_BankTransactionAllocations_RelinkGuard
BEFORE UPDATE OF IsLinked,TransactionId,InvoiceUid,Amount,AmountExact ON BankTransactionAllocations
WHEN NEW.IsLinked=1 AND (OLD.IsLinked=0 OR NEW.TransactionId<>OLD.TransactionId OR NEW.InvoiceUid<>OLD.InvoiceUid
    OR NEW.Amount<>OLD.Amount OR NEW.AmountExact<>OLD.AmountExact)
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
    SELECT CASE WHEN
        COALESCE((SELECT SUM(CAST(CASE WHEN length(trim(a.AmountExact))=0 THEN a.Amount ELSE a.AmountExact END AS REAL))
                  FROM BankTransactionAllocations a WHERE a.TransactionId=NEW.TransactionId AND a.IsLinked=1 AND a.Id<>OLD.Id),0)+
        COALESCE((SELECT SUM(CAST(CASE WHEN length(trim(a.AmountExact))=0 THEN a.Amount ELSE a.AmountExact END AS REAL))
                  FROM MiscPurchaseBankAllocations a WHERE a.TransactionId=NEW.TransactionId AND a.IsLinked=1),0)+
        CAST(CASE WHEN length(trim(NEW.AmountExact))=0 THEN NEW.Amount ELSE NEW.AmountExact END AS REAL)>
        COALESCE((SELECT CAST(CASE WHEN length(trim(t.AmountExact))=0 THEN t.Amount ELSE t.AmountExact END AS REAL)
                  FROM BankTransactions t WHERE t.TransactionId=NEW.TransactionId),0)+0.00000001
    THEN RAISE(ABORT,'bank transaction allocation exceeds its free amount') END;
END;
DROP TRIGGER IF EXISTS TR_BankTransactions_AllocatedIdentityGuard;
CREATE TRIGGER TR_BankTransactions_AllocatedIdentityGuard
BEFORE UPDATE OF CustomerCode,CustomerName,TransactionDate,Direction,Amount,AmountExact,Currency ON BankTransactions
WHEN EXISTS(SELECT 1 FROM BankTransactionAllocations a WHERE a.TransactionId=OLD.TransactionId)
  OR EXISTS(SELECT 1 FROM MiscPurchaseBankAllocations a WHERE a.TransactionId=OLD.TransactionId)
BEGIN
    SELECT RAISE(ABORT,'allocated bank transaction identity is immutable');
END;
CREATE TRIGGER TR_MiscPurchaseBankAllocations_InsertGuard
BEFORE INSERT ON MiscPurchaseBankAllocations WHEN NEW.IsLinked=1
BEGIN
    SELECT CASE WHEN NOT EXISTS(
        SELECT 1 FROM BankTransactions t
        JOIN MiscellaneousPurchaseDocuments d ON d.Uid=NEW.DocumentUid
        JOIN Customers c ON c.Code=t.CustomerCode
        WHERE t.TransactionId=NEW.TransactionId AND d.Status='صادرشده'
          AND length(trim(d.CustomerCode))>0 AND t.CustomerCode=d.CustomerCode
          AND t.Currency=d.Currency AND t.Direction='debit'
          AND t.TransactionDate IS NOT NULL
          AND t.Amount>0 AND t.Currency IN ('تومان','ریال')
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
    ) THEN RAISE(ABORT,'miscellaneous purchase allocation requires a complete same-party debit transaction') END;
    SELECT CASE WHEN
        COALESCE((SELECT SUM(CAST(CASE WHEN length(trim(a.AmountExact))=0 THEN a.Amount ELSE a.AmountExact END AS REAL))
                  FROM BankTransactionAllocations a WHERE a.TransactionId=NEW.TransactionId AND a.IsLinked=1),0)+
        COALESCE((SELECT SUM(CAST(CASE WHEN length(trim(a.AmountExact))=0 THEN a.Amount ELSE a.AmountExact END AS REAL))
                  FROM MiscPurchaseBankAllocations a WHERE a.TransactionId=NEW.TransactionId AND a.IsLinked=1),0)+
        CAST(NEW.AmountExact AS REAL)>
        COALESCE((SELECT CAST(CASE WHEN length(trim(t.AmountExact))=0 THEN t.Amount ELSE t.AmountExact END AS REAL)
                  FROM BankTransactions t WHERE t.TransactionId=NEW.TransactionId),0)+0.00000001
    THEN RAISE(ABORT,'bank transaction allocation exceeds its free amount') END;
END;
CREATE TRIGGER TR_MiscPurchaseBankAllocations_RelinkGuard
BEFORE UPDATE OF IsLinked,TransactionId,DocumentUid,Amount,AmountExact ON MiscPurchaseBankAllocations
WHEN NEW.IsLinked=1 AND (OLD.IsLinked=0 OR NEW.TransactionId<>OLD.TransactionId OR NEW.DocumentUid<>OLD.DocumentUid
    OR NEW.Amount<>OLD.Amount OR NEW.AmountExact<>OLD.AmountExact)
BEGIN
    SELECT CASE WHEN NOT EXISTS(
        SELECT 1 FROM BankTransactions t
        JOIN MiscellaneousPurchaseDocuments d ON d.Uid=NEW.DocumentUid
        JOIN Customers c ON c.Code=t.CustomerCode
        WHERE t.TransactionId=NEW.TransactionId AND d.Status='صادرشده'
          AND length(trim(d.CustomerCode))>0 AND t.CustomerCode=d.CustomerCode
          AND t.Currency=d.Currency AND t.Direction='debit'
          AND t.TransactionDate IS NOT NULL AND t.Amount>0
          AND t.Currency IN ('تومان','ریال') AND t.ConfirmationState IN ('pending','confirmed')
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
    ) THEN RAISE(ABORT,'miscellaneous purchase allocation requires a complete same-party debit transaction') END;
    SELECT CASE WHEN
        COALESCE((SELECT SUM(CAST(CASE WHEN length(trim(a.AmountExact))=0 THEN a.Amount ELSE a.AmountExact END AS REAL))
                  FROM BankTransactionAllocations a WHERE a.TransactionId=NEW.TransactionId AND a.IsLinked=1),0)+
        COALESCE((SELECT SUM(CAST(CASE WHEN length(trim(a.AmountExact))=0 THEN a.Amount ELSE a.AmountExact END AS REAL))
                  FROM MiscPurchaseBankAllocations a WHERE a.TransactionId=NEW.TransactionId AND a.IsLinked=1 AND a.Id<>OLD.Id),0)+
        CAST(NEW.AmountExact AS REAL)>
        COALESCE((SELECT CAST(CASE WHEN length(trim(t.AmountExact))=0 THEN t.Amount ELSE t.AmountExact END AS REAL)
                  FROM BankTransactions t WHERE t.TransactionId=NEW.TransactionId),0)+0.00000001
    THEN RAISE(ABORT,'bank transaction allocation exceeds its free amount') END;
END;
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(17,@date,'Independent single-total miscellaneous purchase documents, settlements and explicit bank allocations');";
                command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
                ValidateObjects(connection, transaction);
                command.CommandText = "PRAGMA foreign_key_check";
                using (var reader = command.ExecuteReader())
                    if (reader.Read()) throw new InvalidOperationException("مهاجرت دفتر خرید متفرقه پیوندهای موجود پایگاه داده را حفظ نکرد؛ هیچ تغییری ثبت نشد.");
                transaction.Commit();
            }
            ValidateObjects();
        }

        private static void ValidateObjects(SQLiteConnection connection = null, SQLiteTransaction transaction = null)
        {
            string[] required =
            {
                "table:MiscellaneousPurchaseDocuments", "table:MiscellaneousPurchasePayments", "table:MiscPurchaseBankAllocations",
                "index:IX_MiscellaneousPurchaseDocuments_StatusDate", "index:IX_MiscellaneousPurchaseDocuments_CustomerDate",
                "index:IX_MiscPurchasePayments_Document", "index:IX_MiscPurchasePayments_StateDate",
                "index:IX_MiscPurchaseBankAllocations_Transaction", "index:IX_MiscPurchaseBankAllocations_Document",
                "trigger:TR_BankTransactionAllocations_InsertGuard", "trigger:TR_BankTransactionAllocations_RelinkGuard",
                "trigger:TR_BankTransactions_AllocatedIdentityGuard", "trigger:TR_MiscPurchaseBankAllocations_InsertGuard",
                "trigger:TR_MiscPurchaseBankAllocations_RelinkGuard"
            };
            bool ownsConnection = connection == null;
            if (ownsConnection) connection = Database.Open();
            try
            {
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type=@type AND name=@name";
                    foreach (string item in required)
                    {
                        string[] parts = item.Split(':');
                        command.Parameters.Clear();
                        command.Parameters.AddWithValue("@type", parts[0]);
                        command.Parameters.AddWithValue("@name", parts[1]);
                        if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                            throw new InvalidOperationException("پایگاه داده نسخهٔ ۱۷ ناقص است؛ شیء دفتر خرید متفرقه پیدا نشد: " + parts[1] + ". نسخهٔ پشتیبان را بررسی کنید.");
                    }
                }
            }
            finally
            {
                if (ownsConnection) connection.Dispose();
            }
        }
    }
}

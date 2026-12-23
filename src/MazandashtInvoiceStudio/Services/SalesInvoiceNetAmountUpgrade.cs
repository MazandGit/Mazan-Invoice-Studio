using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>v23 stores independent sale amounts, snapshots them at issuance, and removes sales-only bank allocations.</summary>
    internal static class SalesInvoiceNetAmountUpgrade
    {
        internal const int Version = 23;

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > Database.CurrentSchemaVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخهٔ جدیدتری است؛ این نسخه اجازهٔ تغییر آن را ندارد.");
            if (version < MiscellaneousPurchaseEvidenceUpgrade.Version)
                throw new InvalidOperationException("برای ثبت مبلغ مستقل فروش، مهاجرت نسخهٔ ۲۲ باید کامل باشد.");
            if (version < Version) MigrateV23(version);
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

        private static void MigrateV23(int expectedVersion)
        {
            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeSalesInvoiceNetAmount-v23-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try { DatabaseBackupService.CreateBackup(backupPath); }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای ثبت مبلغ مستقل فروش و جداکردن تخصیص بانکی از فاکتورهای فروش، تهیهٔ پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
            }

            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(System.Data.IsolationLevel.Serializable))
            {
                using (var versionCommand = connection.CreateCommand())
                {
                    versionCommand.Transaction = transaction;
                    versionCommand.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    int version = Convert.ToInt32(versionCommand.ExecuteScalar(), CultureInfo.InvariantCulture);
                    if (version > Database.CurrentSchemaVersion)
                        throw new InvalidOperationException("پایگاه داده هنگام مهاجرت به نسخهٔ جدیدتری تغییر کرد؛ این نسخه اجازهٔ تغییر آن را ندارد.");
                    if (version >= Version)
                    {
                        transaction.Commit();
                        ValidateObjects();
                        return;
                    }
                    if (version != expectedVersion || version != MiscellaneousPurchaseEvidenceUpgrade.Version)
                        throw new InvalidOperationException("نسخهٔ پایگاه داده هنگام مهاجرت مبلغ مستقل فروش تغییر کرد؛ برنامه را دوباره اجرا کنید.");
                }

                Execute(connection, transaction, @"ALTER TABLE Invoices ADD COLUMN InvoiceKind TEXT NOT NULL DEFAULT 'unknown'
CHECK(InvoiceKind IN ('sale','purchase','unknown'));
ALTER TABLE Invoices ADD COLUMN ManualNetAmountExact TEXT;
ALTER TABLE Invoices ADD COLUMN InvoiceAmountSnapshotExact TEXT;
CREATE INDEX IF NOT EXISTS IX_Invoices_SalesBalance_Date ON Invoices(InvoiceKind,Status,IssueDate,CustomerCode);
CREATE INDEX IF NOT EXISTS IX_Payments_SalesBalance ON Payments(InvoiceUid,ConfirmationState,PaymentDate,DueDate);
CREATE INDEX IF NOT EXISTS IX_BankTransactions_SalesBalance ON BankTransactions(CustomerCode,Currency,TransactionDate,Direction,ConfirmationState);");

                var invoiceKinds = new List<Tuple<string, string>>();
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT Uid,OptionsJson FROM Invoices ORDER BY Uid";
                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            string uid = reader.GetString(0);
                            string optionsJson = reader.IsDBNull(1) ? null : reader.GetString(1);
                            InvoiceOptions options = null;
                            if (!string.IsNullOrWhiteSpace(optionsJson))
                            {
                                try { options = InvoiceOptions.FromJson(optionsJson); }
                                catch (Exception ex)
                                {
                                    throw new InvalidOperationException("گزینه‌های فاکتور «" + uid + "» خوانده نشد؛ مهاجرت برای حفظ داده‌ها متوقف شد.", ex);
                                }
                            }
                            string kind = options != null && !options.KindUnconfirmed &&
                                string.Equals(options.Kind, "purchase", StringComparison.Ordinal) ? "purchase" :
                                options != null && !options.KindUnconfirmed &&
                                string.Equals(options.Kind, "sale", StringComparison.Ordinal) ? "sale" : "unknown";
                            invoiceKinds.Add(Tuple.Create(uid, kind));
                        }
                    }
                }
                foreach (Tuple<string, string> entry in invoiceKinds)
                    Execute(connection, transaction, "UPDATE Invoices SET InvoiceKind=@kind WHERE Uid=@uid",
                        ("@kind", entry.Item2), ("@uid", entry.Item1));

                string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                var salesInvoiceUids = new List<string>();
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT Uid FROM Invoices WHERE InvoiceKind='sale' ORDER BY Uid";
                    using (var reader = command.ExecuteReader())
                        while (reader.Read()) salesInvoiceUids.Add(reader.GetString(0));
                }

                foreach (string invoiceUid in salesInvoiceUids)
                {
                    int unlinked;
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = "UPDATE BankTransactionAllocations SET IsLinked=0,UnlinkedAt=@now,UpdatedAt=@now WHERE InvoiceUid=@uid AND IsLinked=1";
                        command.Parameters.AddWithValue("@now", now);
                        command.Parameters.AddWithValue("@uid", invoiceUid);
                        unlinked = command.ExecuteNonQuery();
                    }
                    if (unlinked > 0)
                    {
                        using (var command = connection.CreateCommand())
                        {
                            command.Transaction = transaction;
                            command.CommandText = @"INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt)
VALUES(@uid,'SALES_BANK_ALLOCATIONS_DETACHED_V23',@details,@now)";
                            command.Parameters.AddWithValue("@uid", invoiceUid);
                            command.Parameters.AddWithValue("@details", unlinked.ToString(CultureInfo.InvariantCulture) +
                                " تخصیص بانکی مستقیم قدیمی از فاکتور فروش غیرفعال شد؛ ردیف‌های اصلی تخصیص حذف نشده‌اند و مانده از جمع حساب طرف‌حساب محاسبه می‌شود.");
                            command.Parameters.AddWithValue("@now", now);
                            command.ExecuteNonQuery();
                        }
                    }
                }

                Execute(connection, transaction, @"DROP TRIGGER IF EXISTS TR_BankTransactionAllocations_InsertGuard;
DROP TRIGGER IF EXISTS TR_BankTransactionAllocations_RelinkGuard;
CREATE TRIGGER TR_BankTransactionAllocations_InsertGuard
BEFORE INSERT ON BankTransactionAllocations WHEN NEW.IsLinked=1
BEGIN
    SELECT CASE WHEN NOT EXISTS(
        SELECT 1 FROM BankTransactions t
        JOIN Invoices i ON i.Uid=NEW.InvoiceUid
        JOIN Customers c ON c.Code=t.CustomerCode
        WHERE t.TransactionId=NEW.TransactionId AND i.Status='پیش‌نویس' AND i.InvoiceKind='purchase'
          AND t.CustomerCode=i.CustomerCode AND t.Direction='debit'
          AND t.TransactionDate IS NOT NULL AND length(trim(t.CustomerCode))>0 AND length(trim(t.CustomerName))>0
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
    ) THEN RAISE(ABORT,'bank allocation requires a complete registered transaction and draft purchase invoice') END;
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
        WHERE t.TransactionId=NEW.TransactionId AND i.Status='پیش‌نویس' AND i.InvoiceKind='purchase'
          AND t.CustomerCode=i.CustomerCode AND t.Direction='debit'
          AND t.TransactionDate IS NOT NULL AND length(trim(t.CustomerCode))>0 AND length(trim(t.CustomerName))>0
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
    ) THEN RAISE(ABORT,'bank allocation requires a complete registered transaction and draft purchase invoice') END;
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
CREATE TRIGGER TR_Invoices_SaleAllocationGuard
BEFORE UPDATE OF InvoiceKind,Status ON Invoices
WHEN NEW.InvoiceKind='sale' AND EXISTS(
    SELECT 1 FROM BankTransactionAllocations a WHERE a.InvoiceUid=NEW.Uid AND a.IsLinked=1
)
BEGIN
    SELECT RAISE(ABORT,'sales invoices cannot have direct bank allocations');
END;");

                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(23,@date,'Store independent sale invoice amounts and issuance snapshots; aggregate receipts by customer; disable direct bank allocations to sales')";
                    command.Parameters.AddWithValue("@date", now);
                    command.ExecuteNonQuery();
                }

                ValidateObjects(connection, transaction);
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "PRAGMA foreign_key_check";
                    using (var reader = command.ExecuteReader())
                        if (reader.Read()) throw new InvalidOperationException("مهاجرت مبلغ مستقل فروش پیوندهای پایگاه داده را حفظ نکرد؛ هیچ تغییری ثبت نشد.");
                }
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
                var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "PRAGMA table_info('Invoices')";
                    using (var reader = command.ExecuteReader())
                        while (reader.Read()) columns.Add(Convert.ToString(reader["name"], CultureInfo.InvariantCulture));
                }
                foreach (string name in new[] { "InvoiceKind", "ManualNetAmountExact", "InvoiceAmountSnapshotExact" })
                    if (!columns.Contains(name)) throw new InvalidOperationException("پایگاه دادهٔ نسخهٔ ۲۳ ستون «" + name + "» را ندارد.");

                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name IN ('IX_Invoices_SalesBalance_Date','IX_Payments_SalesBalance','IX_BankTransactions_SalesBalance')";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 3)
                        throw new InvalidOperationException("پایگاه دادهٔ نسخهٔ ۲۳ شاخص‌های گزارش ماندهٔ فروش را ندارد.");
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='trigger' AND name IN ('TR_BankTransactionAllocations_InsertGuard','TR_BankTransactionAllocations_RelinkGuard','TR_Invoices_SaleAllocationGuard')";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 3)
                        throw new InvalidOperationException("پایگاه دادهٔ نسخهٔ ۲۳ محافظ تخصیص بانکی فروش را ندارد.");
                    command.CommandText = "SELECT COUNT(*) FROM BankTransactionAllocations a JOIN Invoices i ON i.Uid=a.InvoiceUid WHERE i.InvoiceKind='sale' AND a.IsLinked=1";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 0)
                        throw new InvalidOperationException("تخصیص بانکی فعال برای فاکتور فروش باقی مانده است.");
                    command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) < Version)
                        throw new InvalidOperationException("نشانگر مهاجرت نسخهٔ ۲۳ ثبت نشده است.");
                }
            }
            finally
            {
                if (ownsConnection) connection.Dispose();
            }
        }

        private static void Execute(SQLiteConnection connection, SQLiteTransaction transaction, string sql,
            params (string, object)[] parameters)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = sql;
                foreach (var parameter in parameters)
                    command.Parameters.AddWithValue(parameter.Item1, parameter.Item2 ?? DBNull.Value);
                command.ExecuteNonQuery();
            }
        }
    }
}

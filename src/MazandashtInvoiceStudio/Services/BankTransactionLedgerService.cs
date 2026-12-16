using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// The independent bank-statement ledger and invoice-scoped allocations.
    /// Invoice-owned Payments are deliberately not read or changed here.
    /// </summary>
    public static class BankTransactionLedgerService
    {
        public static string DirectionForKind(string kind)
        {
            if (kind == "purchase") return "debit";
            if (kind == "sale") return "credit";
            throw new InvalidOperationException("نوع خرید یا فروش فاکتور برای تطبیق تراکنش بانکی مشخص نیست.");
        }

        public static List<BankTransaction> LoadAll()
        {
            using (var connection = Database.Open())
                return ReadTransactions(connection, null, null, null, null, "");
        }

        /// <summary>
        /// Returns only same-party, same-currency and invoice-direction rows with a positive free remainder.
        /// Linked-to-this-invoice amounts remain visible for context; only their free remainder is offered.
        /// </summary>
        public static List<BankTransaction> LoadEligible(string customerCode, string currency, string kind, string invoiceUid)
        {
            if (string.IsNullOrWhiteSpace(customerCode) || (currency != "تومان" && currency != "ریال"))
                return new List<BankTransaction>();
            string direction = DirectionForKind(kind);
            using (var connection = Database.Open())
                return ReadTransactions(connection, null, customerCode, currency, direction, invoiceUid ?? "")
                    .Where(transaction => transaction.CanAllocate && transaction.AvailableAmount > 0m)
                    .ToList();
        }

        public static List<BankTransactionAllocation> LoadAllocations(string invoiceUid)
        {
            if (string.IsNullOrWhiteSpace(invoiceUid)) return new List<BankTransactionAllocation>();
            using (var connection = Database.Open())
                return LoadAllocations(connection, null, invoiceUid);
        }

        public static List<string> LoadActiveInvoiceUids(string transactionId)
        {
            if (string.IsNullOrWhiteSpace(transactionId)) return new List<string>();
            var result = new List<string>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT DISTINCT InvoiceUid FROM BankTransactionAllocations WHERE TransactionId=@id AND IsLinked=1 ORDER BY InvoiceUid";
                command.Parameters.AddWithValue("@id", transactionId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) result.Add(reader.GetString(0));
            }
            return result;
        }

        internal static List<BankTransactionAllocation> LoadAllocations(SQLiteConnection connection, SQLiteTransaction transaction, string invoiceUid)
        {
            var result = new List<BankTransactionAllocation>();
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT a.Id,a.TransactionId,a.InvoiceUid,i.InvoiceNumber,t.CustomerCode,t.TransactionDate,
 t.Direction,COALESCE(a.AmountExact,CAST(a.Amount AS TEXT)),t.Currency,t.Bank,t.Reference,t.Description,t.ConfirmationState,a.IsLinked
FROM BankTransactionAllocations a
JOIN BankTransactions t ON t.TransactionId=a.TransactionId
JOIN Invoices i ON i.Uid=a.InvoiceUid
WHERE a.InvoiceUid=@uid AND a.IsLinked=1
ORDER BY t.TransactionDate,a.Id";
                command.Parameters.AddWithValue("@uid", invoiceUid);
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) result.Add(ReadAllocation(reader));
            }
            return result;
        }

        internal static List<BankTransactionAllocation> LoadAllActiveAllocations(SQLiteConnection connection, SQLiteTransaction transaction)
        {
            var result = new List<BankTransactionAllocation>();
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT a.Id,a.TransactionId,a.InvoiceUid,i.InvoiceNumber,t.CustomerCode,t.TransactionDate,
 t.Direction,COALESCE(a.AmountExact,CAST(a.Amount AS TEXT)),t.Currency,t.Bank,t.Reference,t.Description,t.ConfirmationState,a.IsLinked
FROM BankTransactionAllocations a
JOIN BankTransactions t ON t.TransactionId=a.TransactionId
JOIN Invoices i ON i.Uid=a.InvoiceUid
WHERE a.IsLinked=1
ORDER BY t.TransactionDate,a.Id";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) result.Add(ReadAllocation(reader));
            }
            return result;
        }

        /// <summary>Reloads the transaction-side state for an invoice without touching its Payments.</summary>
        public static void RefreshInvoiceAllocations(Invoice invoice)
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));
            invoice.BankTransactionAllocations.Clear();
            foreach (BankTransactionAllocation allocation in LoadAllocations(invoice.Uid))
                invoice.BankTransactionAllocations.Add(allocation);
        }

        internal static void ValidateInvoiceAllocations(SQLiteConnection connection, SQLiteTransaction transaction, Invoice invoice)
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT t.CustomerCode,t.Currency,t.Direction
FROM BankTransactionAllocations a JOIN BankTransactions t ON t.TransactionId=a.TransactionId
WHERE a.InvoiceUid=@uid AND a.IsLinked=1";
                command.Parameters.AddWithValue("@uid", invoice.Uid);
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (invoice.Options.KindUnconfirmed ||
                            !string.Equals(reader.GetString(0), invoice.CustomerCode ?? "", StringComparison.Ordinal) ||
                            !string.Equals(reader.GetString(1), invoice.Options.Currency ?? "", StringComparison.Ordinal) ||
                            !string.Equals(reader.GetString(2), DirectionForKind(invoice.Options.Kind), StringComparison.Ordinal))
                            throw new InvalidOperationException("طرف حساب، واحد پول یا نوع فاکتور با تخصیص بانکی پیوندخورده سازگار نیست؛ ابتدا تخصیص را لغو کنید.");
                    }
                }
            }
        }

        /// <summary>
        /// Adds or edits a bank-ledger record. Monetary identity is locked after any allocation history;
        /// its confirmation state and descriptive bank/reference fields can still be updated explicitly.
        /// </summary>
        public static string Save(BankTransaction transaction)
        {
            if (transaction == null) throw new ArgumentNullException(nameof(transaction));
            if (transaction.IsImported)
                throw new InvalidOperationException("ردیف واردشده از فایل از فرم ثبت دستی ویرایش نمی‌شود؛ برای جلوگیری از حذف فرادادهٔ مبدأ، آن را از مسیر واردسازی بازبینی کنید.");
            Validate(transaction);
            transaction.AmountExact = Exact(transaction.Amount);
            string backup = DatabaseBackupService.CreateBackup();
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            bool isNew = string.IsNullOrWhiteSpace(transaction.TransactionId);
            if (isNew) transaction.TransactionId = Guid.NewGuid().ToString("N");

            using (var connection = Database.Open())
            using (var tx = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string customerName;
                using (var customer = connection.CreateCommand())
                {
                    customer.Transaction = tx;
                    customer.CommandText = "SELECT Name FROM Customers WHERE Code=@code";
                    customer.Parameters.AddWithValue("@code", transaction.CustomerCode.Trim());
                    customerName = Convert.ToString(customer.ExecuteScalar(), CultureInfo.InvariantCulture);
                }
                if (string.IsNullOrWhiteSpace(customerName))
                    throw new InvalidOperationException("کد طرف حساب در اطلاعات پایه پیدا نشد؛ ابتدا یک طرف حساب ثبت کنید.");

                string oldCustomerCode = null, oldDate = null, oldDirection = null, oldAmount = null, oldCurrency = null, oldUpdatedAt = null;
                bool exists = false;
                int allocationHistory = 0;
                using (var existing = connection.CreateCommand())
                {
                    existing.Transaction = tx;
                    existing.CommandText = @"SELECT CustomerCode,TransactionDate,Direction,AmountExact,Currency,UpdatedAt,
 (SELECT COUNT(*) FROM BankTransactionAllocations a WHERE a.TransactionId=BankTransactions.TransactionId)
FROM BankTransactions WHERE TransactionId=@id";
                    existing.Parameters.AddWithValue("@id", transaction.TransactionId);
                    using (var reader = existing.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            exists = true;
                            oldCustomerCode = reader.GetString(0);
                            oldDate = reader.IsDBNull(1) ? "" : reader.GetString(1);
                            oldDirection = reader.GetString(2);
                            oldAmount = reader.GetString(3);
                            oldCurrency = reader.GetString(4);
                            oldUpdatedAt = reader.GetString(5);
                            allocationHistory = reader.GetInt32(6);
                        }
                    }
                }

                if (!isNew && !exists)
                    throw new InvalidOperationException("تراکنش بانکی انتخاب‌شده دیگر وجود ندارد؛ دفتر را بازخوانی کنید.");
                if (isNew && exists)
                    throw new InvalidOperationException("شناسه تراکنش بانکی تکراری است.");
                if (exists && (string.IsNullOrWhiteSpace(transaction.UpdatedAt) ||
                    !string.Equals(oldUpdatedAt, transaction.UpdatedAt, StringComparison.Ordinal)))
                    throw new InvalidOperationException("این تراکنش بانکی از زمان بارگذاری تغییر کرده است؛ دفتر را بازخوانی کنید تا تغییر همزمان از بین نرود.");

                if (exists && allocationHistory > 0 &&
                    (!string.Equals(oldCustomerCode, transaction.CustomerCode.Trim(), StringComparison.Ordinal) ||
                     !string.Equals(oldDate, DateText(transaction.TransactionDate), StringComparison.Ordinal) ||
                     !string.Equals(oldDirection, transaction.Direction, StringComparison.Ordinal) ||
                     ParseDecimal(oldAmount) != transaction.Amount ||
                     !string.Equals(oldCurrency, transaction.Currency, StringComparison.Ordinal)))
                    throw new InvalidOperationException("مبلغ، تاریخ، طرف حساب، جهت و واحد پول تراکنشی که سابقهٔ تخصیص دارد قابل تغییر نیست؛ برای اصلاح، ردیف اصلاحی جداگانه بسازید.");

                if (isNew)
                {
                    Execute(connection, tx, @"INSERT INTO BankTransactions
(TransactionId,CustomerCode,CustomerName,TransactionDate,Direction,Amount,AmountExact,Currency,Bank,Reference,Description,ConfirmationState,CreatedAt,UpdatedAt)
VALUES(@id,@code,@name,@date,@direction,@amount,@exact,@currency,@bank,@reference,@description,@state,@now,@now)",
                        ("@id", transaction.TransactionId), ("@code", transaction.CustomerCode.Trim()), ("@name", customerName),
                        ("@date", DateText(transaction.TransactionDate)), ("@direction", transaction.Direction),
                        ("@amount", transaction.Amount), ("@exact", Exact(transaction.Amount)), ("@currency", transaction.Currency),
                        ("@bank", transaction.Bank), ("@reference", transaction.Reference), ("@description", transaction.Description),
                        ("@state", transaction.ConfirmationState), ("@now", now));
                }
                else if (allocationHistory > 0)
                {
                    Execute(connection, tx, @"UPDATE BankTransactions SET Bank=@bank,Reference=@reference,Description=@description,
ConfirmationState=@state,UpdatedAt=@now WHERE TransactionId=@id",
                        ("@id", transaction.TransactionId), ("@bank", transaction.Bank), ("@reference", transaction.Reference),
                        ("@description", transaction.Description), ("@state", transaction.ConfirmationState), ("@now", now));
                }
                else
                {
                    Execute(connection, tx, @"UPDATE BankTransactions SET CustomerCode=@code,CustomerName=@name,TransactionDate=@date,
Direction=@direction,Amount=@amount,AmountExact=@exact,Currency=@currency,Bank=@bank,Reference=@reference,
Description=@description,ConfirmationState=@state,UpdatedAt=@now WHERE TransactionId=@id",
                        ("@id", transaction.TransactionId), ("@code", transaction.CustomerCode.Trim()), ("@name", customerName),
                        ("@date", DateText(transaction.TransactionDate)), ("@direction", transaction.Direction),
                        ("@amount", transaction.Amount), ("@exact", Exact(transaction.Amount)), ("@currency", transaction.Currency),
                        ("@bank", transaction.Bank), ("@reference", transaction.Reference), ("@description", transaction.Description),
                        ("@state", transaction.ConfirmationState), ("@now", now));
                }

                transaction.UpdatedAt = now;
                TouchLinkedInvoices(connection, tx, transaction.TransactionId, now);
                WriteEvent(connection, tx, now, isNew ? "BANK_TX_CREATE" : "BANK_TX_EDIT", "BankTransaction", transaction.TransactionId,
                    (isNew ? "تراکنش بانکی جدید" : "ویرایش تراکنش بانکی") + " | مبلغ=" + Exact(transaction.Amount) + " " + transaction.Currency + " | وضعیت=" + transaction.ConfirmationState);
                tx.Commit();
            }
            return backup;
        }

        /// <summary>
        /// Saves a row edited in the independent ledger without changing its imported-source
        /// identity. Active invoice allocations lock the whole row; any allocation history
        /// continues to lock the financial identity enforced by the database trigger.
        /// </summary>
        public static string UpdateFromLedger(BankTransaction item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            ValidateLedgerEdit(item);
            item.AmountExact = Exact(item.Amount);
            string expectedUpdatedAt = item.UpdatedAt ?? "";
            if (expectedUpdatedAt.Length == 0)
                throw new InvalidOperationException("زمان نسخهٔ تراکنش موجود نیست؛ دفتر را بازخوانی کنید.");

            string backup = DatabaseBackupService.CreateBackup();
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var tx = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string oldCustomerCode = "", oldDate = "", oldDirection = "", oldAmount = "", oldCurrency = "", oldUpdatedAt = "";
                bool exists = false;
                int allocationHistory = 0, activeAllocations = 0;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = tx;
                    command.CommandText = @"SELECT CustomerCode,COALESCE(TransactionDate,''),Direction,AmountExact,Currency,UpdatedAt,
 (SELECT COUNT(*) FROM BankTransactionAllocations a WHERE a.TransactionId=BankTransactions.TransactionId),
 (SELECT COUNT(*) FROM BankTransactionAllocations a WHERE a.TransactionId=BankTransactions.TransactionId AND a.IsLinked=1)
FROM BankTransactions WHERE TransactionId=@id";
                    command.Parameters.AddWithValue("@id", item.TransactionId ?? "");
                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            exists = true;
                            oldCustomerCode = reader.IsDBNull(0) ? "" : reader.GetString(0);
                            oldDate = reader.IsDBNull(1) ? "" : reader.GetString(1);
                            oldDirection = reader.IsDBNull(2) ? "" : reader.GetString(2);
                            oldAmount = reader.IsDBNull(3) ? "" : reader.GetString(3);
                            oldCurrency = reader.IsDBNull(4) ? "" : reader.GetString(4);
                            oldUpdatedAt = reader.IsDBNull(5) ? "" : reader.GetString(5);
                            allocationHistory = reader.GetInt32(6);
                            activeAllocations = reader.GetInt32(7);
                        }
                    }
                }
                if (!exists) throw new InvalidOperationException("تراکنش بانکی پیدا نشد؛ دفتر را بازخوانی کنید.");
                if (!string.Equals(oldUpdatedAt, expectedUpdatedAt, StringComparison.Ordinal))
                    throw new InvalidOperationException("این تراکنش بانکی از زمان بارگذاری تغییر کرده است؛ دفتر را بازخوانی کنید.");
                if (activeAllocations > 0)
                    throw new InvalidOperationException("تراکنش تخصیص فعال به فاکتور دارد و در دفتر فقط‌خواندنی است؛ ابتدا پیوند را طبق قواعد فاکتور تعیین‌تکلیف کنید.");

                if (allocationHistory > 0 &&
                    (!string.Equals(oldCustomerCode, item.CustomerCode ?? "", StringComparison.Ordinal) ||
                     !string.Equals(oldDate, DateText(item.TransactionDate), StringComparison.Ordinal) ||
                     !string.Equals(oldDirection, item.Direction ?? "", StringComparison.Ordinal) ||
                     ParseDecimal(oldAmount) != item.Amount ||
                     !string.Equals(oldCurrency, item.Currency ?? "", StringComparison.Ordinal)))
                    throw new InvalidOperationException("مبلغ، تاریخ، طرف حساب، جهت و واحد پول تراکنشی که سابقهٔ تخصیص دارد قابل تغییر نیست؛ برای اصلاح، ردیف اصلاحی جداگانه بسازید.");

                string customerName = item.CustomerName ?? "";
                bool registered = false;
                if (!string.IsNullOrWhiteSpace(item.CustomerCode))
                {
                    using (var customer = connection.CreateCommand())
                    {
                        customer.Transaction = tx;
                        customer.CommandText = "SELECT Name FROM Customers WHERE Code=@code";
                        customer.Parameters.AddWithValue("@code", item.CustomerCode);
                        object name = customer.ExecuteScalar();
                        registered = name != null && name != DBNull.Value && !string.IsNullOrWhiteSpace(Convert.ToString(name, CultureInfo.InvariantCulture));
                        if (registered) customerName = Convert.ToString(name, CultureInfo.InvariantCulture);
                    }
                }
                if (!item.IsImported && !registered)
                    throw new InvalidOperationException("برای تراکنش دستی، طرف حساب باید در اطلاعات پایه ثبت شده باشد.");
                item.IsPartyRegistered = registered;
                item.CustomerCode = (item.CustomerCode ?? "").Trim();
                item.CustomerName = (customerName ?? "").Trim();

                string sql = allocationHistory > 0
                    ? @"UPDATE BankTransactions SET Bank=@bank,Reference=@reference,Description=@description,
ConfirmationState=@state,TransactionTime=@time,OperationType=@operation,GroupName=@group,SubgroupName=@subgroup,
DepositExact=@deposit,WithdrawalExact=@withdrawal,SourceBalanceExact=@balance,UpdatedAt=@now
WHERE TransactionId=@id AND UpdatedAt=@expected AND NOT EXISTS(
 SELECT 1 FROM BankTransactionAllocations a WHERE a.TransactionId=BankTransactions.TransactionId AND a.IsLinked=1)"
                    : @"UPDATE BankTransactions SET CustomerCode=@code,CustomerName=@name,TransactionDate=@date,
Direction=@direction,Amount=@amount,AmountExact=@exact,Currency=@currency,Bank=@bank,Reference=@reference,
Description=@description,ConfirmationState=@state,TransactionTime=@time,OperationType=@operation,
GroupName=@group,SubgroupName=@subgroup,DepositExact=@deposit,WithdrawalExact=@withdrawal,
SourceBalanceExact=@balance,UpdatedAt=@now
WHERE TransactionId=@id AND UpdatedAt=@expected AND NOT EXISTS(
 SELECT 1 FROM BankTransactionAllocations a WHERE a.TransactionId=BankTransactions.TransactionId AND a.IsLinked=1)";
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = tx;
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@id", item.TransactionId);
                    command.Parameters.AddWithValue("@expected", expectedUpdatedAt);
                    command.Parameters.AddWithValue("@now", now);
                    command.Parameters.AddWithValue("@bank", item.Bank ?? "");
                    command.Parameters.AddWithValue("@reference", item.Reference ?? "");
                    command.Parameters.AddWithValue("@description", item.Description ?? "");
                    command.Parameters.AddWithValue("@state", item.ConfirmationState ?? "");
                    command.Parameters.AddWithValue("@time", item.TransactionTime ?? "");
                    command.Parameters.AddWithValue("@operation", item.OperationType ?? "");
                    command.Parameters.AddWithValue("@group", item.GroupName ?? "");
                    command.Parameters.AddWithValue("@subgroup", item.SubgroupName ?? "");
                    command.Parameters.AddWithValue("@deposit", item.DepositExact ?? "");
                    command.Parameters.AddWithValue("@withdrawal", item.WithdrawalExact ?? "");
                    command.Parameters.AddWithValue("@balance", item.SourceBalanceExact ?? "");
                    if (allocationHistory == 0)
                    {
                        command.Parameters.AddWithValue("@code", item.CustomerCode);
                        command.Parameters.AddWithValue("@name", item.CustomerName);
                        command.Parameters.AddWithValue("@date", item.TransactionDate.HasValue
                            ? (object)DateText(item.TransactionDate)
                            : DBNull.Value);
                        command.Parameters.AddWithValue("@direction", item.Direction ?? "");
                        command.Parameters.AddWithValue("@amount", item.Amount);
                        command.Parameters.AddWithValue("@exact", item.AmountExact);
                        command.Parameters.AddWithValue("@currency", item.Currency ?? "");
                    }
                    if (command.ExecuteNonQuery() != 1)
                        throw new InvalidOperationException("تراکنش از زمان ویرایش تغییر کرده یا به فاکتور تخصیص یافته است؛ دفتر را بازخوانی کنید.");
                }

                WriteEvent(connection, tx, now, "BANK_TX_EDIT", "BankTransaction", item.TransactionId,
                    "ویرایش ردیف دفتر بانکی · مبلغ=" + Exact(item.Amount) + " " + (item.Currency ?? "") +
                    " · وضعیت=" + (item.ConfirmationState ?? "") + (item.IsImported ? " · فرادادهٔ مبدأ حفظ شد" : ""));
                item.UpdatedAt = now;
                tx.Commit();
            }
            return backup;
        }

        public static string SetConfirmationState(string transactionId, string confirmationState, string expectedUpdatedAt = null)
        {
            if (confirmationState != "pending" && confirmationState != "confirmed")
                throw new ArgumentException("وضعیت تأیید تراکنش بانکی نامعتبر است.", nameof(confirmationState));
            if (string.IsNullOrWhiteSpace(transactionId)) throw new ArgumentException("شناسه تراکنش بانکی الزامی است.", nameof(transactionId));

            string backup = DatabaseBackupService.CreateBackup();
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var tx = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string current, currentUpdatedAt;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = tx;
                    command.CommandText = "SELECT ConfirmationState,UpdatedAt FROM BankTransactions WHERE TransactionId=@id";
                    command.Parameters.AddWithValue("@id", transactionId);
                    using (var reader = command.ExecuteReader())
                    {
                        if (!reader.Read()) { current = null; currentUpdatedAt = null; }
                        else { current = reader.GetString(0); currentUpdatedAt = reader.GetString(1); }
                    }
                }
                if (current == null) throw new InvalidOperationException("تراکنش بانکی پیدا نشد؛ دفتر را بازخوانی کنید.");
                if (expectedUpdatedAt != null && !string.Equals(currentUpdatedAt, expectedUpdatedAt, StringComparison.Ordinal))
                    throw new InvalidOperationException("این تراکنش بانکی از زمان بارگذاری تغییر کرده است؛ دفتر را بازخوانی کنید.");
                if (current != confirmationState)
                {
                    Execute(connection, tx, "UPDATE BankTransactions SET ConfirmationState=@state,UpdatedAt=@now WHERE TransactionId=@id",
                        ("@state", confirmationState), ("@now", now), ("@id", transactionId));
                    TouchLinkedInvoices(connection, tx, transactionId, now);
                    WriteEvent(connection, tx, now, "BANK_TX_CONFIRMATION", "BankTransaction", transactionId,
                        "تغییر وضعیت تراکنش بانکی: " + current + " → " + confirmationState + "; ماندهٔ فاکتورهای صادرشده با تخصیص فعال به‌روز می‌شود.");
                }
                tx.Commit();
            }
            return backup;
        }

        public static string Delete(string transactionId, string expectedUpdatedAt = null)
        {
            if (string.IsNullOrWhiteSpace(transactionId)) throw new ArgumentException("شناسه تراکنش بانکی الزامی است.", nameof(transactionId));
            string backup = DatabaseBackupService.CreateBackup();
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var tx = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string currentUpdatedAt;
                using (var current = connection.CreateCommand())
                {
                    current.Transaction = tx;
                    current.CommandText = "SELECT UpdatedAt FROM BankTransactions WHERE TransactionId=@id";
                    current.Parameters.AddWithValue("@id", transactionId);
                    currentUpdatedAt = Convert.ToString(current.ExecuteScalar(), CultureInfo.InvariantCulture);
                }
                if (currentUpdatedAt == null) throw new InvalidOperationException("تراکنش بانکی پیدا نشد؛ دفتر را بازخوانی کنید.");
                if (expectedUpdatedAt != null && !string.Equals(currentUpdatedAt, expectedUpdatedAt, StringComparison.Ordinal))
                    throw new InvalidOperationException("این تراکنش بانکی از زمان بارگذاری تغییر کرده است؛ دفتر را بازخوانی کنید.");
                int count;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = tx;
                    command.CommandText = "SELECT COUNT(*) FROM BankTransactionAllocations WHERE TransactionId=@id";
                    command.Parameters.AddWithValue("@id", transactionId);
                    count = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                }
                if (count != 0)
                    throw new InvalidOperationException("تراکنشی که سابقهٔ تخصیص دارد حذف نمی‌شود؛ برای آزادکردن مبلغ، پیوند پیش‌نویس را لغو کنید.");
                int removedEvidence = Execute(connection, tx,
                    "DELETE FROM EvidenceAttachments WHERE OwnerType='BANK_TRANSACTION' AND OwnerId=@id AND AttachmentKind='RECEIPT'",
                    ("@id", transactionId));
                int removed = Execute(connection, tx, "DELETE FROM BankTransactions WHERE TransactionId=@id", ("@id", transactionId));
                if (removed == 0) throw new InvalidOperationException("تراکنش بانکی پیدا نشد؛ دفتر را بازخوانی کنید.");
                WriteEvent(connection, tx, now, "BANK_TX_DELETE", "BankTransaction", transactionId,
                    removedEvidence > 0 ? "حذف تراکنش بانکیِ تخصیص‌نیافته همراه تصویر رسید" : "حذف تراکنش بانکیِ تخصیص‌نیافته");
                tx.Commit();
            }
            return backup;
        }

        public static string Allocate(string transactionId, string invoiceUid, decimal amount)
        {
            if (string.IsNullOrWhiteSpace(transactionId) || string.IsNullOrWhiteSpace(invoiceUid))
                throw new ArgumentException("تراکنش و فاکتور باید مشخص باشند.");
            if (amount <= 0m) throw new ArgumentOutOfRangeException(nameof(amount), "مبلغ تخصیص باید مثبت باشد.");

            string backup = DatabaseBackupService.CreateBackup();
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var tx = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string customerCode, currency, direction, state, invoiceCode, invoiceStatus, invoiceOptionsJson;
                decimal transactionAmount;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = tx;
                    command.CommandText = @"SELECT TransactionId,CustomerCode,CustomerName,TransactionDate,Direction,
CASE WHEN AmountExact IS NULL OR length(trim(AmountExact))=0 THEN CASE WHEN Amount>0 THEN CAST(Amount AS TEXT) ELSE '' END ELSE AmountExact END,Currency,Bank,Reference,Description,ConfirmationState,TransactionTime,
OperationType,GroupName,SubgroupName,SourceBalanceExact,SourceFileName,
EXISTS(SELECT 1 FROM Customers c WHERE c.Code=BankTransactions.CustomerCode)
FROM BankTransactions WHERE TransactionId=@id";
                    command.Parameters.AddWithValue("@id", transactionId);
                    using (var reader = command.ExecuteReader())
                    {
                        if (!reader.Read()) throw new InvalidOperationException("تراکنش بانکی دیگر وجود ندارد؛ دفتر را بازخوانی کنید.");
                        var candidate = new BankTransaction
                        {
                            TransactionId = reader.GetString(0),
                            CustomerCode = reader.IsDBNull(1) ? "" : reader.GetString(1),
                            CustomerName = reader.IsDBNull(2) ? "" : reader.GetString(2),
                            TransactionDate = reader.IsDBNull(3) ? (DateTime?)null : DateTime.ParseExact(reader.GetString(3), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                            Direction = reader.IsDBNull(4) ? "" : reader.GetString(4),
                            AmountExact = reader.IsDBNull(5) ? "" : Convert.ToString(reader[5], CultureInfo.InvariantCulture),
                            Currency = reader.IsDBNull(6) ? "" : reader.GetString(6),
                            Bank = reader.IsDBNull(7) ? "" : reader.GetString(7),
                            Reference = reader.IsDBNull(8) ? "" : reader.GetString(8),
                            Description = reader.IsDBNull(9) ? "" : reader.GetString(9),
                            ConfirmationState = reader.IsDBNull(10) ? "" : reader.GetString(10),
                            TransactionTime = reader.IsDBNull(11) ? "" : reader.GetString(11),
                            OperationType = reader.IsDBNull(12) ? "" : reader.GetString(12),
                            GroupName = reader.IsDBNull(13) ? "" : reader.GetString(13),
                            SubgroupName = reader.IsDBNull(14) ? "" : reader.GetString(14),
                            SourceBalanceExact = reader.IsDBNull(15) ? "" : reader.GetString(15),
                            SourceFileName = reader.IsDBNull(16) ? "" : reader.GetString(16),
                            IsPartyRegistered = Convert.ToInt32(reader[17], CultureInfo.InvariantCulture) == 1
                        };
                        candidate.Amount = ParseDecimal(candidate.AmountExact);
                        if (!candidate.CanAllocate)
                            throw new InvalidOperationException("تراکنش ناقص یا فاقد طرف حساب ثبت‌شده قابل تخصیص نیست؛ ابتدا اطلاعات مبدأ و فیلدهای لازم را بازبینی کنید.");
                        customerCode = candidate.CustomerCode;
                        currency = candidate.Currency;
                        direction = candidate.Direction;
                        state = candidate.ConfirmationState;
                        transactionAmount = candidate.Amount;
                    }
                }
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = tx;
                    command.CommandText = "SELECT CustomerCode,Status,OptionsJson FROM Invoices WHERE Uid=@uid";
                    command.Parameters.AddWithValue("@uid", invoiceUid);
                    using (var reader = command.ExecuteReader())
                    {
                        if (!reader.Read()) throw new InvalidOperationException("پیش‌نویس فاکتور را ابتدا ذخیره کنید.");
                        invoiceCode = reader.IsDBNull(0) ? "" : reader.GetString(0);
                        invoiceStatus = reader.IsDBNull(1) ? "پیش‌نویس" : reader.GetString(1);
                        invoiceOptionsJson = reader.IsDBNull(2) ? null : reader.GetString(2);
                    }
                }

                InvoiceOptions options = InvoiceOptions.FromJson(invoiceOptionsJson);
                if (invoiceStatus != "پیش‌نویس") throw new InvalidOperationException("فقط به پیش‌نویس می‌توان تخصیص جدید افزود.");
                if (!string.Equals(customerCode, invoiceCode, StringComparison.Ordinal))
                    throw new InvalidOperationException("کد طرف حساب تراکنش با فاکتور یکسان نیست.");
                if (options.KindUnconfirmed || !string.Equals(options.Currency, currency, StringComparison.Ordinal) ||
                    !string.Equals(DirectionForKind(options.Kind), direction, StringComparison.Ordinal))
                    throw new InvalidOperationException("واحد پول یا جهت تراکنش با نوع فاکتور یکسان نیست.");

                decimal allocated = SumLinkedAllocations(connection, tx, transactionId);
                decimal available = transactionAmount - allocated;
                if (amount > available)
                    throw new InvalidOperationException("مبلغ تخصیص از باقیماندهٔ آزاد بیشتر است. باقیمانده: " + Exact(Math.Max(0m, available)) + " " + currency);

                Execute(connection, tx, @"INSERT INTO BankTransactionAllocations
(TransactionId,InvoiceUid,Amount,AmountExact,IsLinked,CreatedAt,UpdatedAt,UnlinkedAt)
VALUES(@transaction,@invoice,@amount,@exact,1,@now,@now,NULL)",
                    ("@transaction", transactionId), ("@invoice", invoiceUid), ("@amount", amount), ("@exact", Exact(amount)), ("@now", now));
                Execute(connection, tx, "UPDATE BankTransactions SET UpdatedAt=@now WHERE TransactionId=@id", ("@now", now), ("@id", transactionId));
                Execute(connection, tx, "UPDATE Invoices SET UpdatedAt=@now WHERE Uid=@uid", ("@now", now), ("@uid", invoiceUid));
                WriteEvent(connection, tx, now, "BANK_ALLOCATION_LINK", "BankTransactionAllocation", transactionId,
                    "پیوند مبلغ " + Exact(amount) + " " + currency + " به فاکتور " + invoiceUid + "؛ وضعیت تراکنش=" + state);
                tx.Commit();
            }
            return backup;
        }

        public static string Unlink(long allocationId, string invoiceUid)
        {
            if (allocationId <= 0 || string.IsNullOrWhiteSpace(invoiceUid))
                throw new ArgumentException("ردیف تخصیص و فاکتور باید مشخص باشند.");
            string backup = DatabaseBackupService.CreateBackup();
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var tx = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string status, transactionId, amount, currency;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = tx;
                    command.CommandText = @"SELECT i.Status,a.TransactionId,a.AmountExact,t.Currency
FROM BankTransactionAllocations a JOIN Invoices i ON i.Uid=a.InvoiceUid
JOIN BankTransactions t ON t.TransactionId=a.TransactionId
WHERE a.Id=@id AND a.InvoiceUid=@uid AND a.IsLinked=1";
                    command.Parameters.AddWithValue("@id", allocationId);
                    command.Parameters.AddWithValue("@uid", invoiceUid);
                    using (var reader = command.ExecuteReader())
                    {
                        if (!reader.Read()) throw new InvalidOperationException("پیوند انتخاب‌شده فعال نیست؛ فهرست را بازخوانی کنید.");
                        status = reader.GetString(0); transactionId = reader.GetString(1); amount = reader.GetString(2); currency = reader.GetString(3);
                    }
                }
                if (status != "پیش‌نویس") throw new InvalidOperationException("پیوند فاکتور صادرشده قفل است؛ ماندهٔ صادرشده را از این فرم تغییر ندهید.");
                Execute(connection, tx, "UPDATE BankTransactionAllocations SET IsLinked=0,UnlinkedAt=@now,UpdatedAt=@now WHERE Id=@id AND InvoiceUid=@uid AND IsLinked=1",
                    ("@now", now), ("@id", allocationId), ("@uid", invoiceUid));
                Execute(connection, tx, "UPDATE BankTransactions SET UpdatedAt=@now WHERE TransactionId=@id", ("@now", now), ("@id", transactionId));
                Execute(connection, tx, "UPDATE Invoices SET UpdatedAt=@now WHERE Uid=@uid", ("@now", now), ("@uid", invoiceUid));
                WriteEvent(connection, tx, now, "BANK_ALLOCATION_UNLINK", "BankTransactionAllocation", transactionId,
                    "لغو پیوند مبلغ " + amount + " " + currency + " از فاکتور " + invoiceUid + "; مبلغ دوباره آزاد شد.");
                tx.Commit();
            }
            return backup;
        }

        private static List<BankTransaction> ReadTransactions(SQLiteConnection connection, SQLiteTransaction transaction,
            string customerCode, string currency, string direction, string invoiceUid)
        {
            var result = new List<BankTransaction>();
            var byId = new Dictionary<string, BankTransaction>(StringComparer.Ordinal);
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT TransactionId,CustomerCode,CustomerName,TransactionDate,Direction,
CASE WHEN AmountExact IS NULL OR length(trim(AmountExact))=0 THEN CASE WHEN Amount>0 THEN CAST(Amount AS TEXT) ELSE '' END ELSE AmountExact END,Currency,Bank,Reference,Description,ConfirmationState,UpdatedAt,
TransactionTime,OperationType,GroupName,SubgroupName,DepositExact,WithdrawalExact,SourceBalanceExact,
SourceFileName,SourceSheet,SourceRowNumber,SourceRecordNumber,ExternalTransactionId,SourceKey,SourcePayloadHash,ImportWarnings,
EXISTS(SELECT 1 FROM EvidenceAttachments e WHERE e.OwnerType='BANK_TRANSACTION' AND e.OwnerId=BankTransactions.TransactionId AND e.AttachmentKind='RECEIPT'),
EXISTS(SELECT 1 FROM Customers c WHERE c.Code=BankTransactions.CustomerCode),
EXISTS(SELECT 1 FROM BankTransactionAllocations h WHERE h.TransactionId=BankTransactions.TransactionId)
FROM BankTransactions" +
                    (customerCode == null ? "" : " WHERE CustomerCode=@code AND Currency=@currency AND Direction=@direction") +
                    " ORDER BY TransactionDate DESC,SourceRowNumber,TransactionId";
                if (customerCode != null)
                {
                    command.Parameters.AddWithValue("@code", customerCode);
                    command.Parameters.AddWithValue("@currency", currency);
                    command.Parameters.AddWithValue("@direction", direction);
                }
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        string amountExact = reader.IsDBNull(5) ? "" : Convert.ToString(reader[5], CultureInfo.InvariantCulture);
                        var item = new BankTransaction
                        {
                            TransactionId = reader.GetString(0),
                            CustomerCode = reader.IsDBNull(1) ? "" : reader.GetString(1),
                            CustomerName = reader.IsDBNull(2) ? "" : reader.GetString(2),
                            TransactionDate = reader.IsDBNull(3) ? (DateTime?)null : DateTime.ParseExact(reader.GetString(3), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                            Direction = reader.IsDBNull(4) ? "" : reader.GetString(4),
                            Amount = ParseDecimal(amountExact), AmountExact = amountExact,
                            Currency = reader.IsDBNull(6) ? "" : reader.GetString(6),
                            Bank = reader.IsDBNull(7) ? "" : reader.GetString(7),
                            Reference = reader.IsDBNull(8) ? "" : reader.GetString(8),
                            Description = reader.IsDBNull(9) ? "" : reader.GetString(9),
                            ConfirmationState = reader.IsDBNull(10) ? "" : reader.GetString(10),
                            UpdatedAt = reader.IsDBNull(11) ? "" : reader.GetString(11),
                            TransactionTime = reader.IsDBNull(12) ? "" : reader.GetString(12),
                            OperationType = reader.IsDBNull(13) ? "" : reader.GetString(13),
                            GroupName = reader.IsDBNull(14) ? "" : reader.GetString(14),
                            SubgroupName = reader.IsDBNull(15) ? "" : reader.GetString(15),
                            DepositExact = reader.IsDBNull(16) ? "" : reader.GetString(16),
                            WithdrawalExact = reader.IsDBNull(17) ? "" : reader.GetString(17),
                            SourceBalanceExact = reader.IsDBNull(18) ? "" : reader.GetString(18),
                            SourceFileName = reader.IsDBNull(19) ? "" : reader.GetString(19),
                            SourceSheet = reader.IsDBNull(20) ? "" : reader.GetString(20),
                            SourceRowNumber = reader.IsDBNull(21) ? 0 : reader.GetInt32(21),
                            SourceRecordNumber = reader.IsDBNull(22) ? "" : reader.GetString(22),
                            ExternalTransactionId = reader.IsDBNull(23) ? "" : reader.GetString(23),
                            SourceKey = reader.IsDBNull(24) ? "" : reader.GetString(24),
                            SourcePayloadHash = reader.IsDBNull(25) ? "" : reader.GetString(25),
                            ImportWarnings = reader.IsDBNull(26) ? "" : reader.GetString(26),
                            HasReceiptEvidence = Convert.ToInt32(reader[27], CultureInfo.InvariantCulture) == 1,
                            IsPartyRegistered = Convert.ToInt32(reader[28], CultureInfo.InvariantCulture) == 1,
                            HasAllocationHistory = Convert.ToInt32(reader[29], CultureInfo.InvariantCulture) == 1
                        };
                        result.Add(item);
                        byId.Add(item.TransactionId, item);
                    }
                }
            }
            if (byId.Count == 0) return result;

            string filter = customerCode == null ? "" : " AND t.CustomerCode=@code AND t.Currency=@currency AND t.Direction=@direction";
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT a.TransactionId,a.InvoiceUid,COALESCE(a.AmountExact,CAST(a.Amount AS TEXT))
FROM BankTransactionAllocations a JOIN BankTransactions t ON t.TransactionId=a.TransactionId
WHERE a.IsLinked=1" + filter + " ORDER BY a.Id";
                if (customerCode != null)
                {
                    command.Parameters.AddWithValue("@code", customerCode);
                    command.Parameters.AddWithValue("@currency", currency);
                    command.Parameters.AddWithValue("@direction", direction);
                }
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (!byId.TryGetValue(reader.GetString(0), out BankTransaction item)) continue;
                        decimal amount = ParseDecimal(Convert.ToString(reader[2], CultureInfo.InvariantCulture));
                        item.AllocatedAmount += amount;
                        if (!string.IsNullOrEmpty(invoiceUid) && string.Equals(reader.GetString(1), invoiceUid, StringComparison.Ordinal))
                            item.AllocatedToCurrentInvoiceAmount += amount;
                    }
                }
            }
            return result;
        }

        private static decimal SumLinkedAllocations(SQLiteConnection connection, SQLiteTransaction transaction, string transactionId)
        {
            decimal sum = 0m;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT CASE WHEN AmountExact IS NULL OR length(trim(AmountExact))=0 THEN CASE WHEN Amount>0 THEN CAST(Amount AS TEXT) ELSE '' END ELSE AmountExact END FROM BankTransactionAllocations WHERE TransactionId=@id AND IsLinked=1";
                command.Parameters.AddWithValue("@id", transactionId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) sum += ParseDecimal(Convert.ToString(reader[0], CultureInfo.InvariantCulture));
            }
            return sum;
        }

        private static BankTransactionAllocation ReadAllocation(IDataRecord reader)
        {
            return new BankTransactionAllocation
            {
                AllocationId = Convert.ToInt64(reader[0], CultureInfo.InvariantCulture),
                TransactionId = reader.GetString(1), InvoiceUid = reader.GetString(2), InvoiceNumber = reader.GetString(3),
                CustomerCode = reader.IsDBNull(4) ? "" : reader.GetString(4),
                TransactionDate = DateTime.ParseExact(reader.GetString(5), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                Direction = reader.GetString(6), Amount = ParseDecimal(Convert.ToString(reader[7], CultureInfo.InvariantCulture)),
                Currency = reader.GetString(8), Bank = reader.IsDBNull(9) ? "" : reader.GetString(9),
                Reference = reader.IsDBNull(10) ? "" : reader.GetString(10), Description = reader.IsDBNull(11) ? "" : reader.GetString(11),
                ConfirmationState = reader.GetString(12), IsLinked = Convert.ToInt32(reader[13], CultureInfo.InvariantCulture) == 1
            };
        }

        private static void ValidateLedgerEdit(BankTransaction transaction)
        {
            if (transaction.IsImported)
            {
                if (transaction.Amount < 0m) throw new ArgumentException("مبلغ تراکنش بانکی نمی‌تواند منفی باشد.");
                if (transaction.Direction != "" && transaction.Direction != "credit" && transaction.Direction != "debit")
                    throw new ArgumentException("جهت تراکنش بانکی معتبر نیست.");
                if (transaction.Currency != "" && transaction.Currency != "تومان" && transaction.Currency != "ریال")
                    throw new ArgumentException("واحد پول تراکنش معتبر نیست.");
                if (transaction.ConfirmationState != "" && transaction.ConfirmationState != "pending" && transaction.ConfirmationState != "confirmed")
                    throw new ArgumentException("وضعیت تأیید تراکنش بانکی معتبر نیست.");
                transaction.CustomerCode = (transaction.CustomerCode ?? "").Trim();
                transaction.CustomerName = (transaction.CustomerName ?? "").Trim();
                transaction.TransactionTime = (transaction.TransactionTime ?? "").Trim();
                transaction.OperationType = (transaction.OperationType ?? "").Trim();
                transaction.GroupName = (transaction.GroupName ?? "").Trim();
                transaction.SubgroupName = (transaction.SubgroupName ?? "").Trim();
                transaction.DepositExact = (transaction.DepositExact ?? "").Trim();
                transaction.WithdrawalExact = (transaction.WithdrawalExact ?? "").Trim();
                transaction.SourceBalanceExact = (transaction.SourceBalanceExact ?? "").Trim();
                transaction.Bank = (transaction.Bank ?? "").Trim();
                transaction.Reference = (transaction.Reference ?? "").Trim();
                transaction.Description = (transaction.Description ?? "").Trim();
                return;
            }
            Validate(transaction);
        }

        private static void Validate(BankTransaction transaction)
        {
            if (!transaction.TransactionDate.HasValue) throw new ArgumentException("تاریخ تراکنش دستی را وارد کنید.");
            if (string.IsNullOrWhiteSpace(transaction.CustomerCode)) throw new ArgumentException("طرف حساب ثبت‌شده را انتخاب کنید.");
            if (transaction.Amount <= 0m) throw new ArgumentException("مبلغ تراکنش بانکی باید مثبت باشد.");
            if (transaction.Direction != "credit" && transaction.Direction != "debit") throw new ArgumentException("جهت تراکنش بانکی معتبر نیست.");
            if (transaction.Currency != "تومان" && transaction.Currency != "ریال") throw new ArgumentException("واحد پول تراکنش را انتخاب کنید.");
            if (transaction.ConfirmationState != "pending" && transaction.ConfirmationState != "confirmed") throw new ArgumentException("وضعیت تأیید تراکنش بانکی معتبر نیست.");
            transaction.CustomerCode = transaction.CustomerCode.Trim();
            transaction.Bank = (transaction.Bank ?? "").Trim();
            transaction.Reference = (transaction.Reference ?? "").Trim();
            transaction.Description = (transaction.Description ?? "").Trim();
        }

        private static void TouchLinkedInvoices(SQLiteConnection connection, SQLiteTransaction transaction, string transactionId, string now)
        {
            Execute(connection, transaction, @"UPDATE Invoices SET UpdatedAt=@now WHERE Uid IN
(SELECT InvoiceUid FROM BankTransactionAllocations WHERE TransactionId=@id AND IsLinked=1)",
                ("@now", now), ("@id", transactionId));
        }

        private static void WriteEvent(SQLiteConnection connection, SQLiteTransaction transaction, string now,
            string eventType, string referenceType, string referenceId, string description)
        {
            Execute(connection, transaction, @"INSERT INTO OperationEvents
(CreatedAt,EventType,Module,ReferenceType,ReferenceID,Actor,Description,BeforeHash,AfterHash,Warning)
VALUES(@now,@event,'bank-ledger',@type,@id,'',@description,NULL,NULL,'')",
                ("@now", now), ("@event", eventType), ("@type", referenceType), ("@id", referenceId), ("@description", description));
        }

        private static int Execute(SQLiteConnection connection, SQLiteTransaction transaction, string sql, params (string, object)[] values)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = sql;
                foreach (var value in values) command.Parameters.AddWithValue(value.Item1, value.Item2 ?? DBNull.Value);
                return command.ExecuteNonQuery();
            }
        }

        private static string DateText(DateTime? value) => value.HasValue ? value.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
        private static string Exact(decimal value) => value.ToString(CultureInfo.InvariantCulture);
        private static decimal ParseDecimal(string value) => string.IsNullOrWhiteSpace(value) ? 0m : decimal.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}

using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    public sealed class BankTransactionImportResult
    {
        public int InsertedRows { get; internal set; }
        public int IncompleteRows { get; internal set; }
        public int AlreadyImportedRows { get; internal set; }
        public int ConflictingRows { get; internal set; }
        public string BackupPath { get; internal set; } = "";
        public string SourceSummary { get; internal set; } = "";
    }

    /// <summary>
    /// Idempotent, all-or-nothing persistence for the independent bank statement ledger.
    /// Incomplete rows are stored as empty fields and are never promoted to invoice payments.
    /// </summary>
    public static class BankTransactionImportService
    {
        public static void Analyze(BankTransactionImportPlan plan)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            var seenInPlan = new Dictionary<string, string>(StringComparer.Ordinal);
            var existingHashes = new Dictionary<string, string>(StringComparer.Ordinal);
            var registeredCodes = new HashSet<string>(StringComparer.Ordinal);
            using (var connection = Database.Open())
            {
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT SourceKey,SourcePayloadHash FROM BankTransactions WHERE length(trim(SourceKey))>0";
                    using (var reader = command.ExecuteReader())
                        while (reader.Read()) existingHashes[reader.GetString(0)] = reader.IsDBNull(1) ? "" : reader.GetString(1);
                }
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT Code FROM Customers";
                    using (var reader = command.ExecuteReader())
                        while (reader.Read()) registeredCodes.Add(reader.GetString(0));
                }
            }

            for (int rowIndex = 0; rowIndex < plan.Rows.Count; rowIndex++)
            {
                BankTransactionImportRecord record = plan.Rows[rowIndex];
                BankTransaction item = record.Transaction;
                if (item == null) throw new InvalidOperationException("پیش‌نمایش شامل ردیف تراکنش خالی است.");
                item.IsPartyRegistered = !string.IsNullOrWhiteSpace(item.CustomerCode) && registeredCodes.Contains(item.CustomerCode.Trim());
                record.AlreadyImported = false;
                record.HasConflict = false;
                record.Result = item.IsIncomplete ? "جدید · ناقص" : "جدید · کامل";
                string key = record.SourceKey ?? "";

                if (existingHashes.TryGetValue(key, out string existingHash))
                {
                    if (string.Equals(existingHash, record.PayloadHash, StringComparison.Ordinal))
                    {
                        record.AlreadyImported = true;
                        record.Result = "تکراری · بدون تغییر";
                    }
                    else
                    {
                        record.HasConflict = true;
                        record.Result = "تعارض شناسه مبدأ · نادیده گرفته می‌شود";
                    }
                }
                else if (seenInPlan.TryGetValue(key, out string previousHash))
                {
                    if (string.Equals(previousHash, record.PayloadHash, StringComparison.Ordinal))
                    {
                        record.AlreadyImported = true;
                        record.Result = "تکراری در همین فایل · یک‌بار ثبت می‌شود";
                    }
                    else
                    {
                        record.HasConflict = true;
                        record.Result = "تعارض شناسه مبدأ در همین فایل · نادیده گرفته می‌شود";
                    }
                }
                else
                    seenInPlan.Add(key, record.PayloadHash ?? "");

                if (rowIndex < plan.Preview.Rows.Count)
                    BankTransactionImportWizard.RefreshPreview(plan, rowIndex);
            }
            plan.HasErrors = plan.Rows.Exists(record => record.HasConflict);
        }

        public static BankTransactionImportResult SaveImportedRows(BankTransactionImportPlan plan)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            Analyze(plan);
            var result = new BankTransactionImportResult
            {
                AlreadyImportedRows = plan.Rows.FindAll(record => record.AlreadyImported).Count,
                ConflictingRows = plan.Rows.FindAll(record => record.HasConflict).Count,
                SourceSummary = string.Join(" / ", new[] { Path.GetFileName(plan.SourceFileName ?? ""), plan.SourceSheet ?? "" }
                    .Where(value => !string.IsNullOrWhiteSpace(value)))
            };
            var candidates = plan.Rows.FindAll(record => !record.AlreadyImported && !record.HasConflict);
            if (candidates.Count == 0) return result;

            result.BackupPath = DatabaseBackupService.CreateBackup();
            var committed = new List<BankTransactionImportRecord>();
            var skipped = new List<BankTransactionImportRecord>();
            var conflicts = new List<BankTransactionImportRecord>();
            var rowPositions = new Dictionary<BankTransactionImportRecord, int>();
            for (int index = 0; index < plan.Rows.Count; index++) rowPositions[plan.Rows[index]] = index;
            var seen = new Dictionary<string, string>(StringComparer.Ordinal);
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);

            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(System.Data.IsolationLevel.Serializable))
            {
                foreach (BankTransactionImportRecord record in candidates)
                {
                    BankTransaction item = record.Transaction;
                    if (item == null || string.IsNullOrWhiteSpace(record.SourceKey) || string.IsNullOrWhiteSpace(record.PayloadHash))
                        throw new InvalidOperationException("شناسه مبدأ و اثرانگشت ردیف واردشده الزامی است؛ هیچ ردیفی ثبت نشد.");

                    string existingHash;
                    using (var lookup = connection.CreateCommand())
                    {
                        lookup.Transaction = transaction;
                        lookup.CommandText = "SELECT SourcePayloadHash FROM BankTransactions WHERE SourceKey=@key";
                        lookup.Parameters.AddWithValue("@key", record.SourceKey);
                        object existing = lookup.ExecuteScalar();
                        existingHash = existing == null || existing == DBNull.Value ? null : Convert.ToString(existing, CultureInfo.InvariantCulture);
                    }
                    if (existingHash != null)
                    {
                        if (string.Equals(existingHash, record.PayloadHash, StringComparison.Ordinal)) skipped.Add(record);
                        else conflicts.Add(record);
                        continue;
                    }
                    if (seen.TryGetValue(record.SourceKey, out string priorHash))
                    {
                        if (string.Equals(priorHash, record.PayloadHash, StringComparison.Ordinal)) skipped.Add(record);
                        else conflicts.Add(record);
                        continue;
                    }
                    seen.Add(record.SourceKey, record.PayloadHash);

                    if (string.IsNullOrWhiteSpace(item.TransactionId)) item.TransactionId = Guid.NewGuid().ToString("N");
                    Insert(connection, transaction, item, now);
                    committed.Add(record);
                }

                if (committed.Count > 0)
                {
                    using (var audit = connection.CreateCommand())
                    {
                        audit.Transaction = transaction;
                        audit.CommandText = @"INSERT INTO OperationEvents
(CreatedAt,EventType,Module,ReferenceType,ReferenceID,Actor,Description,BeforeHash,AfterHash,Warning)
VALUES(@now,'BANK_TX_IMPORT','bank-ledger','BankTransactionImport',@source,'',@description,NULL,NULL,@warning)";
                        audit.Parameters.AddWithValue("@now", now);
                        audit.Parameters.AddWithValue("@source", plan.SourceFileName ?? "");
                        audit.Parameters.AddWithValue("@description", "واردسازی دفتر مستقل بانکی؛ ردیف‌های ثبت‌شده: " + committed.Count.ToString(CultureInfo.InvariantCulture));
                        audit.Parameters.AddWithValue("@warning", "ردیف ناقص پرداخت فاکتور نمی‌سازد و تا تکمیل اطلاعات قابل تخصیص نیست.");
                        audit.ExecuteNonQuery();
                    }
                }
                transaction.Commit();
            }

            foreach (BankTransactionImportRecord record in committed)
            {
                record.Result = record.Transaction.IsIncomplete ? "ثبت شد · ناقص" : "ثبت شد · کامل";
                result.InsertedRows++;
                if (record.Transaction.IsIncomplete) result.IncompleteRows++;
                BankTransactionImportWizard.RefreshPreview(plan, rowPositions[record]);
            }
            foreach (BankTransactionImportRecord record in skipped)
            {
                record.AlreadyImported = true;
                record.Result = "تکراری · بدون تغییر";
                result.AlreadyImportedRows++;
                BankTransactionImportWizard.RefreshPreview(plan, rowPositions[record]);
            }
            foreach (BankTransactionImportRecord record in conflicts)
            {
                record.HasConflict = true;
                record.Result = "تعارض شناسه مبدأ · نادیده گرفته می‌شود";
                result.ConflictingRows++;
                BankTransactionImportWizard.RefreshPreview(plan, rowPositions[record]);
            }
            plan.HasErrors = result.ConflictingRows > 0;
            return result;
        }

        private static void Insert(SQLiteConnection connection, SQLiteTransaction transaction, BankTransaction item, string now)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"INSERT INTO BankTransactions(
TransactionId,CustomerCode,CustomerName,TransactionDate,Direction,Amount,AmountExact,Currency,Bank,Reference,Description,
ConfirmationState,CreatedAt,UpdatedAt,TransactionTime,OperationType,GroupName,SubgroupName,DepositExact,WithdrawalExact,
SourceBalanceExact,SourceFileName,SourceSheet,SourceRowNumber,SourceRecordNumber,ExternalTransactionId,SourceKey,
SourcePayloadHash,ImportWarnings)
VALUES(@id,@code,@name,@date,@direction,@amount,@amountExact,@currency,@bank,@reference,@description,@state,@created,@updated,
@time,@operation,@group,@subgroup,@deposit,@withdrawal,@balance,@file,@sheet,@row,@sourceRecord,@external,@sourceKey,@hash,@warnings)";
                command.Parameters.AddWithValue("@id", item.TransactionId);
                command.Parameters.AddWithValue("@code", item.CustomerCode ?? "");
                command.Parameters.AddWithValue("@name", item.CustomerName ?? "");
                command.Parameters.AddWithValue("@date", item.TransactionDate.HasValue
                    ? (object)item.TransactionDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : DBNull.Value);
                command.Parameters.AddWithValue("@direction", item.Direction ?? "");
                command.Parameters.AddWithValue("@amount", item.Amount);
                command.Parameters.AddWithValue("@amountExact", item.AmountExact ?? "");
                command.Parameters.AddWithValue("@currency", item.Currency ?? "");
                command.Parameters.AddWithValue("@bank", item.Bank ?? "");
                command.Parameters.AddWithValue("@reference", item.Reference ?? "");
                command.Parameters.AddWithValue("@description", item.Description ?? "");
                command.Parameters.AddWithValue("@state", item.ConfirmationState ?? "");
                command.Parameters.AddWithValue("@created", now);
                command.Parameters.AddWithValue("@updated", now);
                command.Parameters.AddWithValue("@time", item.TransactionTime ?? "");
                command.Parameters.AddWithValue("@operation", item.OperationType ?? "");
                command.Parameters.AddWithValue("@group", item.GroupName ?? "");
                command.Parameters.AddWithValue("@subgroup", item.SubgroupName ?? "");
                command.Parameters.AddWithValue("@deposit", item.DepositExact ?? "");
                command.Parameters.AddWithValue("@withdrawal", item.WithdrawalExact ?? "");
                command.Parameters.AddWithValue("@balance", item.SourceBalanceExact ?? "");
                command.Parameters.AddWithValue("@file", Path.GetFileName(item.SourceFileName ?? ""));
                command.Parameters.AddWithValue("@sheet", item.SourceSheet ?? "");
                command.Parameters.AddWithValue("@row", Math.Max(0, item.SourceRowNumber));
                command.Parameters.AddWithValue("@sourceRecord", item.SourceRecordNumber ?? "");
                command.Parameters.AddWithValue("@external", item.ExternalTransactionId ?? "");
                command.Parameters.AddWithValue("@sourceKey", item.SourceKey ?? "");
                command.Parameters.AddWithValue("@hash", item.SourcePayloadHash ?? "");
                command.Parameters.AddWithValue("@warnings", item.ImportWarnings ?? "");
                command.ExecuteNonQuery();
            }
        }
    }
}

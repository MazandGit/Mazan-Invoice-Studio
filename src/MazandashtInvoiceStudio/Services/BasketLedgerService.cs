using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>Persistence, import review, duplicate protection and audit for the independent basket ledger.</summary>
    public static class BasketLedgerService
    {
        private const string SelectColumns = @"TransactionId,EventDateFA,EventTime,OperationType,AccountCode,AccountNameSnapshot,
BasketId,BasketNameSnapshot,QuantityExact,QuantityUnit,AmountExact,UnitPriceExact,DepositExact,PurchaseExact,SourceBalanceExact,
Currency,Reference,Description,ExtraFieldsJson,RawSourceJson,ImportWarnings,SourceFileName,SourceSheet,SourceRowNumber,
SourceRecordNumber,ExternalTransactionId,SourceKey,PayloadHash,CreatedAt,UpdatedAt";

        private sealed class ExistingSource
        {
            internal string TransactionId;
            internal string PayloadHash;
        }

        public static List<BasketLedgerEntry> LoadRows()
        {
            UserSecurityService.Demand(AppPermission.ViewBasketLedger);
            var result = new List<BasketLedgerEntry>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT " + SelectColumns + @" FROM BasketTransactions
ORDER BY EventDateFA DESC,EventTime DESC,CreatedAt DESC,TransactionId DESC";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) result.Add(ReadEntry(reader));
            }
            return result;
        }

        /// <summary>Creates or edits a manual ledger row with a backup, optimistic concurrency and audit.</summary>
        public static string SaveEntry(BasketLedgerEntry entry)
        {
            UserSecurityService.Demand(AppPermission.EditBasketLedger);
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            NormalizeForSave(entry);
            bool isNew = string.IsNullOrWhiteSpace(entry.TransactionId);
            string id = isNew ? Guid.NewGuid().ToString("N") : entry.TransactionId;
            if (!Guid.TryParseExact(id, "N", out _)) throw new FormatException("شناسهٔ ردیف دفتر سبد معتبر نیست؛ دفتر را بازخوانی کنید.");
            if (isNew && (!string.IsNullOrWhiteSpace(entry.SourceFileName) || !string.IsNullOrWhiteSpace(entry.SourceSheet) ||
                !string.IsNullOrWhiteSpace(entry.SourceKey) || !string.IsNullOrWhiteSpace(entry.SourceRecordNumber) ||
                !string.IsNullOrWhiteSpace(entry.ExternalTransactionId) || entry.SourceRowNumber != 0))
                throw new InvalidOperationException("فرادادهٔ فایل مبدأ فقط از مسیر واردسازی ثبت می‌شود.");
            if (entry.BasketId.HasValue && !BasketExists(entry.BasketId.Value))
                throw new InvalidOperationException("سبد انتخاب‌شده دیگر در اطلاعات پایه وجود ندارد؛ دفتر را بازخوانی کنید.");

            string expectedHash = entry.PayloadHash ?? "";
            string backup;
            try { backup = DatabaseBackupService.CreateBackup(); }
            catch (Exception ex) { throw new InvalidOperationException("برای ثبت گردش سبد تهیهٔ پشتیبان الزامی است؛ ردیف تغییر نکرد.", ex); }

            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            try
            {
                using (var connection = Database.Open())
                using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
                {
                    BasketLedgerEntry existing = isNew ? null : ReadById(connection, transaction, id);
                    if (!isNew)
                    {
                        if (existing == null) throw new InvalidOperationException("ردیف انتخاب‌شده دیگر وجود ندارد؛ دفتر را بازخوانی کنید.");
                        if (expectedHash.Length == 0 || !string.Equals(existing.PayloadHash, expectedHash, StringComparison.Ordinal))
                            throw new InvalidOperationException("ردیف دفتر سبد هم‌زمان تغییر کرده است؛ برای جلوگیری از بازنویسی، دفتر را بازخوانی کنید.");
                        if (existing.IsImported && !SameSourceIdentity(existing, entry))
                            throw new InvalidOperationException("شناسه و مشخصات ردیابی فایل مبدأ قابل ویرایش نیستند؛ فقط محتوای رویداد را اصلاح کنید.");
                        entry.CreatedAt = existing.CreatedAt;
                    }
                    else if (!string.IsNullOrWhiteSpace(entry.SourceKey))
                    {
                        throw new InvalidOperationException("ردیف دستی نمی‌تواند شناسهٔ مبدأ فایل داشته باشد.");
                    }

                    entry.TransactionId = id;
                    entry.PayloadHash = BasketTransactionImportWizard.ComputePayloadHash(entry);
                    entry.UpdatedAt = now;
                    if (string.IsNullOrWhiteSpace(entry.CreatedAt)) entry.CreatedAt = now;
                    if (isNew) InsertEntry(connection, transaction, entry);
                    else UpdateEntry(connection, transaction, entry, expectedHash);
                    InsertAudit(connection, transaction, isNew ? "BASKET_CREATE" : "BASKET_EDIT", id,
                        isNew ? "ثبت ردیف گردش سبد" : "ویرایش ردیف گردش سبد",
                        existing?.PayloadHash ?? "", entry.PayloadHash, "");
                    transaction.Commit();
                }
                return backup;
            }
            catch
            {
                if (isNew) entry.TransactionId = "";
                throw;
            }
        }

        /// <summary>Analyzes several staged sheets as one import queue without writing to SQLite.</summary>
        public static string AnalyzeBatch(IEnumerable<BasketTransactionImportPlan> plans)
        {
            UserSecurityService.Demand(AppPermission.ImportBasketLedger);
            if (plans == null) throw new ArgumentNullException(nameof(plans));
            List<BasketTransactionImportPlan> batches = plans.ToList();
            if (batches.Count == 0 || batches.Any(plan => plan == null || plan.Rows.Count == 0))
                throw new InvalidOperationException("صف واردسازی خالی یا نامعتبر است.");

            var keys = batches.SelectMany(plan => plan.Rows).Where(row => row?.Entry != null)
                .Select(row => row.SourceKey ?? "").Where(key => key.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
            var current = FindSources(keys);
            var groups = new Dictionary<string, List<BasketTransactionImportRecord>>(StringComparer.Ordinal);

            foreach (BasketTransactionImportPlan plan in batches)
            {
                plan.HasErrors = false;
                foreach (BasketTransactionImportRecord record in plan.Rows)
                {
                    if (record == null || record.Entry == null || string.IsNullOrWhiteSpace(record.SourceKey) ||
                        !string.Equals(record.SourceKey, record.Entry.SourceKey, StringComparison.Ordinal) ||
                        !string.Equals(record.PayloadHash, BasketTransactionImportWizard.ComputePayloadHash(record.Entry), StringComparison.Ordinal))
                    {
                        if (record != null)
                        {
                            record.AlreadyImported = false;
                            record.HasConflict = true;
                            record.Result = "خطا · ردیف یا هش مبدأ نامعتبر";
                        }
                        plan.HasErrors = true;
                        continue;
                    }

                    record.AlreadyImported = false;
                    record.HasConflict = false;
                    if (current.TryGetValue(record.SourceKey, out ExistingSource existing))
                    {
                        if (string.Equals(existing.PayloadHash, record.PayloadHash, StringComparison.Ordinal))
                        {
                            record.AlreadyImported = true;
                            record.Result = "تکراری · پیش‌تر وارد شده";
                        }
                        else
                        {
                            record.HasConflict = true;
                            record.Result = "تعارض · شناسهٔ مبدأ با محتوای متفاوت";
                        }
                    }
                    else record.Result = record.IsIncomplete ? "جدید · ناقص، با نیاز تکمیل" : "جدید · آماده بررسی";
                    if (!groups.TryGetValue(record.SourceKey, out List<BasketTransactionImportRecord> group))
                    {
                        group = new List<BasketTransactionImportRecord>();
                        groups.Add(record.SourceKey, group);
                    }
                    group.Add(record);
                }
            }

            foreach (var pair in groups)
            {
                List<BasketTransactionImportRecord> group = pair.Value;
                string[] distinctHashes = group.Select(item => item.PayloadHash).Distinct(StringComparer.Ordinal).ToArray();
                if (distinctHashes.Length > 1)
                {
                    foreach (BasketTransactionImportRecord record in group)
                    {
                        record.AlreadyImported = false;
                        record.HasConflict = true;
                        record.Result = "تعارض در صف · یک شناسه با محتوای متفاوت";
                    }
                }
                else if (!current.ContainsKey(pair.Key))
                {
                    foreach (BasketTransactionImportRecord duplicate in group.Skip(1))
                    {
                        duplicate.AlreadyImported = true;
                        duplicate.HasConflict = false;
                        duplicate.Result = "تکراری در صف · فقط یک‌بار ثبت می‌شود";
                    }
                }
            }

            foreach (BasketTransactionImportPlan plan in batches)
            {
                for (int index = 0; index < plan.Rows.Count && index < plan.Preview.Rows.Count; index++)
                {
                    BasketTransactionImportRecord record = plan.Rows[index];
                    if (record == null) continue;
                    plan.Preview.Rows[index]["وضعیت تکمیل"] = record.IsIncomplete ? "ناقص / نیازمند تطبیق" : "کامل برای بررسی";
                    plan.Preview.Rows[index]["نتیجه"] = record.Result;
                }
                plan.AnalysisHash = HashPlan(plan);
            }
            return Hash(batches.Select(plan => plan.AnalysisHash));
        }

        /// <summary>Commits a reviewed queue atomically; changed source rows are never overwritten.</summary>
        public static BasketTransactionImportResult CommitBatch(IEnumerable<BasketTransactionImportPlan> plans,
            string expectedAnalysisHash)
        {
            UserSecurityService.Demand(AppPermission.ImportBasketLedger);
            if (plans == null) throw new ArgumentNullException(nameof(plans));
            List<BasketTransactionImportPlan> batches = plans.ToList();
            if (batches.Count == 0 || batches.Any(plan => plan == null || plan.Rows.Count == 0))
                throw new InvalidOperationException("صف واردسازی خالی یا نامعتبر است.");
            if (string.IsNullOrWhiteSpace(expectedAnalysisHash))
                throw new InvalidOperationException("پیش‌نمایش کل صف باید پیش از ثبت بازبینی شود.");
            string currentAnalysis = AnalyzeBatch(batches);
            if (batches.Any(plan => plan.HasErrors))
                throw new InvalidOperationException("یک یا چند ردیف صف با هش یا شناسهٔ مبدأ نامعتبر است؛ کل صف رد شد.");
            if (!string.Equals(expectedAnalysisHash, currentAnalysis, StringComparison.Ordinal))
                throw new InvalidOperationException("دفتر یا محتوای صف از زمان پیش‌نمایش تغییر کرده است؛ پیش‌نمایش را دوباره بسازید. هیچ ردیفی ثبت نشد.");

            var result = new BasketTransactionImportResult
            {
                AlreadyImportedRows = batches.Sum(plan => plan.DuplicateRows),
                ConflictingRows = batches.Sum(plan => plan.ConflictingRows),
                IncompleteRows = batches.Sum(plan => plan.Rows.Count(row => !row.AlreadyImported && !row.HasConflict && row.IsIncomplete)),
                SourceSummary = string.Join("؛ ", batches.Select(plan =>
                    plan.SourceFileName + (string.IsNullOrWhiteSpace(plan.SourceSheet) ? "" : " / " + plan.SourceSheet) +
                    ": " + plan.Rows.Count.ToString(CultureInfo.InvariantCulture) + " ردیف").Distinct(StringComparer.Ordinal))
            };
            var candidates = batches.SelectMany(plan => plan.Rows).Where(row => !row.AlreadyImported && !row.HasConflict).ToList();
            if (candidates.Count == 0) return result;

            try { result.BackupPath = DatabaseBackupService.CreateBackup(); }
            catch (Exception ex) { throw new InvalidOperationException("برای واردسازی دفتر سبد، پشتیبان‌گیری الزامی است؛ هیچ ردیفی ثبت نشد.", ex); }

            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                foreach (BasketTransactionImportRecord record in candidates)
                {
                    BasketLedgerEntry entry = Clone(record.Entry);
                    NormalizeForSave(entry);
                    string verifiedHash = BasketTransactionImportWizard.ComputePayloadHash(entry);
                    if (!string.Equals(verifiedHash, record.PayloadHash, StringComparison.Ordinal))
                        throw new InvalidOperationException("محتوای ردیف پس از پیش‌نمایش نرمال‌سازی متفاوتی پیدا کرد؛ صف را دوباره بازبینی کنید.");
                    ExistingSource current = FindSource(connection, transaction, record.SourceKey);
                    if (current != null)
                    {
                        if (string.Equals(current.PayloadHash, record.PayloadHash, StringComparison.Ordinal))
                        {
                            result.AlreadyImportedRows++;
                            continue;
                        }
                        throw new InvalidOperationException("شناسهٔ مبدأ هم‌زمان با محتوای دیگری ثبت شد؛ تراکنش کامل بازگردانده شد.");
                    }
                    entry.TransactionId = Guid.NewGuid().ToString("N");
                    entry.SourceKey = record.SourceKey;
                    entry.PayloadHash = verifiedHash;
                    entry.CreatedAt = now;
                    entry.UpdatedAt = now;
                    InsertEntry(connection, transaction, entry);
                    InsertAudit(connection, transaction, "BASKET_IMPORT", entry.TransactionId,
                        "واردسازی ردیف دفتر گردش سبد", "", entry.PayloadHash, entry.SourceFileName + " / " + entry.SourceSheet + " / " + entry.SourceRowNumber.ToString(CultureInfo.InvariantCulture));
                    record.Entry.TransactionId = entry.TransactionId;
                    record.Entry.CreatedAt = now;
                    record.Entry.UpdatedAt = now;
                    record.Entry.PayloadHash = entry.PayloadHash;
                    result.InsertedRows++;
                }
                transaction.Commit();
            }
            return result;
        }

        private static Dictionary<string, ExistingSource> FindSources(IEnumerable<string> keys)
        {
            var result = new Dictionary<string, ExistingSource>(StringComparer.Ordinal);
            string[] all = keys.ToArray();
            using (var connection = Database.Open())
            {
                const int chunkSize = 400;
                for (int offset = 0; offset < all.Length; offset += chunkSize)
                {
                    string[] chunk = all.Skip(offset).Take(chunkSize).ToArray();
                    using (var command = connection.CreateCommand())
                    {
                        var parameters = new List<string>();
                        for (int index = 0; index < chunk.Length; index++)
                        {
                            string name = "@key" + index.ToString(CultureInfo.InvariantCulture);
                            parameters.Add(name);
                            command.Parameters.AddWithValue(name, chunk[index]);
                        }
                        command.CommandText = "SELECT SourceKey,TransactionId,PayloadHash FROM BasketTransactions WHERE SourceKey IN (" + string.Join(",", parameters) + ")";
                        using (var reader = command.ExecuteReader())
                            while (reader.Read()) result[reader.GetString(0)] = new ExistingSource
                            {
                                TransactionId = reader.GetString(1),
                                PayloadHash = reader.GetString(2)
                            };
                    }
                }
            }
            return result;
        }

        private static ExistingSource FindSource(SQLiteConnection connection, SQLiteTransaction transaction, string sourceKey)
        {
            if (string.IsNullOrWhiteSpace(sourceKey)) return null;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT TransactionId,PayloadHash FROM BasketTransactions WHERE SourceKey=@key";
                command.Parameters.AddWithValue("@key", sourceKey);
                using (var reader = command.ExecuteReader())
                    return reader.Read() ? new ExistingSource { TransactionId = reader.GetString(0), PayloadHash = reader.GetString(1) } : null;
            }
        }

        private static BasketLedgerEntry ReadById(SQLiteConnection connection, SQLiteTransaction transaction, string id)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT " + SelectColumns + " FROM BasketTransactions WHERE TransactionId=@id";
                command.Parameters.AddWithValue("@id", id);
                using (var reader = command.ExecuteReader()) return reader.Read() ? ReadEntry(reader) : null;
            }
        }

        private static BasketLedgerEntry ReadEntry(IDataRecord reader)
        {
            return new BasketLedgerEntry
            {
                TransactionId = Text(reader, 0), EventDateFA = Text(reader, 1), EventTime = Text(reader, 2), OperationType = Text(reader, 3),
                AccountCode = Text(reader, 4), AccountNameSnapshot = Text(reader, 5), BasketId = reader.IsDBNull(6) ? (int?)null : Convert.ToInt32(reader[6], CultureInfo.InvariantCulture),
                BasketNameSnapshot = Text(reader, 7), QuantityExact = Text(reader, 8), QuantityUnit = Text(reader, 9), AmountExact = Text(reader, 10),
                UnitPriceExact = Text(reader, 11), DepositExact = Text(reader, 12), PurchaseExact = Text(reader, 13), SourceBalanceExact = Text(reader, 14),
                Currency = Text(reader, 15), Reference = Text(reader, 16), Description = Text(reader, 17), ExtraFieldsJson = Text(reader, 18),
                RawSourceJson = Text(reader, 19), ImportWarnings = Text(reader, 20), SourceFileName = Text(reader, 21), SourceSheet = Text(reader, 22),
                SourceRowNumber = Convert.ToInt32(reader[23], CultureInfo.InvariantCulture), SourceRecordNumber = Text(reader, 24), ExternalTransactionId = Text(reader, 25),
                SourceKey = Text(reader, 26), PayloadHash = Text(reader, 27), CreatedAt = Text(reader, 28), UpdatedAt = Text(reader, 29)
            };
        }

        private static void NormalizeForSave(BasketLedgerEntry entry)
        {
            entry.EventDateFA = (entry.EventDateFA ?? "").Trim();
            entry.EventTime = (entry.EventTime ?? "").Trim();
            entry.OperationType = (entry.OperationType ?? "").Trim();
            entry.AccountCode = (entry.AccountCode ?? "").Trim();
            entry.AccountNameSnapshot = (entry.AccountNameSnapshot ?? "").Trim();
            entry.BasketNameSnapshot = (entry.BasketNameSnapshot ?? "").Trim();
            entry.QuantityUnit = (entry.QuantityUnit ?? "").Trim();
            entry.Currency = (entry.Currency ?? "").Trim();
            entry.Reference = (entry.Reference ?? "").Trim();
            entry.Description = (entry.Description ?? "").Trim();
            entry.ImportWarnings = (entry.ImportWarnings ?? "").Trim();
            entry.ExtraFieldsJson = string.IsNullOrWhiteSpace(entry.ExtraFieldsJson) ? "[]" : entry.ExtraFieldsJson;
            entry.RawSourceJson = string.IsNullOrWhiteSpace(entry.RawSourceJson) ? "[]" : entry.RawSourceJson;

            if (entry.EventDateFA.Length > 0)
            {
                if (BasketTransactionImportWizard.TryParseDate(entry.EventDateFA, out DateTime date))
                    entry.EventDateFA = JalaliDate.Format(date.Date);
                else AddWarning(entry, "تاریخ واردشده نامعتبر یا مبهم است؛ مقدار خام حفظ شد.");
            }
            if (entry.EventTime.Length > 0)
            {
                if (BasketTransactionImportWizard.TryParseTime(entry.EventTime, out string time)) entry.EventTime = time;
                else AddWarning(entry, "ساعت واردشده نامعتبر است؛ مقدار خام حفظ شد.");
            }
            entry.QuantityExact = NormalizeNumber(entry.QuantityExact, "مقدار", entry);
            entry.AmountExact = NormalizeNumber(entry.AmountExact, "مبلغ", entry);
            entry.UnitPriceExact = NormalizeNumber(entry.UnitPriceExact, "فی", entry);
            entry.DepositExact = NormalizeNumber(entry.DepositExact, "واریز / سپرده", entry);
            entry.PurchaseExact = NormalizeNumber(entry.PurchaseExact, "خرید", entry);
            entry.SourceBalanceExact = NormalizeNumber(entry.SourceBalanceExact, "ماندهٔ مبدأ", entry);
            if (entry.SourceRowNumber < 0) throw new ArgumentOutOfRangeException(nameof(entry.SourceRowNumber));
            if (string.IsNullOrWhiteSpace(entry.EventDateFA) && string.IsNullOrWhiteSpace(entry.OperationType) &&
                string.IsNullOrWhiteSpace(entry.AccountCode) && string.IsNullOrWhiteSpace(entry.BasketNameSnapshot) &&
                string.IsNullOrWhiteSpace(entry.QuantityExact) && string.IsNullOrWhiteSpace(entry.AmountExact) &&
                string.IsNullOrWhiteSpace(entry.UnitPriceExact) && string.IsNullOrWhiteSpace(entry.DepositExact) &&
                string.IsNullOrWhiteSpace(entry.PurchaseExact) && string.IsNullOrWhiteSpace(entry.SourceBalanceExact) &&
                string.IsNullOrWhiteSpace(entry.Reference) && string.IsNullOrWhiteSpace(entry.Description))
                throw new InvalidOperationException("ردیف خالی است؛ دست‌کم یک مقدار واقعی وارد کنید.");
        }

        private static string NormalizeNumber(string value, string field, BasketLedgerEntry entry)
        {
            value = (value ?? "").Trim();
            if (value.Length == 0) return "";
            if (BasketTransactionImportWizard.TryNormalizeManualNumber(value, out string exact)) return exact;
            if (!entry.IsImported || string.IsNullOrWhiteSpace(entry.ImportWarnings))
                AddWarning(entry, "عدد «" + field + "» مبهم یا نامعتبر است؛ متن دقیق حفظ شد.");
            return value;
        }

        private static void AddWarning(BasketLedgerEntry entry, string warning)
        {
            if (string.IsNullOrWhiteSpace(warning) || (entry.ImportWarnings ?? "").IndexOf(warning, StringComparison.Ordinal) >= 0) return;
            entry.ImportWarnings = string.IsNullOrWhiteSpace(entry.ImportWarnings)
                ? warning : entry.ImportWarnings.Trim() + "؛ " + warning;
        }

        private static void InsertEntry(SQLiteConnection connection, SQLiteTransaction transaction, BasketLedgerEntry entry)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"INSERT INTO BasketTransactions(
TransactionId,EventDateFA,EventTime,OperationType,AccountCode,AccountNameSnapshot,BasketId,BasketNameSnapshot,
QuantityExact,QuantityUnit,AmountExact,UnitPriceExact,DepositExact,PurchaseExact,SourceBalanceExact,Currency,Reference,
Description,ExtraFieldsJson,RawSourceJson,ImportWarnings,SourceFileName,SourceSheet,SourceRowNumber,SourceRecordNumber,
ExternalTransactionId,SourceKey,PayloadHash,CreatedAt,UpdatedAt)
VALUES(@id,@date,@time,@operation,@code,@name,@basketId,@basket,@quantity,@unit,@amount,@price,@deposit,@purchase,@balance,
@currency,@reference,@description,@extra,@raw,@warnings,@file,@sheet,@row,@sourceRecord,@external,@sourceKey,@hash,@created,@updated)";
                AddEntryParameters(command, entry);
                command.ExecuteNonQuery();
            }
        }

        private static void UpdateEntry(SQLiteConnection connection, SQLiteTransaction transaction, BasketLedgerEntry entry, string expectedHash)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"UPDATE BasketTransactions SET EventDateFA=@date,EventTime=@time,OperationType=@operation,
AccountCode=@code,AccountNameSnapshot=@name,BasketId=@basketId,BasketNameSnapshot=@basket,QuantityExact=@quantity,
QuantityUnit=@unit,AmountExact=@amount,UnitPriceExact=@price,DepositExact=@deposit,PurchaseExact=@purchase,
SourceBalanceExact=@balance,Currency=@currency,Reference=@reference,Description=@description,ExtraFieldsJson=@extra,
RawSourceJson=@raw,ImportWarnings=@warnings,PayloadHash=@hash,UpdatedAt=@updated
WHERE TransactionId=@id AND PayloadHash=@expectedHash";
                AddEntryParameters(command, entry);
                command.Parameters.AddWithValue("@expectedHash", expectedHash);
                if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("ردیف دفتر سبد هنگام ذخیره تغییر کرد؛ هیچ بازنویسی انجام نشد.");
            }
        }

        private static void AddEntryParameters(SQLiteCommand command, BasketLedgerEntry entry)
        {
            command.Parameters.AddWithValue("@id", entry.TransactionId ?? "");
            command.Parameters.AddWithValue("@date", entry.EventDateFA ?? "");
            command.Parameters.AddWithValue("@time", entry.EventTime ?? "");
            command.Parameters.AddWithValue("@operation", entry.OperationType ?? "");
            command.Parameters.AddWithValue("@code", entry.AccountCode ?? "");
            command.Parameters.AddWithValue("@name", entry.AccountNameSnapshot ?? "");
            command.Parameters.AddWithValue("@basketId", entry.BasketId.HasValue ? (object)entry.BasketId.Value : DBNull.Value);
            command.Parameters.AddWithValue("@basket", entry.BasketNameSnapshot ?? "");
            command.Parameters.AddWithValue("@quantity", entry.QuantityExact ?? "");
            command.Parameters.AddWithValue("@unit", entry.QuantityUnit ?? "");
            command.Parameters.AddWithValue("@amount", entry.AmountExact ?? "");
            command.Parameters.AddWithValue("@price", entry.UnitPriceExact ?? "");
            command.Parameters.AddWithValue("@deposit", entry.DepositExact ?? "");
            command.Parameters.AddWithValue("@purchase", entry.PurchaseExact ?? "");
            command.Parameters.AddWithValue("@balance", entry.SourceBalanceExact ?? "");
            command.Parameters.AddWithValue("@currency", entry.Currency ?? "");
            command.Parameters.AddWithValue("@reference", entry.Reference ?? "");
            command.Parameters.AddWithValue("@description", entry.Description ?? "");
            command.Parameters.AddWithValue("@extra", entry.ExtraFieldsJson ?? "[]");
            command.Parameters.AddWithValue("@raw", entry.RawSourceJson ?? "[]");
            command.Parameters.AddWithValue("@warnings", entry.ImportWarnings ?? "");
            command.Parameters.AddWithValue("@file", Path.GetFileName(entry.SourceFileName ?? ""));
            command.Parameters.AddWithValue("@sheet", entry.SourceSheet ?? "");
            command.Parameters.AddWithValue("@row", entry.SourceRowNumber);
            command.Parameters.AddWithValue("@sourceRecord", entry.SourceRecordNumber ?? "");
            command.Parameters.AddWithValue("@external", entry.ExternalTransactionId ?? "");
            command.Parameters.AddWithValue("@sourceKey", entry.SourceKey ?? "");
            command.Parameters.AddWithValue("@hash", entry.PayloadHash ?? "");
            command.Parameters.AddWithValue("@created", entry.CreatedAt ?? "");
            command.Parameters.AddWithValue("@updated", entry.UpdatedAt ?? "");
        }

        private static void InsertAudit(SQLiteConnection connection, SQLiteTransaction transaction, string eventType,
            string referenceId, string description, string beforeHash, string afterHash, string warning)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"INSERT INTO OperationEvents
(CreatedAt,EventType,Module,ReferenceType,ReferenceID,Actor,Description,BeforeHash,AfterHash,Warning)
VALUES(@date,@event,'BasketLedger','BasketTransaction',@id,@actor,@description,@before,@after,@warning)";
                command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.Parameters.AddWithValue("@event", eventType);
                command.Parameters.AddWithValue("@id", referenceId ?? "");
                command.Parameters.AddWithValue("@actor", UserSecurityService.CurrentDisplayName ?? Environment.UserName);
                command.Parameters.AddWithValue("@description", description ?? "");
                command.Parameters.AddWithValue("@before", string.IsNullOrEmpty(beforeHash) ? (object)DBNull.Value : beforeHash);
                command.Parameters.AddWithValue("@after", afterHash ?? "");
                command.Parameters.AddWithValue("@warning", warning ?? "");
                command.ExecuteNonQuery();
            }
        }

        private static bool BasketExists(int id)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM Baskets WHERE Id=@id";
                command.Parameters.AddWithValue("@id", id);
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1;
            }
        }

        private static bool SameSourceIdentity(BasketLedgerEntry left, BasketLedgerEntry right) =>
            string.Equals(left.SourceKey ?? "", right.SourceKey ?? "", StringComparison.Ordinal) &&
            string.Equals(left.SourceFileName ?? "", right.SourceFileName ?? "", StringComparison.Ordinal) &&
            string.Equals(left.SourceSheet ?? "", right.SourceSheet ?? "", StringComparison.Ordinal) &&
            left.SourceRowNumber == right.SourceRowNumber &&
            string.Equals(left.SourceRecordNumber ?? "", right.SourceRecordNumber ?? "", StringComparison.Ordinal) &&
            string.Equals(left.ExternalTransactionId ?? "", right.ExternalTransactionId ?? "", StringComparison.Ordinal);

        private static BasketLedgerEntry Clone(BasketLedgerEntry value) => new BasketLedgerEntry
        {
            TransactionId=value.TransactionId,EventDateFA=value.EventDateFA,EventTime=value.EventTime,OperationType=value.OperationType,
            AccountCode=value.AccountCode,AccountNameSnapshot=value.AccountNameSnapshot,BasketId=value.BasketId,BasketNameSnapshot=value.BasketNameSnapshot,
            QuantityExact=value.QuantityExact,QuantityUnit=value.QuantityUnit,AmountExact=value.AmountExact,UnitPriceExact=value.UnitPriceExact,
            DepositExact=value.DepositExact,PurchaseExact=value.PurchaseExact,SourceBalanceExact=value.SourceBalanceExact,Currency=value.Currency,
            Reference=value.Reference,Description=value.Description,ExtraFieldsJson=value.ExtraFieldsJson,RawSourceJson=value.RawSourceJson,
            ImportWarnings=value.ImportWarnings,SourceFileName=value.SourceFileName,SourceSheet=value.SourceSheet,SourceRowNumber=value.SourceRowNumber,
            SourceRecordNumber=value.SourceRecordNumber,ExternalTransactionId=value.ExternalTransactionId,SourceKey=value.SourceKey,
            PayloadHash=value.PayloadHash,CreatedAt=value.CreatedAt,UpdatedAt=value.UpdatedAt
        };

        private static string HashPlan(BasketTransactionImportPlan plan) => Hash(plan.Rows.SelectMany(record => new[]
        {
            record?.SourceKey ?? "",record?.PayloadHash ?? "",record?.Result ?? "",
            record?.AlreadyImported == true ? "1" : "0",record?.HasConflict == true ? "1" : "0"
        }));

        private static string Hash(IEnumerable<string> values) => Hash(string.Concat(values.Select(value =>
            (value ?? "").Length.ToString(CultureInfo.InvariantCulture) + ":" + (value ?? "") + "|")));

        private static string Hash(string value)
        {
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(value ?? ""))
                    .Select(item => item.ToString("x2", CultureInfo.InvariantCulture)));
        }

        private static string Text(IDataRecord reader, int index) => reader.IsDBNull(index)
            ? "" : Convert.ToString(reader[index], CultureInfo.InvariantCulture) ?? "";
    }
}

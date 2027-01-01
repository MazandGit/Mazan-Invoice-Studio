using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    public sealed class PendingPaymentCandidate
    {
        public string SourceInvoiceUid { get; internal set; }
        public string SourcePaymentKey { get; internal set; }
        public string SourceInvoiceNumber { get; internal set; }
        public string SourceCustomerCode { get; internal set; }
        public string SourceCustomerName { get; internal set; }
        public string SourceStatus { get; internal set; }
        public string SourceKind { get; internal set; }
        public string SourceCurrency { get; internal set; }
        public Payment Payment { get; internal set; }
        public bool IsCurrentInvoice { get; internal set; }
        public bool CanTransfer { get; internal set; }
        public string ReviewLabel { get; internal set; }
        public string MethodLabel => Payment?.Method ?? "";
        public string AmountLabel => Payment == null ? "" : PersianText.Digits(Payment.Amount.ToString("#,0.############################", CultureInfo.InvariantCulture));
        public string DueDateLabel => Payment?.DueDate.HasValue == true ? PersianText.Digits(JalaliDate.Format(Payment.DueDate.Value)) : "تعیین نشده";
        public string StateLabel => Payment?.StateLabel ?? "";
    }

    internal sealed class PendingPaymentTransferResult
    {
        internal Payment Payment { get; set; }
        internal string BackupPath { get; set; }
        internal string SourceInvoiceNumber { get; set; }
    }

    /// <summary>
    /// Lists unresolved invoice-owned payments and safely moves a selected pending row
    /// between matching drafts. Confirmed history is never copied or moved.
    /// </summary>
    internal static class PendingPaymentTransferService
    {
        private sealed class InvoiceInfo
        {
            internal string Uid, Number, CustomerCode, CustomerName, Status;
            internal InvoiceOptions Options;
        }

        internal static List<PendingPaymentCandidate> LoadCandidates(Invoice target)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            var candidates = new List<PendingPaymentCandidate>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT p.InvoiceUid,p.EvidenceKey,p.Method,COALESCE(p.AmountExact,CAST(p.Amount AS TEXT)),
p.PaymentDate,p.Bank,p.TrackingCode,p.ChequeNumber,p.DueDate,p.Notes,p.ConfirmationState,
i.InvoiceNumber,i.CustomerCode,i.CustomerName,i.Status,i.OptionsJson
FROM Payments p JOIN Invoices i ON i.Uid=p.InvoiceUid
WHERE COALESCE(lower(trim(p.ConfirmationState)),'')<>'confirmed'
ORDER BY i.UpdatedAt DESC,i.InvoiceNumber,p.Id";
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        string sourceUid = reader.GetString(0);
                        string sourcePaymentKey = reader.IsDBNull(1) ? "" : reader.GetString(1);
                        string sourceState = reader.IsDBNull(10) ? "" : reader.GetString(10).Trim();
                        string normalizedState = sourceState == "pending" ? "pending" : sourceState == "confirmed" ? "confirmed" : "legacy";
                        var payment = new Payment
                        {
                            EvidenceKey = string.IsNullOrWhiteSpace(sourcePaymentKey) ? Guid.NewGuid().ToString("N") : sourcePaymentKey,
                            Method = reader.IsDBNull(2) ? "" : reader.GetString(2),
                            Amount = Decimal(reader.GetValue(3)),
                            PaymentDate = reader.IsDBNull(4) ? (DateTime?)null : DateTime.Parse(reader.GetString(4), CultureInfo.InvariantCulture),
                            Bank = reader.IsDBNull(5) ? "" : reader.GetString(5),
                            TrackingCode = reader.IsDBNull(6) ? "" : reader.GetString(6),
                            ChequeNumber = reader.IsDBNull(7) ? "" : reader.GetString(7),
                            DueDate = reader.IsDBNull(8) ? (DateTime?)null : DateTime.Parse(reader.GetString(8), CultureInfo.InvariantCulture),
                            Notes = reader.IsDBNull(9) ? "" : reader.GetString(9),
                            ConfirmationState = normalizedState
                        };
                        var options = InvoiceOptions.FromJson(reader.IsDBNull(15) ? null : reader.GetString(15));
                        bool current = string.Equals(sourceUid, target.Uid, StringComparison.Ordinal);
                        string review;
                        bool canTransfer = CanTransfer(target, sourceUid, sourcePaymentKey, reader.GetString(14), reader.IsDBNull(12) ? "" : reader.GetString(12), options, payment, out review);
                        candidates.Add(new PendingPaymentCandidate
                        {
                            SourceInvoiceUid = sourceUid,
                            SourcePaymentKey = sourcePaymentKey,
                            SourceInvoiceNumber = reader.GetString(11),
                            SourceCustomerCode = reader.IsDBNull(12) ? "" : reader.GetString(12),
                            SourceCustomerName = reader.IsDBNull(13) ? "" : reader.GetString(13),
                            SourceStatus = reader.GetString(14),
                            SourceKind = options.Kind,
                            SourceCurrency = options.Currency,
                            Payment = payment,
                            IsCurrentInvoice = current,
                            CanTransfer = canTransfer,
                            ReviewLabel = review
                        });
                    }
                }
            }
            return candidates;
        }

        internal static PendingPaymentTransferResult Transfer(Invoice target, PendingPaymentCandidate candidate)
        {
            UserSecurityService.Demand(AppPermission.EditInvoices);
            UserSecurityService.Demand(AppPermission.ManagePayments);
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (candidate == null || candidate.Payment == null) throw new ArgumentNullException(nameof(candidate));
            if (string.IsNullOrWhiteSpace(target.Uid) || string.IsNullOrWhiteSpace(candidate.SourceInvoiceUid) ||
                string.IsNullOrWhiteSpace(candidate.SourcePaymentKey))
                throw new InvalidOperationException("شناسهٔ پایدار فاکتور و پرداخت برای انتقال لازم است.");
            if (target.Status != "پیش‌نویس" || candidate.SourceInvoiceUid == target.Uid)
                throw new InvalidOperationException("فقط پرداختِ در انتظار از پیش‌نویس دیگری به پیش‌نویس جاری منتقل می‌شود.");

            string backup;
            try { backup = DatabaseBackupService.CreateBackup(); }
            catch (Exception ex) { throw new InvalidOperationException("پیش از انتقال پرداخت، تهیهٔ پشتیبان الزامی است؛ هیچ ردیفی تغییر نکرد.", ex); }

            Payment moved;
            string sourceNumber;
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(System.Data.IsolationLevel.Serializable))
            {
                InvoiceInfo source = ReadInvoice(connection, transaction, candidate.SourceInvoiceUid);
                InvoiceInfo destination = ReadInvoice(connection, transaction, target.Uid);
                EnsureCompatibleDrafts(target, source, destination);
                moved = ReadPendingPayment(connection, transaction, source.Uid, candidate.SourcePaymentKey);
                if (moved.ConfirmationState != "pending")
                    throw new InvalidOperationException("پرداخت دیگر در وضعیت «در انتظار» نیست؛ فهرست را بازخوانی کنید.");
                if (!string.Equals(PaymentHash(moved), PaymentHash(candidate.Payment), StringComparison.Ordinal))
                    throw new InvalidOperationException("جزئیات پرداخت از زمان بازشدن پنجره تغییر کرده‌اند؛ فهرست را بازخوانی کنید.");

                using (var duplicate = connection.CreateCommand())
                {
                    duplicate.Transaction = transaction;
                    duplicate.CommandText = "SELECT COUNT(1) FROM Payments WHERE EvidenceKey=@key AND InvoiceUid<>@source";
                    duplicate.Parameters.AddWithValue("@key", moved.EvidenceKey);
                    duplicate.Parameters.AddWithValue("@source", source.Uid);
                    if (Convert.ToInt32(duplicate.ExecuteScalar(), CultureInfo.InvariantCulture) != 0)
                        throw new InvalidOperationException("شناسهٔ رسید پرداخت قبلاً در فاکتور دیگری استفاده شده است؛ انتقال متوقف شد.");
                }

                sourceNumber = source.Number;
                int deleted;
                using (var remove = connection.CreateCommand())
                {
                    remove.Transaction = transaction;
                    remove.CommandText = "DELETE FROM Payments WHERE InvoiceUid=@source AND EvidenceKey=@key AND ConfirmationState='pending'";
                    remove.Parameters.AddWithValue("@source", source.Uid);
                    remove.Parameters.AddWithValue("@key", moved.EvidenceKey);
                    deleted = remove.ExecuteNonQuery();
                }
                if (deleted != 1) throw new InvalidOperationException("ردیف پرداخت همزمان تغییر کرده یا حذف شده است؛ هیچ انتقالی انجام نشد.");

                using (var insert = connection.CreateCommand())
                {
                    insert.Transaction = transaction;
                    insert.CommandText = @"INSERT INTO Payments(InvoiceUid,Method,Amount,PaymentDate,Bank,TrackingCode,ChequeNumber,DueDate,Notes,AmountExact,ConfirmationState,EvidenceKey)
VALUES(@uid,@method,@amount,@paid,@bank,@tracking,@cheque,@due,@notes,@exact,'pending',@key)";
                    insert.Parameters.AddWithValue("@uid", destination.Uid);
                    insert.Parameters.AddWithValue("@method", moved.Method ?? "");
                    insert.Parameters.AddWithValue("@amount", moved.Amount);
                    insert.Parameters.AddWithValue("@paid", (object)moved.PaymentDate?.ToString("s", CultureInfo.InvariantCulture) ?? DBNull.Value);
                    insert.Parameters.AddWithValue("@bank", moved.Bank ?? "");
                    insert.Parameters.AddWithValue("@tracking", moved.TrackingCode ?? "");
                    insert.Parameters.AddWithValue("@cheque", moved.ChequeNumber ?? "");
                    insert.Parameters.AddWithValue("@due", (object)moved.DueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? DBNull.Value);
                    insert.Parameters.AddWithValue("@notes", moved.Notes ?? "");
                    insert.Parameters.AddWithValue("@exact", moved.Amount.ToString("0.############################", CultureInfo.InvariantCulture));
                    insert.Parameters.AddWithValue("@key", moved.EvidenceKey);
                    insert.ExecuteNonQuery();
                }

                using (var update = connection.CreateCommand())
                {
                    update.Transaction = transaction;
                    update.CommandText = "UPDATE Invoices SET UpdatedAt=@now WHERE Uid IN (@source,@target)";
                    update.Parameters.AddWithValue("@now", now);
                    update.Parameters.AddWithValue("@source", source.Uid);
                    update.Parameters.AddWithValue("@target", destination.Uid);
                    update.ExecuteNonQuery();
                }
                string audit = "پرداخت در انتظار با حفظ شناسهٔ رسید " + moved.EvidenceKey + " منتقل شد؛ مبلغ: " +
                    moved.Amount.ToString("0.############################", CultureInfo.InvariantCulture) + " " + destination.Options.Currency +
                    "؛ منبع: " + source.Number + "؛ مقصد: " + destination.Number + "؛ SHA-256=" + PaymentHash(moved);
                AddHistory(connection, transaction, source.Uid, "PAYMENT_TRANSFER_OUT", audit, now);
                AddHistory(connection, transaction, destination.Uid, "PAYMENT_TRANSFER_IN", audit, now);
                transaction.Commit();
            }

            return new PendingPaymentTransferResult { Payment = moved, BackupPath = backup, SourceInvoiceNumber = sourceNumber };
        }

        private static bool CanTransfer(Invoice target, string sourceUid, string sourcePaymentKey, string sourceStatus, string sourceCustomerCode,
            InvoiceOptions sourceOptions, Payment payment, out string reason)
        {
            if (string.IsNullOrWhiteSpace(sourcePaymentKey))
            { reason = "برای این پرداخت شناسهٔ پایدار وجود ندارد؛ ابتدا در سند مبدأ بازبینی کنید."; return false; }
            if (string.Equals(sourceUid, target.Uid, StringComparison.Ordinal))
            { reason = "از قبل در همین فاکتور است؛ برای تعیین تکلیف همان ردیف را باز کنید."; return false; }
            if (target.Status != "پیش‌نویس")
            { reason = "فاکتور مقصد صادر شده است؛ انتقال به پیش‌نویس مجاز نیست."; return false; }
            if (payment.ConfirmationState != "pending")
            { reason = "وضعیت قدیمی/نامشخص است؛ فقط در سند مبدأ تطبیق شود."; return false; }
            if (sourceStatus != "پیش‌نویس")
            { reason = "سند مبدأ صادر شده است؛ پرداخت را در همان سند تعیین تکلیف کنید."; return false; }
            if (string.IsNullOrWhiteSpace(target.CustomerCode) || !string.Equals(target.CustomerCode, sourceCustomerCode, StringComparison.Ordinal))
            { reason = "کد طرف حساب با فاکتور مقصد یکسان نیست."; return false; }
            if (!string.Equals(target.Options?.Kind, sourceOptions?.Kind, StringComparison.Ordinal))
            { reason = "نوع خرید/فروش با فاکتور مقصد یکسان نیست."; return false; }
            if (!string.Equals(target.Options?.Currency, sourceOptions?.Currency, StringComparison.Ordinal))
            { reason = "واحد پول با فاکتور مقصد یکسان نیست."; return false; }
            reason = "قابل انتقال؛ پس از انتقال همچنان در انتظار می‌ماند و در مانده اثر ندارد.";
            return true;
        }

        private static void EnsureCompatibleDrafts(Invoice target, InvoiceInfo source, InvoiceInfo destination)
        {
            if (source == null || destination == null) throw new InvalidOperationException("فاکتور مبدأ یا مقصد دیگر موجود نیست.");
            if (source.Uid == destination.Uid || source.Status != "پیش‌نویس" || destination.Status != "پیش‌نویس")
                throw new InvalidOperationException("انتقال فقط میان دو پیش‌نویس مجاز است؛ سند صادرشده تغییر نکرد.");
            if (source.CustomerCode.Length == 0 || source.CustomerCode != destination.CustomerCode ||
                source.Options.Kind != destination.Options.Kind || source.Options.Currency != destination.Options.Currency)
                throw new InvalidOperationException("طرف حساب، نوع فاکتور یا واحد پول مبدأ با مقصد تطبیق ندارد؛ انتقال انجام نشد.");
            if (target.CustomerCode != destination.CustomerCode || target.Options?.Kind != destination.Options.Kind ||
                target.Options?.Currency != destination.Options.Currency)
                throw new InvalidOperationException("نوع، واحد پول یا طرف حساب فاکتور مقصد در فرم ذخیره نشده است؛ ابتدا ذخیره یا بازخوانی کنید.");
        }

        private static InvoiceInfo ReadInvoice(SQLiteConnection connection, SQLiteTransaction transaction, string uid)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT Uid,InvoiceNumber,CustomerCode,CustomerName,Status,OptionsJson FROM Invoices WHERE Uid=@uid";
                command.Parameters.AddWithValue("@uid", uid);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return null;
                    return new InvoiceInfo
                    {
                        Uid = reader.GetString(0), Number = reader.GetString(1),
                        CustomerCode = reader.IsDBNull(2) ? "" : reader.GetString(2),
                        CustomerName = reader.IsDBNull(3) ? "" : reader.GetString(3),
                        Status = reader.GetString(4),
                        Options = InvoiceOptions.FromJson(reader.IsDBNull(5) ? null : reader.GetString(5))
                    };
                }
            }
        }

        private static Payment ReadPendingPayment(SQLiteConnection connection, SQLiteTransaction transaction, string invoiceUid, string evidenceKey)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT Method,COALESCE(AmountExact,CAST(Amount AS TEXT)),PaymentDate,Bank,TrackingCode,
ChequeNumber,DueDate,Notes,ConfirmationState,EvidenceKey
FROM Payments WHERE InvoiceUid=@uid AND EvidenceKey=@key";
                command.Parameters.AddWithValue("@uid", invoiceUid);
                command.Parameters.AddWithValue("@key", evidenceKey);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) throw new InvalidOperationException("پرداخت مبدأ دیگر وجود ندارد؛ فهرست را بازخوانی کنید.");
                    return new Payment
                    {
                        Method = reader.IsDBNull(0) ? "" : reader.GetString(0),
                        Amount = Decimal(reader.GetValue(1)),
                        PaymentDate = reader.IsDBNull(2) ? (DateTime?)null : DateTime.Parse(reader.GetString(2), CultureInfo.InvariantCulture),
                        Bank = reader.IsDBNull(3) ? "" : reader.GetString(3),
                        TrackingCode = reader.IsDBNull(4) ? "" : reader.GetString(4),
                        ChequeNumber = reader.IsDBNull(5) ? "" : reader.GetString(5),
                        DueDate = reader.IsDBNull(6) ? (DateTime?)null : DateTime.Parse(reader.GetString(6), CultureInfo.InvariantCulture),
                        Notes = reader.IsDBNull(7) ? "" : reader.GetString(7),
                        ConfirmationState = reader.GetString(8),
                        EvidenceKey = reader.IsDBNull(9) ? evidenceKey : reader.GetString(9)
                    };
                }
            }
        }

        private static void AddHistory(SQLiteConnection connection, SQLiteTransaction transaction, string uid, string eventName, string details, string createdAt)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt) VALUES(@uid,@event,@details,@created)";
                command.Parameters.AddWithValue("@uid", uid);
                command.Parameters.AddWithValue("@event", eventName);
                command.Parameters.AddWithValue("@details", details);
                command.Parameters.AddWithValue("@created", createdAt);
                command.ExecuteNonQuery();
            }
        }

        private static string PaymentHash(Payment payment)
        {
            var text = new StringBuilder();
            foreach (string value in new[]
            {
                payment.EvidenceKey, payment.Method, payment.Amount.ToString("0.############################", CultureInfo.InvariantCulture),
                payment.PaymentDate?.ToString("o", CultureInfo.InvariantCulture) ?? "", payment.Bank, payment.TrackingCode,
                payment.ChequeNumber, payment.DueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "", payment.Notes,
                payment.ConfirmationState
            })
            {
                string item = value ?? "";
                text.Append(item.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(item).Append('|');
            }
            using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-", "").ToLowerInvariant();
        }

        private static decimal Decimal(object value) => value == null || value == DBNull.Value ? 0m :
            decimal.Parse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}

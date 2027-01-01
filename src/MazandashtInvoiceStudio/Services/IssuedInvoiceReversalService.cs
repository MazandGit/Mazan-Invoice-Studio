using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// A deliberately narrow pre-print correction path. Issued invoices are never downgraded
    /// through SaveInvoice; this service only permits a one-time return when there is no financial,
    /// import, print, or weighbridge history to preserve.
    /// </summary>
    internal static class IssuedInvoiceReversalService
    {
        private const string IssuedStatus = "صادرشده";
        private const string DraftStatus = "پیش‌نویس";

        private sealed class InvoiceState
        {
            internal string InvoiceNumber;
            internal string Status;
            internal string UpdatedAt;
            internal string InvoiceKind;
            internal string ManualNetAmountExact;
            internal string InvoiceAmountSnapshotExact;
            internal long DuplicateInvoiceNumberCount;
            internal long LineCount;
            internal long PaymentCount;
            internal long BankAllocationCount;
            internal long FinancialImportKeyCount;
            internal long LinkedWeighbridgeLineCount;
            internal long LinkedWeighbridgeRowCount;
            internal long WeighbridgeHistoryEventCount;
            internal long BankAllocationHistoryEventCount;
            internal long InvoiceHistoryCount;
            internal long InvoiceHistoryMaxId;
            internal long NonSaveInvoiceHistoryCount;
            internal long IssuedSaveCount;
            internal string Fingerprint;

            internal bool Matches(InvoiceState other)
            {
                return other != null &&
                    string.Equals(InvoiceNumber, other.InvoiceNumber, StringComparison.Ordinal) &&
                    string.Equals(Status, other.Status, StringComparison.Ordinal) &&
                    string.Equals(UpdatedAt, other.UpdatedAt, StringComparison.Ordinal) &&
                    string.Equals(InvoiceKind, other.InvoiceKind, StringComparison.Ordinal) &&
                    string.Equals(ManualNetAmountExact, other.ManualNetAmountExact, StringComparison.Ordinal) &&
                    string.Equals(InvoiceAmountSnapshotExact, other.InvoiceAmountSnapshotExact, StringComparison.Ordinal) &&
                    DuplicateInvoiceNumberCount == other.DuplicateInvoiceNumberCount &&
                    LineCount == other.LineCount && PaymentCount == other.PaymentCount &&
                    BankAllocationCount == other.BankAllocationCount &&
                    FinancialImportKeyCount == other.FinancialImportKeyCount &&
                    LinkedWeighbridgeLineCount == other.LinkedWeighbridgeLineCount &&
                    LinkedWeighbridgeRowCount == other.LinkedWeighbridgeRowCount &&
                    WeighbridgeHistoryEventCount == other.WeighbridgeHistoryEventCount &&
                    BankAllocationHistoryEventCount == other.BankAllocationHistoryEventCount &&
                    InvoiceHistoryCount == other.InvoiceHistoryCount &&
                    InvoiceHistoryMaxId == other.InvoiceHistoryMaxId &&
                    NonSaveInvoiceHistoryCount == other.NonSaveInvoiceHistoryCount &&
                    IssuedSaveCount == other.IssuedSaveCount &&
                    string.Equals(Fingerprint, other.Fingerprint, StringComparison.Ordinal);
            }
        }

        /// <summary>
        /// Returns a safe issued document to draft before it has been printed or connected to any
        /// payment, bank allocation, imported record, or weighbridge row. The verified backup and
        /// database-wide data version are checked before and under the write transaction so an
        /// unrelated concurrent commit cannot make the recovery copy stale; both audit records
        /// commit atomically with the status change.
        /// </summary>
        internal static string ReturnToDraft(string invoiceUid, string reason)
        {
            if (string.IsNullOrWhiteSpace(invoiceUid))
                throw new ArgumentException("شناسهٔ فاکتور برای بازگرداندن الزامی است.", nameof(invoiceUid));

            UserSecurityService.Demand(AppPermission.EditInvoices);
            UserSecurityService.Demand(AppPermission.EditIssuedInvoices);
            string actorUserId = UserSecurityService.CurrentSession?.UserId;
            if (string.IsNullOrWhiteSpace(actorUserId))
                throw new UnauthorizedAccessException("برای این عملیات، ورود کاربر دارای مجوز الزامی است.");

            string normalizedReason = NormalizeReason(reason);
            string backup;
            using (var connection = Database.Open())
            {
                long initialDataVersion = ReadDataVersion(connection, null);
                InvoiceState initialState;
                using (var initialTransaction = connection.BeginTransaction(IsolationLevel.Serializable))
                {
                    initialState = ReadState(connection, initialTransaction, invoiceUid);
                    EnsureReversible(initialState);
                    initialTransaction.Commit();
                }
                if (ReadDataVersion(connection, null) != initialDataVersion)
                    throw new InvalidOperationException("پایگاه داده هنگام بررسی اولیه تغییر کرد؛ پیش از تهیهٔ نسخهٔ پشتیبان دوباره بارگذاری کنید.");

                backup = DatabaseBackupService.CreateBackup();
                if (string.IsNullOrWhiteSpace(backup) || !File.Exists(backup))
                    throw new InvalidOperationException("تهیه و اعتبارسنجی نسخهٔ پشتیبان کامل نشد؛ هیچ تغییری اعمال نشد.");

                InvoiceState backupState;
                using (var backupConnection = new SQLiteConnection(
                    "Data Source=" + Path.GetFullPath(backup) + ";Version=3;Read Only=True;Pooling=False;"))
                {
                    backupConnection.Open();
                    backupState = ReadState(backupConnection, null, invoiceUid);
                    EnsureReversible(backupState);
                }
                if (!initialState.Matches(backupState))
                    throw new InvalidOperationException("وضعیت فاکتور هنگام تهیهٔ پشتیبان تغییر کرده است؛ سند بازخوانی شدنی نیست و هیچ تغییری اعمال نشد.");
                if (ReadDataVersion(connection, null) != initialDataVersion)
                    throw new InvalidOperationException("داده‌ای در پایگاه هنگام تهیه یا بررسی پشتیبان تغییر کرده است؛ برای جلوگیری از backup قدیمی، عملیات متوقف شد.");

                using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
                {
                    if (ReadDataVersion(connection, transaction) != initialDataVersion)
                        throw new InvalidOperationException("داده‌ای در پایگاه پس از تهیهٔ پشتیبان تغییر کرده است؛ برای جلوگیری از بازگردانی قدیمی، عملیات متوقف شد.");

                    InvoiceState lockedState = ReadState(connection, transaction, invoiceUid);
                    EnsureReversible(lockedState);
                    if (!backupState.Matches(lockedState))
                        throw new InvalidOperationException("پایگاه داده پس از تهیهٔ پشتیبان تغییر کرده است؛ برای جلوگیری از بازگشت وضعیت قدیمی، عملیات متوقف شد.");

                    string now = DateTime.Now.ToString("s", CultureInfo.InvariantCulture);
                    using (var update = connection.CreateCommand())
                    {
                        update.Transaction = transaction;
                        update.CommandText = @"UPDATE Invoices
SET Status=@draft,InvoiceAmountSnapshotExact=NULL,UpdatedAt=@now
WHERE Uid=@uid AND Status=@issued AND UpdatedAt=@expectedUpdatedAt";
                        update.Parameters.AddWithValue("@draft", DraftStatus);
                        update.Parameters.AddWithValue("@now", now);
                        update.Parameters.AddWithValue("@uid", invoiceUid);
                        update.Parameters.AddWithValue("@issued", IssuedStatus);
                        update.Parameters.AddWithValue("@expectedUpdatedAt", lockedState.UpdatedAt);
                        if (update.ExecuteNonQuery() != 1)
                            throw new InvalidOperationException("وضعیت فاکتور هم‌زمان تغییر کرده است؛ هیچ تغییری ثبت نشد.");
                    }

                    string auditDetails = "InvoiceUid=" + invoiceUid +
                        "; InvoiceNumber=" + lockedState.InvoiceNumber +
                        "; From=" + IssuedStatus + "; To=" + DraftStatus +
                        "; ClearedInvoiceAmountSnapshot=true" +
                        "; Backup=" + backup +
                        "; Reason=" + normalizedReason;
                    using (var history = connection.CreateCommand())
                    {
                        history.Transaction = transaction;
                        history.CommandText = @"INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt)
VALUES(@uid,'RETURN_TO_DRAFT',@details,@now)";
                        history.Parameters.AddWithValue("@uid", invoiceUid);
                        history.Parameters.AddWithValue("@details", auditDetails);
                        history.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                        history.ExecuteNonQuery();
                    }

                    UserSecurityService.RecordActionAudit(connection, transaction, actorUserId,
                        "INVOICE_RETURN_TO_DRAFT", auditDetails);
                    transaction.Commit();
                }
            }

            return backup;
        }

        private static long ReadDataVersion(SQLiteConnection connection, SQLiteTransaction transaction)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "PRAGMA data_version";
                return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        private static string NormalizeReason(string reason)
        {
            string value = (reason ?? "").Trim();
            if (value.Length < 5)
                throw new ArgumentException("برای ثبت ممیزی، دلیل را با حداقل ۵ نویسه وارد کنید.", nameof(reason));
            if (value.Length > 500)
                throw new ArgumentException("دلیل عملیات حداکثر ۵۰۰ نویسه باشد.", nameof(reason));
            if (value.Any(char.IsControl))
                throw new ArgumentException("دلیل عملیات نباید نویسهٔ کنترلی داشته باشد.", nameof(reason));
            return value;
        }

        private static InvoiceState ReadState(SQLiteConnection connection, SQLiteTransaction transaction, string invoiceUid)
        {
            var state = new InvoiceState();
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT InvoiceNumber,Status,COALESCE(UpdatedAt,''),COALESCE(InvoiceKind,'unknown'),
COALESCE(ManualNetAmountExact,''),COALESCE(InvoiceAmountSnapshotExact,'')
FROM Invoices WHERE Uid=@uid";
                command.Parameters.AddWithValue("@uid", invoiceUid);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read())
                        throw new InvalidOperationException("فاکتور برای بازگرداندن پیدا نشد؛ فهرست را بازخوانی کنید.");
                    state.InvoiceNumber = ReadText(reader, 0);
                    state.Status = ReadText(reader, 1);
                    state.UpdatedAt = ReadText(reader, 2);
                    state.InvoiceKind = ReadText(reader, 3);
                    state.ManualNetAmountExact = ReadText(reader, 4);
                    state.InvoiceAmountSnapshotExact = ReadText(reader, 5);
                }
            }

            state.DuplicateInvoiceNumberCount = ScalarInt64(connection, transaction,
                "SELECT COUNT(*) FROM Invoices WHERE InvoiceNumber=@number", ("@number", state.InvoiceNumber));
            state.LineCount = ScalarInt64(connection, transaction,
                "SELECT COUNT(*) FROM InvoiceLines WHERE InvoiceUid=@uid", ("@uid", invoiceUid));
            state.PaymentCount = ScalarInt64(connection, transaction,
                "SELECT COUNT(*) FROM Payments WHERE InvoiceUid=@uid", ("@uid", invoiceUid));
            state.BankAllocationCount = ScalarInt64(connection, transaction,
                "SELECT COUNT(*) FROM BankTransactionAllocations WHERE InvoiceUid=@uid", ("@uid", invoiceUid));
            state.FinancialImportKeyCount = ScalarInt64(connection, transaction,
                "SELECT COUNT(*) FROM FinancialImportKeys WHERE InvoiceUid=@uid", ("@uid", invoiceUid));
            state.LinkedWeighbridgeLineCount = ScalarInt64(connection, transaction,
                "SELECT COUNT(*) FROM InvoiceLines WHERE InvoiceUid=@uid AND length(trim(COALESCE(WeighbridgeRecordId,'')))>0",
                ("@uid", invoiceUid));
            state.LinkedWeighbridgeRowCount = ScalarInt64(connection, transaction,
                "SELECT COUNT(*) FROM WeighbridgeRows WHERE InvoiceUid=@uid", ("@uid", invoiceUid));
            state.WeighbridgeHistoryEventCount = ScalarInt64(connection, transaction, @"SELECT COUNT(*) FROM OperationEvents
WHERE Module='Weighbridge' AND EventType GLOB 'WEIGH_INVOICE_*'
  AND (instr(COALESCE(Description,''),'[InvoiceUid='||@uid||']')>0
       OR substr(COALESCE(Description,''),-length(@suffix))=@suffix)",
                ("@uid", invoiceUid), ("@suffix", "فاکتور " + state.InvoiceNumber));
            state.BankAllocationHistoryEventCount = ScalarInt64(connection, transaction, @"SELECT COUNT(*) FROM OperationEvents
WHERE Module='bank-ledger' AND EventType IN ('BANK_ALLOCATION_LINK','BANK_ALLOCATION_UNLINK')
  AND instr(COALESCE(Description,''),'فاکتور '||@uid)>0", ("@uid", invoiceUid));
            state.InvoiceHistoryCount = ScalarInt64(connection, transaction,
                "SELECT COUNT(*) FROM InvoiceHistory WHERE InvoiceUid=@uid", ("@uid", invoiceUid));
            state.InvoiceHistoryMaxId = ScalarInt64(connection, transaction,
                "SELECT COALESCE(MAX(Id),0) FROM InvoiceHistory WHERE InvoiceUid=@uid", ("@uid", invoiceUid));
            state.NonSaveInvoiceHistoryCount = ScalarInt64(connection, transaction,
                "SELECT COUNT(*) FROM InvoiceHistory WHERE InvoiceUid=@uid AND COALESCE(Event,'')<>'SAVE'",
                ("@uid", invoiceUid));
            state.IssuedSaveCount = ScalarInt64(connection, transaction,
                "SELECT COUNT(*) FROM InvoiceHistory WHERE InvoiceUid=@uid AND Event='SAVE' AND Details=@issued",
                ("@uid", invoiceUid), ("@issued", IssuedStatus));
            state.Fingerprint = ComputeFingerprint(connection, transaction, invoiceUid, state.InvoiceNumber);
            return state;
        }

        private static void EnsureReversible(InvoiceState state)
        {
            if (!string.Equals(state.Status, IssuedStatus, StringComparison.Ordinal))
                throw new InvalidOperationException("فقط سند با وضعیت دقیق «صادرشده» و پیش از ارسال به صف چاپ قابل بازگشت است؛ وضعیت فعلی تغییر نکرد.");
            if (state.DuplicateInvoiceNumberCount != 1)
                throw new InvalidOperationException("شمارهٔ فاکتور یکتا نیست؛ سابقهٔ مرتبط مبهم است و بازگشت انجام نشد.");
            if (state.PaymentCount > 0)
                throw new InvalidOperationException("فاکتور پرداخت یا چک در وضعیت قطعی، در انتظار یا قدیمی دارد؛ ابتدا وضعیت مالی را جداگانه بررسی کنید. هیچ تغییری اعمال نشد.");
            if (state.BankAllocationCount > 0 || state.BankAllocationHistoryEventCount > 0)
                throw new InvalidOperationException("فاکتور تخصیص فعال یا سابقه‌دار از دفتر بانک دارد؛ برای حفظ ردپای بانکی بازگشت مجاز نیست.");
            if (state.FinancialImportKeyCount > 0)
                throw new InvalidOperationException("فاکتور به شناسهٔ واردسازی مالی خارجی پیوند دارد؛ اصلاح باید از مسیر همان مبدأ انجام شود.");
            if (state.LinkedWeighbridgeLineCount > 0 || state.LinkedWeighbridgeRowCount > 0 || state.WeighbridgeHistoryEventCount > 0)
                throw new InvalidOperationException("فاکتور پیوند فعال یا سابقهٔ پیوند با دفتر باسکول دارد؛ بازگشت وضعیت مجاز نیست.");
            if (state.NonSaveInvoiceHistoryCount > 0)
                throw new InvalidOperationException("در سابقهٔ سند رویداد چاپ، پرداخت، انتقال یا رویداد دیگری ثبت شده است؛ وضعیت مالی را دستی تغییر ندهید.");
            if (state.IssuedSaveCount != 1)
                throw new InvalidOperationException("سابقهٔ صدور سند کامل یا یکتا نیست؛ برای جلوگیری از اصلاح مبهم، بازگشت انجام نشد.");
        }

        private static string ComputeFingerprint(SQLiteConnection connection, SQLiteTransaction transaction,
            string invoiceUid, string invoiceNumber)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                AppendRows(writer, connection, transaction, "invoice",
                    "SELECT * FROM Invoices WHERE Uid=@uid ORDER BY Uid", ("@uid", invoiceUid));
                AppendRows(writer, connection, transaction, "invoice-lines",
                    "SELECT * FROM InvoiceLines WHERE InvoiceUid=@uid ORDER BY Id", ("@uid", invoiceUid));
                AppendRows(writer, connection, transaction, "payments",
                    "SELECT * FROM Payments WHERE InvoiceUid=@uid ORDER BY Id", ("@uid", invoiceUid));
                AppendRows(writer, connection, transaction, "bank-allocations",
                    "SELECT * FROM BankTransactionAllocations WHERE InvoiceUid=@uid ORDER BY Id", ("@uid", invoiceUid));
                AppendRows(writer, connection, transaction, "financial-import-keys",
                    "SELECT * FROM FinancialImportKeys WHERE InvoiceUid=@uid ORDER BY ExternalKey", ("@uid", invoiceUid));
                AppendRows(writer, connection, transaction, "invoice-history",
                    "SELECT * FROM InvoiceHistory WHERE InvoiceUid=@uid ORDER BY Id", ("@uid", invoiceUid));
                AppendRows(writer, connection, transaction, "weighbridge-rows",
                    "SELECT * FROM WeighbridgeRows WHERE InvoiceUid=@uid ORDER BY RecordID", ("@uid", invoiceUid));
                AppendRows(writer, connection, transaction, "weighbridge-events", @"SELECT * FROM OperationEvents
WHERE Module='Weighbridge' AND EventType GLOB 'WEIGH_INVOICE_*'
  AND (instr(COALESCE(Description,''),'[InvoiceUid='||@uid||']')>0
       OR substr(COALESCE(Description,''),-length(@suffix))=@suffix)
ORDER BY EventID", ("@uid", invoiceUid), ("@suffix", "فاکتور " + invoiceNumber));
                AppendRows(writer, connection, transaction, "bank-allocation-events", @"SELECT * FROM OperationEvents
WHERE Module='bank-ledger' AND EventType IN ('BANK_ALLOCATION_LINK','BANK_ALLOCATION_UNLINK')
  AND instr(COALESCE(Description,''),'فاکتور '||@uid)>0
ORDER BY EventID", ("@uid", invoiceUid));
                writer.Flush();
                using (SHA256 sha = SHA256.Create())
                    return Convert.ToBase64String(sha.ComputeHash(stream.ToArray()));
            }
        }

        private static void AppendRows(BinaryWriter writer, SQLiteConnection connection, SQLiteTransaction transaction,
            string tag, string sql, params (string, object)[] parameters)
        {
            writer.Write(tag ?? "");
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = sql;
                foreach (var parameter in parameters)
                    command.Parameters.AddWithValue(parameter.Item1, parameter.Item2 ?? DBNull.Value);
                using (var reader = command.ExecuteReader())
                {
                    writer.Write(reader.FieldCount);
                    while (reader.Read())
                    {
                        writer.Write((byte)0x52);
                        for (int index = 0; index < reader.FieldCount; index++)
                        {
                            if (reader.IsDBNull(index))
                            {
                                writer.Write((byte)0);
                                continue;
                            }

                            object value = reader.GetValue(index);
                            if (value is byte[] bytes)
                            {
                                writer.Write((byte)1);
                                writer.Write(bytes.Length);
                                writer.Write(bytes);
                            }
                            else
                            {
                                writer.Write((byte)2);
                                writer.Write(value.GetType().FullName ?? "");
                                writer.Write(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
                            }
                        }
                    }
                    writer.Write((byte)0x45);
                }
            }
        }

        private static long ScalarInt64(SQLiteConnection connection, SQLiteTransaction transaction,
            string sql, params (string, object)[] parameters)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = sql;
                foreach (var parameter in parameters)
                    command.Parameters.AddWithValue(parameter.Item1, parameter.Item2 ?? DBNull.Value);
                object value = command.ExecuteScalar();
                return value == null || value == DBNull.Value
                    ? 0L : Convert.ToInt64(value, CultureInfo.InvariantCulture);
            }
        }

        private static string ReadText(IDataRecord reader, int index)
        {
            return reader.IsDBNull(index) ? "" : Convert.ToString(reader.GetValue(index), CultureInfo.InvariantCulture) ?? "";
        }
    }
}

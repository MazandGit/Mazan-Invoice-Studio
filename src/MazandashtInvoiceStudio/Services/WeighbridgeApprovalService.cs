using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Records the operator's explicit approval of a complete weighbridge payload before
    /// it can be newly linked to an invoice. The payload hash and current link are the
    /// approval concurrency boundary; later edits return the row to review.
    /// </summary>
    public static class WeighbridgeApprovalService
    {
        public const string ApprovedWorkflowStatus = "تأییدشده";
        private const string InitialWorkflowStatus = "محاسبه نشده";
        private const string ReviewingWorkflowStatus = "در حال بررسی";

        private sealed class StoredRow
        {
            internal string RecordId;
            internal string EventDate;
            internal string EventTime;
            internal string Operation;
            internal string AccountCode;
            internal string Product;
            internal string BasketCount;
            internal string GrossWeight;
            internal string PayloadJson;
            internal string PayloadHash;
            internal string WorkflowStatus;
            internal string InvoiceUid;
        }

        public static string ApproveForInvoice(string recordId, string expectedPayloadHash,
            string expectedWorkflowStatus, string expectedInvoiceUid)
        {
            if (string.IsNullOrWhiteSpace(recordId))
                throw new ArgumentException("شناسهٔ ردیف باسکول برای تأیید الزامی است.", nameof(recordId));
            if (string.IsNullOrWhiteSpace(expectedPayloadHash))
                throw new ArgumentException("مهر هش ردیف برای تأیید در دسترس نیست؛ دفتر را بازخوانی کنید.", nameof(expectedPayloadHash));
            if (expectedWorkflowStatus != InitialWorkflowStatus && expectedWorkflowStatus != ReviewingWorkflowStatus)
                throw new InvalidOperationException("وضعیت فعلی ردیف اجازهٔ تأیید دوباره را نمی‌دهد.");
            if (!string.IsNullOrWhiteSpace(expectedInvoiceUid))
                throw new InvalidOperationException("تأیید باسکول باید در دفتر و پیش از پیوند مستقل انجام شود؛ ابتدا پیوند پیش‌نویس را صریحاً لغو کنید.");

            string backup;
            try { backup = DatabaseBackupService.CreateBackup(); }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای تأیید باسکول تهیهٔ پشتیبان الزامی است؛ ردیف تغییر نکرد.", ex);
            }

            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                StoredRow row = Load(connection, transaction, recordId);
                if (row == null) throw new InvalidOperationException("ردیف باسکول پیدا نشد؛ دفتر را بازخوانی کنید.");
                if (!string.Equals(row.PayloadHash, expectedPayloadHash, StringComparison.Ordinal) ||
                    !string.Equals(row.WorkflowStatus, expectedWorkflowStatus, StringComparison.Ordinal) ||
                    !string.Equals(row.InvoiceUid ?? "", expectedInvoiceUid ?? "", StringComparison.Ordinal))
                    throw new InvalidOperationException("ردیف باسکول از زمان بازبینی تغییر کرده است؛ دفتر را بازخوانی و دوباره بررسی کنید.");
                if (!string.IsNullOrWhiteSpace(row.InvoiceUid))
                    throw new InvalidOperationException("تأیید باسکول باید پیش از پیوند مستقل انجام شود؛ ابتدا پیوند پیش‌نویس را صریحاً لغو کنید.");

                Dictionary<string, string> payload = WeighbridgeImportService.ReadStoredPayload(row.PayloadJson, row.PayloadHash);
                VerifyProjection(row, payload);
                if (!WeighbridgeCompletionCriteria.IsComplete(payload))
                    throw new InvalidOperationException("ردیف ناقص باسکول را نمی‌توان برای فاکتور تأیید کرد؛ ابتدا فیلدهای لازم را کامل کنید.");
                if (string.IsNullOrWhiteSpace(row.AccountCode))
                    throw new InvalidOperationException("برای تأیید پیوندپذیر به فاکتور، کد طرف حساب را وارد کنید.");
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"UPDATE WeighbridgeRows SET WorkflowStatus=@approved,UpdatedAt=@now
WHERE RecordID=@id AND PayloadHash=@hash AND WorkflowStatus=@status
  AND ((InvoiceUid IS NULL AND @invoiceUid='') OR InvoiceUid=@invoiceUid)";
                    command.Parameters.AddWithValue("@approved", ApprovedWorkflowStatus);
                    command.Parameters.AddWithValue("@now", now);
                    command.Parameters.AddWithValue("@id", row.RecordId);
                    command.Parameters.AddWithValue("@hash", row.PayloadHash);
                    command.Parameters.AddWithValue("@status", row.WorkflowStatus);
                    command.Parameters.AddWithValue("@invoiceUid", row.InvoiceUid ?? "");
                    if (command.ExecuteNonQuery() != 1)
                        throw new InvalidOperationException("ردیف باسکول هم‌زمان تغییر کرده است؛ تأیید انجام نشد.");
                }

                WeighbridgeImportService.InsertEvent(connection, transaction, new WeighbridgeImportOperation
                {
                    Action = WeighbridgeImportAction.Merge,
                    RecordId = row.RecordId,
                    EventDate = row.EventDate,
                    EventTime = row.EventTime,
                    ExpectedPayloadHash = row.PayloadHash,
                    ExpectedWorkflowStatus = row.WorkflowStatus,
                    ExpectedInvoiceUid = row.InvoiceUid,
                    Payload = payload,
                    SourceRows = "تأیید صریح دفتر عملیاتی",
                    EventType = "WEIGH_APPROVAL",
                    EventDescription = "تأیید صریح ردیف کامل باسکول برای استفاده در فاکتور"
                }, "WEIGH_APPROVAL", Environment.UserName ?? "", now, row.PayloadHash, row.PayloadHash, "");

                transaction.Commit();
            }
            return backup;
        }

        private static StoredRow Load(SQLiteConnection connection, SQLiteTransaction transaction, string recordId)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,
ProductDisplay,BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash,WorkflowStatus,InvoiceUid
FROM WeighbridgeRows WHERE RecordID=@id";
                command.Parameters.AddWithValue("@id", recordId);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return null;
                    return new StoredRow
                    {
                        RecordId = reader.GetString(0),
                        EventDate = reader.GetString(1),
                        EventTime = reader.GetString(2),
                        Operation = reader.GetString(3),
                        AccountCode = reader.GetString(4),
                        Product = reader.GetString(5),
                        BasketCount = reader.GetString(6),
                        GrossWeight = reader.GetString(7),
                        PayloadJson = reader.GetString(8),
                        PayloadHash = reader.GetString(9),
                        WorkflowStatus = reader.GetString(10),
                        InvoiceUid = reader.IsDBNull(11) ? "" : reader.GetString(11)
                    };
                }
            }
        }

        private static void VerifyProjection(StoredRow row, IDictionary<string, string> payload)
        {
            if (!string.Equals(row.EventDate, Value(payload, "WEIGH.EVENT_DATE"), StringComparison.Ordinal) ||
                !string.Equals(row.EventTime, Value(payload, "WEIGH.EVENT_TIME"), StringComparison.Ordinal) ||
                !string.Equals(row.Operation, Value(payload, "WEIGH.OPERATION_DISPLAY"), StringComparison.Ordinal) ||
                !string.Equals(row.AccountCode, Value(payload, "WEIGH.ACCOUNT_CODE"), StringComparison.Ordinal) ||
                !string.Equals(row.Product, Value(payload, "WEIGH.PRODUCT_DISPLAY"), StringComparison.Ordinal) ||
                !string.Equals(row.BasketCount, Value(payload, "WEIGH.BASKET_COUNT"), StringComparison.Ordinal) ||
                !string.Equals(row.GrossWeight, Value(payload, "WEIGH.GROSS_WEIGHT_KG"), StringComparison.Ordinal))
                throw new InvalidOperationException("ستون‌های کلیدی ردیف باسکول با payload هش‌شده یکسان نیستند؛ تأیید متوقف شد.");
            if (row.Operation != "خرید" && row.Operation != "فروش")
                throw new InvalidOperationException("نوع عملیات ردیف باسکول برای تأیید معتبر نیست.");
        }

        private static string Value(IDictionary<string, string> payload, string key)
        {
            string value;
            return payload != null && payload.TryGetValue(key, out value) ? value ?? "" : "";
        }
    }
}

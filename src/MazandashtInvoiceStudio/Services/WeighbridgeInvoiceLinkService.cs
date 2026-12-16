using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Keeps the one-to-one weighbridge-row / invoice-line link inside the invoice save
    /// transaction. The invoice line is the editable snapshot; a successful save mirrors
    /// its product and scale values back to that exact operational row.
    /// </summary>
    public static class WeighbridgeInvoiceLinkService
    {
        public const string InvoicedWorkflowStatus = "تأییدشده/فاکتورشده";
        public const string ApprovedWorkflowStatus = WeighbridgeApprovalService.ApprovedWorkflowStatus;
        private const string InitialWorkflowStatus = "محاسبه نشده";
        private const string ReviewingWorkflowStatus = "در حال بررسی";

        private sealed class StoredRow
        {
            internal string RecordId;
            internal string EventDate;
            internal string EventTime;
            internal string Operation;
            internal string AccountCode;
            internal string AccountDisplay;
            internal string Product;
            internal string BasketCount;
            internal string GrossWeight;
            internal string PayloadJson;
            internal string PayloadHash;
            internal string WorkflowStatus;
            internal string InvoiceUid;
            internal Dictionary<string, string> Payload;
        }

        public static List<WeighbridgeLedgerRecord> LoadRowsForAccount(string accountCode, string invoiceUid, string invoiceKind)
        {
            if (string.IsNullOrWhiteSpace(accountCode)) return new List<WeighbridgeLedgerRecord>();
            string operation = OperationForKind(invoiceKind);
            return WeighbridgeLedgerService.LoadRows()
                .Where(row =>
                {
                    bool linkedToCurrentInvoice = !string.IsNullOrWhiteSpace(invoiceUid) &&
                        string.Equals(row.InvoiceUid, invoiceUid, StringComparison.Ordinal);
                    return string.Equals(row.AccountCode, accountCode, StringComparison.Ordinal) &&
                        (string.IsNullOrWhiteSpace(row.InvoiceUid) || linkedToCurrentInvoice) &&
                        (linkedToCurrentInvoice ||
                         (row.IsComplete && IsApprovedWorkflowStatus(row.WorkflowStatus) &&
                          string.Equals(row.OperationDisplay, operation, StringComparison.Ordinal)));
                })
                .ToList();
        }

        public static WeighbridgeLedgerEntry CreateQuickEntry(string accountCode, string accountDisplay,
            string invoiceKind, DateTime localNow)
        {
            if (string.IsNullOrWhiteSpace(accountCode))
                throw new ArgumentException("کد طرف حساب برای ثبت سریع باسکول الزامی است.", nameof(accountCode));
            return new WeighbridgeLedgerEntry
            {
                EventDateFA = JalaliDate.Format(localNow.Date),
                EventTime = localNow.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                OperationDisplay = OperationForKind(invoiceKind),
                AccountCode = accountCode.Trim(),
                AccountDisplay = accountDisplay ?? ""
            };
        }

        internal static void Save(SQLiteConnection connection, SQLiteTransaction transaction, Invoice invoice, bool allowWeighbridgeUnlink)
        {
            if (connection == null) throw new ArgumentNullException(nameof(connection));
            if (transaction == null) throw new ArgumentNullException(nameof(transaction));
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));

            List<InvoiceLine> linkedLines = invoice.Lines
                .Where(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId)).ToList();
            if (linkedLines.Count > 1)
                throw new InvalidOperationException("طبق پیوند یک‌به‌یک، هر فاکتور فقط می‌تواند یک ردیف باسکول داشته باشد.");

            InvoiceLine linkedLine = linkedLines.SingleOrDefault();
            if (linkedLine != null && string.IsNullOrWhiteSpace(linkedLine.ProductName))
                throw new InvalidOperationException("قلم پیوندخورده به باسکول باید نام محصول داشته باشد؛ ابتدا نام محصول را ثبت کنید یا پیوند را بردارید.");

            string currentRecordId = FindInvoiceRecordId(connection, transaction, invoice.Uid);
            string candidateRecordId = linkedLine == null ? "" : linkedLine.WeighbridgeRecordId.Trim();
            if (!string.IsNullOrWhiteSpace(currentRecordId) &&
                !string.Equals(currentRecordId, candidateRecordId, StringComparison.Ordinal))
            {
                if (!allowWeighbridgeUnlink || !string.IsNullOrWhiteSpace(candidateRecordId))
                    throw new InvalidOperationException("برای جلوگیری از لغو ناخواستهٔ پیوند، از دکمهٔ مستقل «لغو پیوند» استفاده کنید.");
                StoredRow current = LoadById(connection, transaction, currentRecordId);
                if (current == null) throw new InvalidOperationException("ردیف پیوندخوردهٔ باسکول پیدا نشد؛ ذخیره متوقف شد.");
                Detach(connection, transaction, invoice, current);
            }

            if (linkedLine == null) return;

            StoredRow candidate = LoadById(connection, transaction, candidateRecordId);
            if (candidate == null) throw new InvalidOperationException("ردیف باسکول برای پیوند پیدا نشد؛ دفتر را دوباره بارگذاری کنید.");
            SaveCandidate(connection, transaction, invoice, linkedLine, candidate);
        }

        private static void SaveCandidate(SQLiteConnection connection, SQLiteTransaction transaction,
            Invoice invoice, InvoiceLine line, StoredRow row)
        {
            bool linkedToThisInvoice = string.Equals(row.InvoiceUid, invoice.Uid, StringComparison.Ordinal);
            if (!string.IsNullOrWhiteSpace(row.InvoiceUid) && !linkedToThisInvoice)
                throw new InvalidOperationException("این ردیف باسکول از قبل به فاکتور دیگری پیوند دارد.");
            if (!string.Equals(line.WeighbridgeInvoiceUidSnapshot ?? "", row.InvoiceUid ?? "", StringComparison.Ordinal))
                throw new InvalidOperationException("وضعیت پیوند ردیف باسکول از زمان بارگذاری تغییر کرده است؛ فاکتور را دوباره بارگذاری کنید.");
            if (string.IsNullOrWhiteSpace(line.WeighbridgePayloadHashSnapshot) ||
                !string.Equals(line.WeighbridgePayloadHashSnapshot, row.PayloadHash, StringComparison.Ordinal))
                throw new InvalidOperationException("ردیف باسکول از زمان بارگذاری یا انتخاب تغییر کرده است؛ فهرست را بازخوانی و ردیف را دوباره بررسی کنید.");
            if (string.IsNullOrWhiteSpace(invoice.CustomerCode) ||
                !string.Equals(row.AccountCode, invoice.CustomerCode, StringComparison.Ordinal))
                throw new InvalidOperationException("کد طرف حساب فاکتور با حساب ثبت‌شده در ردیف باسکول یکسان نیست.");
            if (invoice.Options == null || invoice.Options.KindUnconfirmed)
                throw new InvalidOperationException("نوع خرید یا فروش فاکتور را پیش از پیوند باسکول تأیید کنید.");
            if (!string.Equals(row.Operation, OperationForKind(invoice.Options.Kind), StringComparison.Ordinal))
                throw new InvalidOperationException("نوع عملیات باسکول با نوع فاکتور خرید/فروش سازگار نیست.");
            if (string.IsNullOrWhiteSpace(row.AccountCode))
                throw new InvalidOperationException("کد طرف حساب برای پیوند ردیف باسکول الزامی است.");
            if (!WeighbridgeCompletionCriteria.IsComplete(row.Payload))
                throw new InvalidOperationException("ردیف ناقص باسکول تا تکمیل اطلاعات عملیاتی قابل پیوند به فاکتور نیست.");

            string storedPayloadProduct = Value(row.Payload, "WEIGH.PRODUCT_DISPLAY");
            decimal storedPayloadBasketCount = DecimalValue(Value(row.Payload, "WEIGH.BASKET_COUNT"));
            decimal storedPayloadGrossWeight = DecimalValue(Value(row.Payload, "WEIGH.GROSS_WEIGHT_KG"));
            if (!string.Equals(row.Product, storedPayloadProduct, StringComparison.Ordinal) ||
                DecimalValue(row.BasketCount) != storedPayloadBasketCount || DecimalValue(row.GrossWeight) != storedPayloadGrossWeight)
                throw new InvalidOperationException("مقادیر ستون‌های ردیف باسکول با payload هش‌شده سازگار نیست؛ ذخیره متوقف شد.");

            string product = line.ProductName.Trim();
            string basketCount = line.BasketCount.ToString(CultureInfo.InvariantCulture);
            string grossWeight = Canonical(line.GrossWeight);
            bool payloadChanged = !string.Equals(storedPayloadProduct, product, StringComparison.Ordinal) ||
                storedPayloadBasketCount != line.BasketCount || storedPayloadGrossWeight != line.GrossWeight;
            bool invoiceIssued = IsIssued(invoice.Status);
            bool statusChanged = invoiceIssued && row.WorkflowStatus != InvoicedWorkflowStatus;

            if (row.WorkflowStatus == InvoicedWorkflowStatus)
            {
                if (!linkedToThisInvoice || !invoiceIssued)
                    throw new InvalidOperationException("ردیف باسکول فاکتورشده قابل پیوند مجدد یا بازگرداندن به پیش‌نویس نیست.");
                if (payloadChanged)
                    throw new InvalidOperationException("ردیف باسکول فاکتورشده فقط در مرحلهٔ اصلاح سند قابل تغییر است؛ تغییری ذخیره نشد.");
                return;
            }
            bool newlyLinked = !linkedToThisInvoice;
            bool approved = IsApprovedWorkflowStatus(row.WorkflowStatus);
            if (newlyLinked && payloadChanged)
                throw new InvalidOperationException("مقادیر قلم هنگام پیوند باید با snapshot تأییدشدهٔ باسکول یکسان باشند؛ ابتدا ردیف را در دفتر ویرایش و دوباره تأیید کنید.");
            if (newlyLinked && !approved)
                throw new InvalidOperationException("فقط ردیف باسکولِ صریحاً تأییدشده را می‌توان به فاکتور پیوند زد.");
            if (invoiceIssued && !approved)
                throw new InvalidOperationException("پیش از صدور، ردیف باسکول باید از دفتر عملیاتی صریحاً تأیید شود.");
            if (invoiceIssued && payloadChanged)
                throw new InvalidOperationException("تغییر محصول، تعداد یا وزن باسکول را ابتدا در پیش‌نویس ذخیره و سپس دوباره تأیید کنید؛ صدور با مقادیر تأییدنشده متوقف شد.");
            if (!newlyLinked && !payloadChanged && !statusChanged) return;
            if (!approved && row.WorkflowStatus != InitialWorkflowStatus && row.WorkflowStatus != ReviewingWorkflowStatus)
                throw new InvalidOperationException("وضعیت فعلی ردیف باسکول اجازهٔ پیوند به فاکتور را نمی‌دهد.");

            var payload = new Dictionary<string, string>(row.Payload, StringComparer.Ordinal)
            {
                ["WEIGH.PRODUCT_DISPLAY"] = product,
                ["WEIGH.BASKET_COUNT"] = basketCount,
                ["WEIGH.GROSS_WEIGHT_KG"] = grossWeight
            };
            string afterHash = WeighbridgeImportService.HashPayload(payload);
            string payloadJson = WeighbridgeImportService.SerializePayload(payload);
            string nextStatus = invoiceIssued ? InvoicedWorkflowStatus :
                payloadChanged ? ReviewingWorkflowStatus : row.WorkflowStatus;
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);

            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"UPDATE WeighbridgeRows SET
ProductDisplay=@product,BasketCountExact=@basket,GrossWeightExact=@gross,
PayloadJson=@payload,PayloadHash=@hash,InvoiceUid=@invoiceUid,WorkflowStatus=@nextStatus,UpdatedAt=@now
WHERE RecordID=@id AND PayloadHash=@beforeHash AND WorkflowStatus=@oldStatus
  AND ((InvoiceUid IS NULL AND @oldInvoiceUid='') OR InvoiceUid=@oldInvoiceUid)";
                command.Parameters.AddWithValue("@product", product);
                command.Parameters.AddWithValue("@basket", basketCount);
                command.Parameters.AddWithValue("@gross", grossWeight);
                command.Parameters.AddWithValue("@payload", payloadJson);
                command.Parameters.AddWithValue("@hash", afterHash);
                command.Parameters.AddWithValue("@invoiceUid", invoice.Uid);
                command.Parameters.AddWithValue("@nextStatus", nextStatus);
                command.Parameters.AddWithValue("@now", now);
                command.Parameters.AddWithValue("@id", row.RecordId);
                command.Parameters.AddWithValue("@beforeHash", row.PayloadHash);
                command.Parameters.AddWithValue("@oldStatus", row.WorkflowStatus);
                command.Parameters.AddWithValue("@oldInvoiceUid", row.InvoiceUid ?? "");
                if (command.ExecuteNonQuery() != 1)
                    throw new InvalidOperationException("ردیف باسکول هم‌زمان تغییر کرده است؛ فاکتور را دوباره بارگذاری و بررسی کنید.");
            }

            if (newlyLinked || payloadChanged || statusChanged)
            {
                string eventType = invoiceIssued ? "WEIGH_INVOICE_ISSUE" :
                    payloadChanged ? "WEIGH_INVOICE_EDIT" : "WEIGH_INVOICE_LINK";
                string description = invoiceIssued
                    ? "پیوند و تأیید ردیف باسکول پس از صدور فاکتور " + invoice.InvoiceNumber
                    : payloadChanged
                        ? "ویرایش ردیف پیوندخوردهٔ باسکول از فاکتور " + invoice.InvoiceNumber
                        : "پیوند ردیف باسکول به پیش‌نویس فاکتور " + invoice.InvoiceNumber;
                WriteEvent(connection, transaction, row, eventType, description, afterHash, now);
            }
            line.WeighbridgePayloadHashSnapshot = afterHash;
            line.WeighbridgeInvoiceUidSnapshot = invoice.Uid;
        }

        private static void Detach(SQLiteConnection connection, SQLiteTransaction transaction, Invoice invoice, StoredRow row)
        {
            if (!string.Equals(row.InvoiceUid, invoice.Uid, StringComparison.Ordinal))
                throw new InvalidOperationException("پیوند فعلی فاکتور با ردیف باسکول سازگار نیست.");
            if (row.WorkflowStatus == InvoicedWorkflowStatus || IsIssued(invoice.Status))
                throw new InvalidOperationException("پیوند ردیف فاکتورشده قابل حذف نیست؛ اصلاح سند صادرشده خارج از این مرحله است.");
            if (row.WorkflowStatus != InitialWorkflowStatus && row.WorkflowStatus != ReviewingWorkflowStatus &&
                row.WorkflowStatus != ApprovedWorkflowStatus)
                throw new InvalidOperationException("وضعیت فعلی ردیف باسکول اجازهٔ لغو پیوند را نمی‌دهد.");

            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"UPDATE WeighbridgeRows SET InvoiceUid=NULL,UpdatedAt=@now
WHERE RecordID=@id AND InvoiceUid=@invoiceUid AND PayloadHash=@hash AND WorkflowStatus=@status";
                command.Parameters.AddWithValue("@now", now);
                command.Parameters.AddWithValue("@id", row.RecordId);
                command.Parameters.AddWithValue("@invoiceUid", invoice.Uid);
                command.Parameters.AddWithValue("@hash", row.PayloadHash);
                command.Parameters.AddWithValue("@status", row.WorkflowStatus);
                if (command.ExecuteNonQuery() != 1)
                    throw new InvalidOperationException("ردیف باسکول هم‌زمان تغییر کرده است؛ لغو پیوند انجام نشد.");
            }
            WriteEvent(connection, transaction, row, "WEIGH_INVOICE_UNLINK",
                "لغو پیوند ردیف باسکول از پیش‌نویس فاکتور " + invoice.InvoiceNumber,
                row.PayloadHash, now);
        }

        private static void WriteEvent(SQLiteConnection connection, SQLiteTransaction transaction,
            StoredRow row, string eventType, string description, string afterHash, string createdAt)
        {
            WeighbridgeImportService.InsertEvent(connection, transaction, new WeighbridgeImportOperation
            {
                Action = WeighbridgeImportAction.Merge,
                RecordId = row.RecordId,
                EventDate = row.EventDate,
                EventTime = row.EventTime,
                ExpectedPayloadHash = row.PayloadHash,
                EventType = eventType,
                EventDescription = description,
                SourceRows = "فاکتور "
            }, eventType, Environment.UserName ?? "", createdAt, row.PayloadHash, afterHash, "");
        }

        private static StoredRow LoadById(SQLiteConnection connection, SQLiteTransaction transaction, string recordId)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,AccountDisplay,
ProductDisplay,BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash,WorkflowStatus,InvoiceUid
FROM WeighbridgeRows WHERE RecordID=@id";
                command.Parameters.AddWithValue("@id", recordId);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return null;
                    var row = new StoredRow
                    {
                        RecordId = reader.GetString(0),
                        EventDate = reader.GetString(1),
                        EventTime = reader.GetString(2),
                        Operation = reader.GetString(3),
                        AccountCode = reader.GetString(4),
                        AccountDisplay = reader.GetString(5),
                        Product = reader.GetString(6),
                        BasketCount = reader.GetString(7),
                        GrossWeight = reader.GetString(8),
                        PayloadJson = reader.GetString(9),
                        PayloadHash = reader.GetString(10),
                        WorkflowStatus = reader.GetString(11),
                        InvoiceUid = reader.IsDBNull(12) ? "" : reader.GetString(12)
                    };
                    row.Payload = WeighbridgeImportService.ReadStoredPayload(row.PayloadJson, row.PayloadHash);
                    return row;
                }
            }
        }

        private static string FindInvoiceRecordId(SQLiteConnection connection, SQLiteTransaction transaction, string invoiceUid)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT RecordID FROM WeighbridgeRows WHERE InvoiceUid=@uid";
                command.Parameters.AddWithValue("@uid", invoiceUid);
                object value = command.ExecuteScalar();
                return value == null || value == DBNull.Value ? "" : Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }

        private static string OperationForKind(string invoiceKind)
        {
            return string.Equals(invoiceKind, "purchase", StringComparison.OrdinalIgnoreCase) ? "خرید" : "فروش";
        }

        private static bool IsIssued(string status)
        {
            return string.Equals(status, "صادرشده", StringComparison.Ordinal) ||
                string.Equals(status, "ارسال‌شده برای چاپ", StringComparison.Ordinal);
        }

        private static bool IsApprovedWorkflowStatus(string status)
        {
            return string.Equals(status, ApprovedWorkflowStatus, StringComparison.Ordinal);
        }

        private static decimal DecimalValue(string value)
        {
            decimal result;
            if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out result))
                throw new InvalidOperationException("مقدار دقیق باسکول قابل خواندن نیست؛ ردیف برای بررسی دستی حفظ شد.");
            return result;
        }

        private static string Canonical(decimal value)
        {
            return value.ToString("0.############################", CultureInfo.InvariantCulture);
        }

        private static string Value(IDictionary<string, string> payload, string key)
        {
            string value;
            return payload != null && payload.TryGetValue(key, out value) ? value ?? "" : "";
        }
    }
}

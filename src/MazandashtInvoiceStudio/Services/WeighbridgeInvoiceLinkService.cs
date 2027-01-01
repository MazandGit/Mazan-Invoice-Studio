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
    /// Synchronizes explicitly linked weighbridge rows with invoice lines in the same SQLite
    /// transaction. Complete purchase lines may create a corresponding weighbridge row when no
    /// row has been selected; sales-row creation and cardinality remain governed by explicit
    /// weighbridge selection so no weight-aggregation policy is assumed.
    /// </summary>
    public static class WeighbridgeInvoiceLinkService
    {
        public const string InvoicedWorkflowStatus = "تأییدشده/فاکتورشده";
        public const string DraftLinkedWorkflowStatus = "پیوندخورده به پیش‌نویس فاکتور";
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
                         (IsLinkableWorkflowStatus(row.WorkflowStatus) && string.Equals(row.OperationDisplay, operation, StringComparison.Ordinal)));
                })
                .ToList();
        }

        public static WeighbridgeLedgerEntry CreateQuickEntry(string accountCode, string accountDisplay,
            string invoiceKind, DateTime localNow, string vehiclePlate = "", string destinationCity = "")
        {
            if (string.IsNullOrWhiteSpace(accountCode))
                throw new ArgumentException("کد طرف حساب برای ثبت سریع باسکول الزامی است.", nameof(accountCode));
            string normalizedPlate = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(vehiclePlate);
            VehicleDriverRecord savedDriver = normalizedPlate.Length == 0 ? null : VehicleDriverService.Find(normalizedPlate);
            return new WeighbridgeLedgerEntry
            {
                EventDateFA = JalaliDate.Format(localNow.Date),
                EventTime = localNow.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                OperationDisplay = OperationForKind(invoiceKind),
                AccountCode = accountCode.Trim(),
                AccountDisplay = accountDisplay ?? "",
                VehiclePlate = normalizedPlate,
                DriverName = savedDriver?.DriverName ?? "",
                DriverPhone = savedDriver?.DriverPhone ?? "",
                DestinationCity = (destinationCity ?? "").Trim()
            };
        }

        internal static bool RequiresWeighbridgeSync(Invoice invoice)
        {
            if (invoice?.Options == null || invoice.Options.KindUnconfirmed || invoice.Options.Kind != "purchase" ||
                string.IsNullOrWhiteSpace(invoice.CustomerCode)) return false;
            return invoice.Lines != null && invoice.Lines.Any(line => line != null &&
                string.IsNullOrWhiteSpace(line.WeighbridgeRecordId) &&
                !string.IsNullOrWhiteSpace(line.ProductName) && line.GrossWeight > 0m && line.BasketCount >= 0);
        }

        internal static void Save(SQLiteConnection connection, SQLiteTransaction transaction, Invoice invoice, bool allowWeighbridgeUnlink)
        {
            if (connection == null) throw new ArgumentNullException(nameof(connection));
            if (transaction == null) throw new ArgumentNullException(nameof(transaction));
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));

            var currentRows = FindInvoiceRows(connection, transaction, invoice.Uid)
                .Select(recordId => LoadById(connection, transaction, recordId))
                .Where(row => row != null).ToList();
            List<InvoiceLine> linkedLines = invoice.Lines
                .Where(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId)).ToList();
            var candidateIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (InvoiceLine line in linkedLines)
                if (!candidateIds.Add(line.WeighbridgeRecordId.Trim()))
                    throw new InvalidOperationException("یک ردیف باسکول را نمی‌توان به چند قلم فاکتور پیوند داد.");

            bool kindConfirmed = invoice.Options != null && !invoice.Options.KindUnconfirmed;
            bool purchase = kindConfirmed && invoice.Options.Kind == "purchase";
            bool sale = kindConfirmed && invoice.Options.Kind == "sale";

            if (!allowWeighbridgeUnlink)
            {
                if (purchase) EnsurePurchaseRows(connection, transaction, invoice);
                linkedLines = invoice.Lines
                    .Where(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId)).ToList();
                candidateIds = new HashSet<string>(linkedLines.Select(line => line.WeighbridgeRecordId.Trim()), StringComparer.Ordinal);
            }

            foreach (StoredRow current in currentRows.Where(row => !candidateIds.Contains(row.RecordId)))
            {
                if (!allowWeighbridgeUnlink)
                    throw new InvalidOperationException("برای جلوگیری از لغو ناخواستهٔ پیوند، از دکمهٔ مستقل «لغو پیوند» استفاده کنید.");
                Detach(connection, transaction, invoice, current);
            }

            foreach (InvoiceLine line in linkedLines)
            {
                if (string.IsNullOrWhiteSpace(line.ProductName) && !sale)
                    throw new InvalidOperationException("قلم خرید پیوندخورده به باسکول باید نوع محصول داشته باشد.");
                StoredRow candidate = LoadById(connection, transaction, line.WeighbridgeRecordId.Trim());
                if (candidate == null) throw new InvalidOperationException("ردیف باسکول برای پیوند پیدا نشد؛ دفتر را دوباره بارگذاری کنید.");
                SaveCandidate(connection, transaction, invoice, line, candidate);
            }

            if (sale && IsIssued(invoice.Status) && linkedLines.Count > 0)
                ValidateSaleGrossWeightMatch(connection, transaction, invoice);
        }

        private static void ValidateSaleGrossWeightMatch(SQLiteConnection connection, SQLiteTransaction transaction, Invoice invoice)
        {
            if (invoice?.Lines == null || invoice.Lines.Count == 0) return;
            if (invoice.Lines.Any(line => line == null || string.IsNullOrWhiteSpace(line.WeighbridgeRecordId)))
                throw new InvalidOperationException("برای صدور فاکتور فروشِ دارای پیوند باسکول، همهٔ اقلام باید به ردیف خروج متناظر متصل باشند.");

            decimal invoiceGrossWeight = 0m;
            decimal outboundGrossWeight = 0m;
            foreach (InvoiceLine line in invoice.Lines)
            {
                invoiceGrossWeight = checked(invoiceGrossWeight + line.GrossWeight);
                StoredRow source = LoadById(connection, transaction, line.WeighbridgeRecordId.Trim());
                if (source == null || !string.Equals(source.Operation, "فروش", StringComparison.Ordinal))
                    throw new InvalidOperationException("منبع یکی از اقلام، ردیف خروج باسکول معتبر نیست؛ فاکتور صادر نشد.");

                decimal sourceGrossWeight = DecimalValue(Value(source.Payload, "WEIGH.GROSS_WEIGHT_KG"));
                if (sourceGrossWeight != line.GrossWeight)
                    throw new InvalidOperationException("وزن ناخالص قلم «" + (line.ProductName ?? "") +
                        "» با وزن خروج ثبت‌شده در باسکول برابر نیست؛ صدور متوقف شد. وزن فاکتور یا ردیف باسکول را اصلاح کنید.");
                outboundGrossWeight = checked(outboundGrossWeight + sourceGrossWeight);
            }

            if (invoiceGrossWeight != outboundGrossWeight)
                throw new InvalidOperationException("جمع وزن ناخالص اقلام فاکتور فروش با جمع وزن خروج باسکول برابر نیست؛ صدور متوقف شد.");
        }

        private static void EnsurePurchaseRows(SQLiteConnection connection, SQLiteTransaction transaction, Invoice invoice)
        {
            if (string.IsNullOrWhiteSpace(invoice.CustomerCode)) return;
            foreach (InvoiceLine line in invoice.Lines)
            {
                if (string.IsNullOrWhiteSpace(line.WeighbridgeRecordId) &&
                    !string.IsNullOrWhiteSpace(line.ProductName) && line.GrossWeight > 0m && line.BasketCount >= 0)
                {
                    StoredRow created = CreateInvoiceRow(connection, transaction, invoice, line);
                    line.WeighbridgeRecordId = created.RecordId;
                    line.WeighbridgePayloadHashSnapshot = created.PayloadHash;
                    line.WeighbridgeInvoiceUidSnapshot = invoice.Uid;
                    line.WeighbridgeEventDateFA = created.EventDate;
                }

                if (!string.IsNullOrWhiteSpace(line.WeighbridgeRecordId) && string.IsNullOrWhiteSpace(line.ProductName))
                    throw new InvalidOperationException("هر ردیف باسکول خرید باید به قلمی با نوع محصول متصل باشد.");
                if (IsIssued(invoice.Status) && !string.IsNullOrWhiteSpace(line.ProductName) &&
                    (line.GrossWeight <= 0m || line.BasketCount < 0))
                    throw new InvalidOperationException("برای صدور خرید، هر قلم باید وزن باسکول مثبت و تعداد سبد نامنفی داشته باشد.");
            }
        }

        private static StoredRow CreateInvoiceRow(SQLiteConnection connection, SQLiteTransaction transaction,
            Invoice invoice, InvoiceLine line)
        {
            if (string.IsNullOrWhiteSpace(invoice.CustomerCode))
                throw new InvalidOperationException("برای ایجاد ردیف باسکول خرید، طرف حساب ثبت‌شده الزامی است.");
            if (invoice.Options == null || invoice.Options.KindUnconfirmed || invoice.Options.Kind != "purchase")
                throw new InvalidOperationException("ردیف خودکار باسکول فقط برای قلم خرید ایجاد می‌شود.");
            DateTime eventAt = FindUnusedEventTime(connection, transaction, DateTime.Now);
            string eventDate = JalaliDate.Format(eventAt.Date);
            string eventTime = eventAt.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            string operation = OperationForKind(invoice.Options.Kind);
            string accountDisplay = string.IsNullOrWhiteSpace(invoice.CustomerName)
                ? invoice.CustomerCode.Trim() : invoice.CustomerName.Trim();
            string product = (line.ProductName ?? "").Trim();
            string basketType = (line.BasketName ?? "").Trim();
            string basketCount = line.BasketCount.ToString(CultureInfo.InvariantCulture);
            string grossWeight = Canonical(line.GrossWeight);
            var payload = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["WEIGH.EVENT_DATE"] = eventDate,
                ["WEIGH.EVENT_TIME"] = eventTime,
                ["WEIGH.OPERATION_DISPLAY"] = operation,
                ["WEIGH.ACCOUNT_CODE"] = invoice.CustomerCode.Trim(),
                ["WEIGH.ACCOUNT_DISPLAY"] = accountDisplay,
                ["WEIGH.PRODUCT_GROUP_DISPLAY"] = line.CargoNameSnapshot ?? "",
                ["WEIGH.PRODUCT_SUBGROUP_DISPLAY"] = "",
                ["WEIGH.PRODUCT_DISPLAY"] = product,
                ["WEIGH.BASKET_TYPE_DISPLAY"] = basketType,
                ["WEIGH.BASKET_COUNT"] = basketCount,
                ["WEIGH.MANUAL_TARE_KG"] = Canonical(line.TarePerBasket),
                ["WEIGH.GROSS_WEIGHT_KG"] = grossWeight,
                ["WEIGH.AMOUNT_IRR"] = "",
                ["WEIGH.VEHICLE_PLATE"] = "",
                ["WEIGH.DRIVER_NAME"] = "",
                ["WEIGH.DRIVER_PHONE"] = "",
                ["WEIGH.DESTINATION_CITY"] = (invoice.Options.DestinationCity ?? "").Trim(),
                ["WEIGH.TRANSPORT_COST_IRR"] = "",
                ["WEIGH.DESCRIPTION"] = ""
            };
            string recordId = Guid.NewGuid().ToString("N");
            string hash = WeighbridgeImportService.HashPayload(payload);
            string json = WeighbridgeImportService.SerializePayload(payload);
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"INSERT INTO WeighbridgeRows
(RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,AccountDisplay,ProductDisplay,
BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash,WorkflowStatus,InvoiceUid,CreatedAt,UpdatedAt)
VALUES(@id,@date,@time,@operation,@account,@accountDisplay,@product,@basket,@gross,@payload,@hash,@status,@invoice,@now,@now)";
                command.Parameters.AddWithValue("@id", recordId);
                command.Parameters.AddWithValue("@date", eventDate);
                command.Parameters.AddWithValue("@time", eventTime);
                command.Parameters.AddWithValue("@operation", operation);
                command.Parameters.AddWithValue("@account", invoice.CustomerCode.Trim());
                command.Parameters.AddWithValue("@accountDisplay", accountDisplay);
                command.Parameters.AddWithValue("@product", product);
                command.Parameters.AddWithValue("@basket", basketCount);
                command.Parameters.AddWithValue("@gross", grossWeight);
                command.Parameters.AddWithValue("@payload", json);
                command.Parameters.AddWithValue("@hash", hash);
                command.Parameters.AddWithValue("@status", DraftLinkedWorkflowStatus);
                command.Parameters.AddWithValue("@invoice", invoice.Uid);
                command.Parameters.AddWithValue("@now", now);
                command.ExecuteNonQuery();
            }
            var row = new StoredRow
            {
                RecordId = recordId, EventDate = eventDate, EventTime = eventTime, Operation = operation,
                AccountCode = invoice.CustomerCode.Trim(), AccountDisplay = accountDisplay,
                Product = product, BasketCount = basketCount,
                GrossWeight = grossWeight, PayloadJson = json, PayloadHash = hash,
                WorkflowStatus = DraftLinkedWorkflowStatus, InvoiceUid = invoice.Uid, Payload = payload
            };
            WriteEvent(connection, transaction, row, "WEIGH_INVOICE_AUTO_CREATE",
                "ایجاد ردیف باسکول برای قلم خرید در فاکتور " + (invoice.InvoiceNumber ?? "") +
                    " [InvoiceUid=" + invoice.Uid + "]", hash, now);
            return row;
        }

        private static DateTime FindUnusedEventTime(SQLiteConnection connection, SQLiteTransaction transaction, DateTime localNow)
        {
            DateTime candidate = new DateTime(localNow.Year, localNow.Month, localNow.Day,
                localNow.Hour, localNow.Minute, localNow.Second, DateTimeKind.Local);
            for (int attempt = 0; attempt < 86400; attempt++)
            {
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT COUNT(1) FROM WeighbridgeRows WHERE EventDateFA=@date AND EventTime=@time";
                    command.Parameters.AddWithValue("@date", JalaliDate.Format(candidate.Date));
                    command.Parameters.AddWithValue("@time", candidate.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0) return candidate;
                }
                candidate = candidate.AddSeconds(1);
            }
            throw new InvalidOperationException("برای ثبت ردیف باسکول، ساعت یکتایی در این روز پیدا نشد.");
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
            if (!string.Equals(row.Operation, OperationForKind(invoice.Options == null ? "sale" : invoice.Options.Kind), StringComparison.Ordinal))
                throw new InvalidOperationException("نوع عملیات باسکول با نوع فاکتور خرید/فروش سازگار نیست.");

            string storedPayloadProduct = Value(row.Payload, "WEIGH.PRODUCT_DISPLAY");
            decimal storedPayloadBasketCount = DecimalValue(Value(row.Payload, "WEIGH.BASKET_COUNT"));
            decimal storedPayloadGrossWeight = DecimalValue(Value(row.Payload, "WEIGH.GROSS_WEIGHT_KG"));
            if (!string.Equals(row.Product, storedPayloadProduct, StringComparison.Ordinal) ||
                DecimalValue(row.BasketCount) != storedPayloadBasketCount || DecimalValue(row.GrossWeight) != storedPayloadGrossWeight)
                throw new InvalidOperationException("مقادیر ستون‌های ردیف باسکول با payload هش‌شده سازگار نیست؛ ذخیره متوقف شد.");

            string storedPayloadBasketType = Value(row.Payload, "WEIGH.BASKET_TYPE_DISPLAY");
            string storedManualTare = Value(row.Payload, "WEIGH.MANUAL_TARE_KG");
            bool saleInvoice = invoice.Options != null && !invoice.Options.KindUnconfirmed && invoice.Options.Kind == "sale";
            string basketType = (line.BasketName ?? "").Trim();
            string product = (line.ProductName ?? "").Trim();
            string basketCount = line.BasketCount.ToString(CultureInfo.InvariantCulture);
            // Outbound weighbridge gross weight is the source value for sales. Invoice edits may be
            // saved as a draft, but they must not overwrite the scale reading before issue validation.
            string grossWeight = saleInvoice ? Canonical(storedPayloadGrossWeight) : Canonical(line.GrossWeight);
            bool basketTypeChanged = !string.Equals(storedPayloadBasketType, basketType, StringComparison.Ordinal);
            bool grossWeightChanged = !saleInvoice && storedPayloadGrossWeight != line.GrossWeight;
            bool payloadChanged = !string.Equals(storedPayloadProduct, product, StringComparison.Ordinal) ||
                storedPayloadBasketCount != line.BasketCount || grossWeightChanged || basketTypeChanged;
            bool invoiceIssued = IsIssued(invoice.Status);
            bool statusChanged = invoiceIssued && row.WorkflowStatus != InvoicedWorkflowStatus;
            bool newlyLinked = !linkedToThisInvoice;
            if (newlyLinked || string.IsNullOrWhiteSpace(line.WeighbridgeEventDateFA))
                line.WeighbridgeEventDateFA = row.EventDate ?? "";

            if (row.WorkflowStatus == InvoicedWorkflowStatus)
            {
                if (!linkedToThisInvoice || !invoiceIssued)
                    throw new InvalidOperationException("ردیف باسکول فاکتورشده قابل پیوند مجدد یا بازگرداندن به پیش‌نویس نیست.");
                if (payloadChanged)
                    throw new InvalidOperationException("ردیف باسکول فاکتورشده فقط در مرحلهٔ اصلاح سند قابل تغییر است؛ تغییری ذخیره نشد.");
                return;
            }
            if (row.WorkflowStatus == DraftLinkedWorkflowStatus && !linkedToThisInvoice)
                throw new InvalidOperationException("ردیف پیوندخوردهٔ پیش‌نویس ابتدا باید از همان فاکتور جدا شود.");
            if (!newlyLinked && !payloadChanged && !statusChanged) return;
            if (row.WorkflowStatus != InitialWorkflowStatus && row.WorkflowStatus != ReviewingWorkflowStatus &&
                row.WorkflowStatus != DraftLinkedWorkflowStatus)
                throw new InvalidOperationException("وضعیت فعلی ردیف باسکول اجازهٔ پیوند به فاکتور را نمی‌دهد.");

            var payload = new Dictionary<string, string>(row.Payload, StringComparer.Ordinal)
            {
                ["WEIGH.PRODUCT_DISPLAY"] = product,
                ["WEIGH.BASKET_TYPE_DISPLAY"] = basketType,
                ["WEIGH.BASKET_COUNT"] = basketCount,
                ["WEIGH.GROSS_WEIGHT_KG"] = grossWeight
            };
            if (basketTypeChanged && !string.IsNullOrWhiteSpace(storedPayloadBasketType) &&
                !string.IsNullOrWhiteSpace(storedManualTare))
                payload["WEIGH.MANUAL_TARE_KG"] = "";
            string afterHash = WeighbridgeImportService.HashPayload(payload);
            string payloadJson = WeighbridgeImportService.SerializePayload(payload);
            string nextStatus = invoiceIssued ? InvoicedWorkflowStatus :
                newlyLinked ? DraftLinkedWorkflowStatus : row.WorkflowStatus;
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
                description += " [InvoiceUid=" + invoice.Uid + "]";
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
                row.WorkflowStatus != DraftLinkedWorkflowStatus)
                throw new InvalidOperationException("وضعیت فعلی ردیف باسکول اجازهٔ لغو پیوند را نمی‌دهد.");

            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"UPDATE WeighbridgeRows SET InvoiceUid=NULL,WorkflowStatus=@nextStatus,UpdatedAt=@now
WHERE RecordID=@id AND InvoiceUid=@invoiceUid AND PayloadHash=@hash AND WorkflowStatus=@status";
                command.Parameters.AddWithValue("@nextStatus", InitialWorkflowStatus);
                command.Parameters.AddWithValue("@now", now);
                command.Parameters.AddWithValue("@id", row.RecordId);
                command.Parameters.AddWithValue("@invoiceUid", invoice.Uid);
                command.Parameters.AddWithValue("@hash", row.PayloadHash);
                command.Parameters.AddWithValue("@status", row.WorkflowStatus);
                if (command.ExecuteNonQuery() != 1)
                    throw new InvalidOperationException("ردیف باسکول هم‌زمان تغییر کرده است؛ لغو پیوند انجام نشد.");
            }
            WriteEvent(connection, transaction, row, "WEIGH_INVOICE_UNLINK",
                "لغو پیوند ردیف باسکول از پیش‌نویس فاکتور " + invoice.InvoiceNumber +
                    " [InvoiceUid=" + invoice.Uid + "]",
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

        private static List<string> FindInvoiceRows(SQLiteConnection connection, SQLiteTransaction transaction, string invoiceUid)
        {
            var recordIds = new List<string>();
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT RecordID FROM WeighbridgeRows WHERE InvoiceUid=@uid ORDER BY EventDateFA,EventTime,RecordID";
                command.Parameters.AddWithValue("@uid", invoiceUid);
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) recordIds.Add(reader.GetString(0));
            }
            return recordIds;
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

        private static bool IsLinkableWorkflowStatus(string status)
        {
            return string.Equals(status, InitialWorkflowStatus, StringComparison.Ordinal) ||
                string.Equals(status, ReviewingWorkflowStatus, StringComparison.Ordinal);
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

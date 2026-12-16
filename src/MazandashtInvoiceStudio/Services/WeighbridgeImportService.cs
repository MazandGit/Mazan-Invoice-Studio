using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Matches a validated preview against persisted weighbridge rows and commits only to
    /// WeighbridgeRows + OperationEvents. It never creates customers, invoices, payments,
    /// financial import keys or ledger entries.
    /// </summary>
    public static class WeighbridgeImportService
    {
        private const string InitialWorkflowStatus = "محاسبه نشده";
        private const string ReviewingWorkflowStatus = "در حال بررسی";
        private const string ExtraFieldPrefix = "EXTRA:";

        [DataContract]
        private sealed class PayloadField
        {
            [DataMember(Name = "key", Order = 1)] public string Key { get; set; }
            [DataMember(Name = "value", Order = 2)] public string Value { get; set; }
        }

        private sealed class ExistingRow
        {
            internal string RecordId;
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

        public static WeighbridgeImportPlan Analyze(WeighbridgeImportPlan plan)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (plan.Preview == null || plan.ResolvedRows == null)
                throw new InvalidOperationException("پیش‌نمایش معتبر باسکول لازم است.");
            if (!plan.Preview.Columns.Contains(WeighbridgeImportWizard.DatabaseMatchColumn))
                throw new InvalidOperationException("ستون تطبیق پایگاه داده در پیش‌نمایش وجود ندارد؛ پیش‌نمایش را دوباره بسازید.");

            plan.PersistenceOperations = new List<WeighbridgeImportOperation>();
            plan.PersistenceAnalyzed = false;
            plan.CanCommit = false;
            plan.HasErrors = plan.ValidationHasErrors;
            plan.DatabaseDuplicateRows = 0;
            plan.DatabaseAddedRows = 0;
            plan.DatabaseMergedRows = 0;
            plan.DatabaseReplacedRows = 0;
            plan.DatabaseRejectedRows = 0;
            plan.DatabaseNoChangeRows = 0;
            plan.DatabaseErrorRows = 0;

            foreach (DataRow sourceRow in plan.Preview.Rows)
                sourceRow[WeighbridgeImportWizard.DatabaseMatchColumn] = "";

            var operations = new List<WeighbridgeImportOperation>();
            using (var connection = Database.Open())
            {
                foreach (DataRow resolvedRow in plan.ResolvedRows.Rows)
                {
                    Dictionary<string, string> incoming = PayloadFromResolvedRow(resolvedRow);
                    string date = Value(incoming, "WEIGH.EVENT_DATE");
                    string time = Value(incoming, "WEIGH.EVENT_TIME");
                    if (date.Length == 0 || time.Length == 0)
                    {
                        AddDatabaseError(plan, resolvedRow, "کلید تطبیق تاریخ + ساعت ناقص است؛ پیش‌نمایش را دوباره بررسی کنید.");
                        continue;
                    }

                    ExistingRow existing = FindByDateTime(connection, null, date, time);
                    string sourceRows = CellText(resolvedRow[WeighbridgeImportWizard.ResolvedSourceRowsColumn]);
                    DataRow primaryPreviewRow = PrimaryPreviewRow(plan, sourceRows);
                    if (existing == null)
                    {
                        operations.Add(new WeighbridgeImportOperation
                        {
                            Action = WeighbridgeImportAction.Insert,
                            RecordId = Guid.NewGuid().ToString("N"),
                            EventDate = date,
                            EventTime = time,
                            Payload = incoming,
                            SourceRows = sourceRows
                        });
                        plan.DatabaseAddedRows++;
                        continue;
                    }

                    plan.DatabaseDuplicateRows++;
                    if (primaryPreviewRow != null)
                    {
                        primaryPreviewRow[WeighbridgeImportWizard.DatabaseMatchColumn] = MatchDescription(existing);
                    }

                    string action = primaryPreviewRow == null
                        ? WeighbridgeImportWizard.ChooseDuplicateAction
                        : CellText(primaryPreviewRow[WeighbridgeImportWizard.DuplicateActionColumn]);
                    if (action == WeighbridgeImportWizard.ChooseDuplicateAction ||
                        !WeighbridgeImportWizard.DuplicateActions.Contains(action, StringComparer.Ordinal))
                    {
                        AddDatabaseError(plan, resolvedRow,
                            "در پایگاه داده رکوردی با همین تاریخ + ساعت وجود دارد؛ در ردیف اصلی پیش‌نمایش، ادغام، جایگزینی یا رد را انتخاب کنید.");
                        continue;
                    }

                    if (action == WeighbridgeImportWizard.RejectDuplicateAction)
                    {
                        operations.Add(Operation(WeighbridgeImportAction.Reject, existing, incoming, sourceRows));
                        plan.DatabaseRejectedRows++;
                        SetDatabaseStatus(primaryPreviewRow, "رد شد؛ رکورد ذخیره‌شده حفظ شد");
                        continue;
                    }

                    bool editableWorkflowState = string.Equals(existing.WorkflowStatus, InitialWorkflowStatus, StringComparison.Ordinal) ||
                        string.Equals(existing.WorkflowStatus, ReviewingWorkflowStatus, StringComparison.Ordinal) ||
                        string.Equals(existing.WorkflowStatus, WeighbridgeApprovalService.ApprovedWorkflowStatus, StringComparison.Ordinal);
                    if (!string.IsNullOrEmpty(existing.InvoiceUid) || !editableWorkflowState)
                    {
                        AddDatabaseError(plan, resolvedRow,
                            "رکورد ذخیره‌شده به فاکتور پیوند دارد یا وضعیت آن اجازهٔ ورود مجدد نمی‌دهد؛ ادغام/جایگزینی برای حفظ تاریخچه مجاز نیست. فقط رد را انتخاب کنید.");
                        continue;
                    }

                    if (action == WeighbridgeImportWizard.MergeDuplicateAction)
                    {
                        List<string> conflicts;
                        Dictionary<string, string> merged = Merge(existing.Payload, incoming, out conflicts);
                        if (conflicts.Count > 0)
                        {
                            AddDatabaseError(plan, resolvedRow,
                                "تعارض با رکورد ذخیره‌شده در «" + string.Join("، ", conflicts) + "»؛ مقدار را اصلاح، جایگزینی یا رد را انتخاب کنید.");
                            continue;
                        }

                        WeighbridgeImportOperation operation = Operation(WeighbridgeImportAction.Merge, existing, merged, sourceRows);
                        operations.Add(operation);
                        if (string.Equals(operation.ExpectedPayloadHash, HashPayload(merged), StringComparison.Ordinal))
                        {
                            plan.DatabaseNoChangeRows++;
                            SetDatabaseStatus(primaryPreviewRow, "بدون تغییر؛ ادغام بررسی شد");
                        }
                        else
                        {
                            plan.DatabaseMergedRows++;
                            SetDatabaseStatus(primaryPreviewRow, "ادغام در رکورد ذخیره‌شده");
                        }
                        continue;
                    }

                    if (action == WeighbridgeImportWizard.ReplaceDuplicateAction)
                    {
                        operations.Add(Operation(WeighbridgeImportAction.Replace, existing, incoming, sourceRows));
                        plan.DatabaseReplacedRows++;
                        SetDatabaseStatus(primaryPreviewRow, "جایگزینی صریح رکورد ذخیره‌شده");
                    }
                }
            }

            plan.PersistenceOperations = operations;
            plan.PersistenceAnalyzed = true;
            plan.HasErrors = plan.HasErrors || plan.DatabaseErrorRows > 0;
            plan.CanCommit = !plan.HasErrors && operations.Count > 0;
            plan.PersistencePreviewHash = HashPreview(plan.Preview);
            return plan;
        }

        public static string SaveManualEntry(WeighbridgeLedgerEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            var values = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["WEIGH.EVENT_DATE"] = entry.EventDateFA ?? "",
                ["WEIGH.EVENT_TIME"] = entry.EventTime ?? "",
                ["WEIGH.OPERATION_DISPLAY"] = entry.OperationDisplay ?? "",
                ["WEIGH.ACCOUNT_CODE"] = entry.AccountCode ?? "",
                ["WEIGH.ACCOUNT_DISPLAY"] = entry.AccountDisplay ?? "",
                ["WEIGH.PRODUCT_GROUP_DISPLAY"] = entry.ProductGroupDisplay ?? "",
                ["WEIGH.PRODUCT_SUBGROUP_DISPLAY"] = entry.ProductSubgroupDisplay ?? "",
                ["WEIGH.PRODUCT_DISPLAY"] = entry.ProductDisplay ?? "",
                ["WEIGH.BASKET_COUNT"] = entry.BasketCount ?? "",
                ["WEIGH.GROSS_WEIGHT_KG"] = entry.GrossWeight ?? "",
                ["WEIGH.VEHICLE_PLATE"] = string.IsNullOrWhiteSpace(entry.VehiclePlate)
                    ? ""
                    : WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(entry.VehiclePlate),
                ["WEIGH.TRANSPORT_COST_IRR"] = entry.TransportCost ?? "",
                ["WEIGH.DESCRIPTION"] = entry.Description ?? ""
            };
            var source = new DataTable("ManualWeighbridgeEntry") { Locale = CultureInfo.InvariantCulture };
            foreach (string key in values.Keys) source.Columns.Add(key);
            DataRow sourceRow = source.NewRow();
            foreach (KeyValuePair<string, string> value in values) sourceRow[value.Key] = value.Value;
            source.Rows.Add(sourceRow);
            var mapping = values.Keys.ToDictionary(key => key, key => key, StringComparer.Ordinal);
            WeighbridgeImportPlan plan = WeighbridgeImportWizard.BuildPreview(source, mapping);
            if (plan.HasErrors)
                throw new InvalidOperationException("ردیف دستی باسکول معتبر نیست: " + string.Join("؛ ",
                    plan.GlobalErrors.Concat(plan.Preview.Rows.Cast<DataRow>()
                        .Select(row => CellText(row[WeighbridgeImportWizard.IssuesColumn]))
                        .Where(message => message.Length > 0))));

            plan = Analyze(plan);
            if (plan.HasErrors || !plan.CanCommit || plan.PersistenceOperations.Count != 1 ||
                plan.PersistenceOperations[0].Action != WeighbridgeImportAction.Insert)
            {
                string details = string.Join("؛ ", plan.GlobalErrors.Concat(plan.Preview.Rows.Cast<DataRow>()
                    .Select(row => CellText(row[WeighbridgeImportWizard.IssuesColumn]))
                    .Where(message => message.Length > 0)));
                if (plan.DatabaseDuplicateRows > 0)
                    details = (details.Length == 0 ? "" : details + "؛ ") + "رکوردی با همین تاریخ + ساعت در دفتر باسکول وجود دارد.";
                throw new InvalidOperationException("ردیف دستی باسکول ثبت نشد" + (details.Length == 0 ? "." : ": " + details));
            }

            WeighbridgeImportOperation operation = plan.PersistenceOperations[0];
            operation.EventType = "WEIGH_MANUAL_CREATE";
            operation.EventDescription = "ثبت دستی از دفتر عملیاتی باسکول";
            operation.SourceRows = "ثبت دستی";
            operation.CalculateCumulativeOutbound = true;
            return Commit(plan);
        }

        public static string UpdateManualEntry(string recordId, string expectedPayloadHash,
            string expectedWorkflowStatus, string expectedInvoiceUid, WeighbridgeLedgerEntry entry)
        {
            if (string.IsNullOrWhiteSpace(recordId)) throw new ArgumentException("شناسه ردیف باسکول الزامی است.", nameof(recordId));
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            if (!string.IsNullOrWhiteSpace(expectedInvoiceUid))
                throw new InvalidOperationException("ردیف پیوندخورده به فاکتور در دفتر قابل ویرایش نیست.");
            if (!string.Equals(expectedWorkflowStatus, InitialWorkflowStatus, StringComparison.Ordinal) &&
                !string.Equals(expectedWorkflowStatus, "در حال بررسی", StringComparison.Ordinal) &&
                !string.Equals(expectedWorkflowStatus, WeighbridgeApprovalService.ApprovedWorkflowStatus, StringComparison.Ordinal))
                throw new InvalidOperationException("وضعیت گردش‌کار فعلی اجازه ویرایش ردیف باسکول را نمی‌دهد.");

            string normalizedPlate = string.IsNullOrWhiteSpace(entry.VehiclePlate)
                ? ""
                : WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(entry.VehiclePlate);
            var values = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["WEIGH.EVENT_DATE"] = entry.EventDateFA ?? "",
                ["WEIGH.EVENT_TIME"] = entry.EventTime ?? "",
                ["WEIGH.OPERATION_DISPLAY"] = entry.OperationDisplay ?? "",
                ["WEIGH.ACCOUNT_CODE"] = entry.AccountCode ?? "",
                ["WEIGH.ACCOUNT_DISPLAY"] = entry.AccountDisplay ?? "",
                ["WEIGH.PRODUCT_GROUP_DISPLAY"] = entry.ProductGroupDisplay ?? "",
                ["WEIGH.PRODUCT_SUBGROUP_DISPLAY"] = entry.ProductSubgroupDisplay ?? "",
                ["WEIGH.PRODUCT_DISPLAY"] = entry.ProductDisplay ?? "",
                ["WEIGH.BASKET_COUNT"] = entry.BasketCount ?? "",
                ["WEIGH.GROSS_WEIGHT_KG"] = entry.GrossWeight ?? "",
                ["WEIGH.VEHICLE_PLATE"] = normalizedPlate,
                ["WEIGH.TRANSPORT_COST_IRR"] = entry.TransportCost ?? "",
                ["WEIGH.DESCRIPTION"] = entry.Description ?? ""
            };
            var source = new DataTable("ManualWeighbridgeEdit") { Locale = CultureInfo.InvariantCulture };
            foreach (string key in values.Keys) source.Columns.Add(key);
            DataRow sourceRow = source.NewRow();
            foreach (KeyValuePair<string, string> value in values) sourceRow[value.Key] = value.Value;
            source.Rows.Add(sourceRow);
            var mapping = values.Keys.ToDictionary(key => key, key => key, StringComparer.Ordinal);
            WeighbridgeImportPlan validation = WeighbridgeImportWizard.BuildPreview(source, mapping);
            if (validation.HasErrors)
                throw new InvalidOperationException("ردیف باسکول ویرایش نشد: " + string.Join("؛ ",
                    validation.GlobalErrors.Concat(validation.Preview.Rows.Cast<DataRow>()
                        .Select(row => CellText(row[WeighbridgeImportWizard.IssuesColumn]))
                        .Where(message => message.Length > 0))));

            var normalized = new Dictionary<string, string>(StringComparer.Ordinal);
            DataRow normalizedRow = validation.Preview.Rows[0];
            foreach (string key in values.Keys)
                normalized[key] = CellText(normalizedRow[WeighbridgeImportWizard.PreviewColumnName(key)]);

            string backupPath;
            try { backupPath = DatabaseBackupService.CreateBackup(); }
            catch (Exception ex) { throw new InvalidOperationException("برای ویرایش باسکول، تهیه پشتیبان الزامی است؛ ردیف تغییر نکرد.", ex); }

            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                ExistingRow existing = FindById(connection, transaction, recordId);
                if (existing == null) throw new InvalidOperationException("ردیف باسکول دیگر وجود ندارد؛ دفتر را بازخوانی کنید.");
                if (!string.Equals(existing.PayloadHash, expectedPayloadHash ?? "", StringComparison.Ordinal) ||
                    !string.Equals(existing.WorkflowStatus, expectedWorkflowStatus ?? "", StringComparison.Ordinal) ||
                    !string.Equals(existing.InvoiceUid ?? "", expectedInvoiceUid ?? "", StringComparison.Ordinal))
                    throw new InvalidOperationException("ردیف باسکول از زمان بارگذاری تغییر کرده است؛ دفتر را بازخوانی کنید تا ویرایش همزمان بازنویسی نشود.");
                if (!string.IsNullOrWhiteSpace(existing.InvoiceUid) ||
                    (existing.WorkflowStatus != InitialWorkflowStatus && existing.WorkflowStatus != "در حال بررسی" &&
                     existing.WorkflowStatus != WeighbridgeApprovalService.ApprovedWorkflowStatus))
                    throw new InvalidOperationException("ردیف فاکتورشده یا خارج از مرحلهٔ بررسی قابل ویرایش نیست.");

                string date = Value(normalized, "WEIGH.EVENT_DATE");
                string time = Value(normalized, "WEIGH.EVENT_TIME");
                if (date.Length > 0 && time.Length > 0)
                {
                    using (var duplicate = connection.CreateCommand())
                    {
                        duplicate.Transaction = transaction;
                        duplicate.CommandText = "SELECT RecordID FROM WeighbridgeRows WHERE EventDateFA=@date AND EventTime=@time AND RecordID<>@id LIMIT 1";
                        duplicate.Parameters.AddWithValue("@date", date);
                        duplicate.Parameters.AddWithValue("@time", time);
                        duplicate.Parameters.AddWithValue("@id", recordId);
                        object match = duplicate.ExecuteScalar();
                        if (match != null && match != DBNull.Value)
                            throw new InvalidOperationException("ردیف دیگری با همین تاریخ + ساعت وجود دارد؛ تاریخ/ساعت را اصلاح کنید.");
                    }
                }

                var payload = new Dictionary<string, string>(existing.Payload, StringComparer.Ordinal);
                foreach (KeyValuePair<string, string> field in normalized) payload[field.Key] = field.Value;
                string payloadHash = HashPayload(payload);
                string payloadJson = SerializePayload(payload);
                bool payloadChanged = !string.Equals(existing.PayloadHash, payloadHash, StringComparison.Ordinal);
                string nextStatus = !WeighbridgeCompletionCriteria.IsComplete(payload) ? "در حال بررسی" :
                    payloadChanged && string.Equals(existing.WorkflowStatus, WeighbridgeApprovalService.ApprovedWorkflowStatus, StringComparison.Ordinal)
                        ? "در حال بررسی" : existing.WorkflowStatus;
                var operation = new WeighbridgeImportOperation
                {
                    Action = WeighbridgeImportAction.Merge,
                    RecordId = recordId,
                    EventDate = date,
                    EventTime = time,
                    ExpectedPayloadHash = existing.PayloadHash,
                    ExpectedWorkflowStatus = existing.WorkflowStatus,
                    ExpectedInvoiceUid = existing.InvoiceUid,
                    Payload = payload,
                    SourceRows = "ویرایش دفتر عملیاتی",
                    EventType = "WEIGH_MANUAL_EDIT",
                    EventDescription = "ویرایش ردیف از دفتر عملیاتی باسکول"
                };
                using (var update = connection.CreateCommand())
                {
                    update.Transaction = transaction;
                    update.CommandText = @"UPDATE WeighbridgeRows SET
EventDateFA=@date,EventTime=@time,OperationDisplay=@operation,AccountCode=@accountCode,
AccountDisplay=@accountDisplay,ProductDisplay=@product,BasketCountExact=@basket,GrossWeightExact=@gross,
PayloadJson=@payload,PayloadHash=@hash,WorkflowStatus=@status,UpdatedAt=@now
WHERE RecordID=@id AND PayloadHash=@expectedHash AND WorkflowStatus=@expectedStatus AND InvoiceUid IS NULL";
                    AddRowParameters(update, recordId, payload, payloadJson, payloadHash, now);
                    update.Parameters.AddWithValue("@status", nextStatus);
                    update.Parameters.AddWithValue("@expectedHash", existing.PayloadHash);
                    update.Parameters.AddWithValue("@expectedStatus", existing.WorkflowStatus);
                    if (update.ExecuteNonQuery() != 1)
                        throw new InvalidOperationException("ردیف باسکول همزمان تغییر کرده یا پیوند خورده است؛ دفتر را بازخوانی کنید.");
                }
                InsertEvent(connection, transaction, operation, "WEIGH_MANUAL_EDIT", Environment.UserName ?? "", now,
                    existing.PayloadHash, payloadHash, "");
                transaction.Commit();
            }
            return backupPath;
        }

        public static string Commit(WeighbridgeImportPlan plan) => CommitBatch(new[] { plan });

        /// <summary>Commits independently reviewed sheets as one all-or-nothing ledger batch.</summary>
        public static string CommitBatch(IEnumerable<WeighbridgeImportPlan> plans)
        {
            if (plans == null) throw new ArgumentNullException(nameof(plans));
            List<WeighbridgeImportPlan> batches = plans.ToList();
            if (batches.Count == 0) throw new InvalidOperationException("صف واردسازی باسکول خالی است.");

            var operations = new List<WeighbridgeImportOperation>();
            var naturalKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (WeighbridgeImportPlan plan in batches)
            {
                if (plan == null || !plan.PersistenceAnalyzed || !plan.CanCommit || plan.HasErrors ||
                    plan.PersistenceOperations == null || plan.PersistenceOperations.Count == 0)
                    throw new InvalidOperationException("همهٔ شیت‌های صف باید جداگانه بازبینی، اعتبارسنجی و دارای عملیات مجاز باشند.");
                if (!string.Equals(plan.PersistencePreviewHash, HashPreview(plan.Preview), StringComparison.Ordinal))
                    throw new InvalidOperationException("پیش‌نمایش یکی از شیت‌ها پس از اعتبارسنجی تغییر کرده است؛ دوباره اعتبارسنجی کنید. هیچ ردیفی ثبت نشد.");

                foreach (WeighbridgeImportOperation operation in plan.PersistenceOperations)
                {
                    string naturalKey = operation.EventDate + "\u001f" + operation.EventTime;
                    if (!naturalKeys.Add(naturalKey))
                        throw new InvalidOperationException("چند شیت ردیف باسکول یکسان با کلید تاریخ + ساعت دارند؛ ادغام خودکار بین شیت‌ها انجام نمی‌شود. ردیف‌ها را جداگانه بازبینی کنید.");
                    if (string.IsNullOrWhiteSpace(operation.EventDescription))
                    {
                        string source = string.Join(" / ", new[] { Path.GetFileName(plan.SourceFileName), plan.SourceSheet }
                            .Where(value => !string.IsNullOrWhiteSpace(value)));
                        operation.EventDescription = "ورود مستقل باسکول" + (source.Length == 0 ? "" : " · " + source) +
                            " · ردیف(های) مبدأ: " + (string.IsNullOrWhiteSpace(operation.SourceRows) ? "نامشخص" : operation.SourceRows);
                    }
                    operations.Add(operation);
                }
            }
            if (operations.Count == 0) throw new InvalidOperationException("هیچ عملیات معتبری برای ثبت در صف وجود ندارد.");

            string backupPath;
            try
            {
                backupPath = DatabaseBackupService.CreateBackup();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای ورود باسکول، تهیه پشتیبان الزامی است؛ هیچ ردیفی ثبت نشد.", ex);
            }

            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                foreach (WeighbridgeImportOperation operation in operations)
                    VerifyExpectedState(connection, transaction, operation);

                string committedAt = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                string actor = Environment.UserName ?? "";
                foreach (WeighbridgeImportOperation operation in operations)
                {
                    decimal currentWeight;
                    if (operation.CalculateCumulativeOutbound &&
                        string.Equals(Value(operation.Payload, "WEIGH.OPERATION_DISPLAY"), "فروش", StringComparison.Ordinal) &&
                        decimal.TryParse(Value(operation.Payload, "WEIGH.GROSS_WEIGHT_KG"), NumberStyles.Number,
                            CultureInfo.InvariantCulture, out currentWeight))
                    {
                        decimal previousOutbound = CumulativeOutboundBefore(connection, transaction,
                            operation.EventDate, operation.EventTime);
                        operation.Payload["WEIGH.CUMULATIVE_WEIGHT_KG"] =
                            (previousOutbound + currentWeight).ToString("0.############################", CultureInfo.InvariantCulture);
                    }

                    string afterHash = HashPayload(operation.Payload ?? new Dictionary<string, string>());
                    string payloadJson = SerializePayload(operation.Payload ?? new Dictionary<string, string>());
                    string eventType;
                    string warning = "";
                    switch (operation.Action)
                    {
                        case WeighbridgeImportAction.Insert:
                            InsertRow(connection, transaction, operation, payloadJson, afterHash, committedAt);
                            eventType = string.IsNullOrWhiteSpace(operation.EventType) ? "WEIGH_IMPORT_CREATE" : operation.EventType;
                            break;
                        case WeighbridgeImportAction.Merge:
                            if (!string.Equals(operation.ExpectedPayloadHash, afterHash, StringComparison.Ordinal))
                                UpdateRow(connection, transaction, operation, payloadJson, afterHash, committedAt);
                            eventType = string.Equals(operation.ExpectedPayloadHash, afterHash, StringComparison.Ordinal)
                                ? "WEIGH_IMPORT_MERGE_NO_CHANGE"
                                : "WEIGH_IMPORT_MERGE";
                            break;
                        case WeighbridgeImportAction.Replace:
                            UpdateRow(connection, transaction, operation, payloadJson, afterHash, committedAt);
                            eventType = "WEIGH_IMPORT_REPLACE";
                            warning = "جایگزینی کامل با انتخاب صریح کاربر؛ رکورد بدون پیوند فاکتور و در وضعیت اولیه بود.";
                            break;
                        case WeighbridgeImportAction.Reject:
                            eventType = "WEIGH_IMPORT_REJECT";
                            warning = "ورودی تکراری به انتخاب کاربر رد شد؛ رکورد ذخیره‌شده تغییر نکرد.";
                            afterHash = operation.ExpectedPayloadHash;
                            break;
                        default:
                            throw new InvalidOperationException("عملیات ورود باسکول ناشناخته است.");
                    }

                    InsertEvent(connection, transaction, operation, eventType, actor, committedAt,
                        operation.ExpectedPayloadHash, afterHash, warning);
                }

                transaction.Commit();
            }

            return backupPath;
        }

        private static WeighbridgeImportOperation Operation(WeighbridgeImportAction action, ExistingRow existing,
            Dictionary<string, string> payload, string sourceRows)
        {
            return new WeighbridgeImportOperation
            {
                Action = action,
                RecordId = existing.RecordId,
                EventDate = Value(payload, "WEIGH.EVENT_DATE"),
                EventTime = Value(payload, "WEIGH.EVENT_TIME"),
                ExpectedPayloadHash = existing.PayloadHash,
                ExpectedWorkflowStatus = existing.WorkflowStatus,
                ExpectedInvoiceUid = existing.InvoiceUid,
                Payload = payload,
                SourceRows = sourceRows
            };
        }

        private static void VerifyExpectedState(SQLiteConnection connection, SQLiteTransaction transaction,
            WeighbridgeImportOperation operation)
        {
            ExistingRow current = FindByDateTime(connection, transaction, operation.EventDate, operation.EventTime);
            if (operation.Action == WeighbridgeImportAction.Insert)
            {
                if (current != null)
                    throw new InvalidOperationException("پس از پیش‌نمایش، رکورد دیگری با همین تاریخ + ساعت ثبت شده است؛ دوباره بررسی کنید. هیچ ردیفی ثبت نشد.");
                return;
            }

            if (current == null || !string.Equals(current.RecordId, operation.RecordId, StringComparison.Ordinal) ||
                !string.Equals(current.PayloadHash, operation.ExpectedPayloadHash, StringComparison.Ordinal) ||
                !string.Equals(current.WorkflowStatus, operation.ExpectedWorkflowStatus, StringComparison.Ordinal) ||
                !string.Equals(current.InvoiceUid ?? "", operation.ExpectedInvoiceUid ?? "", StringComparison.Ordinal))
                throw new InvalidOperationException("رکورد باسکول پس از پیش‌نمایش تغییر کرده است؛ دوباره بررسی کنید. هیچ ردیفی ثبت نشد.");
        }

        private static decimal CumulativeOutboundBefore(SQLiteConnection connection, SQLiteTransaction transaction,
            string date, string time)
        {
            decimal total = 0m;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT GrossWeightExact FROM WeighbridgeRows
WHERE OperationDisplay='فروش' AND
    (EventDateFA<@date OR (EventDateFA=@date AND EventTime<@time))
ORDER BY EventDateFA,EventTime,RecordID";
                command.Parameters.AddWithValue("@date", date);
                command.Parameters.AddWithValue("@time", time);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                    {
                        decimal weight;
                        if (decimal.TryParse(reader.GetString(0), NumberStyles.Number, CultureInfo.InvariantCulture, out weight))
                            total += weight;
                    }
            }
            return total;
        }

        private static ExistingRow FindById(SQLiteConnection connection, SQLiteTransaction transaction, string recordId)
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
                    var row = new ExistingRow
                    {
                        RecordId = reader.GetString(0),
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
                    row.Payload = DeserializePayload(row.PayloadJson);
                    if (!string.Equals(row.PayloadHash, HashPayload(row.Payload), StringComparison.Ordinal))
                        throw new InvalidDataException("محتوای ردیف باسکول با هش ثبت‌شده یکسان نیست؛ ویرایش متوقف شد.");
                    return row;
                }
            }
        }

        private static ExistingRow FindByDateTime(SQLiteConnection connection, SQLiteTransaction transaction,
            string date, string time)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,AccountDisplay,
ProductDisplay,BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash,WorkflowStatus,InvoiceUid
FROM WeighbridgeRows WHERE EventDateFA=@date AND EventTime=@time";
                command.Parameters.AddWithValue("@date", date);
                command.Parameters.AddWithValue("@time", time);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return null;
                    var row = new ExistingRow
                    {
                        RecordId = reader.GetString(0),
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
                    row.Payload = DeserializePayload(row.PayloadJson);
                    if (!string.Equals(row.PayloadHash, HashPayload(row.Payload), StringComparison.Ordinal))
                        throw new InvalidDataException("روند داده باسکول در پایگاه داده با هش ثبت‌شده یکسان نیست؛ ثبت متوقف شد.");
                    return row;
                }
            }
        }

        private static void InsertRow(SQLiteConnection connection, SQLiteTransaction transaction,
            WeighbridgeImportOperation operation, string payloadJson, string payloadHash, string createdAt)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"INSERT INTO WeighbridgeRows(
RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,AccountDisplay,ProductDisplay,
BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash,WorkflowStatus,InvoiceUid,CreatedAt,UpdatedAt)
VALUES(@id,@date,@time,@operation,@accountCode,@accountDisplay,@product,@basket,@gross,@payload,@hash,@status,NULL,@now,@now)";
                AddRowParameters(command, operation.RecordId, operation.Payload, payloadJson, payloadHash, createdAt);
                command.Parameters.AddWithValue("@status", WeighbridgeCompletionCriteria.IsComplete(operation.Payload)
                    ? InitialWorkflowStatus
                    : ReviewingWorkflowStatus);
                command.ExecuteNonQuery();
            }
        }

        private static void UpdateRow(SQLiteConnection connection, SQLiteTransaction transaction,
            WeighbridgeImportOperation operation, string payloadJson, string payloadHash, string updatedAt)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"UPDATE WeighbridgeRows SET
EventDateFA=@date,EventTime=@time,OperationDisplay=@operation,AccountCode=@accountCode,
AccountDisplay=@accountDisplay,ProductDisplay=@product,BasketCountExact=@basket,GrossWeightExact=@gross,
PayloadJson=@payload,PayloadHash=@hash,WorkflowStatus=@nextStatus,UpdatedAt=@now
WHERE RecordID=@id AND PayloadHash=@expectedHash AND InvoiceUid IS NULL AND WorkflowStatus=@expectedStatus";
                AddRowParameters(command, operation.RecordId, operation.Payload, payloadJson, payloadHash, updatedAt);
                command.Parameters.AddWithValue("@expectedHash", operation.ExpectedPayloadHash);
                string expectedStatus = operation.ExpectedWorkflowStatus ?? InitialWorkflowStatus;
                command.Parameters.AddWithValue("@expectedStatus", expectedStatus);
                bool payloadChanged = !string.Equals(operation.ExpectedPayloadHash, payloadHash, StringComparison.Ordinal);
                string nextStatus = !WeighbridgeCompletionCriteria.IsComplete(operation.Payload)
                    ? ReviewingWorkflowStatus
                    : !payloadChanged ? expectedStatus
                    : expectedStatus == WeighbridgeApprovalService.ApprovedWorkflowStatus || expectedStatus == ReviewingWorkflowStatus
                        ? ReviewingWorkflowStatus
                        : InitialWorkflowStatus;
                command.Parameters.AddWithValue("@nextStatus", nextStatus);
                if (command.ExecuteNonQuery() != 1)
                    throw new InvalidOperationException("رکورد موجود تغییر کرد، پیوند خورد یا وضعیت آن عوض شد؛ هیچ ردیفی ثبت نشد.");
            }
        }

        private static void AddRowParameters(SQLiteCommand command, string recordId,
            IDictionary<string, string> payload, string payloadJson, string payloadHash, string timestamp)
        {
            command.Parameters.AddWithValue("@id", recordId);
            command.Parameters.AddWithValue("@date", Value(payload, "WEIGH.EVENT_DATE"));
            command.Parameters.AddWithValue("@time", Value(payload, "WEIGH.EVENT_TIME"));
            command.Parameters.AddWithValue("@operation", Value(payload, "WEIGH.OPERATION_DISPLAY"));
            command.Parameters.AddWithValue("@accountCode", Value(payload, "WEIGH.ACCOUNT_CODE"));
            command.Parameters.AddWithValue("@accountDisplay", Value(payload, "WEIGH.ACCOUNT_DISPLAY"));
            command.Parameters.AddWithValue("@product", Value(payload, "WEIGH.PRODUCT_DISPLAY"));
            command.Parameters.AddWithValue("@basket", Value(payload, "WEIGH.BASKET_COUNT"));
            command.Parameters.AddWithValue("@gross", Value(payload, "WEIGH.GROSS_WEIGHT_KG"));
            command.Parameters.AddWithValue("@payload", payloadJson);
            command.Parameters.AddWithValue("@hash", payloadHash);
            command.Parameters.AddWithValue("@now", timestamp);
        }

        internal static void InsertEvent(SQLiteConnection connection, SQLiteTransaction transaction,
            WeighbridgeImportOperation operation, string eventType, string actor, string createdAt,
            string beforeHash, string afterHash, string warning)
        {
            string description = string.IsNullOrWhiteSpace(operation.EventDescription)
                ? "ورود گروهی باسکول؛ ردیف(های) مبدأ: " +
                    (string.IsNullOrWhiteSpace(operation.SourceRows) ? "نامشخص" : operation.SourceRows)
                : operation.EventDescription;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"INSERT INTO OperationEvents
(CreatedAt,EventType,Module,ReferenceType,ReferenceID,Actor,Description,BeforeHash,AfterHash,Warning)
VALUES(@created,@type,'Weighbridge','WeighbridgeRow',@reference,@actor,@description,@before,@after,@warning)";
                command.Parameters.AddWithValue("@created", createdAt);
                command.Parameters.AddWithValue("@type", eventType);
                command.Parameters.AddWithValue("@reference", operation.RecordId);
                command.Parameters.AddWithValue("@actor", actor);
                command.Parameters.AddWithValue("@description", description);
                command.Parameters.AddWithValue("@before", string.IsNullOrEmpty(beforeHash) ? (object)DBNull.Value : beforeHash);
                command.Parameters.AddWithValue("@after", string.IsNullOrEmpty(afterHash) ? (object)DBNull.Value : afterHash);
                command.Parameters.AddWithValue("@warning", warning ?? "");
                command.ExecuteNonQuery();
            }
        }

        private static Dictionary<string, string> PayloadFromResolvedRow(DataRow row)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (DataColumn column in row.Table.Columns)
            {
                object extraValue = column.ExtendedProperties["ExtraField"];
                bool isExtra = extraValue is bool && (bool)extraValue;
                string key;
                if (isExtra)
                {
                    string sourceHeader = Convert.ToString(column.ExtendedProperties["SourceHeader"], CultureInfo.InvariantCulture) ?? column.ColumnName;
                    key = ExtraFieldPrefix + sourceHeader;
                }
                else
                {
                    key = WeighbridgeImportWizard.CanonicalKey(column);
                    if (key.Length == 0) continue;
                }
                result[key] = CellText(row[column]);
            }
            return result;
        }

        private static Dictionary<string, string> Merge(IDictionary<string, string> existing,
            IDictionary<string, string> incoming, out List<string> conflicts)
        {
            var merged = new Dictionary<string, string>(existing ?? new Dictionary<string, string>(), StringComparer.Ordinal);
            conflicts = new List<string>();
            foreach (KeyValuePair<string, string> field in incoming ?? new Dictionary<string, string>())
            {
                string incomingValue = field.Value ?? "";
                if (incomingValue.Length == 0) continue;
                string oldValue;
                if (!merged.TryGetValue(field.Key, out oldValue) || string.IsNullOrEmpty(oldValue))
                {
                    merged[field.Key] = incomingValue;
                    continue;
                }
                if (!string.Equals(oldValue, incomingValue, StringComparison.Ordinal))
                    conflicts.Add(FieldTitle(field.Key));
            }
            return merged;
        }

        private static string FieldTitle(string key)
        {
            if (key.StartsWith(ExtraFieldPrefix, StringComparison.Ordinal)) return key.Substring(ExtraFieldPrefix.Length);
            WeighbridgeColumnDefinition definition = WeighbridgeColumnCatalog.Find(key);
            return definition == null ? key : definition.Title;
        }

        private static DataRow PrimaryPreviewRow(WeighbridgeImportPlan plan, string sourceRows)
        {
            int first;
            string text = (sourceRows ?? "").Split(',').FirstOrDefault()?.Trim();
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out first) || first < 1)
                return null;

            if (plan.Preview.Columns.Contains(WeighbridgeImportWizard.SourceRowColumn))
            {
                foreach (DataRow row in plan.Preview.Rows)
                    if (Convert.ToInt32(row[WeighbridgeImportWizard.SourceRowColumn], CultureInfo.InvariantCulture) == first)
                        return row;
                return null;
            }

            return first <= plan.Preview.Rows.Count ? plan.Preview.Rows[first - 1] : null;
        }

        private static void AddDatabaseError(WeighbridgeImportPlan plan, DataRow resolvedRow, string message)
        {
            plan.DatabaseErrorRows++;
            DataRow primary = PrimaryPreviewRow(plan,
                CellText(resolvedRow[WeighbridgeImportWizard.ResolvedSourceRowsColumn]));
            if (primary == null) return;
            AppendIssue(primary, message, "تعارض/خطای تکرار پایگاه داده");
        }

        private static void AppendIssue(DataRow row, string message, string status)
        {
            string previous = CellText(row[WeighbridgeImportWizard.IssuesColumn]);
            row[WeighbridgeImportWizard.IssuesColumn] = previous.Length == 0 ? message : previous + "؛ " + message;
            row[WeighbridgeImportWizard.StatusColumn] = status;
        }

        private static void SetDatabaseStatus(DataRow row, string status)
        {
            if (row != null) row[WeighbridgeImportWizard.StatusColumn] = status;
        }

        private static string MatchDescription(ExistingRow existing)
        {
            string account = existing.AccountDisplay;
            if (!string.IsNullOrWhiteSpace(existing.AccountCode))
                account = account.Length == 0 ? existing.AccountCode : account + " [" + existing.AccountCode + "]";
            string description = "رکورد پایگاه داده — عملیات: " + existing.Operation + " · حساب: " + account + " · محصول: " + existing.Product +
                " · وزن: " + existing.GrossWeight + " · تعداد سبد: " + existing.BasketCount + " · وضعیت: " + existing.WorkflowStatus;
            if (!string.IsNullOrEmpty(existing.InvoiceUid)) description += " · پیوند فاکتور";
            return description;
        }

        private static string HashPreview(DataTable preview)
        {
            var builder = new StringBuilder();
            foreach (DataColumn column in preview.Columns)
            {
                if (column.ColumnName == WeighbridgeImportWizard.SourceRowColumn ||
                    column.ColumnName == WeighbridgeImportWizard.StatusColumn ||
                    column.ColumnName == WeighbridgeImportWizard.IssuesColumn ||
                    column.ColumnName == WeighbridgeImportWizard.DatabaseMatchColumn ||
                    column.ColumnName == WeighbridgeImportWizard.NaturalKeyColumn)
                    continue;
                AppendPart(builder, column.ColumnName);
                foreach (DataRow row in preview.Rows) AppendPart(builder, CellText(row[column]));
            }
            return Sha256(builder.ToString());
        }

        internal static string HashPayload(IDictionary<string, string> payload)
        {
            var builder = new StringBuilder();
            foreach (KeyValuePair<string, string> field in (payload ?? new Dictionary<string, string>()).OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                AppendPart(builder, field.Key);
                AppendPart(builder, field.Value ?? "");
            }
            return Sha256(builder.ToString());
        }

        private static void AppendPart(StringBuilder builder, string value)
        {
            string text = value ?? "";
            builder.Append(text.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(text).Append('|');
        }

        private static string Sha256(string value)
        {
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value ?? ""))).Replace("-", "");
        }

        internal static string SerializePayload(IDictionary<string, string> payload)
        {
            List<PayloadField> fields = (payload ?? new Dictionary<string, string>())
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new PayloadField { Key = pair.Key, Value = pair.Value ?? "" }).ToList();
            var serializer = new DataContractJsonSerializer(typeof(List<PayloadField>));
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, fields);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        private static Dictionary<string, string> DeserializePayload(string json)
        {
            try
            {
                var serializer = new DataContractJsonSerializer(typeof(List<PayloadField>));
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json ?? "")))
                {
                    var fields = serializer.ReadObject(stream) as List<PayloadField>;
                    if (fields == null) throw new InvalidDataException("محتوای فیلدهای ذخیره‌شده خالی است.");
                    var result = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (PayloadField field in fields)
                    {
                        if (field == null || string.IsNullOrEmpty(field.Key) || result.ContainsKey(field.Key))
                            throw new InvalidDataException("کلید فیلد اضافی تکراری یا نامعتبر است.");
                        result.Add(field.Key, field.Value ?? "");
                    }
                    return result;
                }
            }
            catch (SerializationException ex)
            {
                throw new InvalidDataException("محتوای فیلدهای ذخیره‌شده خوانده نشد.", ex);
            }
        }

        internal static Dictionary<string, string> ReadStoredPayload(string json, string expectedHash)
        {
            Dictionary<string, string> payload = DeserializePayload(json);
            if (!string.Equals(HashPayload(payload), expectedHash, StringComparison.Ordinal))
                throw new InvalidDataException("روند داده باسکول با هش ثبت‌شده یکسان نیست؛ دفتر باسکول بارگذاری نشد.");
            return payload;
        }

        private static string Value(IDictionary<string, string> payload, string key)
        {
            string value;
            return payload != null && payload.TryGetValue(key, out value) ? value ?? "" : "";
        }

        private static string CellText(object value)
        {
            return value == null || value == DBNull.Value ? "" : Convert.ToString(value, CultureInfo.InvariantCulture).Trim();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Services
{
    public sealed class WeighbridgeImportPlan
    {
        public string SourceFileName { get; set; } = "";
        public string SourceSheet { get; set; } = "";
        public string SourceLabel => (string.IsNullOrWhiteSpace(SourceFileName) ? "فایل نامشخص" : System.IO.Path.GetFileName(SourceFileName)) +
            (string.IsNullOrWhiteSpace(SourceSheet) ? "" : " / " + SourceSheet);
        public DataTable Preview { get; internal set; }
        public DataTable ResolvedRows { get; internal set; }
        public bool HasErrors { get; internal set; }
        public int ValidRows { get; internal set; }
        public int ErrorRows { get; internal set; }
        public int DuplicateRows { get; internal set; }
        public int MergedRows { get; internal set; }
        public int ReplacedRows { get; internal set; }
        public int RejectedRows { get; internal set; }
        public int DatabaseDuplicateRows { get; internal set; }
        public int DatabaseAddedRows { get; internal set; }
        public int DatabaseMergedRows { get; internal set; }
        public int DatabaseReplacedRows { get; internal set; }
        public int DatabaseRejectedRows { get; internal set; }
        public int DatabaseNoChangeRows { get; internal set; }
        public int DatabaseErrorRows { get; internal set; }
        public bool CanCommit { get; internal set; }
        public IReadOnlyList<string> GlobalErrors { get; internal set; } = Array.Empty<string>();
        internal bool ValidationHasErrors { get; set; }
        internal string PersistencePreviewHash { get; set; }
        internal List<WeighbridgeImportOperation> PersistenceOperations { get; set; } = new List<WeighbridgeImportOperation>();
        internal bool PersistenceAnalyzed { get; set; }
    }

    internal enum WeighbridgeImportAction
    {
        Insert,
        Merge,
        Replace,
        Reject
    }

    internal sealed class WeighbridgeImportOperation
    {
        internal WeighbridgeImportAction Action { get; set; }
        internal string RecordId { get; set; }
        internal string EventDate { get; set; }
        internal string EventTime { get; set; }
        internal string ExpectedPayloadHash { get; set; }
        internal string ExpectedWorkflowStatus { get; set; }
        internal string ExpectedInvoiceUid { get; set; }
        internal Dictionary<string, string> Payload { get; set; }
        internal string SourceRows { get; set; }
        internal string EventType { get; set; }
        internal string EventDescription { get; set; }
        internal bool CalculateCumulativeOutbound { get; set; }
    }

    /// <summary>
    /// Portable mapping, preview and validation for the weighbridge workbook wizard.
    /// Persistence is handled by WeighbridgeImportService so workbook parsing stays testable without SQLite.
    /// </summary>
    public static class WeighbridgeImportWizard
    {
        public const string ExtraFieldKey = "WEIGH.EXTRA_FIELD";
        public const string SourceRowColumn = "__SOURCE_ROW";
        public const string DuplicateActionColumn = "__DUPLICATE_ACTION";
        public const string StatusColumn = "__STATUS";
        public const string IssuesColumn = "__ISSUES";
        public const string DatabaseMatchColumn = "__DATABASE_MATCH";
        public const string NaturalKeyColumn = "__NATURAL_KEY";
        public const string ResolvedSourceRowsColumn = "__SOURCE_ROWS";
        public const string ResolvedNaturalKeyColumn = "__NATURAL_KEY";

        public const string ChooseDuplicateAction = "انتخاب اقدام…";
        public const string MergeDuplicateAction = "ادغام فیلدهای خالی در ردیف اول";
        public const string ReplaceDuplicateAction = "جایگزینی ردیف اول با این ردیف";
        public const string RejectDuplicateAction = "رد این ردیف تکراری";

        public static readonly string[] DuplicateActions =
        {
            ChooseDuplicateAction, MergeDuplicateAction, ReplaceDuplicateAction, RejectDuplicateAction
        };

        private static readonly string[] RequiredKeys =
        {
            "WEIGH.EVENT_DATE", "WEIGH.EVENT_TIME", "WEIGH.OPERATION_DISPLAY"
        };

        private sealed class ImportColumn
        {
            internal string SourceHeader;
            internal string TargetKey;
            internal string PreviewName;
            internal bool Extra;
        }

        /// <summary>
        /// Suggests canonical mappings from Persian/English aliases. Unknown columns,
        /// and imported IDs, are preserved as separate extra fields rather than discarded.
        /// </summary>
        public static Dictionary<string, string> SuggestMapping(DataTable source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            var mapping = new Dictionary<string, string>(StringComparer.Ordinal);
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DataColumn column in source.Columns)
            {
                WeighbridgeColumnDefinition definition = WeighbridgeColumnCatalog.Match(column.ColumnName);
                string target = definition == null || definition.Hidden ? ExtraFieldKey : definition.Key;
                if (target != ExtraFieldKey && !used.Add(target)) target = ExtraFieldKey;
                mapping[column.ColumnName] = target;
            }
            return mapping;
        }

        public static string PreviewColumnName(string canonicalKey)
        {
            if (string.IsNullOrWhiteSpace(canonicalKey)) throw new ArgumentException("کلید ستون مشخص نشده است.", nameof(canonicalKey));
            return "C_" + canonicalKey.Replace('.', '_');
        }

        public static string CanonicalKey(DataColumn column)
        {
            return column == null ? "" : Convert.ToString(column.ExtendedProperties["CanonicalKey"], CultureInfo.InvariantCulture) ?? "";
        }

        public static WeighbridgeImportPlan BuildPreview(DataTable source, IDictionary<string, string> mapping)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (source.Rows.Count == 0) throw new FormatException("شیت انتخاب‌شده ردیف داده ندارد.");
            if (mapping == null) mapping = SuggestMapping(source);

            var columns = new List<ImportColumn>();
            var usedTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int extraIndex = 0;
            foreach (DataColumn sourceColumn in source.Columns)
            {
                string target;
                if (!mapping.TryGetValue(sourceColumn.ColumnName, out target)) continue;
                target = (target ?? "").Trim();
                if (target.Length == 0) continue;
                if (target == ExtraFieldKey)
                {
                    columns.Add(new ImportColumn
                    {
                        SourceHeader = sourceColumn.ColumnName,
                        TargetKey = ExtraFieldKey,
                        PreviewName = "EXTRA_" + (++extraIndex).ToString(CultureInfo.InvariantCulture),
                        Extra = true
                    });
                    continue;
                }

                WeighbridgeColumnDefinition definition = WeighbridgeColumnCatalog.Find(target);
                if (definition == null) throw new FormatException("کلید مقصد ناشناخته است: " + target);
                if (definition.Hidden) throw new FormatException("شناسه یکتای داخلی از فایل پذیرفته نمی‌شود؛ شناسه هنگام ثبت در دیتابیس تولید خواهد شد.");
                if (!usedTargets.Add(definition.Key)) throw new FormatException("چند سرستون به یک مقصد نگاشت شده‌اند: " + definition.Title);
                columns.Add(new ImportColumn
                {
                    SourceHeader = sourceColumn.ColumnName,
                    TargetKey = definition.Key,
                    PreviewName = PreviewColumnName(definition.Key),
                    Extra = false
                });
            }

            var mappedKeys = new HashSet<string>(columns.Where(column => !column.Extra).Select(column => column.TargetKey), StringComparer.OrdinalIgnoreCase);
            var missing = RequiredKeys.Where(key => !mappedKeys.Contains(key)).ToList();
            bool accountMapped = mappedKeys.Contains("WEIGH.ACCOUNT_CODE") || mappedKeys.Contains("WEIGH.ACCOUNT_DISPLAY");
            if (!accountMapped) missing.Add("WEIGH.ACCOUNT_CODE یا WEIGH.ACCOUNT_DISPLAY");

            var preview = new DataTable("WeighbridgeImportPreview") { Locale = CultureInfo.InvariantCulture };
            var includedKeys = new HashSet<string>(mappedKeys, StringComparer.OrdinalIgnoreCase);
            foreach (string key in RequiredKeys) includedKeys.Add(key);
            foreach (WeighbridgeColumnDefinition required in WeighbridgeColumnCatalog.Definitions.Where(definition => definition.Required && !definition.Hidden))
                includedKeys.Add(required.Key);
            includedKeys.Add("WEIGH.ACCOUNT_CODE");
            includedKeys.Add("WEIGH.ACCOUNT_DISPLAY");
            foreach (WeighbridgeColumnDefinition definition in WeighbridgeColumnCatalog.Definitions)
            {
                if (!includedKeys.Contains(definition.Key) || definition.Hidden) continue;
                var column = preview.Columns.Add(PreviewColumnName(definition.Key), typeof(string));
                column.Caption = definition.Title;
                column.ExtendedProperties["CanonicalKey"] = definition.Key;
                column.ExtendedProperties["Editable"] = definition.Editable;
                column.ExtendedProperties["Computed"] = definition.Computed;
            }
            foreach (ImportColumn importColumn in columns.Where(column => column.Extra))
            {
                var column = preview.Columns.Add(importColumn.PreviewName, typeof(string));
                column.Caption = "فیلد اضافی · " + importColumn.SourceHeader;
                column.ExtendedProperties["SourceHeader"] = importColumn.SourceHeader;
                column.ExtendedProperties["ExtraField"] = true;
            }

            AddMetadataColumn(preview, SourceRowColumn, typeof(int), "ردیف فایل");
            AddMetadataColumn(preview, DuplicateActionColumn, typeof(string), "اقدام تکرار");
            AddMetadataColumn(preview, StatusColumn, typeof(string), "وضعیت بررسی");
            AddMetadataColumn(preview, IssuesColumn, typeof(string), "خطا / توضیح");
            AddMetadataColumn(preview, DatabaseMatchColumn, typeof(string), "تطبیق با دیتابیس · تاریخ + ساعت");
            AddMetadataColumn(preview, NaturalKeyColumn, typeof(string), "کلید تکرار");
            preview.ExtendedProperties["ImportColumns"] = columns;
            preview.ExtendedProperties["MissingMappings"] = missing.ToArray();
            int[] sourceRowNumbers = source.ExtendedProperties["SourceRowNumbers"] as int[];

            for (int rowIndex = 0; rowIndex < source.Rows.Count; rowIndex++)
            {
                DataRow sourceRow = source.Rows[rowIndex];
                int sourceRowNumber = sourceRowNumbers != null && rowIndex < sourceRowNumbers.Length
                    ? sourceRowNumbers[rowIndex]
                    : rowIndex + 1;
                DataRow targetRow = preview.NewRow();
                foreach (ImportColumn column in columns)
                    targetRow[column.PreviewName] = CatalogWorkbook.MappedText(source, rowIndex, column.SourceHeader, column.TargetKey);
                targetRow[SourceRowColumn] = sourceRowNumber;
                targetRow[DuplicateActionColumn] = ChooseDuplicateAction;
                targetRow[StatusColumn] = "در انتظار بررسی";
                targetRow[IssuesColumn] = "";
                targetRow[NaturalKeyColumn] = "";
                preview.Rows.Add(targetRow);
            }
            return Validate(preview);
        }

        public static WeighbridgeImportPlan Validate(DataTable preview)
        {
            if (preview == null) throw new ArgumentNullException(nameof(preview));
            var columns = preview.ExtendedProperties["ImportColumns"] as List<ImportColumn>;
            if (columns == null) throw new InvalidOperationException("پیش‌نمایش از جادوگر ورود باسکول ساخته نشده است.");
            var missing = preview.ExtendedProperties["MissingMappings"] as string[] ?? Array.Empty<string>();
            var globalErrors = new List<string>();
            if (missing.Length > 0)
                globalErrors.Add("سرستون الزامی نگاشت نشده است: " + string.Join("، ", missing.Select(MissingTitle)));

            var plan = new WeighbridgeImportPlan
            {
                Preview = preview,
                GlobalErrors = globalErrors.AsReadOnly(),
                PersistenceOperations = new List<WeighbridgeImportOperation>(),
                PersistenceAnalyzed = false,
                CanCommit = false
            };
            var rowErrors = new Dictionary<DataRow, List<string>>();
            foreach (DataRow row in preview.Rows)
            {
                var issues = new List<string>();
                row[NaturalKeyColumn] = "";
                string operationDisplay = Value(row, "WEIGH.OPERATION_DISPLAY");
                foreach (ImportColumn importColumn in columns.Where(column => !column.Extra))
                {
                    WeighbridgeColumnDefinition definition = WeighbridgeColumnCatalog.Find(importColumn.TargetKey);
                    if (definition == null || !preview.Columns.Contains(importColumn.PreviewName)) continue;
                    string value = Text(row[importColumn.PreviewName]);
                    if (value.Length == 0)
                    {
                        if (WeighbridgeColumnCatalog.IsRequiredForOperation(definition, operationDisplay) && definition.Key != "WEIGH.ACCOUNT_DISPLAY")
                            issues.Add("مقدار «" + definition.Title + "» الزامی است.");
                        continue;
                    }
                    try
                    {
                        row[importColumn.PreviewName] = Normalize(definition, value);
                    }
                    catch (FormatException ex)
                    {
                        issues.Add("«" + definition.Title + "»: " + ex.Message);
                    }
                }

                operationDisplay = Value(row, "WEIGH.OPERATION_DISPLAY");
                foreach (WeighbridgeColumnDefinition definition in WeighbridgeColumnCatalog.RequiredFieldsForOperation(operationDisplay))
                {
                    if (definition.Key == "WEIGH.ACCOUNT_DISPLAY") continue;
                    string columnName = PreviewColumnName(definition.Key);
                    if (preview.Columns.Contains(columnName) && Value(row, definition.Key).Length == 0 &&
                        !issues.Any(issue => issue.Contains("«" + definition.Title + "»")))
                        issues.Add("مقدار «" + definition.Title + "» الزامی است.");
                }
                string amount = Value(row, "WEIGH.AMOUNT_IRR");
                if (amount.Length > 0 && !WeighbridgeColumnCatalog.AllowsAmountForOperation(operationDisplay))
                    issues.Add("ثبت مبلغ فقط برای عملیات «درآمد» و «انعام» مجاز است.");

                string accountCode = Value(row, "WEIGH.ACCOUNT_CODE");
                string accountName = Value(row, "WEIGH.ACCOUNT_DISPLAY");
                if (accountCode.Length == 0 && accountName.Length == 0)
                    issues.Add("کد حساب یا نام حساب باید وارد شود.");

                foreach (ImportColumn importColumn in columns.Where(column => column.Extra))
                {
                    string extra = Text(row[importColumn.PreviewName]);
                    if (extra.Length > 20000) issues.Add("مقدار فیلد اضافی «" + importColumn.SourceHeader + "» بیش از حد طولانی است.");
                }

                if (issues.Count == 0)
                {
                    string naturalKey = NaturalKey(row);
                    if (naturalKey.Length == 0) issues.Add("کلید تطبیق تاریخ/ساعت ساخته نشد؛ تاریخ و ساعت را کامل کنید.");
                    else row[NaturalKeyColumn] = naturalKey;
                }
                rowErrors[row] = issues;
                row[IssuesColumn] = string.Join("؛ ", issues);
                row[StatusColumn] = issues.Count == 0 ? "آماده بررسی" : "خطا";
            }

            var resolved = CreateResolvedTable(preview, columns);
            var leaders = new Dictionary<string, DataRow>(StringComparer.Ordinal);
            foreach (DataRow row in preview.Rows)
            {
                List<string> issues = rowErrors[row];
                string key = Text(row[NaturalKeyColumn]);
                if (issues.Count > 0 || key.Length == 0) continue;

                DataRow leader;
                if (!leaders.TryGetValue(key, out leader))
                {
                    leader = AddResolvedRow(resolved, row, columns, key);
                    leaders.Add(key, leader);
                    row[StatusColumn] = "آماده؛ ردیف اصلی";
                    continue;
                }

                plan.DuplicateRows++;
                string action = Text(row[DuplicateActionColumn]);
                if (action == MergeDuplicateAction)
                {
                    var changes = new List<Tuple<string, string>>();
                    var conflicts = new List<string>();
                    foreach (ImportColumn importColumn in columns)
                    {
                        string existing = Text(leader[importColumn.PreviewName]);
                        string incoming = Text(row[importColumn.PreviewName]);
                        if (incoming.Length == 0) continue;
                        if (existing.Length == 0) changes.Add(Tuple.Create(importColumn.PreviewName, incoming));
                        else if (!string.Equals(existing, incoming, StringComparison.Ordinal))
                            conflicts.Add(importColumn.Extra ? importColumn.SourceHeader : (WeighbridgeColumnCatalog.Find(importColumn.TargetKey)?.Title ?? importColumn.TargetKey));
                    }
                    if (conflicts.Count > 0)
                    {
                        issues.Add("تعارض با ردیف اصلی در «" + string.Join("، ", conflicts.Distinct(StringComparer.Ordinal)) + "»؛ مقدارها را اصلاح یا جایگزینی را انتخاب کنید.");
                        rowErrors[row] = issues;
                        row[IssuesColumn] = string.Join("؛ ", issues);
                        row[StatusColumn] = "تکرار · تعارض در ادغام";
                    }
                    else
                    {
                        foreach (Tuple<string, string> change in changes) leader[change.Item1] = change.Item2;
                        AppendSourceRow(leader, row);
                        row[StatusColumn] = "ادغام شد در ردیف اصلی";
                        plan.MergedRows++;
                    }
                }
                else if (action == ReplaceDuplicateAction)
                {
                    foreach (ImportColumn importColumn in columns)
                        leader[importColumn.PreviewName] = row[importColumn.PreviewName];
                    AppendSourceRow(leader, row);
                    row[StatusColumn] = "جایگزین ردیف اصلی شد";
                    plan.ReplacedRows++;
                }
                else if (action == RejectDuplicateAction)
                {
                    row[StatusColumn] = "رد شد به انتخاب کاربر";
                    plan.RejectedRows++;
                }
                else
                {
                    issues.Add("تکرار احتمالی با ردیف اصلی فایل؛ ادغام، جایگزینی یا رد را مشخص کنید.");
                    rowErrors[row] = issues;
                    row[IssuesColumn] = string.Join("؛ ", issues);
                    row[StatusColumn] = "تکرار احتمالی · اقدام لازم";
                }
            }

            plan.ResolvedRows = resolved;
            plan.ValidRows = resolved.Rows.Count;
            plan.ErrorRows = rowErrors.Count(pair => pair.Value.Count > 0);
            plan.HasErrors = globalErrors.Count > 0 || plan.ErrorRows > 0;
            plan.ValidationHasErrors = plan.HasErrors;
            return plan;
        }

        private static void AddMetadataColumn(DataTable table, string name, Type type, string caption)
        {
            var column = table.Columns.Add(name, type);
            column.Caption = caption;
        }

        private static DataTable CreateResolvedTable(DataTable preview, List<ImportColumn> columns)
        {
            var table = new DataTable("ResolvedWeighbridgeImport") { Locale = CultureInfo.InvariantCulture };
            foreach (ImportColumn importColumn in columns)
            {
                DataColumn source = preview.Columns[importColumn.PreviewName];
                var column = table.Columns.Add(importColumn.PreviewName, typeof(string));
                column.Caption = source.Caption;
                foreach (string property in source.ExtendedProperties.Keys)
                    column.ExtendedProperties[property] = source.ExtendedProperties[property];
            }
            AddMetadataColumn(table, ResolvedSourceRowsColumn, typeof(string), "ردیف‌های مبدأ");
            AddMetadataColumn(table, ResolvedNaturalKeyColumn, typeof(string), "کلید تکرار طبیعی");
            return table;
        }

        private static DataRow AddResolvedRow(DataTable resolved, DataRow source, List<ImportColumn> columns, string key)
        {
            DataRow row = resolved.NewRow();
            foreach (ImportColumn column in columns) row[column.PreviewName] = source[column.PreviewName];
            row[ResolvedSourceRowsColumn] = Text(source[SourceRowColumn]);
            row[ResolvedNaturalKeyColumn] = key;
            resolved.Rows.Add(row);
            return row;
        }

        private static void AppendSourceRow(DataRow resolved, DataRow source)
        {
            string previous = Text(resolved[ResolvedSourceRowsColumn]);
            string next = Text(source[SourceRowColumn]);
            resolved[ResolvedSourceRowsColumn] = previous.Length == 0 ? next : previous + ", " + next;
        }

        private static string Normalize(WeighbridgeColumnDefinition definition, string value)
        {
            value = value.Trim();
            if (value.Length > 20000) throw new FormatException("مقدار سلول بیش از حد طولانی است.");
            if (value.Any(char.IsControl)) throw new FormatException("نویسهٔ کنترلی در این مقدار مجاز نیست.");

            if (definition.Key == "WEIGH.EVENT_DATE")
            {
                DateTime parsed;
                if (!TryParseDate(value, out parsed)) throw new FormatException("تاریخ کامل شمسی یا میلادی معتبر وارد کنید؛ نمونه ۱۴۰۵/۰۱/۰۱ یا ۲۰۲۶-۰۳-۲۱.");
                return JalaliDate.Format(parsed);
            }
            if (definition.Key == "WEIGH.EVENT_TIME")
            {
                TimeSpan parsed;
                if (!TryParseTime(value, out parsed)) throw new FormatException("ساعت معتبر با قالب ساعت:دقیقه وارد کنید.");
                return parsed.Seconds == 0 ? parsed.ToString(@"hh\:mm", CultureInfo.InvariantCulture) : parsed.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
            }
            if (definition.Key == "WEIGH.OPERATION_DISPLAY") return NormalizeOperation(value);
            if (definition.Key == "WEIGH.VEHICLE_PLATE") return WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(value);
            if (definition.Key == "WEIGH.DRIVER_NAME")
            {
                if (value.Length > 200) throw new FormatException("نام راننده حداکثر ۲۰۰ نویسه باشد.");
                return value;
            }
            if (definition.Key == "WEIGH.DRIVER_PHONE") return NormalizeDriverPhone(value);

            if (definition.DataType == "Decimal" || definition.DataType == "Currency" || definition.DataType == "Integer")
            {
                decimal number;
                if (!LocalizedNumberParser.TryParseDecimal(value, out number)) throw new FormatException("عدد فارسی، عربی یا لاتین معتبر وارد کنید.");
                if (number < 0m) throw new FormatException("مقدار منفی برای این ستون مجاز نیست.");
                if (definition.Key == "WEIGH.GROSS_WEIGHT_KG" && number == 0m) throw new FormatException("وزن باسکول باید بیشتر از صفر باشد.");
                if (definition.Key == "WEIGH.BASKET_COUNT" && number != decimal.Truncate(number)) throw new FormatException("تعداد سبد باید عدد صحیح باشد.");
                if (definition.Unit == "PERCENT" && number > 100m) throw new FormatException("درصد باید بین صفر تا صد باشد.");
                if (definition.DataType == "Integer" && number != decimal.Truncate(number)) throw new FormatException("این ستون عدد صحیح می‌خواهد.");
                return number.ToString("0.############################", CultureInfo.InvariantCulture);
            }
            return value;
        }

        internal static string NormalizeDriverPhone(string value)
        {
            string phone = AsciiDigits((value ?? "").Trim()).Replace(" ", "").Replace("-", "");
            if (phone.Length == 0) return "";
            if (phone.StartsWith("+98", StringComparison.Ordinal)) phone = "0" + phone.Substring(3);
            else if (phone.StartsWith("0098", StringComparison.Ordinal)) phone = "0" + phone.Substring(4);
            if (phone.Length != 11 || !phone.StartsWith("09", StringComparison.Ordinal) || phone.Any(ch => ch < '0' || ch > '9'))
                throw new FormatException("موبایل راننده باید خالی باشد یا شمارهٔ ۱۱ رقمی با ۰۹ باشد.");
            return phone;
        }

        private static string NormalizeOperation(string value)
        {
            string normalized = value.Trim().Replace('ي', 'ی').Replace('ك', 'ک').Replace('\u200c', ' ').ToLowerInvariant();
            string compact = WeighbridgeColumnCatalog.NormalizeHeader(normalized);
            string configured = WeighbridgeColumnCatalog.FindConfiguredOperation(compact);
            if (!string.IsNullOrWhiteSpace(configured)) return configured;

            string canonical = "";
            if (new[] { "خرید", "ورودی", "ورود", "ورودیبار", "ورودبار", "purchase", "purchases", "buy", "in", "input", "inbound", "buyinput" }.Contains(compact)) canonical = "خرید";
            else if (new[] { "فروش", "خروجی", "خروج", "خروجیبار", "خروجبار", "sale", "sales", "sell", "out", "output", "outbound", "saleoutput" }.Contains(compact)) canonical = "فروش";
            else if (new[] { "درآمد", "income", "revenue" }.Contains(compact)) canonical = "درآمد";
            else if (new[] { "انعام", "tip", "tips", "gratuity" }.Contains(compact)) canonical = "انعام";

            configured = canonical.Length == 0 ? null : WeighbridgeColumnCatalog.FindConfiguredOperation(WeighbridgeColumnCatalog.NormalizeHeader(canonical));
            if (!string.IsNullOrWhiteSpace(configured)) return configured;
            throw new FormatException("نوع عملیات در تنظیمات دفتر باسکول تعریف نشده است.");
        }

        private static bool TryParseDate(string input, out DateTime date)
        {
            date = default(DateTime);
            string value = AsciiDigits(input.Trim()).Replace('\\', '/');
            string[] parts = value.Split(new[] { '/', '-', '.' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3 || parts.Any(part => part.Length == 0)) return false;
            int year, month, day;
            if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out year) ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out month) ||
                !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out day)) return false;
            if (parts[0].Length != 4) return false;

            if (year >= 1200 && year <= 1600)
                return JalaliDate.TryParse(value, DateTime.Today, out date);
            if (year < 1900 || year > 2100) return false;
            return DateTime.TryParseExact(value,
                new[] { "yyyy/M/d", "yyyy/MM/dd", "yyyy-M-d", "yyyy-MM-dd", "yyyy.M.d", "yyyy.MM.dd" },
                CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        }

        private static bool TryParseTime(string input, out TimeSpan time)
        {
            string value = AsciiDigits(input.Trim()).Replace('.', ':');
            string[] formats =
            {
                @"h\:m", @"hh\:mm", @"h\:mm", @"hh\:m",
                @"h\:m\:s", @"hh\:mm\:ss", @"h\:mm\:ss", @"hh\:m\:ss"
            };
            return TimeSpan.TryParseExact(value, formats, CultureInfo.InvariantCulture, out time) &&
                time >= TimeSpan.Zero && time < TimeSpan.FromDays(1);
        }

        private static string NaturalKey(DataRow row)
        {
            string date = WeighbridgeColumnCatalog.NormalizeValue(Value(row, "WEIGH.EVENT_DATE"));
            string time = WeighbridgeColumnCatalog.NormalizeValue(Value(row, "WEIGH.EVENT_TIME"));
            if (date.Length == 0 || time.Length == 0) return "";
            return Pack(new[] { date, time });
        }

        private static string Pack(IEnumerable<string> values)
        {
            var builder = new StringBuilder();
            foreach (string value in values)
            {
                string part = value ?? "";
                builder.Append(part.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(part).Append('|');
            }
            return builder.ToString();
        }

        private static string Value(DataRow row, string key)
        {
            string name = PreviewColumnName(key);
            return row.Table.Columns.Contains(name) ? Text(row[name]) : "";
        }

        private static string MissingTitle(string key)
        {
            if (key == "WEIGH.ACCOUNT_CODE یا WEIGH.ACCOUNT_DISPLAY") return "کد یا نام حساب";
            WeighbridgeColumnDefinition definition = WeighbridgeColumnCatalog.Find(key);
            return definition == null ? key : definition.Title;
        }

        private static string Text(object value)
        {
            return value == null || value == DBNull.Value ? "" : Convert.ToString(value, CultureInfo.InvariantCulture).Trim();
        }

        private static string AsciiDigits(string value)
        {
            var chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] >= '۰' && chars[i] <= '۹') chars[i] = (char)('0' + chars[i] - '۰');
                else if (chars[i] >= '٠' && chars[i] <= '٩') chars[i] = (char)('0' + chars[i] - '٠');
            }
            return new string(chars);
        }
    }
}

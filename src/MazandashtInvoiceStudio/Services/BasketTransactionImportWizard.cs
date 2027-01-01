using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Review-first mapper for an independent basket circulation/vendor statement ledger.
    /// Unknown currency, quantity unit, direction and balance semantics are never inferred.
    /// </summary>
    public static class BasketTransactionImportWizard
    {
        public const string ExtraFieldKey = "BASKET.EXTRA_FIELD";
        public const string SourceRowKey = "BASKET.SOURCE_ROW";
        public const string ExternalIdKey = "BASKET.EXTERNAL_ID";
        public const string DateKey = "BASKET.DATE";
        public const string TimeKey = "BASKET.TIME";
        public const string OperationKey = "BASKET.OPERATION";
        public const string AccountCodeKey = "BASKET.ACCOUNT_CODE";
        public const string AccountNameKey = "BASKET.ACCOUNT_NAME";
        public const string BasketNameKey = "BASKET.BASKET_NAME";
        public const string QuantityKey = "BASKET.QUANTITY";
        public const string QuantityUnitKey = "BASKET.QUANTITY_UNIT";
        public const string AmountKey = "BASKET.AMOUNT";
        public const string UnitPriceKey = "BASKET.UNIT_PRICE";
        public const string DepositKey = "BASKET.DEPOSIT";
        public const string PurchaseKey = "BASKET.PURCHASE";
        public const string SourceBalanceKey = "BASKET.SOURCE_BALANCE";
        public const string CurrencyKey = "BASKET.CURRENCY";
        public const string ReferenceKey = "BASKET.REFERENCE";
        public const string DescriptionKey = "BASKET.DESCRIPTION";
        public const string NumberFormatUnknown = "unknown";
        public const string NumberFormatLocalized = "localized";
        public const string NumberFormatEuropean = "european";

        public const string DeliverOperation = "تحویل سبد به شخص";
        public const string ReturnOperation = "دریافت سبد از شخص";
        public const string CargoInOperation = "ورود بار";
        public const string CargoOutOperation = "خروج بار";
        public const string TipOperation = "انعام";
        public const string WeighbridgeRevenueOperation = "درآمد باسکول";
        public const string WeighbridgeReceivableOperation = "طلب پول باسکول از شخص";
        public const string BuyOperation = "خرید سبد";
        public const string OtherOperation = "سایر / نیازمند بررسی";

        public const string ManualBasketNameField = "BasketName";
        public const string ManualQuantityField = "Quantity";
        public const string ManualUnitPriceField = "UnitPrice";
        public const string ManualAmountField = "Amount";
        public const string ManualCurrencyField = "Currency";

        public static readonly string[] DefinedOperations =
        {
            DeliverOperation, ReturnOperation, CargoInOperation, CargoOutOperation, TipOperation,
            WeighbridgeRevenueOperation, WeighbridgeReceivableOperation, BuyOperation, OtherOperation
        };

        public static IReadOnlyList<string> RequiredManualFields(string operationType)
        {
            string operation = (operationType ?? "").Trim();
            if (string.Equals(operation, BuyOperation, StringComparison.Ordinal))
                return new[] { ManualBasketNameField, ManualQuantityField, ManualUnitPriceField };
            if (string.Equals(operation, DeliverOperation, StringComparison.Ordinal) ||
                string.Equals(operation, ReturnOperation, StringComparison.Ordinal))
                return new[] { ManualBasketNameField, ManualQuantityField };
            if (string.Equals(operation, TipOperation, StringComparison.Ordinal) ||
                string.Equals(operation, WeighbridgeRevenueOperation, StringComparison.Ordinal) ||
                string.Equals(operation, WeighbridgeReceivableOperation, StringComparison.Ordinal))
                return new[] { ManualAmountField, ManualCurrencyField };
            return Array.Empty<string>();
        }

        public static readonly string[] QuantityUnits = { "نامشخص", "سبد", "عدد", "کیلوگرم", "تن" };
        public static readonly string[] CurrencyUnits = { "نامشخص", "تومان", "ریال" };

        [DataContract]
        private sealed class NamedValue
        {
            [DataMember(Name = "name", Order = 1)] public string Name { get; set; }
            [DataMember(Name = "value", Order = 2)] public string Value { get; set; }
        }

        private sealed class ColumnDefinition
        {
            internal string Key;
            internal string[] Aliases;
        }

        private static readonly ColumnDefinition[] Definitions =
        {
            new ColumnDefinition { Key=SourceRowKey, Aliases=new[]{"ردیف","ردیف منبع","شماره ردیف","No.","No","Row","Row No.","Row Number"} },
            new ColumnDefinition { Key=ExternalIdKey, Aliases=new[]{"شناسه تراکنش","شناسه گردش","شناسه","Transaction Id","TransactionID","External Id","ID"} },
            new ColumnDefinition { Key=DateKey, Aliases=new[]{"تاریخ","تاریخ رویداد","تاریخ گردش","Date","Transaction Date","Event Date"} },
            new ColumnDefinition { Key=TimeKey, Aliases=new[]{"ساعت","زمان","ساعت تراکنش","Time","Transaction Time","Event Time"} },
            new ColumnDefinition { Key=OperationKey, Aliases=new[]{"نوع","نوع رویداد","نوع گردش","عملیات","Type","Operation","Operation Type","Transaction Type"} },
            new ColumnDefinition { Key=AccountCodeKey, Aliases=new[]{"کد طرف حساب","کد حساب","Account Code","Party Code","Customer Code","Vendor Code"} },
            new ColumnDefinition { Key=AccountNameKey, Aliases=new[]{"نام طرف حساب","نام حساب","نام فروشنده","نام مشتری","Account Name","Party Name","Customer Name","Vendor Name"} },
            new ColumnDefinition { Key=BasketNameKey, Aliases=new[]{"نوع سبد","نام سبد","سبد","Basket","Basket Type","Basket Name"} },
            new ColumnDefinition { Key=QuantityKey, Aliases=new[]{"Qty","Quantity","مقدار","تعداد","تعداد سبد","مقدار دقیق","Basket Count"} },
            new ColumnDefinition { Key=QuantityUnitKey, Aliases=new[]{"واحد","واحد مقدار","واحد تعداد","Qty Unit","Quantity Unit","Unit"} },
            new ColumnDefinition { Key=AmountKey, Aliases=new[]{"مبلغ دقیق","مبلغ","Amount","Amount Exact","Money Amount","Transaction Amount"} },
            new ColumnDefinition { Key=UnitPriceKey, Aliases=new[]{"Unit Price","Price per Unit","فی","فی واحد","قیمت واحد","نرخ واحد"} },
            new ColumnDefinition { Key=DepositKey, Aliases=new[]{"Deposit","Deposits","واریز","سپرده","سپرده / واریز","دریافت وجه"} },
            new ColumnDefinition { Key=PurchaseKey, Aliases=new[]{"Purchase Amount","Purchase","خرید مبلغ","مبلغ خرید","خرید سبد","خرید"} },
            new ColumnDefinition { Key=SourceBalanceKey, Aliases=new[]{"Balance","Source Balance","مانده","مانده مبدأ","مانده حساب"} },
            new ColumnDefinition { Key=CurrencyKey, Aliases=new[]{"Currency","Currency Unit","ارز","واحد پول","واحد مبلغ","واحد مبالغ"} },
            new ColumnDefinition { Key=ReferenceKey, Aliases=new[]{"Doc / Bank","Document","Bank","مرجع","سند / بانک","سند","شماره سند","بانک","شماره پیگیری","Reference","Ref"} },
            new ColumnDefinition { Key=DescriptionKey, Aliases=new[]{"Notes","Note","Description","توضیحات","یادداشت","شرح","ملاحظات"} }
        };

        public static IReadOnlyList<KeyValuePair<string, string>> MappingTargets => Definitions
            .Select(definition => new KeyValuePair<string, string>(definition.Key, TargetLabel(definition.Key)))
            .Concat(new[] { new KeyValuePair<string, string>(ExtraFieldKey, "فیلد اضافی · حفظ مقدار مبدأ") })
            .ToList().AsReadOnly();

        public static Dictionary<string, string> SuggestMapping(DataTable source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (DataColumn column in source.Columns)
            {
                ColumnDefinition match = Match(column.ColumnName);
                if (match == null || !used.Add(match.Key)) result[column.ColumnName] = ExtraFieldKey;
                else result[column.ColumnName] = match.Key;
            }
            return result;
        }

        public static int DetectHeaderRow(string path, string sheet)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) ||
                !string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase)) return 1;
            using (var workbook = new XLWorkbook(path))
            {
                IXLWorksheet worksheet = string.IsNullOrWhiteSpace(sheet) ? workbook.Worksheets.First() : workbook.Worksheet(sheet);
                int lastRow = Math.Min(80, worksheet.LastRowUsed()?.RowNumber() ?? 0);
                int lastColumn = Math.Min(100, worksheet.LastColumnUsed()?.ColumnNumber() ?? 0);
                for (int row = 1; row <= lastRow; row++)
                {
                    int matched = 0;
                    int nonempty = 0;
                    var found = new HashSet<string>(StringComparer.Ordinal);
                    for (int column = 1; column <= lastColumn; column++)
                    {
                        string text = worksheet.Cell(row, column).GetFormattedString().Trim();
                        if (text.Length == 0) continue;
                        nonempty++;
                        ColumnDefinition definition = Match(text);
                        if (definition != null && found.Add(definition.Key)) matched++;
                    }
                    bool party = found.Contains(AccountCodeKey) || found.Contains(AccountNameKey);
                    bool content = found.Contains(QuantityKey) || found.Contains(UnitPriceKey) || found.Contains(DepositKey) || found.Contains(PurchaseKey);
                    if (nonempty >= 3 && found.Contains(DateKey) && party && content) return row;
                }
            }
            return 1;
        }

        public static BasketTransactionImportPlan BuildPreview(DataTable source, string sourceFileName,
            string sourceSheet, int headerRowNumber, IDictionary<string, string> mapping = null,
            string defaultOperation = "", string defaultAccountCode = "", string defaultAccountName = "",
            int? defaultBasketId = null, string defaultBasketName = "", string defaultQuantityUnit = "",
            string defaultCurrency = "", string numberFormat = NumberFormatUnknown)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (source.Columns.Count == 0) throw new FormatException("شیت انتخاب‌شده ستون قابل خواندن ندارد.");
            if (source.Rows.Count > 20000 || source.Columns.Count > 100)
                throw new FormatException("حداکثر ۲۰۰۰۰ ردیف و ۱۰۰ ستون مجاز است.");
            if (numberFormat != NumberFormatUnknown && numberFormat != NumberFormatLocalized && numberFormat != NumberFormatEuropean)
                throw new ArgumentException("قالب عددی انتخاب‌شده معتبر نیست.", nameof(numberFormat));
            if (!string.IsNullOrWhiteSpace(defaultOperation) && !DefinedOperations.Contains(defaultOperation, StringComparer.Ordinal))
                throw new ArgumentException("نوع رویداد پیش‌فرض معتبر نیست.", nameof(defaultOperation));
            if (!string.IsNullOrWhiteSpace(defaultQuantityUnit) && !QuantityUnits.Contains(defaultQuantityUnit, StringComparer.Ordinal))
                throw new ArgumentException("واحد مقدار پیش‌فرض معتبر نیست.", nameof(defaultQuantityUnit));
            if (!string.IsNullOrWhiteSpace(defaultCurrency) && !CurrencyUnits.Contains(defaultCurrency, StringComparer.Ordinal))
                throw new ArgumentException("واحد پول پیش‌فرض معتبر نیست.", nameof(defaultCurrency));

            Dictionary<string, string> effective = mapping == null ? SuggestMapping(source) :
                new Dictionary<string, string>(mapping, StringComparer.Ordinal);
            ValidateMapping(source, effective);
            var plan = new BasketTransactionImportPlan
            {
                SourceFileName = Path.GetFileName(sourceFileName ?? ""),
                SourceSheet = sourceSheet ?? "",
                HeaderRowNumber = headerRowNumber
            };

            int[] sourceRows = source.ExtendedProperties["SourceRowNumbers"] as int[];
            int usedRow = 0;
            for (int rowIndex = 0; rowIndex < source.Rows.Count; rowIndex++)
            {
                DataRow row = source.Rows[rowIndex];
                var warnings = new List<string>();
                var raw = new Dictionary<string, string>(StringComparer.Ordinal);
                var extra = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (DataColumn column in source.Columns)
                {
                    string value = Text(row[column]);
                    raw[column.ColumnName] = value;
                    string target = effective[column.ColumnName];
                    if (target == ExtraFieldKey && value.Length > 0) extra[column.ColumnName] = value;
                }
                if (raw.Values.All(string.IsNullOrWhiteSpace)) continue;
                usedRow++;

                int sourceRowNumber = sourceRows != null && rowIndex < sourceRows.Length
                    ? Math.Max(0, sourceRows[rowIndex])
                    : Math.Max(0, headerRowNumber) + rowIndex + 1;
                string dateRaw = MappedValue(row, effective, DateKey);
                string timeRaw = MappedValue(row, effective, TimeKey);
                string operation = MappedValue(row, effective, OperationKey);
                if (operation.Length == 0) operation = defaultOperation ?? "";
                string accountCode = MappedValue(row, effective, AccountCodeKey);
                if (accountCode.Length == 0) accountCode = defaultAccountCode ?? "";
                string accountName = MappedValue(row, effective, AccountNameKey);
                if (accountName.Length == 0) accountName = defaultAccountName ?? "";
                string basketName = MappedValue(row, effective, BasketNameKey);
                if (basketName.Length == 0) basketName = defaultBasketName ?? "";
                string unitRaw = MappedValue(row, effective, QuantityUnitKey);
                string unit = NormalizeUnit(unitRaw);
                if (unit.Length == 0) unit = defaultQuantityUnit == "نامشخص" ? "" : defaultQuantityUnit ?? "";
                string currencyRaw = MappedValue(row, effective, CurrencyKey);
                string currency = NormalizeCurrency(currencyRaw);
                if (currency.Length == 0) currency = defaultCurrency == "نامشخص" ? "" : defaultCurrency ?? "";

                DateTime parsedDate;
                string normalizedDate = "";
                if (dateRaw.Length > 0)
                {
                    if (TryParseDate(dateRaw, out parsedDate)) normalizedDate = JalaliDate.Format(parsedDate.Date);
                    else warnings.Add("تاریخ مبدأ مبهم یا نامعتبر است؛ متن دقیق در مقادیر خام حفظ شد.");
                }
                string normalizedTime = "";
                if (timeRaw.Length > 0)
                {
                    if (TryParseTime(timeRaw, out string formattedTime)) normalizedTime = formattedTime;
                    else warnings.Add("ساعت مبدأ نامعتبر است؛ متن دقیق در مقادیر خام حفظ شد.");
                }

                string quantity = NormalizeMappedNumber(row, rowIndex, source, effective, QuantityKey,
                    numberFormat, "مقدار", warnings);
                string amount = NormalizeMappedNumber(row, rowIndex, source, effective, AmountKey,
                    numberFormat, "مبلغ", warnings);
                string unitPrice = NormalizeMappedNumber(row, rowIndex, source, effective, UnitPriceKey,
                    numberFormat, "فی", warnings);
                string deposit = NormalizeMappedNumber(row, rowIndex, source, effective, DepositKey,
                    numberFormat, "واریز / سپرده", warnings);
                string purchase = NormalizeMappedNumber(row, rowIndex, source, effective, PurchaseKey,
                    numberFormat, "خرید", warnings);
                string balance = NormalizeMappedNumber(row, rowIndex, source, effective, SourceBalanceKey,
                    numberFormat, "ماندهٔ مبدأ", warnings);

                if (currencyRaw.Length > 0 && currency.Length == 0)
                    warnings.Add("واحد پول مبدأ شناخته نشد؛ هیچ تبدیل یا واحدی حدس زده نشد.");
                if (unitRaw.Length > 0 && unit.Length == 0)
                    warnings.Add("واحد مقدار مبدأ شناخته نشد؛ مقدار فقط به‌عنوان متن مبدأ نگهداری می‌شود.");

                string externalId = MappedValue(row, effective, ExternalIdKey);
                string sourceRecordNumber = MappedValue(row, effective, SourceRowKey);
                if (sourceRecordNumber.Length == 0) sourceRecordNumber = sourceRowNumber.ToString(CultureInfo.InvariantCulture);
                var entry = new BasketLedgerEntry
                {
                    EventDateFA = normalizedDate,
                    EventTime = normalizedTime,
                    OperationType = operation,
                    AccountCode = accountCode,
                    AccountNameSnapshot = accountName,
                    BasketId = defaultBasketId,
                    BasketNameSnapshot = basketName,
                    QuantityExact = quantity,
                    QuantityUnit = unit,
                    AmountExact = amount,
                    UnitPriceExact = unitPrice,
                    DepositExact = deposit,
                    PurchaseExact = purchase,
                    SourceBalanceExact = balance,
                    Currency = currency,
                    Reference = MappedValue(row, effective, ReferenceKey),
                    Description = MappedValue(row, effective, DescriptionKey),
                    ExtraFieldsJson = SerializeValues(extra),
                    RawSourceJson = SerializeValues(raw),
                    ImportWarnings = string.Join("؛ ", warnings.Distinct(StringComparer.Ordinal)),
                    SourceFileName = Path.GetFileName(sourceFileName ?? ""),
                    SourceSheet = sourceSheet ?? "",
                    SourceRowNumber = sourceRowNumber,
                    SourceRecordNumber = sourceRecordNumber,
                    ExternalTransactionId = externalId
                };
                if (entry.BasketNameSnapshot.Length == 0 && !string.IsNullOrWhiteSpace(entry.BasketId?.ToString(CultureInfo.InvariantCulture)))
                    entry.BasketNameSnapshot = defaultBasketName ?? "";
                entry.SourceKey = CreateSourceKey(entry, headerRowNumber);
                entry.PayloadHash = ComputePayloadHash(entry);
                string[] missing = MissingFields(entry);
                var record = new BasketTransactionImportRecord
                {
                    Entry = entry,
                    SourceKey = entry.SourceKey,
                    PayloadHash = entry.PayloadHash,
                    IsIncomplete = missing.Length > 0
                };
                plan.Rows.Add(record);
                if (plan.Preview.Rows.Count < ImportPreviewRows.MaximumDisplayedRows)
                    plan.Preview.Rows.Add(new object[]
                    {
                        usedRow, sourceRowNumber, normalizedDate.Length == 0 ? dateRaw : normalizedDate, normalizedTime.Length == 0 ? timeRaw : PersianText.Digits(normalizedTime),
                        operation, accountCode, accountName, basketName, quantity.Length == 0 ? MappedValue(row,effective,QuantityKey) : PersianText.Digits(quantity),
                        unit.Length == 0 ? unitRaw : unit, amount.Length == 0 ? MappedValue(row,effective,AmountKey) : PersianText.Digits(amount),
                        unitPrice.Length == 0 ? MappedValue(row,effective,UnitPriceKey) : PersianText.Digits(unitPrice),
                        deposit.Length == 0 ? MappedValue(row,effective,DepositKey) : PersianText.Digits(deposit),
                        purchase.Length == 0 ? MappedValue(row,effective,PurchaseKey) : PersianText.Digits(purchase),
                        balance.Length == 0 ? MappedValue(row,effective,SourceBalanceKey) : PersianText.Digits(balance), currency,
                        entry.Reference, entry.Description, FormatExtraFields(extra), SerializeValues(raw), entry.ImportWarnings,
                        record.IsIncomplete ? "ناقص / نیازمند تطبیق" : "کامل برای بررسی", "جدید · بررسی نشده"
                    });
            }
            if (plan.Rows.Count == 0) throw new FormatException("پس از حذف ردیف‌های خالی، ردیف عملیاتی برای پیش‌نمایش باقی نماند.");
            return plan;
        }

        public static string[] MissingFields(BasketLedgerEntry entry)
        {
            var missing = new List<string>();
            if (entry == null) return new[] { "ردیف مبدأ" };
            if (string.IsNullOrWhiteSpace(entry.EventDateFA)) missing.Add("تاریخ معتبر");
            if (string.IsNullOrWhiteSpace(entry.OperationType)) missing.Add("نوع رویداد");
            if (string.IsNullOrWhiteSpace(entry.AccountCode)) missing.Add("طرف حساب");
            bool hasMoney = HasValue(entry.AmountExact) || HasValue(entry.UnitPriceExact) || HasValue(entry.DepositExact) ||
                HasValue(entry.PurchaseExact) || HasValue(entry.SourceBalanceExact);
            foreach (var pair in new[]
            {
                new KeyValuePair<string,string>("مقدار",entry.QuantityExact), new KeyValuePair<string,string>("مبلغ",entry.AmountExact),
                new KeyValuePair<string,string>("فی",entry.UnitPriceExact), new KeyValuePair<string,string>("واریز / سپرده",entry.DepositExact),
                new KeyValuePair<string,string>("خرید",entry.PurchaseExact), new KeyValuePair<string,string>("ماندهٔ مبدأ",entry.SourceBalanceExact)
            })
                if (HasValue(pair.Value) && !TryParseInvariant(pair.Value, out _)) missing.Add("عدد «" + pair.Key + "» نیازمند بازبینی قالب است");
            if (hasMoney && entry.Currency != "تومان" && entry.Currency != "ریال") missing.Add("واحد پول صریح");
            if (!string.IsNullOrWhiteSpace(entry.ImportWarnings)) missing.Add("بازبینی هشدارهای مبدأ");
            return missing.Distinct(StringComparer.Ordinal).ToArray();
        }

        /// <summary>Only explicit, positive whole-basket purchases and hand-offs count as circulation.</summary>
        public static bool IsCountMovement(BasketLedgerEntry entry)
        {
            return entry != null && (entry.OperationType == BuyOperation || entry.OperationType == DeliverOperation || entry.OperationType == ReturnOperation) &&
                !string.IsNullOrWhiteSpace(entry.EventDateFA) && string.IsNullOrWhiteSpace(entry.ImportWarnings) &&
                entry.QuantityUnit == "سبد" && !string.IsNullOrWhiteSpace(entry.AccountCode) &&
                !string.IsNullOrWhiteSpace(entry.BasketNameSnapshot) && TryParseInvariant(entry.QuantityExact, out decimal quantity) &&
                quantity > 0m && quantity == decimal.Truncate(quantity);
        }

        public static string ComputePayloadHash(BasketLedgerEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            return Hash(Pack(new[]
            {
                entry.EventDateFA,entry.EventTime,entry.OperationType,entry.AccountCode,entry.AccountNameSnapshot,
                entry.BasketId?.ToString(CultureInfo.InvariantCulture) ?? "",entry.BasketNameSnapshot,
                entry.QuantityExact,entry.QuantityUnit,entry.AmountExact,entry.UnitPriceExact,entry.DepositExact,
                entry.PurchaseExact,entry.SourceBalanceExact,entry.Currency,entry.Reference,entry.Description,
                entry.ExtraFieldsJson,entry.RawSourceJson,entry.ImportWarnings
            }));
        }

        public static string SerializeValues(IDictionary<string, string> values)
        {
            var list = (values ?? new Dictionary<string, string>()).OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new NamedValue { Name = pair.Key ?? "", Value = pair.Value ?? "" }).ToList();
            var serializer = new DataContractJsonSerializer(typeof(List<NamedValue>));
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, list);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        public static Dictionary<string, string> DeserializeValues(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, string>(StringComparer.Ordinal);
            var serializer = new DataContractJsonSerializer(typeof(List<NamedValue>));
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var values = serializer.ReadObject(stream) as List<NamedValue> ?? new List<NamedValue>();
                return values.Where(value => value != null).GroupBy(value => value.Name ?? "", StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.Last().Value ?? "", StringComparer.Ordinal);
            }
        }

        public static string FormatExtraFields(IDictionary<string, string> values) =>
            string.Join("؛ ", (values ?? new Dictionary<string, string>()).OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Key + ": " + pair.Value));

        public static bool TryParseDate(string input, out DateTime date)
        {
            date = default(DateTime);
            string value = AsciiDigits((input ?? "").Trim()).Replace('\\', '/');
            string yearToken = value.Length >= 4 ? value.Substring(0, 4) : "";
            if (int.TryParse(yearToken, NumberStyles.None, CultureInfo.InvariantCulture, out int year) && year >= 1600)
            {
                if (value.IndexOf('-') >= 0 && value.IndexOf('/') < 0 && value.IndexOf('.') < 0)
                    return DateTime.TryParseExact(value, new[] { "yyyy-MM-dd", "yyyy-M-d" }, CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out date);
                return false;
            }
            if (JalaliDate.TryParse(value, DateTime.Today, out date)) return true;
            return DateTime.TryParseExact(value,
                new[] { "yyyy-MM-dd", "yyyy/M/d", "yyyy/MM/dd", "yyyy-M-d", "yyyy.M.d", "yyyy.MM.dd", "yyyyMMdd" },
                CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        }

        public static bool TryParseTime(string input, out string time)
        {
            time = "";
            string value = AsciiDigits((input ?? "").Trim()).Replace('.', ':');
            if (decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal serial) &&
                serial >= 0m && serial < 1m && value.IndexOf(':') < 0)
            {
                TimeSpan span = TimeSpan.FromDays((double)serial);
                time = span.Seconds == 0 ? span.ToString(@"hh\:mm", CultureInfo.InvariantCulture) : span.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
                return true;
            }
            if (!TimeSpan.TryParseExact(value,
                new[] { @"h\:m", @"hh\:mm", @"h\:mm", @"hh\:m", @"h\:m\:s", @"hh\:mm\:ss", @"h\:mm\:ss", @"hh\:m\:ss" },
                CultureInfo.InvariantCulture, out TimeSpan parsed) || parsed < TimeSpan.Zero || parsed >= TimeSpan.FromDays(1)) return false;
            time = parsed.Seconds == 0 ? parsed.ToString(@"hh\:mm", CultureInfo.InvariantCulture) : parsed.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
            return true;
        }

        public static bool TryParseInvariant(string text, out decimal value)
        {
            value = 0m;
            string input = AsciiDigits((text ?? "").Trim()).Replace('٫', '.').Replace('−', '-');
            return decimal.TryParse(input, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out value);
        }

        public static bool TryNormalizeManualNumber(string text, out string exact)
        {
            exact = "";
            if (string.IsNullOrWhiteSpace(text)) return true;
            string input = AsciiDigits(text.Trim()).Replace('٫', '.').Replace('−', '-');
            if (input.IndexOf(',') >= 0) return false;
            string sign = "";
            if (input.StartsWith("+", StringComparison.Ordinal) || input.StartsWith("-", StringComparison.Ordinal))
            {
                sign = input.Substring(0, 1);
                input = input.Substring(1);
            }
            int decimalIndex = input.IndexOf('.');
            if (decimalIndex >= 0 && input.IndexOf('.', decimalIndex + 1) >= 0) return false;
            string integer = decimalIndex < 0 ? input : input.Substring(0, decimalIndex);
            string fraction = decimalIndex < 0 ? "" : input.Substring(decimalIndex + 1);
            if (fraction.Any(ch => ch < '0' || ch > '9')) return false;
            if (integer.IndexOf('٬') >= 0)
            {
                string[] groups = integer.Split('٬');
                if (groups.Length < 2 || groups[0].Length < 1 || groups[0].Length > 3 || !IsAsciiDigits(groups[0]) ||
                    groups.Skip(1).Any(group => group.Length != 3 || !IsAsciiDigits(group))) return false;
                integer = string.Concat(groups);
            }
            else if (integer.Any(ch => ch < '0' || ch > '9')) return false;
            if (integer.Length == 0 && fraction.Length == 0) return false;
            string canonical = sign + (integer.Length == 0 ? "0" : integer) + (fraction.Length == 0 ? "" : "." + fraction);
            if (!decimal.TryParse(canonical, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out decimal number)) return false;
            exact = number.ToString("0.############################", CultureInfo.InvariantCulture);
            return true;
        }

        private static string NormalizeMappedNumber(DataRow row, int rowIndex, DataTable source,
            IDictionary<string, string> mapping, string target, string numberFormat, string title, IList<string> warnings)
        {
            string sourceHeader = mapping.FirstOrDefault(pair => pair.Value == target).Key;
            if (sourceHeader == null || !source.Columns.Contains(sourceHeader)) return "";
            string raw = Text(row[sourceHeader]);
            if (raw.Length == 0) return "";
            bool sourceIsNumeric = CatalogWorkbook.TryGetRawValue(source, rowIndex, sourceHeader, out string exactValue);
            string numberRaw = sourceIsNumeric ? exactValue : raw;
            if (!TryParseSourceNumber(numberRaw, sourceIsNumeric, numberFormat, out decimal number))
            {
                warnings.Add("عدد ستون «" + sourceHeader + "» مبهم یا نامعتبر است؛ متن دقیق مبدأ حفظ شد و قالب نیازمند بازبینی است.");
                return raw.Trim();
            }
            return number.ToString("0.############################", CultureInfo.InvariantCulture);
        }

        private static bool TryParseSourceNumber(string raw, bool sourceIsNumeric, string numberFormat, out decimal value)
        {
            value = 0m;
            string input = AsciiDigits((raw ?? "").Trim()).Replace('−', '-').Replace('\u00a0', ' ').Replace('\u202f', ' ');
            if (input.Length == 0) return false;
            if (sourceIsNumeric)
                return decimal.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
            bool persianDecimal = input.IndexOf('٫') >= 0;
            bool persianGroup = input.IndexOf('٬') >= 0;
            if (persianDecimal || persianGroup)
            {
                if (input.IndexOfAny(new[] { '.', ',' }) >= 0) return false;
                char decimalSeparator = persianDecimal ? '٫' : numberFormat == NumberFormatEuropean ? ',' : '.';
                char groupSeparator = persianGroup ? '٬' : numberFormat == NumberFormatEuropean ? '.' : ',';
                return TryParseGrouped(input, decimalSeparator, groupSeparator, out value);
            }
            if (numberFormat == NumberFormatUnknown)
            {
                if (input.IndexOfAny(new[] { '.', ',' }) >= 0 || input.IndexOf(' ') >= 0) return false;
                return decimal.TryParse(input, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
            }
            return numberFormat == NumberFormatEuropean
                ? TryParseGrouped(input, ',', '.', out value)
                : TryParseGrouped(input, '.', ',', out value);
        }

        private static bool TryParseGrouped(string text, char decimalSeparator, char groupSeparator, out decimal value)
        {
            value = 0m;
            string input = (text ?? "").Trim();
            string sign = "";
            if (input.StartsWith("+", StringComparison.Ordinal) || input.StartsWith("-", StringComparison.Ordinal))
            {
                sign = input.Substring(0, 1);
                input = input.Substring(1);
            }
            if (input.Length == 0) return false;
            int decimalIndex = input.IndexOf(decimalSeparator);
            if (decimalIndex >= 0 && input.IndexOf(decimalSeparator, decimalIndex + 1) >= 0) return false;
            string integer = decimalIndex < 0 ? input : input.Substring(0, decimalIndex);
            string fraction = decimalIndex < 0 ? "" : input.Substring(decimalIndex + 1);
            if (decimalIndex >= 0 && !IsAsciiDigits(fraction)) return false;
            if (integer.IndexOf(groupSeparator) >= 0)
            {
                string[] groups = integer.Split(groupSeparator);
                if (groups.Length < 2 || groups[0].Length < 1 || groups[0].Length > 3 || !IsAsciiDigits(groups[0]) ||
                    groups.Skip(1).Any(group => group.Length != 3 || !IsAsciiDigits(group))) return false;
                integer = string.Concat(groups);
            }
            else if (integer.Length > 0 && !IsAsciiDigits(integer)) return false;
            if (integer.Length == 0 && fraction.Length == 0) return false;
            string canonical = sign + (integer.Length == 0 ? "0" : integer) +
                (decimalIndex >= 0 ? "." + fraction : "");
            return decimal.TryParse(canonical, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out value);
        }

        private static string CreateSourceKey(BasketLedgerEntry entry, int headerRowNumber)
        {
            string identity = !string.IsNullOrWhiteSpace(entry.ExternalTransactionId)
                ? Pack(new[] { "external", entry.SourceFileName, entry.SourceSheet, entry.ExternalTransactionId })
                : Pack(new[] { "row", entry.SourceFileName, entry.SourceSheet, headerRowNumber.ToString(CultureInfo.InvariantCulture),
                    entry.SourceRowNumber.ToString(CultureInfo.InvariantCulture) });
            return Hash(identity);
        }

        private static void ValidateMapping(DataTable source, IDictionary<string, string> mapping)
        {
            if (mapping == null) throw new ArgumentNullException(nameof(mapping));
            var targets = new HashSet<string>(StringComparer.Ordinal);
            foreach (DataColumn column in source.Columns)
            {
                if (!mapping.TryGetValue(column.ColumnName, out string target) || string.IsNullOrWhiteSpace(target))
                    throw new FormatException("برای ستون «" + column.ColumnName + "» مقصد نگاشت نشده است؛ آن را صریحاً به «فیلد اضافی» بفرستید.");
                if (target != ExtraFieldKey && !Definitions.Any(definition => definition.Key == target))
                    throw new FormatException("مقصد نامعتبر برای ستون «" + column.ColumnName + "».");
                if (target != ExtraFieldKey && !targets.Add(target))
                    throw new FormatException("مقصد «" + TargetLabel(target) + "» به بیش از یک ستون مبدأ نگاشت شده است.");
            }
        }

        private static ColumnDefinition Match(string header)
        {
            if (string.IsNullOrWhiteSpace(header)) return null;
            string normalized = WeighbridgeColumnCatalog.NormalizeHeader(header);
            foreach (ColumnDefinition definition in Definitions)
                if (string.Equals(normalized, WeighbridgeColumnCatalog.NormalizeHeader(definition.Key), StringComparison.Ordinal) ||
                    definition.Aliases.Any(alias => string.Equals(normalized, WeighbridgeColumnCatalog.NormalizeHeader(alias), StringComparison.Ordinal)))
                    return definition;
            return null;
        }

        private static string MappedValue(DataRow row, IDictionary<string, string> mapping, string target)
        {
            string source = mapping.FirstOrDefault(pair => pair.Value == target).Key;
            return source == null || !row.Table.Columns.Contains(source) ? "" : Text(row[source]).Trim();
        }

        private static string NormalizeUnit(string value)
        {
            string normalized = NormalizeKey(value);
            if (new[] { "سبد", "سبدها", "basket", "baskets" }.Contains(normalized)) return "سبد";
            if (new[] { "عدد", "عدد", "piece", "pieces", "pcs", "unit", "units" }.Contains(normalized)) return "عدد";
            if (new[] { "کیلوگرم", "کیلو", "kg", "kgs", "kilogram", "kilograms" }.Contains(normalized)) return "کیلوگرم";
            if (new[] { "تن", "ton", "tons", "tonne", "tonnes" }.Contains(normalized)) return "تن";
            return "";
        }

        private static string NormalizeCurrency(string value)
        {
            string normalized = NormalizeKey(value);
            if (new[] { "تومان", "تومانایران", "toman", "tomans", "irt" }.Contains(normalized)) return "تومان";
            if (new[] { "ریال", "ریالایران", "rial", "rials", "irr" }.Contains(normalized)) return "ریال";
            return "";
        }

        private static string NormalizeKey(string value) => Regex.Replace((value ?? "").Trim()
            .Replace('ي', 'ی').Replace('ك', 'ک').Replace('\u200c', ' ').ToLowerInvariant(), @"[\s_\-–—/\\:()（）\[\]،,٫.]+", "");

        private static string TargetLabel(string key)
        {
            switch (key)
            {
                case SourceRowKey: return "ردیف مبدأ / شمارهٔ دفتر";
                case ExternalIdKey: return "شناسهٔ یکتای مبدأ";
                case DateKey: return "تاریخ";
                case TimeKey: return "ساعت";
                case OperationKey: return "نوع رویداد (متن مبدأ)";
                case AccountCodeKey: return "کد طرف حساب";
                case AccountNameKey: return "نام طرف حساب";
                case BasketNameKey: return "نوع / نام سبد";
                case QuantityKey: return "مقدار دقیق · واحد را جداگانه تأیید کنید";
                case QuantityUnitKey: return "واحد مقدار";
                case AmountKey: return "مبلغ دقیق رویداد · ثبت خنثی";
                case UnitPriceKey: return "فی / قیمت واحد";
                case DepositKey: return "واریز / سپرده";
                case PurchaseKey: return "مبلغ خرید";
                case SourceBalanceKey: return "ماندهٔ مبدأ · فقط تطبیق";
                case CurrencyKey: return "واحد مبالغ مبدأ";
                case ReferenceKey: return "شمارهٔ سند / بانک / مرجع";
                case DescriptionKey: return "توضیحات";
                default: return key;
            }
        }

        private static string Text(object value) => value == null || value == DBNull.Value
            ? "" : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";

        private static bool HasValue(string value) => !string.IsNullOrWhiteSpace(value);

        private static bool IsAsciiDigits(string text) => !string.IsNullOrEmpty(text) &&
            text.All(character => character >= '0' && character <= '9');

        private static string AsciiDigits(string value)
        {
            char[] chars = (value ?? "").ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] >= '۰' && chars[i] <= '۹') chars[i] = (char)('0' + chars[i] - '۰');
                else if (chars[i] >= '٠' && chars[i] <= '٩') chars[i] = (char)('0' + chars[i] - '٠');
            }
            return new string(chars);
        }

        private static string Pack(IEnumerable<string> values) => string.Concat(values.Select(value =>
            (value ?? "").Length.ToString(CultureInfo.InvariantCulture) + ":" + (value ?? "") + "|"));

        private static string Hash(string value)
        {
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(value ?? ""))
                    .Select(item => item.ToString("x2", CultureInfo.InvariantCulture)));
        }
    }
}

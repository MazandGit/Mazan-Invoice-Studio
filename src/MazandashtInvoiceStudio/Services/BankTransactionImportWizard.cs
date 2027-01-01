using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    public sealed class BankTransactionImportRecord
    {
        public BankTransaction Transaction { get; set; }
        public string SourceKey { get; set; } = "";
        public string PayloadHash { get; set; } = "";
        public string Result { get; set; } = "";
        public bool AlreadyImported { get; set; }
        public bool HasConflict { get; set; }
        public string IdentityReviewWarning { get; set; } = "";
    }

    public sealed class BankTransactionImportPlan
    {
        public string SourceFileName { get; set; } = "";
        public string SourceSheet { get; set; } = "";
        public int HeaderRowNumber { get; set; }
        public string Currency { get; set; } = "";
        public int SkippedTemplateRows { get; set; }
        public int DuplicateExternalIdRows { get; set; }
        public int DuplicateExternalIdGroups { get; set; }
        public List<BankTransactionImportRecord> Rows { get; } = new List<BankTransactionImportRecord>();
        public DataTable Preview { get; } = CreatePreviewTable();
        public bool HasErrors { get; set; }
        public int NewRows => Rows.Count(row => !row.AlreadyImported && !row.HasConflict);
        public int IncompleteRows => Rows.Count(row => !row.AlreadyImported && !row.HasConflict &&
            row.Transaction != null && row.Transaction.IsIncomplete);

        private static DataTable CreatePreviewTable()
        {
            var table = new DataTable("BankTransactionImportPreview") { Locale = CultureInfo.InvariantCulture };
            foreach (string column in new[]
            {
                "ردیف فایل", "ردیف تراکنش", "تاریخ", "ساعت", "عملیات", "کد طرف حساب", "نام طرف حساب",
                "گروه", "زیرگروه", "بانک", "جهت", "واریز", "برداشت", "مانده حساب", "واحد پول",
                "مرجع", "شرح و ستون‌های مکمل", "هشدار واردسازی", "وضعیت تأیید", "وضعیت تکمیل", "نتیجه"
            }) table.Columns.Add(column);
            return table;
        }
    }

    /// <summary>
    /// Maps bank statements into the independent bank ledger. Values that cannot be mapped,
    /// parsed or safely interpreted are retained in Description; no missing value is invented.
    /// </summary>
    public static class BankTransactionImportWizard
    {
        public const string ConfirmationStateKey = "BANK.CONFIRMATION_STATE";
        public const string SourceRowKey = "BANK.SOURCE_ROW";
        public const string BankKey = "BANK.BANK";
        public const string CurrencyKey = "BANK.CURRENCY";
        public const string DateKey = "BANK.DATE";
        public const string TimeKey = "BANK.TIME";
        public const string OperationKey = "BANK.OPERATION";
        public const string AccountCodeKey = "BANK.ACCOUNT_CODE";
        public const string AccountNameKey = "BANK.ACCOUNT_NAME";
        public const string GroupKey = "BANK.GROUP";
        public const string SubgroupKey = "BANK.SUBGROUP";
        public const string DepositKey = "BANK.DEPOSIT";
        public const string WithdrawalKey = "BANK.WITHDRAWAL";
        public const string BalanceKey = "BANK.BALANCE";
        public const string DirectAmountKey = "BANK.AMOUNT";
        public const string DirectDirectionKey = "BANK.DIRECTION";
        public const string ReferenceKey = "BANK.REFERENCE";
        public const string ExternalIdKey = "BANK.EXTERNAL_ID";
        public const string DescriptionKey = "BANK.DESCRIPTION";
        public const string ExtraFieldKey = "BANK.EXTRA";
        public const string NumberFormatLocalized = "localized";
        public const string NumberFormatEuropean = "european";

        private sealed class ColumnDefinition
        {
            internal string Key;
            internal string[] Aliases;
        }

        private sealed class SourceColumnMapping
        {
            private readonly Dictionary<string,List<string>> sourcesByTarget = new Dictionary<string,List<string>>(StringComparer.Ordinal);
            private readonly Dictionary<string,List<string>> targetsBySource = new Dictionary<string,List<string>>(StringComparer.Ordinal);

            internal SourceColumnMapping(DataTable source)
            {
                foreach(DataColumn column in source.Columns)targetsBySource[column.ColumnName]=new List<string>();
            }

            internal IEnumerable<string> SourcesForTarget(string target)
            {
                if(sourcesByTarget.TryGetValue(target ?? "",out List<string> sources))return sources;
                return Array.Empty<string>();
            }

            internal IEnumerable<string> TargetsForSource(string sourceHeader)
            {
                if(targetsBySource.TryGetValue(sourceHeader ?? "",out List<string> targets))return targets;
                return Array.Empty<string>();
            }

            internal void Add(string sourceHeader,string target)
            {
                if(target==ExtraFieldKey)return;
                if(!sourcesByTarget.TryGetValue(target,out List<string> sources))
                    sourcesByTarget[target]=sources=new List<string>();
                if(!sources.Contains(sourceHeader,StringComparer.Ordinal))sources.Add(sourceHeader);
                if(!targetsBySource.TryGetValue(sourceHeader,out List<string> targets))
                    targetsBySource[sourceHeader]=targets=new List<string>();
                if(!targets.Contains(target,StringComparer.Ordinal))targets.Add(target);
            }
        }

        private static readonly ColumnDefinition[] Definitions =
        {
            new ColumnDefinition { Key=ConfirmationStateKey, Aliases=new[]{"وضعیت تأیید","وضعیت تایید","Confirmation State","Confirmation Status","Status"} },
            new ColumnDefinition { Key=SourceRowKey, Aliases=new[]{"ردیف","ردیف تراکنش","شماره ردیف","No.","No","Row","Row No.","Row Number"} },
            new ColumnDefinition { Key=BankKey, Aliases=new[]{"بانک","نام بانک","Bank","Bank Name"} },
            new ColumnDefinition { Key=CurrencyKey, Aliases=new[]{"واحد پول","ارز","Currency","Currency Unit","Currency Code"} },
            new ColumnDefinition { Key=DateKey, Aliases=new[]{"تاریخ","تاریخ تراکنش","Date","Transaction Date","Event Date"} },
            new ColumnDefinition { Key=TimeKey, Aliases=new[]{"ساعت","ساعت تراکنش","Time","Transaction Time","Event Time"} },
            new ColumnDefinition { Key=OperationKey, Aliases=new[]{"عملیات","نوع عملیات","Operation","Operation Type"} },
            new ColumnDefinition { Key=AccountCodeKey, Aliases=new[]{"کد طرف حساب","کد حساب","Account Code","Party Code","Customer Code"} },
            new ColumnDefinition { Key=AccountNameKey, Aliases=new[]{"نام طرف حساب","نام حساب","نام مشتری","Account Name","Party Name","Customer Name"} },
            new ColumnDefinition { Key=GroupKey, Aliases=new[]{"گروه","نام گروه","Group","Group Name"} },
            new ColumnDefinition { Key=SubgroupKey, Aliases=new[]{"زیرگروه","نام زیرگروه","Subgroup","Sub Group","Subgroup Name"} },
            new ColumnDefinition { Key=DepositKey, Aliases=new[]{"واریز","Deposit","Deposits","Credit","Credits"} },
            new ColumnDefinition { Key=WithdrawalKey, Aliases=new[]{"برداشت","Withdrawal","Withdrawals","Debit","Debits"} },
            new ColumnDefinition { Key=BalanceKey, Aliases=new[]{"مانده","مانده حساب","Balance","Account Balance"} },
            new ColumnDefinition { Key=DirectAmountKey, Aliases=new[]{"مبلغ","مبلغ تراکنش","Amount","Transaction Amount"} },
            new ColumnDefinition { Key=DirectDirectionKey, Aliases=new[]{"جهت","جهت تراکنش","Direction","Transaction Direction"} },
            new ColumnDefinition { Key=ReferenceKey, Aliases=new[]{"شماره چک / مرجع","شماره مرجع","مرجع","Reference","Ref","Check Number","Doc / Bank"} },
            new ColumnDefinition { Key=ExternalIdKey, Aliases=new[]{"شناسه تراکنش","شناسه تراکنش بانکی","Transaction Id","TransactionID","External Id"} },
            new ColumnDefinition { Key=DescriptionKey, Aliases=new[]{"توضیحات","شرح","یادداشت","Description","Details","Notes"} }
        };

        public static IReadOnlyList<KeyValuePair<string, string>> MappingTargets => Definitions
            .Select(definition => new KeyValuePair<string, string>(definition.Key, TargetLabel(definition.Key)))
            .Concat(new[] { new KeyValuePair<string, string>(ExtraFieldKey, "توضیحات · نگهداری ستون مبدأ") })
            .ToList().AsReadOnly();

        public static Dictionary<string, string> SuggestMapping(DataTable source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            var mapping = new Dictionary<string, string>(StringComparer.Ordinal);
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (DataColumn column in source.Columns)
            {
                ColumnDefinition definition = Match(column.ColumnName);
                if (definition == null || !used.Add(definition.Key))
                    mapping[column.ColumnName] = ExtraFieldKey;
                else
                    mapping[column.ColumnName] = definition.Key;
            }
            return mapping;
        }

        /// <summary>Detects a likely title row in ordinary Excel exports; the user can override it.</summary>
        public static int DetectHeaderRow(string path, string sheet)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) ||
                !string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase)) return 1;
            using (var workbook = new XLWorkbook(path))
            {
                IXLWorksheet worksheet = string.IsNullOrWhiteSpace(sheet) ? workbook.Worksheets.First() : workbook.Worksheet(sheet);
                int last = Math.Min(80, worksheet.LastRowUsed()?.RowNumber() ?? 0);
                for (int row = 1; row <= last; row++)
                {
                    var keys = new HashSet<string>(StringComparer.Ordinal);
                    int nonempty = 0;
                    int lastColumn = Math.Min(100, worksheet.LastColumnUsed()?.ColumnNumber() ?? 0);
                    for (int column = 1; column <= lastColumn; column++)
                    {
                        string value = worksheet.Cell(row, column).GetFormattedString().Trim();
                        if (value.Length == 0) continue;
                        nonempty++;
                        ColumnDefinition definition = Match(value);
                        if (definition != null) keys.Add(definition.Key);
                    }
                    bool hasCounterparty = keys.Contains(AccountCodeKey) || keys.Contains(AccountNameKey);
                    bool hasMovement = keys.Contains(DepositKey) || keys.Contains(WithdrawalKey) || keys.Contains(DirectAmountKey);
                    if (nonempty >= 5 && keys.Contains(DateKey) && keys.Contains(OperationKey) && hasCounterparty && hasMovement)
                        return row;
                }
            }
            return 1;
        }

        public static BankTransactionImportPlan BuildPreview(DataTable source, string sourceFileName,
            string sourceSheet, int headerRowNumber, string currency, IDictionary<string, string> mapping = null,
            string numberFormat = NumberFormatLocalized)
        {
            ValidateBuildInput(source, headerRowNumber, numberFormat);
            IDictionary<string,string> sourceToTarget=mapping ?? SuggestMapping(source);
            SourceColumnMapping selectedMapping=FromSourceDestinations(source,sourceToTarget);
            return BuildPreviewCore(source,sourceFileName,sourceSheet,headerRowNumber,currency,selectedMapping,numberFormat,null);
        }

        public static BankTransactionImportPlan BuildPreviewWithMultipleSources(DataTable source, string sourceFileName,
            string sourceSheet, int headerRowNumber, string currency, IDictionary<string, List<string>> destinationToSources,
            string numberFormat = NumberFormatLocalized, IEnumerable<string> requiredReviewTargets = null)
        {
            ValidateBuildInput(source, headerRowNumber, numberFormat);
            SourceColumnMapping selectedMapping=FromDestinationSources(source,destinationToSources);
            return BuildPreviewCore(source,sourceFileName,sourceSheet,headerRowNumber,currency,selectedMapping,numberFormat,requiredReviewTargets);
        }

        private static void ValidateBuildInput(DataTable source,int headerRowNumber,string numberFormat)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (source.Columns.Count == 0) throw new FormatException("شیت انتخاب‌شده ستون قابل خواندن ندارد.");
            if (source.Rows.Count > 20000 || source.Columns.Count > 100)
                throw new FormatException("حداکثر ۲۰۰۰۰ ردیف و ۱۰۰ ستون برای واردسازی تراکنش مجاز است.");
            if (headerRowNumber < 1) throw new ArgumentOutOfRangeException(nameof(headerRowNumber));
            if (numberFormat != NumberFormatLocalized && numberFormat != NumberFormatEuropean)
                throw new FormatException("قالب عددی مبدأ شناخته‌شده نیست.");
        }

        private static SourceColumnMapping FromSourceDestinations(DataTable source,IDictionary<string,string> sourceToTarget)
        {
            if(sourceToTarget==null)throw new ArgumentNullException(nameof(sourceToTarget));
            var sourceHeaders=new HashSet<string>(source.Columns.Cast<DataColumn>().Select(column=>column.ColumnName),StringComparer.Ordinal);
            foreach(KeyValuePair<string,string> selection in sourceToTarget)
            {
                if(!sourceHeaders.Contains(selection.Key))
                    throw new FormatException("نگاشت به ستونی اشاره می‌کند که در شیت انتخاب‌شده وجود ندارد: "+selection.Key);
                if(selection.Value!=ExtraFieldKey && !Definitions.Any(definition=>definition.Key==selection.Value))
                    throw new FormatException("کلید مقصد تراکنش بانکی ناشناخته است: "+selection.Value);
            }
            var result=new SourceColumnMapping(source);
            foreach(DataColumn column in source.Columns)
            {
                string target=sourceToTarget.TryGetValue(column.ColumnName,out string selectedTarget)?selectedTarget:ExtraFieldKey;
                result.Add(column.ColumnName,target);
            }
            return result;
        }

        private static SourceColumnMapping FromDestinationSources(DataTable source,IDictionary<string,List<string>> destinationToSources)
        {
            if(destinationToSources==null)throw new ArgumentNullException(nameof(destinationToSources));
            var sourceHeaders=new HashSet<string>(source.Columns.Cast<DataColumn>().Select(column=>column.ColumnName),StringComparer.Ordinal);
            var selectedByTarget=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
            foreach(KeyValuePair<string,List<string>> selection in destinationToSources)
            {
                if(!Definitions.Any(definition=>definition.Key==selection.Key))
                    throw new FormatException("کلید مقصد تراکنش بانکی ناشناخته است: "+selection.Key);
                var selectedHeaders=new HashSet<string>(StringComparer.Ordinal);
                foreach(string header in selection.Value ?? new List<string>())
                {
                    if(string.IsNullOrWhiteSpace(header))continue;
                    if(!sourceHeaders.Contains(header))
                        throw new FormatException("ستون مبدأ انتخاب‌شده در فایل وجود ندارد: "+header);
                    selectedHeaders.Add(header);
                }
                selectedByTarget[selection.Key]=selectedHeaders;
            }

            var result=new SourceColumnMapping(source);
            foreach(DataColumn column in source.Columns)
                foreach(ColumnDefinition definition in Definitions)
                    if(selectedByTarget.TryGetValue(definition.Key,out HashSet<string> headers) && headers.Contains(column.ColumnName))
                        result.Add(column.ColumnName,definition.Key);
            return result;
        }

        private static HashSet<string> ValidateRequiredReviewTargets(IEnumerable<string> requiredReviewTargets)
        {
            var required=new HashSet<string>(StringComparer.Ordinal);
            foreach(string target in requiredReviewTargets ?? Enumerable.Empty<string>())
            {
                if(!Definitions.Any(definition=>definition.Key==target))
                    throw new FormatException("فیلد اجباری بازبینی ناشناخته است: "+target);
                required.Add(target);
            }
            return required;
        }

        private static BankTransactionImportPlan BuildPreviewCore(DataTable source,string sourceFileName,string sourceSheet,
            int headerRowNumber,string currency,SourceColumnMapping selectedMapping,string numberFormat,
            IEnumerable<string> requiredReviewTargets)
        {
            HashSet<string> requiredTargets=ValidateRequiredReviewTargets(requiredReviewTargets);
            // Read directly from the source table; copying every cell into MappedData here
            // doubles peak memory for large statements without changing the parsing result.
            int[] sourceRowNumbers = source.ExtendedProperties["SourceRowNumbers"] as int[];
            string safeFileName = Path.GetFileName(sourceFileName ?? "").Trim();
            if (safeFileName.Length == 0)
                throw new FormatException("نام فایل مبدأ برای حفظ شناسه و جلوگیری از تکرار الزامی است.");
            string selectedCurrency = currency == "تومان" || currency == "ریال" ? currency : "";
            var plan = new BankTransactionImportPlan
            {
                SourceFileName = safeFileName,
                SourceSheet = sourceSheet ?? "",
                HeaderRowNumber = headerRowNumber,
                Currency = selectedCurrency
            };
            bool bankStatementLayout = IsBankStatementLayout(source);
            ColumnDefinition[] multiSourceTargets=Definitions
                .Where(definition=>selectedMapping.SourcesForTarget(definition.Key).Skip(1).Any()).ToArray();

            for (int rowIndex = 0; rowIndex < source.Rows.Count; rowIndex++)
            {
                DataRow sourceRow = source.Rows[rowIndex];
                if (bankStatementLayout && !HasBankStatementTransactionEvidence(sourceRow, selectedMapping))
                {
                    plan.SkippedTemplateRows++;
                    continue;
                }
                int sourceRowNumber = sourceRowNumbers != null && rowIndex < sourceRowNumbers.Length
                    ? sourceRowNumbers[rowIndex]
                    : headerRowNumber + rowIndex + 1;
                var warnings = new List<string>();
                var descriptionParts = new List<string>();
                string rawDescription = MappedValue(sourceRow, selectedMapping, DescriptionKey);
                if (!string.IsNullOrWhiteSpace(rawDescription)) descriptionParts.Add(rawDescription.Trim());
                string rawConfirmation = MappedValue(sourceRow, selectedMapping, ConfirmationStateKey);
                string externalId = MappedValue(sourceRow, selectedMapping, ExternalIdKey);
                if (string.IsNullOrWhiteSpace(externalId)) externalId = ExtractSmsKey(sourceRow);

                var transaction = new BankTransaction
                {
                    TransactionId = Guid.NewGuid().ToString("N"),
                    SourceFileName = safeFileName,
                    SourceSheet = sourceSheet ?? "",
                    SourceRowNumber = sourceRowNumber,
                    SourceRecordNumber = MappedValue(sourceRow, selectedMapping, SourceRowKey),
                    TransactionDate = null,
                    Currency = selectedCurrency,
                    CustomerCode = MappedValue(sourceRow, selectedMapping, AccountCodeKey),
                    CustomerName = MappedValue(sourceRow, selectedMapping, AccountNameKey),
                    Bank = MappedValue(sourceRow, selectedMapping, BankKey),
                    OperationType = MappedValue(sourceRow, selectedMapping, OperationKey),
                    GroupName = MappedValue(sourceRow, selectedMapping, GroupKey),
                    SubgroupName = MappedValue(sourceRow, selectedMapping, SubgroupKey),
                    Reference = MappedValue(sourceRow, selectedMapping, ReferenceKey),
                    ExternalTransactionId = externalId,
                    ConfirmationState = NormalizeConfirmation(rawConfirmation)
                };

                string rawCurrency = MappedValue(sourceRow, selectedMapping, CurrencyKey);
                if (!string.IsNullOrWhiteSpace(rawCurrency))
                {
                    string parsedCurrency = NormalizeCurrency(rawCurrency);
                    if (parsedCurrency.Length > 0) transaction.Currency = parsedCurrency;
                    else
                    {
                        transaction.Currency = "";
                        AddInvalidSourceValue(descriptionParts, warnings, HeaderFor(selectedMapping, CurrencyKey), rawCurrency, "واحد پول");
                    }
                }

                string rawDate = MappedValue(source, selectedMapping, DateKey, rowIndex);
                if (!string.IsNullOrWhiteSpace(rawDate))
                {
                    if (TryParseDate(rawDate, out DateTime parsedDate)) transaction.TransactionDate = parsedDate;
                    else AddInvalidSourceValue(descriptionParts, warnings, HeaderFor(selectedMapping, DateKey), rawDate, "تاریخ");
                }

                string rawTime = MappedValue(source, selectedMapping, TimeKey, rowIndex);
                if (!string.IsNullOrWhiteSpace(rawTime))
                {
                    if (TryParseTime(rawTime, out string parsedTime)) transaction.TransactionTime = parsedTime;
                    else AddInvalidSourceValue(descriptionParts, warnings, HeaderFor(selectedMapping, TimeKey), rawTime, "ساعت");
                }

                string rawDeposit = MappedValue(source, selectedMapping, DepositKey, rowIndex);
                string rawWithdrawal = MappedValue(source, selectedMapping, WithdrawalKey, rowIndex);
                transaction.DepositExact = NormalizeNumber(rawDeposit, false, HeaderFor(selectedMapping, DepositKey), numberFormat,
                    IsNumericSourceCell(source, rowIndex, selectedMapping, DepositKey), descriptionParts, warnings);
                transaction.WithdrawalExact = NormalizeNumber(rawWithdrawal, false, HeaderFor(selectedMapping, WithdrawalKey), numberFormat,
                    IsNumericSourceCell(source, rowIndex, selectedMapping, WithdrawalKey), descriptionParts, warnings);
                string rawDirectAmount = MappedValue(source, selectedMapping, DirectAmountKey, rowIndex);
                string directAmount = NormalizeNumber(rawDirectAmount, false, HeaderFor(selectedMapping, DirectAmountKey), numberFormat,
                    IsNumericSourceCell(source, rowIndex, selectedMapping, DirectAmountKey), descriptionParts, warnings);
                string rawBalance = MappedValue(source, selectedMapping, BalanceKey, rowIndex);
                transaction.SourceBalanceExact = NormalizeNumber(rawBalance, true, HeaderFor(selectedMapping, BalanceKey), numberFormat,
                    IsNumericSourceCell(source, rowIndex, selectedMapping, BalanceKey), descriptionParts, warnings);

                string rawDirection = MappedValue(sourceRow, selectedMapping, DirectDirectionKey);
                string explicitDirection = NormalizeDirection(rawDirection);
                decimal deposit = Number(transaction.DepositExact);
                decimal withdrawal = Number(transaction.WithdrawalExact);
                bool depositInvalid = !string.IsNullOrWhiteSpace(rawDeposit) && string.IsNullOrWhiteSpace(transaction.DepositExact);
                bool withdrawalInvalid = !string.IsNullOrWhiteSpace(rawWithdrawal) && string.IsNullOrWhiteSpace(transaction.WithdrawalExact);
                if (!depositInvalid && !withdrawalInvalid && deposit > 0m && withdrawal == 0m)
                    ApplyMovement(transaction, "credit", deposit, transaction.DepositExact, explicitDirection, descriptionParts, warnings, rawDirection);
                else if (!depositInvalid && !withdrawalInvalid && withdrawal > 0m && deposit == 0m)
                    ApplyMovement(transaction, "debit", withdrawal, transaction.WithdrawalExact, explicitDirection, descriptionParts, warnings, rawDirection);
                else if (!depositInvalid && !withdrawalInvalid && deposit > 0m && withdrawal > 0m)
                {
                    warnings.Add("واریز و برداشت هم‌زمان مبلغ مثبت دارند؛ جهت و مبلغ مؤثر تعیین نشد.");
                    descriptionParts.Add("هشدار واردسازی: واریز و برداشت هم‌زمان مبلغ مثبت دارند؛ ردیف برای بازبینی نگه داشته شد.");
                }
                else if (Number(directAmount) > 0m)
                {
                    transaction.Amount = Number(directAmount);
                    transaction.AmountExact = directAmount;
                    if (explicitDirection.Length > 0) transaction.Direction = explicitDirection;
                }

                if (!string.IsNullOrWhiteSpace(rawDirection) && explicitDirection.Length == 0)
                    AddInvalidSourceValue(descriptionParts, warnings, HeaderFor(selectedMapping, DirectDirectionKey), rawDirection, "جهت");
                if (!string.IsNullOrWhiteSpace(rawConfirmation))
                    descriptionParts.Add("وضعیت تأیید مبدأ: " + rawConfirmation.Trim());
                if (!string.IsNullOrWhiteSpace(rawConfirmation) && string.IsNullOrWhiteSpace(transaction.ConfirmationState))
                    AddInvalidSourceValue(descriptionParts, warnings, HeaderFor(selectedMapping, ConfirmationStateKey), rawConfirmation, "وضعیت تأیید");

                // Unmapped source columns remain traceable in Description, including source-specific IDs,
                // matching flags, helper columns and fields beyond the statement's Balance column.
                foreach (DataColumn column in source.Columns)
                {
                    string sourceValue = Text(sourceRow[column.ColumnName]);
                    if (sourceValue.Length == 0 || selectedMapping.TargetsForSource(column.ColumnName).Any()) continue;
                    string rawNumber = CatalogWorkbook.TryGetRawValue(source, rowIndex, column.ColumnName, out string exactValue)
                        ? exactValue : "";
                    descriptionParts.Add(column.ColumnName.Trim() + ": " + sourceValue +
                        (rawNumber.Length > 0 && !string.Equals(rawNumber, sourceValue, StringComparison.Ordinal)
                            ? " (مقدار دقیق عددی مبدأ: " + rawNumber + ")" : ""));
                }

                // A supplementary Amount column is retained if the statement also provided debit/credit
                // values, rather than silently discarding one of two independently supplied amounts.
                if (Number(directAmount) > 0m && (deposit > 0m || withdrawal > 0m))
                    descriptionParts.Add(HeaderFor(selectedMapping, DirectAmountKey) + " (مبلغ منبع برای تطبیق): " + directAmount);

                CaptureAlternativeSourceValues(source,rowIndex,selectedMapping,multiSourceTargets,descriptionParts,warnings);
                string[] missingRequiredReviewFields=requiredTargets
                    .Where(target=>!HasRequiredReviewValue(source,rowIndex,selectedMapping,target,transaction))
                    .Select(TargetLabel).ToArray();
                if(missingRequiredReviewFields.Length>0)
                {
                    string requiredWarning="فیلدهای اجباری برای بازبینی خالی یا نامعتبرند: "+string.Join("، ",missingRequiredReviewFields);
                    warnings.Add(requiredWarning);
                    descriptionParts.Add(requiredWarning);
                }

                transaction.Description = JoinDescription(descriptionParts);
                transaction.ImportWarnings = string.Join("؛ ", warnings.Distinct(StringComparer.Ordinal));
                transaction.SourceKey = CreateSourceKey(transaction);
                transaction.SourcePayloadHash = Hash(Pack(new[]
                {
                    transaction.SourceRecordNumber, transaction.CustomerCode, transaction.CustomerName, transaction.Bank,
                    transaction.TransactionDate.HasValue ? transaction.TransactionDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "",
                    transaction.TransactionTime, transaction.OperationType, transaction.GroupName, transaction.SubgroupName,
                    transaction.DepositExact, transaction.WithdrawalExact, transaction.Direction, transaction.AmountExact,
                    transaction.SourceBalanceExact, transaction.Currency, transaction.Reference,
                    transaction.ExternalTransactionId, transaction.Description, transaction.ConfirmationState,
                    transaction.ImportWarnings
                }));

                var record = new BankTransactionImportRecord
                {
                    Transaction = transaction,
                    SourceKey = transaction.SourceKey,
                    PayloadHash = transaction.SourcePayloadHash,
                    Result = transaction.IsIncomplete ? "جدید · ناقص" : "جدید · کامل"
                };
                plan.Rows.Add(record);
                if (plan.Preview.Rows.Count < ImportPreviewRows.MaximumDisplayedRows)
                    plan.Preview.Rows.Add(
                        sourceRowNumber,
                        transaction.SourceRecordNumber,
                        transaction.DateLabel,
                        transaction.TimeLabel,
                        transaction.OperationType,
                        transaction.CustomerCode,
                        transaction.CustomerName,
                        transaction.GroupName,
                        transaction.SubgroupName,
                        transaction.Bank,
                        transaction.DirectionLabel,
                        transaction.DepositLabel,
                        transaction.WithdrawalLabel,
                        transaction.BalanceLabel,
                        transaction.Currency,
                        transaction.Reference,
                        transaction.Description,
                        transaction.ImportWarnings,
                        transaction.ConfirmationLabel,
                        transaction.CompletionLabel,
                        record.Result);
            }
            ReconcileDuplicateExternalIds(plan);
            return plan;
        }

        internal static void ReconcileDuplicateExternalIds(BankTransactionImportPlan plan)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            plan.DuplicateExternalIdRows = 0;
            plan.DuplicateExternalIdGroups = 0;
            var rowIndexes = new Dictionary<BankTransactionImportRecord, int>();
            for (int index = 0; index < plan.Rows.Count; index++)
            {
                BankTransactionImportRecord record = plan.Rows[index];
                rowIndexes[record] = index;
                record.IdentityReviewWarning = "";
                if (index < plan.Preview.Rows.Count)
                    plan.Preview.Rows[index]["هشدار واردسازی"] = record.Transaction?.ImportWarnings ?? "";
            }

            var duplicateIdentities = plan.Rows
                .Where(record => record.Transaction != null && !string.IsNullOrWhiteSpace(record.Transaction.ExternalTransactionId))
                .GroupBy(record => Pack(new[] { record.Transaction.Bank, record.Transaction.ExternalTransactionId }), StringComparer.Ordinal)
                .Where(group => group.Count() > 1);

            foreach (var group in duplicateIdentities)
            {
                plan.DuplicateExternalIdGroups++;
                plan.DuplicateExternalIdRows += group.Count();
                bool keepLegacyExternalKey = true;
                foreach (BankTransactionImportRecord record in group)
                {
                    // Keep the first row on the pre-existing bank+external-id key for backward
                    // compatibility; later same-id rows receive stable physical-row identities.
                    record.SourceKey = keepLegacyExternalKey
                        ? CreateSourceKey(record.Transaction)
                        : CreateRowSourceKey(record.Transaction);
                    record.Transaction.SourceKey = record.SourceKey;
                    record.IdentityReviewWarning = "شناسهٔ بیرونی در چند ردیف مبدأ تکرار شده است؛ ردیف‌ها جدا نگه داشته شده‌اند و بازبینی لازم است.";
                    int previewIndex = rowIndexes[record];
                    if (previewIndex < plan.Preview.Rows.Count)
                    {
                        string warnings = string.Join("؛ ", new[] { record.Transaction.ImportWarnings, record.IdentityReviewWarning }
                            .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.Ordinal));
                        plan.Preview.Rows[previewIndex]["هشدار واردسازی"] = warnings;
                    }
                    keepLegacyExternalKey = false;
                }
            }
        }

        internal static void RefreshPreview(BankTransactionImportPlan plan, int index)
        {
            if (plan == null || index < 0 || index >= plan.Rows.Count || index >= plan.Preview.Rows.Count) return;
            BankTransactionImportRecord record = plan.Rows[index];
            BankTransaction transaction = record.Transaction;
            DataRow preview = plan.Preview.Rows[index];
            preview["وضعیت تکمیل"] = transaction.CompletionLabel;
            preview["نتیجه"] = record.HasConflict ? "تعارض شناسه مبدأ" : record.AlreadyImported ? "تکراری · بدون تغییر" :
                transaction.IsIncomplete ? "ثبت جدید · ناقص" : "ثبت جدید · کامل";
        }

        private static string TargetLabel(string key)
        {
            switch (key)
            {
                case ConfirmationStateKey: return "وضعیت تأیید";
                case SourceRowKey: return "ردیف تراکنش در فایل";
                case BankKey: return "بانک";
                case CurrencyKey: return "واحد پول";
                case DateKey: return "تاریخ";
                case TimeKey: return "ساعت";
                case OperationKey: return "عملیات";
                case AccountCodeKey: return "کد طرف حساب";
                case AccountNameKey: return "نام طرف حساب";
                case GroupKey: return "گروه";
                case SubgroupKey: return "زیرگروه";
                case DepositKey: return "واریز";
                case WithdrawalKey: return "برداشت";
                case BalanceKey: return "ماندهٔ مبدأ صورت‌حساب";
                case DirectAmountKey: return "مبلغ تراکنش";
                case DirectDirectionKey: return "جهت تراکنش";
                case ReferenceKey: return "شماره مرجع";
                case ExternalIdKey: return "شناسه تراکنش";
                case DescriptionKey: return "توضیحات";
                default: return key;
            }
        }

        private static ColumnDefinition Match(string header)
        {
            if (string.IsNullOrWhiteSpace(header)) return null;
            string normalized = WeighbridgeColumnCatalog.NormalizeHeader(header);
            foreach (ColumnDefinition definition in Definitions)
            {
                if (string.Equals(normalized, WeighbridgeColumnCatalog.NormalizeHeader(definition.Key), StringComparison.Ordinal))
                    return definition;
                if (definition.Aliases.Any(alias => string.Equals(normalized,
                    WeighbridgeColumnCatalog.NormalizeHeader(alias), StringComparison.Ordinal))) return definition;
            }
            return null;
        }

        private static bool IsBankStatementLayout(DataTable source)
        {
            var targets = new HashSet<string>(source.Columns.Cast<DataColumn>()
                .Select(column => Match(column.ColumnName)?.Key)
                .Where(key => !string.IsNullOrWhiteSpace(key)), StringComparer.Ordinal);
            return targets.Contains(ConfirmationStateKey) && targets.Contains(SourceRowKey) &&
                targets.Contains(BankKey) && targets.Contains(OperationKey) &&
                targets.Contains(DepositKey) && targets.Contains(WithdrawalKey) && targets.Contains(BalanceKey);
        }

        private static bool HasBankStatementTransactionEvidence(DataRow row, SourceColumnMapping mapping)
        {
            string[] evidenceTargets =
            {
                DateKey, TimeKey, OperationKey, AccountCodeKey, AccountNameKey, GroupKey, SubgroupKey,
                DepositKey, WithdrawalKey, DirectAmountKey, DirectDirectionKey, ReferenceKey, ExternalIdKey, DescriptionKey
            };
            foreach (string target in evidenceTargets)
                if (!string.IsNullOrWhiteSpace(MappedValue(row, mapping, target))) return true;

            // These raw source inputs can identify a genuine but incomplete event. Deliberately do not
            // count template defaults or formula-only helper/status/code columns as transaction evidence.
            string[] sourceEvidenceHeaders =
            {
                "تاریخ ورودی", "ساعت ورودی", "اطلاعات منبع", "نوع تراکنش منبع", "کارمزد"
            };
            var normalizedEvidenceHeaders = new HashSet<string>(sourceEvidenceHeaders
                .Select(WeighbridgeColumnCatalog.NormalizeHeader), StringComparer.Ordinal);
            foreach (DataColumn column in row.Table.Columns)
            {
                if (normalizedEvidenceHeaders.Contains(WeighbridgeColumnCatalog.NormalizeHeader(column.ColumnName)) &&
                    !string.IsNullOrWhiteSpace(Text(row[column]))) return true;
            }
            return false;
        }

        private static string ExtractSmsKey(DataRow row)
        {
            DataColumn sourceInfo = row.Table.Columns.Cast<DataColumn>().FirstOrDefault(column =>
                WeighbridgeColumnCatalog.NormalizeHeader(column.ColumnName) ==
                WeighbridgeColumnCatalog.NormalizeHeader("اطلاعات منبع"));
            if (sourceInfo == null) return "";
            Match match = Regex.Match(Text(row[sourceInfo]),
                @"(?i)SMSKEY\s*[:=]\s*([A-Za-z0-9][A-Za-z0-9._-]*)");
            return match.Success ? match.Groups[1].Value.Trim() : "";
        }

        private static string HeaderFor(SourceColumnMapping mapping, string target)
        {
            string[] headers=mapping.SourcesForTarget(target).ToArray();
            return headers.Length==0?target:string.Join(" / ",headers);
        }

        private static string MappedValue(DataTable source, SourceColumnMapping mapping, string target, int rowIndex)
        {
            foreach(string sourceHeader in mapping.SourcesForTarget(target))
            {
                if(!source.Columns.Contains(sourceHeader))continue;
                string value=CatalogWorkbook.MappedText(source,rowIndex,sourceHeader,target);
                if(!string.IsNullOrWhiteSpace(value))return value;
            }
            return "";
        }

        private static string MappedValue(DataRow row, SourceColumnMapping mapping, string target)
        {
            foreach(string sourceHeader in mapping.SourcesForTarget(target))
            {
                if(!row.Table.Columns.Contains(sourceHeader))continue;
                string value=Text(row[sourceHeader]);
                if(!string.IsNullOrWhiteSpace(value))return value;
            }
            return "";
        }

        private static void CaptureAlternativeSourceValues(DataTable source,int rowIndex,SourceColumnMapping mapping,
            IEnumerable<ColumnDefinition> multiSourceTargets,IList<string> description,IList<string> warnings)
        {
            foreach(ColumnDefinition definition in multiSourceTargets)
            {
                var values=mapping.SourcesForTarget(definition.Key)
                    .Select(header=>new { Header=header, Value=CatalogWorkbook.MappedText(source,rowIndex,header,definition.Key) })
                    .Where(item=>!string.IsNullOrWhiteSpace(item.Value)).ToList();
                if(values.Count<2 || values.All(item=>string.Equals(item.Value,values[0].Value,StringComparison.Ordinal)))continue;
                string label=TargetLabel(definition.Key);
                warnings.Add("چند ستون مبدأ برای «"+label+"» مقدارهای متفاوت دارند؛ ستون «"+values[0].Header+
                    "» ملاک است و سایر مقدارهای متفاوت در شرح نگهداری شده‌اند.");
                foreach(var alternative in values.Skip(1).Where(item=>!string.Equals(item.Value,values[0].Value,StringComparison.Ordinal)))
                    description.Add("مقدار جایگزین · "+label+" · "+alternative.Header+": "+alternative.Value);
            }
        }

        private static bool HasRequiredReviewValue(DataTable source,int rowIndex,SourceColumnMapping mapping,
            string target,BankTransaction transaction)
        {
            string raw=MappedValue(source,mapping,target,rowIndex);
            if(target==CurrencyKey && (transaction.Currency=="تومان" || transaction.Currency=="ریال"))return true;
            if(target==ExternalIdKey && !string.IsNullOrWhiteSpace(transaction.ExternalTransactionId))return true;
            if(string.IsNullOrWhiteSpace(raw))return false;
            switch(target)
            {
                case DateKey: return transaction.TransactionDate.HasValue;
                case TimeKey: return !string.IsNullOrWhiteSpace(transaction.TransactionTime);
                case ConfirmationStateKey: return transaction.ConfirmationState=="pending" || transaction.ConfirmationState=="confirmed";
                case CurrencyKey: return transaction.Currency=="تومان" || transaction.Currency=="ریال";
                case DepositKey: return !string.IsNullOrWhiteSpace(transaction.DepositExact);
                case WithdrawalKey: return !string.IsNullOrWhiteSpace(transaction.WithdrawalExact);
                case BalanceKey: return !string.IsNullOrWhiteSpace(transaction.SourceBalanceExact);
                case DirectAmountKey: return !string.IsNullOrWhiteSpace(transaction.AmountExact);
                case DirectDirectionKey: return NormalizeDirection(raw).Length>0;
                case ExternalIdKey: return !string.IsNullOrWhiteSpace(transaction.ExternalTransactionId);
                default: return true;
            }
        }

        private static void ApplyMovement(BankTransaction transaction, string movementDirection, decimal amount,
            string exact, string explicitDirection, IList<string> description, IList<string> warnings, string rawDirection)
        {
            transaction.Amount = amount;
            transaction.AmountExact = exact;
            if (explicitDirection.Length > 0 && explicitDirection != movementDirection)
            {
                transaction.Direction = "";
                string header = string.IsNullOrWhiteSpace(rawDirection) ? "جهت" : rawDirection.Trim();
                description.Add("جهت منبع با ستون واریز/برداشت تعارض دارد: " + header);
                warnings.Add("جهت اعلام‌شده با ستون واریز/برداشت ناسازگار بود؛ جهت مقصد خالی ماند.");
                return;
            }
            transaction.Direction = movementDirection;
        }

        private static bool IsNumericSourceCell(DataTable source, int rowIndex,
            SourceColumnMapping mapping, string target)
        {
            string sourceColumn=mapping.SourcesForTarget(target).FirstOrDefault(header=>
                !string.IsNullOrWhiteSpace(Text(source.Rows[rowIndex][header])));
            return sourceColumn != null && CatalogWorkbook.TryGetRawValue(source, rowIndex, sourceColumn, out _);
        }

        private static string NormalizeNumber(string raw, bool allowNegative, string header, string numberFormat,
            bool sourceIsNumericCell, IList<string> description, IList<string> warnings)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            if (!TryParseSourceNumber(raw, numberFormat, sourceIsNumericCell, out decimal value) || (!allowNegative && value < 0m))
            {
                AddInvalidSourceValue(description, warnings, header, raw, "عدد");
                return "";
            }
            return Exact(value);
        }

        private static bool TryParseSourceNumber(string raw, string numberFormat, bool sourceIsNumericCell, out decimal value)
        {
            value = 0m;
            string text = NormalizeNumberText(raw);
            if (text.Length == 0) return false;

            // XLSX numeric cells have already been read as invariant, unformatted values. Do not
            // reinterpret their decimal point using the user's text-file locale selection.
            if (sourceIsNumericCell)
                return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

            bool hasPersianDecimal = text.IndexOf('٫') >= 0;
            bool hasPersianGroup = text.IndexOf('٬') >= 0;
            if (hasPersianDecimal || hasPersianGroup)
            {
                // Persian separators carry their own unambiguous meaning. Reject mixed ASCII
                // punctuation instead of guessing whether it is a second decimal/group style.
                if (text.IndexOfAny(new[] { '.', ',' }) >= 0) return false;
                char decimalSeparator = hasPersianDecimal ? '٫' : (numberFormat == NumberFormatEuropean ? ',' : '.');
                char groupSeparator = hasPersianGroup ? '٬' : (numberFormat == NumberFormatEuropean ? '.' : ',');
                return TryParseGroupedDecimal(text, decimalSeparator, groupSeparator, out value);
            }

            return numberFormat == NumberFormatEuropean
                ? TryParseGroupedDecimal(text, ',', '.', out value)
                : TryParseGroupedDecimal(text, '.', ',', out value);
        }

        private static string NormalizeNumberText(string raw)
        {
            string text = AsciiDigits((raw ?? "").Trim())
                .Replace('\u2212', '-')
                .Replace('\u00a0', ' ')
                .Replace('\u202f', ' ')
                .Replace('\u2009', ' ');
            return Regex.Replace(text, @"\s+", " ");
        }

        private static bool TryParseGroupedDecimal(string text, char decimalSeparator, char groupSeparator, out decimal value)
        {
            value = 0m;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string input = text.Trim();
            string sign = "";
            if (input[0] == '+' || input[0] == '-')
            {
                sign = input.Substring(0, 1);
                input = input.Substring(1);
            }
            if (input.Length == 0) return false;

            int decimalIndex = input.IndexOf(decimalSeparator);
            if (decimalIndex >= 0 && input.IndexOf(decimalSeparator, decimalIndex + 1) >= 0) return false;
            string integerPart = decimalIndex >= 0 ? input.Substring(0, decimalIndex) : input;
            string fractionalPart = decimalIndex >= 0 ? input.Substring(decimalIndex + 1) : "";
            if (decimalIndex >= 0 && (fractionalPart.Length == 0 || !IsAsciiDigits(fractionalPart))) return false;

            bool hasConfiguredGrouping = integerPart.IndexOf(groupSeparator) >= 0;
            bool hasSpaceGrouping = integerPart.IndexOf(' ') >= 0;
            if (hasConfiguredGrouping && hasSpaceGrouping) return false;

            string wholeDigits;
            if (hasConfiguredGrouping)
            {
                if (!IsGroupedNumber(integerPart, groupSeparator)) return false;
                wholeDigits = integerPart.Replace(groupSeparator.ToString(), "");
            }
            else if (hasSpaceGrouping)
            {
                if (!IsGroupedNumber(integerPart, ' ')) return false;
                wholeDigits = integerPart.Replace(" ", "");
            }
            else
            {
                if (integerPart.Length > 0 && !IsAsciiDigits(integerPart)) return false;
                wholeDigits = integerPart;
            }

            if (wholeDigits.Length == 0 && fractionalPart.Length == 0) return false;
            if (wholeDigits.Length == 0) wholeDigits = "0";
            string canonical = sign + wholeDigits + (decimalIndex >= 0 ? "." + fractionalPart : "");
            return decimal.TryParse(canonical, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out value);
        }

        private static bool IsGroupedNumber(string text, char separator)
        {
            string[] groups = (text ?? "").Split(separator);
            return groups.Length > 1 && groups[0].Length >= 1 && groups[0].Length <= 3 &&
                IsAsciiDigits(groups[0]) && groups.Skip(1).All(group => group.Length == 3 && IsAsciiDigits(group));
        }

        private static bool IsAsciiDigits(string text)
        {
            return !string.IsNullOrEmpty(text) && text.All(character => character >= '0' && character <= '9');
        }

        private static void AddInvalidSourceValue(IList<string> description, IList<string> warnings,
            string header, string raw, string kind)
        {
            string title = string.IsNullOrWhiteSpace(header) ? "ستون مبدأ" : header.Trim();
            description.Add(title + " (مقدار نامعتبر): " + (raw ?? "").Trim());
            warnings.Add("مقدار «" + title + "» برای " + kind + " معتبر نبود؛ این مقدار نامعتبر نادیده گرفته شد و فیلد مقصد خالی نگه داشته شد.");
        }

        private static bool TryParseDate(string raw, out DateTime date)
        {
            date = default(DateTime);
            string value = AsciiDigits(raw.Trim()).Replace('\\', '/').Replace('-', '/').Replace('.', '/');
            string[] parts = value.Split(new[] { '/' }, StringSplitOptions.None).Select(part => part.Trim()).ToArray();
            if (parts.Length != 3 || parts.Any(part => part.Length == 0) ||
                !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int first) ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int second) ||
                !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int third))
                return TryParseDateSerial(raw, out date);
            int year, month, day;
            if (parts[0].Length == 4) { year = first; month = second; day = third; }
            else if (parts[2].Length == 4)
            {
                year = third;
                if (first > 12 && second <= 12) { day = first; month = second; }
                else if (second > 12 && first <= 12) { month = first; day = second; }
                else { day = first; month = second; }
            }
            else return TryParseDateSerial(raw, out date);
            try
            {
                if (year >= 1300 && year <= 1600)
                    date = new PersianCalendar().ToDateTime(year, month, day, 0, 0, 0, 0);
                else if (year >= 1900 && year <= 2200)
                    date = new DateTime(year, month, day);
                else return false;
                return true;
            }
            catch (ArgumentOutOfRangeException) { return false; }
        }

        private static bool TryParseTime(string raw, out string time)
        {
            time = "";
            string rawValue = AsciiDigits(raw.Trim()).Replace('٫', '.');
            if (decimal.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal serial) &&
                serial >= 0m && serial < 1m && rawValue.IndexOf(':') < 0)
            {
                time = FormatTime(TimeSpan.FromDays((double)serial));
                return true;
            }
            string value = rawValue.Replace('.', ':');
            string[] formats = { @"h\:m", @"hh\:mm", @"h\:mm", @"hh\:m", @"h\:m\:s", @"hh\:mm\:ss", @"h\:mm\:ss", @"hh\:m\:ss" };
            if (TimeSpan.TryParseExact(value, formats, CultureInfo.InvariantCulture, out TimeSpan parsed) &&
                parsed >= TimeSpan.Zero && parsed < TimeSpan.FromDays(1))
            {
                time = FormatTime(parsed);
                return true;
            }
            return false;
        }

        private static string FormatTime(TimeSpan parsed)
        {
            return parsed.Seconds == 0
                ? parsed.ToString(@"hh\:mm", CultureInfo.InvariantCulture)
                : parsed.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
        }

        private static string NormalizeCurrency(string raw)
        {
            string value = NormalizeValue(raw);
            if (new[] { "تومان", "toman", "tomans", "irt", "تومانایران", "ایرانیتومان" }.Contains(value)) return "تومان";
            if (new[] { "ریال", "rial", "rials", "irr", "ریالایران", "ایرانریال" }.Contains(value)) return "ریال";
            return "";
        }

        private static string NormalizeConfirmation(string raw)
        {
            string value = NormalizeValue(raw);
            if (new[] { "confirmed", "تاییدشده", "تایید", "وصولشده", "تاییدشد" }.Contains(value)) return "confirmed";
            if (new[] { "pending", "درانتظار", "درانتظارتایید", "معلق", "تاییدنشده", "جدیدبانکی", "نیازمندبررسی", "مغایرتبانکی" }.Contains(value) ||
                value.StartsWith("تاییدنشد", StringComparison.Ordinal)) return "pending";
            return "";
        }

        private static string NormalizeDirection(string raw)
        {
            string value = NormalizeValue(raw);
            if (new[] { "credit", "deposit", "in", "inbound", "واریز", "دریافت", "ورودی" }.Contains(value)) return "credit";
            if (new[] { "debit", "withdrawal", "out", "outbound", "برداشت", "پرداخت", "خروجی" }.Contains(value)) return "debit";
            return "";
        }

        private static string NormalizeValue(string value)
        {
            string normalized = (value ?? "").Trim().Replace('ي', 'ی').Replace('ك', 'ک')
                .Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا').Replace('ئ', 'ی').Replace('\u200c', ' ').ToLowerInvariant();
            return Regex.Replace(normalized, @"[\s_\-–—/\\:()（）\[\]،,٫.]+", "");
        }

        private static bool TryParseDateSerial(string raw, out DateTime date)
        {
            date = default(DateTime);
            if (!double.TryParse(AsciiDigits(raw.Trim()), NumberStyles.Float, CultureInfo.InvariantCulture, out double serial) || serial < 1d || serial >= 2958466d) return false;
            try { date = DateTime.FromOADate(serial).Date; return true; }
            catch (ArgumentException) { return false; }
        }

        private static string CreateSourceKey(BankTransaction transaction)
        {
            if (!string.IsNullOrWhiteSpace(transaction.ExternalTransactionId))
                return Hash(Pack(new[] { "external", transaction.Bank, transaction.ExternalTransactionId }));
            return CreateRowSourceKey(transaction);
        }

        private static string CreateRowSourceKey(BankTransaction transaction)
        {
            return Hash(Pack(new[] { "row", transaction.SourceFileName, transaction.SourceSheet,
                transaction.SourceRowNumber.ToString(CultureInfo.InvariantCulture) }));
        }

        private static void SetAmount(BankTransaction transaction, string direction, decimal amount, string exact)
        {
            transaction.Direction = direction;
            transaction.Amount = amount;
            transaction.AmountExact = exact;
        }

        private static decimal Number(string value)
        {
            return decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number) ? number : 0m;
        }

        private static string JoinDescription(IEnumerable<string> values)
        {
            string[] parts = values.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).Distinct(StringComparer.Ordinal).ToArray();
            string result = string.Join(" | ", parts);
            if (result.Length > 20000)
                throw new FormatException("شرح و ستون‌های مبدأ بیش از ۲۰۰۰۰ نویسه است؛ برای جلوگیری از حذف بی‌صدا، ردیف وارد نشد.");
            return result;
        }

        private static string Text(object value)
        {
            return value == null || value == DBNull.Value ? "" : Convert.ToString(value, CultureInfo.InvariantCulture).Trim();
        }

        private static string Exact(decimal value) => value.ToString("0.############################", CultureInfo.InvariantCulture);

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

        private static string Hash(string value)
        {
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value ?? ""))).Replace("-", "");
        }
    }
}

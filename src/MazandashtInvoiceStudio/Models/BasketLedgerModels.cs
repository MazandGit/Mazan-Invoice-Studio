using System;
using System.Collections.Generic;
using System.Globalization;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio.Models
{
    /// <summary>One exact source-traceable event in the independent basket/vendor ledger.</summary>
    public sealed class BasketLedgerEntry
    {
        private string extraFieldsJson = "[]";
        private Dictionary<string, string> parsedExtraFields;

        public string TransactionId { get; set; } = "";
        public string EventDateFA { get; set; } = "";
        public string EventTime { get; set; } = "";
        public string OperationType { get; set; } = "";
        public string AccountCode { get; set; } = "";
        public string AccountNameSnapshot { get; set; } = "";
        public int? BasketId { get; set; }
        public string BasketNameSnapshot { get; set; } = "";
        public string QuantityExact { get; set; } = "";
        public string QuantityUnit { get; set; } = "";
        public string AmountExact { get; set; } = "";
        public string UnitPriceExact { get; set; } = "";
        public string DepositExact { get; set; } = "";
        public string PurchaseExact { get; set; } = "";
        public string SourceBalanceExact { get; set; } = "";
        public string Currency { get; set; } = "";
        public string Reference { get; set; } = "";
        public string Description { get; set; } = "";
        public string ExtraFieldsJson
        {
            get => extraFieldsJson;
            set { extraFieldsJson = value ?? "[]"; parsedExtraFields = null; }
        }
        public IDictionary<string, string> ExtraFieldValues
        {
            get
            {
                if (parsedExtraFields != null) return parsedExtraFields;
                try { parsedExtraFields = BasketTransactionImportWizard.DeserializeValues(extraFieldsJson); }
                catch { parsedExtraFields = new Dictionary<string, string>(StringComparer.Ordinal); }
                return parsedExtraFields;
            }
        }
        public string RawSourceJson { get; set; } = "[]";
        public string ImportWarnings { get; set; } = "";
        public string SourceFileName { get; set; } = "";
        public string SourceSheet { get; set; } = "";
        public int SourceRowNumber { get; set; }
        public string SourceRecordNumber { get; set; } = "";
        public string ExternalTransactionId { get; set; } = "";
        public string SourceKey { get; set; } = "";
        public string PayloadHash { get; set; } = "";
        public string CreatedAt { get; set; } = "";
        public string UpdatedAt { get; set; } = "";

        public bool IsImported => !string.IsNullOrWhiteSpace(SourceFileName);
        public string SourceLocation => (IsImported ? SourceFileName : "ثبت دستی") +
            (string.IsNullOrWhiteSpace(SourceSheet) ? "" : " / " + SourceSheet) +
            (SourceRowNumber > 0 ? " / ردیف " + PersianText.Digits(SourceRowNumber.ToString(CultureInfo.InvariantCulture)) : "");
        public string DateLabel => string.IsNullOrWhiteSpace(EventDateFA) ? "" : PersianText.Digits(EventDateFA);
        public string QuantityLabel => PersianText.Digits(QuantityExact ?? "") +
            (string.IsNullOrWhiteSpace(QuantityUnit) ? "" : " " + QuantityUnit);
        public string BasketCountLabel => QuantityUnit == "سبد" ? PersianText.Digits(QuantityExact ?? "") : "";
        public string AmountLabel => PersianText.Digits(AmountExact ?? "");
        public string UnitPriceLabel => PersianText.Digits(UnitPriceExact ?? "");
        public string ExtraFieldsLabel
        {
            get
            {
                try { return BasketTransactionImportWizard.FormatExtraFields(ExtraFieldValues); }
                catch { return ""; }
            }
        }
        public string DepositLabel => PersianText.Digits(DepositExact ?? "");
        public string PurchaseLabel => PersianText.Digits(PurchaseExact ?? "");
        public string BalanceLabel => PersianText.Digits(SourceBalanceExact ?? "");
        public string CompletionLabel => BasketTransactionImportWizard.MissingFields(this).Length == 0 ? "کامل" :
            "ناقص · " + string.Join("، ", BasketTransactionImportWizard.MissingFields(this));
        public bool IsCountMovement => BasketTransactionImportWizard.IsCountMovement(this);
        public string MovementLabel => !IsCountMovement ? "بدون شمارش" :
            (OperationType == BasketTransactionImportWizard.ReturnOperation ? "−" : "+") + QuantityLabel;
    }

    public sealed class BasketTransactionImportRecord
    {
        public BasketLedgerEntry Entry { get; set; }
        public string SourceKey { get; set; } = "";
        public string PayloadHash { get; set; } = "";
        public string Result { get; set; } = "";
        public bool AlreadyImported { get; set; }
        public bool HasConflict { get; set; }
        public bool IsIncomplete { get; set; }
    }

    public sealed class BasketTransactionImportPlan
    {
        public string SourceFileName { get; set; } = "";
        public string SourceSheet { get; set; } = "";
        public int HeaderRowNumber { get; set; }
        public System.Collections.Generic.List<BasketTransactionImportRecord> Rows { get; } =
            new System.Collections.Generic.List<BasketTransactionImportRecord>();
        public System.Data.DataTable Preview { get; } = CreatePreviewTable();
        public bool HasErrors { get; set; }
        public string AnalysisHash { get; set; } = "";
        public int NewRows => Rows.FindAll(row => !row.AlreadyImported && !row.HasConflict).Count;
        public int IncompleteRows => Rows.FindAll(row => !row.AlreadyImported && !row.HasConflict && row.IsIncomplete).Count;
        public int DuplicateRows => Rows.FindAll(row => row.AlreadyImported).Count;
        public int ConflictingRows => Rows.FindAll(row => row.HasConflict).Count;

        private static System.Data.DataTable CreatePreviewTable()
        {
            var table = new System.Data.DataTable("BasketTransactionImportPreview")
            {
                Locale = CultureInfo.InvariantCulture
            };
            foreach (string column in new[]
            {
                "ردیف فایل", "ردیف منبع", "تاریخ", "ساعت", "نوع رویداد مبدأ", "کد طرف حساب", "نام طرف حساب",
                "نوع سبد", "مقدار دقیق", "واحد مقدار", "مبلغ دقیق · ثبت خنثی", "فی دقیق", "واریز / سپرده دقیق",
                "خرید دقیق", "مانده مبدأ · فقط تطبیق", "واحد مبالغ", "مرجع", "توضیحات", "فیلدهای اضافی مبدأ",
                "مقادیر خام ردیف مبدأ", "هشدار واردسازی", "وضعیت تکمیل", "نتیجه"
            }) table.Columns.Add(column);
            return table;
        }
    }

    public sealed class BasketTransactionImportResult
    {
        public int InsertedRows { get; set; }
        public int IncompleteRows { get; set; }
        public int AlreadyImportedRows { get; set; }
        public int ConflictingRows { get; set; }
        public string SourceSummary { get; set; } = "";
        public string BackupPath { get; set; } = "";
    }
}

using System;
using System.Globalization;
using System.ComponentModel;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Models
{
    /// <summary>
    /// A bank-statement transaction, independent from invoice-owned Payments.
    /// </summary>
    public sealed class BankTransaction : INotifyPropertyChanged
    {
        private bool isEditing;
        public event PropertyChangedEventHandler PropertyChanged;

        public string TransactionId { get; set; } = "";
        public string CustomerCode { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public DateTime? TransactionDate { get; set; } = DateTime.Today;
        public string TransactionTime { get; set; } = "";
        public string OperationType { get; set; } = "";
        public string GroupName { get; set; } = "";
        public string SubgroupName { get; set; } = "";
        public string Direction { get; set; } = "";
        public decimal Amount { get; set; }
        public string AmountExact { get; set; } = "";
        public string DepositExact { get; set; } = "";
        public string WithdrawalExact { get; set; } = "";
        public string SourceBalanceExact { get; set; } = "";
        public string Currency { get; set; } = "";
        public string Bank { get; set; } = "";
        public string Reference { get; set; } = "";
        public string Description { get; set; } = "";
        public string ConfirmationState { get; set; } = "";
        public string SourceFileName { get; set; } = "";
        public string SourceSheet { get; set; } = "";
        public int SourceRowNumber { get; set; }
        public string ExternalTransactionId { get; set; } = "";
        public string SourceRecordNumber { get; set; } = "";
        public string SourceKey { get; set; } = "";
        public string SourcePayloadHash { get; set; } = "";
        public string ImportWarnings { get; set; } = "";
        public string UpdatedAt { get; set; } = "";
        public bool IsPartyRegistered { get; set; }
        public bool HasReceiptEvidence { get; set; }
        public string ReceiptEvidenceLabel => HasReceiptEvidence ? "مشاهده / تغییر رسید" : "افزودن تصویر رسید";
        public decimal AllocatedAmount { get; set; }
        public decimal AllocatedToCurrentInvoiceAmount { get; set; }
        public bool HasAllocationHistory { get; set; }
        public bool HasActiveAllocation => AllocatedAmount > 0m;
        public bool CanEdit => !HasActiveAllocation;
        public bool CanEditIdentity => !HasAllocationHistory;
        public bool IsEditing
        {
            get => isEditing;
            set
            {
                if (isEditing == value) return;
                isEditing = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEditing)));
            }
        }
        public string DirectionChoice
        {
            get => Direction == "debit" ? "پرداخت / برداشت" : Direction == "credit" ? "دریافت / واریز" : "";
            set => Direction = value == "پرداخت / برداشت" ? "debit" : value == "دریافت / واریز" ? "credit" : "";
        }
        public string ConfirmationChoice
        {
            get => ConfirmationState == "confirmed" ? "تأییدشده" : ConfirmationState == "pending" ? "در انتظار تأیید" : "";
            set => ConfirmationState = value == "تأییدشده" ? "confirmed" : value == "در انتظار تأیید" ? "pending" : "";
        }
        public bool IsImported => !string.IsNullOrWhiteSpace(SourceFileName);
        public string SourceLocation => (string.IsNullOrWhiteSpace(SourceFileName) ? "دفتر دستی" : SourceFileName) +
            (string.IsNullOrWhiteSpace(SourceSheet) ? "" : " / " + SourceSheet) +
            (SourceRowNumber > 0 ? " / ردیف " + PersianText.Digits(SourceRowNumber.ToString(CultureInfo.InvariantCulture)) : "");
        // AmountExact is populated on new writes; Amount remains the compatibility source for older/manual rows.
        public bool HasAmount => Amount > 0m;
        public decimal AvailableAmount => HasAmount ? Math.Max(0m, Amount - AllocatedAmount) : 0m;
        public bool HasCurrentInvoiceAllocation => AllocatedToCurrentInvoiceAmount > 0m;
        public bool IsConfirmed => ConfirmationState == "confirmed";
        public bool CanAllocate => !IsIncomplete && IsPartyRegistered && HasAmount &&
            (Direction == "credit" || Direction == "debit") &&
            (Currency == "تومان" || Currency == "ریال");
        public bool IsIncomplete => MissingFields.Length > 0;
        public string[] MissingFields
        {
            get
            {
                var missing = new System.Collections.Generic.List<string>();
                if (!TransactionDate.HasValue) missing.Add("تاریخ");
                if (IsImported && !IsValidTime(TransactionTime)) missing.Add("ساعت");
                if (IsImported && string.IsNullOrWhiteSpace(OperationType)) missing.Add("عملیات");
                if (string.IsNullOrWhiteSpace(CustomerCode)) missing.Add("کد طرف حساب");
                else if (!IsPartyRegistered) missing.Add("تطبیق حساب");
                if (string.IsNullOrWhiteSpace(CustomerName)) missing.Add("نام طرف حساب");
                if (Direction != "credit" && Direction != "debit") missing.Add("جهت واریز/برداشت");
                if (!HasAmount) missing.Add("مبلغ واریز/برداشت");
                if (Currency != "تومان" && Currency != "ریال") missing.Add("واحد پول");
                if (ConfirmationState != "pending" && ConfirmationState != "confirmed") missing.Add("وضعیت تأیید");
                if (IsImported && !string.IsNullOrWhiteSpace(ImportWarnings)) missing.Add("بازبینی داده‌های مبدأ");
                if (IsImported)
                {
                    if (string.IsNullOrWhiteSpace(Bank)) missing.Add("بانک");
                    if (string.IsNullOrWhiteSpace(GroupName)) missing.Add("گروه");
                    if (string.IsNullOrWhiteSpace(SubgroupName)) missing.Add("زیرگروه");
                    if (string.IsNullOrWhiteSpace(SourceBalanceExact)) missing.Add("مانده حساب");
                }
                return missing.ToArray();
            }
        }
        public string CompletionLabel => IsIncomplete ? "ناقص · " + string.Join("، ", MissingFields) : "کامل";
        public string DirectionLabel => Direction == "debit" ? "پرداخت / برداشت" : Direction == "credit" ? "دریافت / واریز" : "نامشخص";
        public string ConfirmationLabel => IsConfirmed ? "تأییدشده" : ConfirmationState == "pending" ? "در انتظار تأیید" : "نامشخص";
        public string DateLabel => TransactionDate.HasValue ? PersianText.Digits(JalaliDate.Format(TransactionDate.Value)) : "";
        public string TimeLabel => PersianText.Digits(TransactionTime ?? "");
        public string AmountLabel => HasAmount ? PersianText.Digits(Amount.ToString("#,0.############################", CultureInfo.InvariantCulture)) : "";
        public string DepositLabel => FormatExact(DepositExact);
        public string WithdrawalLabel => FormatExact(WithdrawalExact);
        public string BalanceLabel => FormatExact(SourceBalanceExact);
        public string AllocatedAmountLabel => PersianText.Digits(AllocatedAmount.ToString("#,0.############################", CultureInfo.InvariantCulture));
        public string AvailableAmountLabel => PersianText.Digits(AvailableAmount.ToString("#,0.############################", CultureInfo.InvariantCulture));
        public string CurrentInvoiceAmountLabel => PersianText.Digits(AllocatedToCurrentInvoiceAmount.ToString("#,0.############################", CultureInfo.InvariantCulture));

        private static bool IsValidTime(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string normalized = value.Trim();
            return TimeSpan.TryParseExact(normalized,
                new[] { @"h\:m", @"hh\:mm", @"h\:mm", @"hh\:m", @"h\:m\:s", @"hh\:mm\:ss", @"h\:mm\:ss", @"hh\:m\:ss" },
                CultureInfo.InvariantCulture, out TimeSpan parsed) && parsed >= TimeSpan.Zero && parsed < TimeSpan.FromDays(1);
        }

        private static string FormatExact(string exact)
        {
            if (string.IsNullOrWhiteSpace(exact)) return "";
            decimal value;
            if (!decimal.TryParse(exact, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return "";
            string formatted = value.ToString("#,0.############################", CultureInfo.InvariantCulture).Replace('.', '٫');
            return PersianText.Digits(formatted);
        }
    }

    /// <summary>
    /// A separately audited, invoice-scoped allocation from a bank-ledger transaction.
    /// Unlinked rows remain as history but never contribute to an invoice balance.
    /// </summary>
    public sealed class BankTransactionAllocation
    {
        public long AllocationId { get; set; }
        public string TransactionId { get; set; } = "";
        public string InvoiceUid { get; set; } = "";
        public string InvoiceNumber { get; set; } = "";
        public string CustomerCode { get; set; } = "";
        public DateTime TransactionDate { get; set; }
        public string Direction { get; set; } = "credit";
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "تومان";
        public string Bank { get; set; } = "";
        public string Reference { get; set; } = "";
        public string Description { get; set; } = "";
        public string ConfirmationState { get; set; } = "pending";
        public bool IsLinked { get; set; } = true;
        public bool IsConfirmed => ConfirmationState == "confirmed";
        public string DateLabel => PersianText.Digits(JalaliDate.Format(TransactionDate));
        public string ConfirmationLabel => IsConfirmed ? "تأییدشده" : "در انتظار تأیید";
        public string AmountLabel => PersianText.Digits(Amount.ToString("#,0.############################", CultureInfo.InvariantCulture));
        public string DirectionLabel => Direction == "debit" ? "پرداخت / برداشت" : "دریافت / واریز";
        public decimal EffectiveAmount(bool calculateDecimals)
        {
            if (!IsLinked || !IsConfirmed) return 0m;
            return calculateDecimals ? Amount : decimal.Truncate(Amount);
        }
    }
}

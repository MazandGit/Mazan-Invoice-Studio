using System;
using System.Globalization;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Models
{
    /// <summary>
    /// A bank-statement transaction, independent from invoice-owned Payments.
    /// </summary>
    public sealed class BankTransaction
    {
        public string TransactionId { get; set; } = "";
        public string CustomerCode { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public DateTime TransactionDate { get; set; } = DateTime.Today;
        public string Direction { get; set; } = "credit";
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "تومان";
        public string Bank { get; set; } = "";
        public string Reference { get; set; } = "";
        public string Description { get; set; } = "";
        public string ConfirmationState { get; set; } = "pending";
        public string UpdatedAt { get; set; } = "";
        public bool HasReceiptEvidence { get; set; }
        public string ReceiptEvidenceLabel => HasReceiptEvidence ? "مشاهده / تغییر رسید" : "افزودن تصویر رسید";
        public decimal AllocatedAmount { get; set; }
        public decimal AllocatedToCurrentInvoiceAmount { get; set; }
        public decimal AvailableAmount => Math.Max(0m, Amount - AllocatedAmount);
        public bool HasCurrentInvoiceAllocation => AllocatedToCurrentInvoiceAmount > 0m;
        public bool IsConfirmed => ConfirmationState == "confirmed";
        public string DirectionLabel => Direction == "debit" ? "پرداخت / برداشت" : "دریافت / واریز";
        public string ConfirmationLabel => IsConfirmed ? "تأییدشده" : "در انتظار تأیید";
        public string DateLabel => PersianText.Digits(JalaliDate.Format(TransactionDate));
        public string AmountLabel => PersianText.Digits(Amount.ToString("#,0.############################", CultureInfo.InvariantCulture));
        public string AllocatedAmountLabel => PersianText.Digits(AllocatedAmount.ToString("#,0.############################", CultureInfo.InvariantCulture));
        public string AvailableAmountLabel => PersianText.Digits(AvailableAmount.ToString("#,0.############################", CultureInfo.InvariantCulture));
        public string CurrentInvoiceAmountLabel => PersianText.Digits(AllocatedToCurrentInvoiceAmount.ToString("#,0.############################", CultureInfo.InvariantCulture));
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

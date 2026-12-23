using System;
using System.Collections.Generic;
using System.Globalization;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Models
{
    /// <summary>A single-description, single-total purchase document kept separate from produce and basket invoices.</summary>
    public sealed class MiscellaneousPurchaseDocument
    {
        public string Uid { get; set; } = "";
        public string DocumentNumber { get; set; } = "";
        public DateTime IssueDate { get; set; } = DateTime.Today;
        public string Description { get; set; } = "";
        public decimal Total { get; set; }
        public string Currency { get; set; } = "تومان";
        public string CustomerCode { get; set; } = "";
        public string CustomerNameSnapshot { get; set; } = "";
        public string Notes { get; set; } = "";
        public string Status { get; set; } = "پیش‌نویس";
        public string UpdatedAt { get; set; } = "";
        public List<MiscellaneousPurchasePayment> Payments { get; } = new List<MiscellaneousPurchasePayment>();
        public List<MiscPurchaseBankAllocation> BankAllocations { get; } = new List<MiscPurchaseBankAllocation>();

        public bool IsIssued => Status == "صادرشده";
        public string StatusLabel => IsIssued ? "صادرشده" : "پیش‌نویس";
        public string DateLabel => PersianText.Digits(JalaliDate.Format(IssueDate));
        public string TotalLabel => Money(Total);
        public string PaidLabel => Money(Paid);
        public string BalanceLabel => Money(Balance);
        public decimal Paid
        {
            get
            {
                if (!IsIssued) return 0m;
                decimal value = 0m;
                foreach (MiscellaneousPurchasePayment payment in Payments)
                    if (payment.IsConfirmed) value += payment.Amount;
                foreach (MiscPurchaseBankAllocation allocation in BankAllocations)
                    if (allocation.IsLinked && allocation.IsConfirmed) value += allocation.Amount;
                return value;
            }
        }
        public decimal PendingAmount
        {
            get
            {
                decimal value = 0m;
                foreach (MiscellaneousPurchasePayment payment in Payments)
                    if (!payment.IsConfirmed) value += payment.Amount;
                foreach (MiscPurchaseBankAllocation allocation in BankAllocations)
                    if (allocation.IsLinked && !allocation.IsConfirmed) value += allocation.Amount;
                return value;
            }
        }
        public decimal Balance => Total - Paid;

        private static string Money(decimal value) => PersianText.Digits(value.ToString("#,0.############################", CultureInfo.InvariantCulture));
    }

    public sealed class MiscellaneousPurchasePayment
    {
        public long Id { get; set; }
        public string EvidenceKey { get; set; } = "";
        public bool HasReceiptEvidence { get; set; }
        public string ReceiptLabel => HasReceiptEvidence ? "رسید ثبت‌شده" : "بدون رسید";
        public string Method { get; set; } = "نقدی";
        public decimal Amount { get; set; }
        public DateTime? PaymentDate { get; set; } = DateTime.Today;
        public DateTime? DueDate { get; set; }
        public string Bank { get; set; } = "";
        public string TrackingCode { get; set; } = "";
        public string ChequeNumber { get; set; } = "";
        public string Notes { get; set; } = "";
        public string ConfirmationState { get; set; } = "confirmed";

        public bool IsConfirmed => ConfirmationState == "confirmed";
        public string AmountLabel => PersianText.Digits(Amount.ToString("#,0.############################", CultureInfo.InvariantCulture));
        public string PaymentDateLabel => PaymentDate.HasValue ? PersianText.Digits(JalaliDate.Format(PaymentDate.Value)) : "—";
        public string DueDateLabel => DueDate.HasValue ? PersianText.Digits(JalaliDate.Format(DueDate.Value)) : "—";
        public string ConfirmationLabel => IsConfirmed ? "تأییدشده" : ConfirmationState == "pending" ? "در انتظار" : "نامشخص";
    }

    public sealed class MiscPurchaseBankAllocation
    {
        public long AllocationId { get; set; }
        public string TransactionId { get; set; } = "";
        public string DocumentUid { get; set; } = "";
        public DateTime TransactionDate { get; set; }
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "تومان";
        public string Bank { get; set; } = "";
        public string Reference { get; set; } = "";
        public string Description { get; set; } = "";
        public string ConfirmationState { get; set; } = "pending";
        public bool IsLinked { get; set; } = true;
        public bool IsConfirmed => ConfirmationState == "confirmed";
        public string DateLabel => PersianText.Digits(JalaliDate.Format(TransactionDate));
        public string AmountLabel => PersianText.Digits(Amount.ToString("#,0.############################", CultureInfo.InvariantCulture));
        public string ConfirmationLabel => IsConfirmed ? "تأییدشده" : "در انتظار تأیید";
    }
}

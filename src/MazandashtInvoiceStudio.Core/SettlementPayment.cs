using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MazandashtInvoiceStudio.Core
{
    public class SettlementPayment : INotifyPropertyChanged
    {
        private string method = "نقدی", state = "confirmed";
        private decimal amount;
        private string bank,trackingCode,chequeNumber;
        private string evidenceKey = Guid.NewGuid().ToString("N");
        private bool hasReceiptEvidence;
        public string EvidenceKey { get => evidenceKey; set { evidenceKey = string.IsNullOrWhiteSpace(value) ? Guid.NewGuid().ToString("N") : value.Trim(); Changed(); } }
        public bool HasReceiptEvidence { get => hasReceiptEvidence; set { if (hasReceiptEvidence == value) return; hasReceiptEvidence = value; Changed(); Changed(nameof(ReceiptEvidenceLabel)); } }
        public string ReceiptEvidenceLabel => HasReceiptEvidence ? "مشاهده / تغییر رسید" : "افزودن تصویر رسید";
        private DateTime? paymentDate = DateTime.Today, dueDate;
        public string Method
        {
            get => method;
            set
            {
                bool wasCheque = IsCheque; string next=value??"";if(method!=next)ReviewLegacyChange();method=next;
                if (IsCheque && !wasCheque) { state = "pending"; paymentDate = null; }
                Changed(); Changed(nameof(IsCheque)); Changed(nameof(ConfirmationState)); Changed(nameof(IsConfirmed)); Changed(nameof(ConfirmationChoice)); Changed(nameof(PaymentDate)); Changed(nameof(StateLabel));
            }
        }
        public decimal Amount { get => amount; set { if(amount!=value)ReviewLegacyChange();amount = value; Changed(); } }
        public DateTime? PaymentDate { get => paymentDate; set { if(paymentDate!=value)ReviewLegacyChange();paymentDate = value; Changed(); } }
        public DateTime? DueDate { get => dueDate; set { if(dueDate!=value)ReviewLegacyChange();dueDate = value; Changed(); } }
        public string Bank { get => bank;set {if(bank!=value)ReviewLegacyChange();bank=value;Changed();} }
        public string TrackingCode { get => trackingCode;set {if(trackingCode!=value)ReviewLegacyChange();trackingCode=value;Changed();} }
        public string ChequeNumber { get => chequeNumber;set {if(chequeNumber!=value)ReviewLegacyChange();chequeNumber=value;Changed();} }
        public string Notes { get; set; }
        public bool IsCheque => Method.Contains("چک") || Method.IndexOf("cheque", StringComparison.OrdinalIgnoreCase) >= 0;
        public string ConfirmationState
        {
            get => state;
            set
            {
                if (value != "legacy" && value != "pending" && value != "confirmed") throw new ArgumentException("وضعیت تأیید پرداخت نامعتبر است.");
                state = value; Changed(); Changed(nameof(IsConfirmed)); Changed(nameof(ConfirmationChoice)); Changed(nameof(StateLabel));
            }
        }
        public bool IsConfirmed { get => state != "pending"; set => ConfirmationState = value ? "confirmed" : "pending"; }
        public bool? ConfirmationChoice { get => state=="legacy" ? (bool?)null : IsConfirmed;set => IsConfirmed=value==true; }
        public string StateLabel => state == "legacy" ? "ثبت قدیمی؛ نیازمند تطبیق" : IsConfirmed ? "پرداخت / وصول تأییدشده" : "در انتظار پرداخت / وصول";
        public decimal EffectiveAmount(bool calculateDecimals) => IsConfirmed ? (calculateDecimals ? Amount : decimal.Truncate(Amount)) : 0m;
        public void ValidateChequeNumber()
        {
            // Untouched historical rows remain readable; every newly edited cheque needs an identity.
            if (state == "legacy") return;
            if (IsCheque && string.IsNullOrWhiteSpace(ChequeNumber))
                throw new ArgumentException("برای هر ردیف چک، شمارهٔ آن را وارد کنید.");
        }
        public void Validate()
        {
            // Untouched historical zero/blank rows also keep their original treatment.
            if (state == "legacy") return;
            if (Amount <= 0m) throw new ArgumentException("مبلغ پرداخت باید مثبت باشد.");
            if (string.IsNullOrWhiteSpace(Method)) throw new ArgumentException("روش پرداخت را انتخاب کنید.");
            ValidateChequeNumber();
            if (IsCheque && !DueDate.HasValue)
                throw new ArgumentException("برای چک، تاریخ سررسید را وارد کنید.");
            if (IsConfirmed && !PaymentDate.HasValue) throw new ArgumentException("برای تأیید پرداخت یا وصول، تاریخ واقعی آن را وارد کنید.");
            if (IsConfirmed && PaymentDate.Value.Date > DateTime.Today) throw new ArgumentException("تاریخ پرداخت تأییدشده نمی‌تواند در آینده باشد؛ سررسید را جدا ثبت کنید.");
        }
        private void ReviewLegacyChange() { if(state=="legacy")ConfirmationState="pending"; }
        public event PropertyChangedEventHandler PropertyChanged;
        private void Changed([CallerMemberName] string property = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }
}

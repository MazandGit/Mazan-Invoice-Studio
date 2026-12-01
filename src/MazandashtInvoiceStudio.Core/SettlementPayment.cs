using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MazandashtInvoiceStudio.Core
{
    public class SettlementPayment : INotifyPropertyChanged
    {
        private string method = "نقدی", state = "confirmed";
        private decimal amount;
        private DateTime? paymentDate = DateTime.Today, dueDate;
        public string Method
        {
            get => method;
            set
            {
                bool wasCheque = IsCheque; method = value ?? "";
                if (IsCheque && !wasCheque) { state = "pending"; paymentDate = null; }
                Changed(); Changed(nameof(IsCheque)); Changed(nameof(ConfirmationState)); Changed(nameof(IsConfirmed)); Changed(nameof(PaymentDate)); Changed(nameof(StateLabel));
            }
        }
        public decimal Amount { get => amount; set { amount = value; Changed(); } }
        public DateTime? PaymentDate { get => paymentDate; set { paymentDate = value; Changed(); } }
        public DateTime? DueDate { get => dueDate; set { dueDate = value; Changed(); } }
        public string Bank { get; set; }
        public string TrackingCode { get; set; }
        public string ChequeNumber { get; set; }
        public string Notes { get; set; }
        public bool IsCheque => Method.Contains("چک") || Method.IndexOf("cheque", StringComparison.OrdinalIgnoreCase) >= 0;
        public string ConfirmationState
        {
            get => state;
            set
            {
                if (value != "legacy" && value != "pending" && value != "confirmed") throw new ArgumentException("وضعیت تأیید پرداخت نامعتبر است.");
                state = value; Changed(); Changed(nameof(IsConfirmed)); Changed(nameof(StateLabel));
            }
        }
        public bool IsConfirmed { get => state != "pending"; set => ConfirmationState = value ? "confirmed" : "pending"; }
        public string StateLabel => state == "legacy" ? "ثبت قدیمی؛ نیازمند تطبیق" : IsConfirmed ? "پرداخت / وصول تأییدشده" : "در انتظار پرداخت / وصول";
        public decimal EffectiveAmount(bool calculateDecimals) => IsConfirmed ? (calculateDecimals ? Amount : decimal.Truncate(Amount)) : 0m;
        public void Validate()
        {
            if (Amount <= 0m) throw new ArgumentException("مبلغ پرداخت باید مثبت باشد.");
            if (string.IsNullOrWhiteSpace(Method)) throw new ArgumentException("روش پرداخت را انتخاب کنید.");
            // Legacy rows retain their historical accounting treatment until explicitly reviewed.
            if (state == "legacy") return;
            if (IsCheque && (string.IsNullOrWhiteSpace(ChequeNumber) || !DueDate.HasValue))
                throw new ArgumentException("برای چک، شماره و تاریخ سررسید را وارد کنید.");
            if (IsConfirmed && !PaymentDate.HasValue) throw new ArgumentException("برای تأیید پرداخت یا وصول، تاریخ واقعی آن را وارد کنید.");
            if (IsConfirmed && PaymentDate.Value.Date > DateTime.Today) throw new ArgumentException("تاریخ پرداخت تأییدشده نمی‌تواند در آینده باشد؛ سررسید را جدا ثبت کنید.");
        }
        public event PropertyChangedEventHandler PropertyChanged;
        private void Changed([CallerMemberName] string property = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }
}

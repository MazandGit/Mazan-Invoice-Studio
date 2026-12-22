using System;
using System.Collections.Generic;
using System.Globalization;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Models
{
    public sealed class EmployeeWorkGroup
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int ForemanEmployeeId { get; set; }
        public string ForemanCode { get; set; } = "";
        public string ForemanName { get; set; } = "";
        public decimal MaleDayRate { get; set; }
        public decimal FemaleDayRate { get; set; }
        public decimal OvertimeHourlyRate { get; set; }
        public string Currency { get; set; } = "تومان";
        public bool IsActive { get; set; } = true;
        public string UpdatedAt { get; set; } = "";
        public string DisplayLabel => (Name ?? "") + " · " + (ForemanName ?? "سرپرست نامشخص") + (IsActive ? " · فعال" : " · غیرفعال");
        public string StatusLabel => IsActive ? "فعال" : "غیرفعال";
        public string MaleRateLabel => Money(MaleDayRate) + " " + Currency;
        public string FemaleRateLabel => Money(FemaleDayRate) + " " + Currency;
        public string OvertimeRateLabel => Money(OvertimeHourlyRate) + " / ساعت " + Currency;
        private static string Money(decimal value) => PersianText.Digits(value.ToString("#,0.############################", CultureInfo.InvariantCulture));
    }

    public sealed class EmployeeWorkEntry
    {
        public string EntryId { get; set; } = Guid.NewGuid().ToString("N");
        public int GroupId { get; set; }
        public int ForemanEmployeeId { get; set; }
        public string GroupNameSnapshot { get; set; } = "";
        public string ForemanCodeSnapshot { get; set; } = "";
        public string ForemanNameSnapshot { get; set; } = "";
        public DateTime WorkDate { get; set; } = DateTime.Today;
        public string PeriodKey { get; set; } = "";
        public decimal MalePersonDays { get; set; }
        public decimal FemalePersonDays { get; set; }
        public decimal OvertimeHours { get; set; }
        public decimal MaleDayRate { get; set; }
        public decimal FemaleDayRate { get; set; }
        public decimal OvertimeHourlyRate { get; set; }
        public decimal GrossAmount { get; set; }
        public decimal GuaranteeAmount { get; set; }
        public decimal PayCapAmount { get; set; }
        public string Currency { get; set; } = "تومان";
        public string Notes { get; set; } = "";
        public string UpdatedAt { get; set; } = "";
        public string DateLabel => PersianText.Digits(JalaliDate.Format(WorkDate));
        public string MaleDaysLabel => Number(MalePersonDays);
        public string FemaleDaysLabel => Number(FemalePersonDays);
        public string OvertimeLabel => Number(OvertimeHours);
        public string GrossAmountLabel => Money(GrossAmount);
        public string GuaranteeLabel => Money(GuaranteeAmount);
        public string PayCapLabel => Money(PayCapAmount);
        private static string Number(decimal value) => PersianText.Digits(value.ToString("0.##", CultureInfo.InvariantCulture));
        private static string Money(decimal value) => PersianText.Digits(value.ToString("#,0.############################", CultureInfo.InvariantCulture));
    }

    public sealed class EmployeeLedgerPayment
    {
        public long Id { get; set; }
        public string PaymentKey { get; set; } = Guid.NewGuid().ToString("N");
        public int ForemanEmployeeId { get; set; }
        public string EmployeeCode { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string PeriodKey { get; set; } = "";
        public DateTime PaymentDate { get; set; } = DateTime.Today;
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "تومان";
        public string Method { get; set; } = "نقدی";
        public string ConfirmationState { get; set; } = "confirmed";
        public string Notes { get; set; } = "";
        public string UpdatedAt { get; set; } = "";
        public bool IsConfirmed => ConfirmationState == "confirmed";
        public string StateLabel => IsConfirmed ? "قطعی" : "در انتظار";
        public string DateLabel => PersianText.Digits(JalaliDate.Format(PaymentDate));
        public string AmountLabel => PersianText.Digits(Amount.ToString("#,0.############################", CultureInfo.InvariantCulture));
    }

    public sealed class EmployeeWorkPeriodSummary
    {
        public string PeriodKey { get; set; } = "";
        public int EmployeeId { get; set; }
        public string EmployeeCode { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string Currency { get; set; } = "تومان";
        public decimal MalePersonDays { get; set; }
        public decimal FemalePersonDays { get; set; }
        public decimal OvertimeHours { get; set; }
        public decimal GrossAccrued { get; set; }
        public decimal GuaranteeHeld { get; set; }
        public decimal PaymentCap { get; set; }
        public decimal ConfirmedPayments { get; set; }
        public decimal PendingPayments { get; set; }
        public decimal Balance => GrossAccrued - ConfirmedPayments;
        public bool OverLimit => ConfirmedPayments > PaymentCap;
        public decimal OverLimitAmount => Math.Max(0m, ConfirmedPayments - PaymentCap);
        public int EntryCount { get; set; }
        public string PeriodLabel => PersianText.Digits(PeriodKey ?? "");
        public string GrossLabel => Money(GrossAccrued);
        public string GuaranteeLabel => Money(GuaranteeHeld);
        public string CapLabel => Money(PaymentCap);
        public string PaidLabel => Money(ConfirmedPayments);
        public string PendingLabel => Money(PendingPayments);
        public string BalanceLabel => Money(Balance);
        public string WarningLabel => OverLimit ? "هشدار · عبور از سقف به اندازهٔ " + Money(OverLimitAmount) : "در محدودهٔ سقف";
        private string Money(decimal value) => PersianText.Digits(value.ToString("#,0.############################", CultureInfo.InvariantCulture)) + " " + Currency;
    }
}

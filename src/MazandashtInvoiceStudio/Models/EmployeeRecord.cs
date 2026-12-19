using System;
using System.Globalization;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Models
{
    public sealed class EmployeeRecord
    {
        public int Id { get; set; }
        public string EmployeeCode { get; set; } = "";
        public string FirstName { get; set; } = "";
        public string LastName { get; set; } = "";
        public string Mobile { get; set; } = "";
        public string Position { get; set; } = "";
        public DateTime HireDate { get; set; }
        public decimal BaseSalary { get; set; }
        public bool IsActive { get; set; } = true;
        public string Notes { get; set; } = "";

        public string FullName => ((FirstName ?? "").Trim() + " " + (LastName ?? "").Trim()).Trim();
        public string HireDateLabel => PersianText.Digits(JalaliDate.Format(HireDate));
        public string BaseSalaryLabel => PersianText.Digits(BaseSalary.ToString("#,0.############################", CultureInfo.InvariantCulture));
        public string StatusLabel => IsActive ? "فعال" : "غیرفعال";
    }
}

using System.Collections.Generic;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class ContactDetailsFormatter
    {
        internal static string ForParty(Customer customer)
        {
            if (customer == null) return "";
            var details = new List<string>();
            if (!string.IsNullOrWhiteSpace(customer.Address)) details.Add("نشانی: " + customer.Address.Trim());
            if (!string.IsNullOrWhiteSpace(customer.Email)) details.Add("ایمیل: " + customer.Email.Trim());
            if (!string.IsNullOrWhiteSpace(customer.NationalId)) details.Add("کد ملی: " + customer.NationalId.Trim());
            if (!string.IsNullOrWhiteSpace(customer.Details)) details.Add(customer.Details.Trim());
            return string.Join("\n", details.Where(value => !string.IsNullOrWhiteSpace(value)));
        }
    }
}

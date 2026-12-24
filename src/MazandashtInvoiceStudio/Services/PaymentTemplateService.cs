using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    [DataContract]
    internal sealed class PaymentTemplateItem
    {
        [DataMember(Order = 1)] public string Method { get; set; }
        [DataMember(Order = 2)] public decimal Amount { get; set; }
        [DataMember(Order = 3)] public string Bank { get; set; }
        [DataMember(Order = 4)] public string Notes { get; set; }
        [DataMember(Order = 5)] public int? DueDaysFromInvoice { get; set; }
    }

    internal static class PaymentTemplateService
    {
        private static string SettingKey(string kind, string currency) =>
            "InvoicePaymentTemplate.v1." + Uri.EscapeDataString(kind ?? "purchase") + "." + Uri.EscapeDataString(currency ?? "تومان");

        internal static string StorageSettingKey(string kind, string currency) => SettingKey(kind, currency);

        internal static string AutoApplySettingKey(string kind, string currency) =>
            SettingKey(kind, currency) + ".AutoApply";

        internal static List<PaymentTemplateItem> Load(string kind, string currency)
        {
            string json = Database.GetSetting(SettingKey(kind, currency), "");
            if (string.IsNullOrWhiteSpace(json)) return new List<PaymentTemplateItem>();
            try
            {
                var serializer = new DataContractJsonSerializer(typeof(List<PaymentTemplateItem>));
                using (var input = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                    return ((List<PaymentTemplateItem>)serializer.ReadObject(input) ?? new List<PaymentTemplateItem>())
                        .Where(item => item != null && !string.IsNullOrWhiteSpace(item.Method) && item.Amount > 0m)
                        .ToList();
            }
            catch { return new List<PaymentTemplateItem>(); }
        }

        internal static void Save(IEnumerable<Payment> payments, DateTime invoiceDate, string kind, string currency)
        {
            UserSecurityService.Demand(AppPermission.ManagePayments);
            var items = (payments ?? Enumerable.Empty<Payment>())
                .Where(payment => payment != null)
                .Select(payment =>
                {
                    if (string.IsNullOrWhiteSpace(payment.Method) || payment.Amount <= 0m)
                        throw new ArgumentException("برای ساخت الگو، روش و مبلغ هر ردیف را کامل کنید.");
                    return new PaymentTemplateItem
                    {
                        Method = payment.Method.Trim(),
                        Amount = payment.Amount,
                        Bank = payment.Bank ?? "",
                        Notes = payment.Notes ?? "",
                        DueDaysFromInvoice = payment.DueDate.HasValue ? (int?)(payment.DueDate.Value.Date - invoiceDate.Date).Days : null
                    };
                }).ToList();
            if (items.Count == 0) throw new InvalidOperationException("برای ذخیرهٔ الگو، دست‌کم یک ردیف پرداخت لازم است.");
            var serializer = new DataContractJsonSerializer(typeof(List<PaymentTemplateItem>));
            using (var output = new MemoryStream())
            {
                serializer.WriteObject(output, items);
                Database.SetSetting(SettingKey(kind, currency), Encoding.UTF8.GetString(output.ToArray()));
            }
        }

        internal static List<Payment> CreatePayments(DateTime invoiceDate, string kind, string currency)
        {
            return Load(kind, currency).Select(item => new Payment
            {
                Method = item.Method,
                Amount = item.Amount,
                Bank = item.Bank,
                Notes = item.Notes,
                DueDate = item.DueDaysFromInvoice.HasValue ? invoiceDate.Date.AddDays(item.DueDaysFromInvoice.Value) : (DateTime?)null,
                TrackingCode = "",
                ChequeNumber = "",
                PaymentDate = null,
                ConfirmationState = "pending"
            }).ToList();
        }

        internal static bool HasTemplate(string kind, string currency) => Load(kind, currency).Count > 0;
    }
}

using System;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Sales-only rule for amounts treated as received: an explicit confirmed state and a real
    /// payment date no later than the as-of date are both required. Purchase invoices retain their
    /// historical SettlementPayment behavior so old purchase balances are not silently rewritten.
    /// </summary>
    internal static class SalesReceiptPolicy
    {
        internal static bool IsEligible(string confirmationState, DateTime? paymentDate, DateTime asOf)
        {
            return string.Equals(confirmationState, "confirmed", StringComparison.Ordinal) &&
                paymentDate.HasValue && paymentDate.Value.Date <= asOf.Date;
        }

        internal static bool IsEligible(Payment payment, DateTime asOf)
        {
            return payment != null && IsEligible(payment.ConfirmationState, payment.PaymentDate, asOf);
        }

        internal static decimal NormalizeAmount(decimal amount, bool calculateDecimals)
        {
            return calculateDecimals ? amount : decimal.Truncate(amount);
        }

        internal static decimal ConfirmedDatedAmount(Invoice invoice, DateTime? asOf = null)
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));
            if (invoice.Options == null || invoice.Options.KindUnconfirmed ||
                !string.Equals(invoice.Options.Kind, "sale", StringComparison.Ordinal)) return 0m;
            DateTime cutoff = (asOf ?? DateTime.Today).Date;
            bool calculateDecimals = invoice.Options == null || invoice.Options.CalculateDecimals;
            decimal total = 0m;
            if (invoice.Payments == null) return total;
            foreach (Payment payment in invoice.Payments)
                if (IsEligible(payment, cutoff))
                    total = checked(total + NormalizeAmount(payment.Amount, calculateDecimals));
            return total;
        }

        internal static decimal Balance(Invoice invoice, DateTime? asOf = null)
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));
            if (invoice.Options == null || invoice.Options.KindUnconfirmed ||
                !string.Equals(invoice.Options.Kind, "sale", StringComparison.Ordinal))
                return invoice.Balance;
            return checked(invoice.Total - ConfirmedDatedAmount(invoice, asOf));
        }
    }
}

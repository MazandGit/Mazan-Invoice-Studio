using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;
using System.Text;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Builds a cautious, invoice-backed comparison for the management printout.
    /// Monetary values are never added across currencies; independent bank-ledger
    /// entries are reported separately from invoice payments and allocations.
    /// </summary>
    internal static class CounterpartyPrintAnalysis
    {
        private sealed class SideTotals
        {
            internal int InvoiceCount;
            internal decimal Payable;
            internal decimal ConfirmedPayments;
            internal decimal Balance;
        }

        internal static string Build(Invoice current)
        {
            if (current == null) throw new ArgumentNullException(nameof(current));
            return Build(current, LoadRelatedInvoices(current));
        }

        internal static string Build(Invoice current, IEnumerable<Invoice> relatedInvoices)
        {
            if (current == null) throw new ArgumentNullException(nameof(current));

            List<Invoice> documents = (relatedInvoices ?? Enumerable.Empty<Invoice>()).Where(item => item != null).ToList();
            if (!documents.Any(item => string.Equals(item.Uid, current.Uid, StringComparison.Ordinal)))
                documents.Add(current);

            var purchase = new SideTotals();
            var sale = new SideTotals();
            int unknownKindCount = 0;
            int sameCurrencyCount = 0;
            int otherCurrencyCount = 0;
            int paymentRows = 0;
            int confirmedPaymentRows = 0;
            int pendingPaymentRows = 0;
            int legacyPaymentRows = 0;
            int allocationRows = 0;
            int activeAllocationRows = 0;
            decimal rawNetWeight = 0m;
            decimal billableWeight = 0m;
            decimal basketCount = 0m;

            string currency = string.IsNullOrWhiteSpace(current.Options.Currency) ? "واحد ثبت‌نشده" : current.Options.Currency;
            foreach (Invoice document in documents)
            {
                if (document == null || string.Equals(document.Status, "پیش‌نویس", StringComparison.Ordinal)) continue;

                rawNetWeight += document.RawNetWeight;
                billableWeight += document.NetWeight;
                basketCount += document.Lines.Sum(line => (decimal)line.BasketCount);
                paymentRows += document.Payments.Count;
                confirmedPaymentRows += document.Payments.Count(payment => payment.ConfirmationState == "confirmed");
                pendingPaymentRows += document.Payments.Count(payment => payment.ConfirmationState == "pending");
                legacyPaymentRows += document.Payments.Count(payment => payment.ConfirmationState == "legacy");
                allocationRows += document.BankTransactionAllocations.Count;
                activeAllocationRows += document.BankTransactionAllocations.Count(allocation => allocation.IsLinked);

                if (!string.Equals(document.Options.Currency, currency, StringComparison.Ordinal))
                {
                    otherCurrencyCount++;
                    continue;
                }

                sameCurrencyCount++;
                if (document.Options.KindUnconfirmed ||
                    (document.Options.Kind != "purchase" && document.Options.Kind != "sale"))
                {
                    unknownKindCount++;
                    continue;
                }

                decimal confirmedPayments = document.Payments
                    .Where(payment => payment.ConfirmationState == "confirmed")
                    .Sum(payment => payment.EffectiveAmount(document.Options.CalculateDecimals));
                decimal confirmedAllocations = document.BankTransactionAllocations
                    .Sum(allocation => allocation.EffectiveAmount(document.Options.CalculateDecimals));

                SideTotals side = document.Options.Kind == "purchase" ? purchase : sale;
                side.InvoiceCount++;
                side.Payable += document.Financial.Payable;
                side.ConfirmedPayments += confirmedPayments + confirmedAllocations;
                side.Balance += document.Financial.Balance;
            }

            int bankLedgerCount = 0;
            int sameCurrencyBankLedgerCount = 0;
            int confirmedBankLedgerCount = 0;
            int pendingBankLedgerCount = 0;
            decimal confirmedCredits = 0m;
            decimal confirmedDebits = 0m;
            string code = ResolveCustomerCode(current);
            List<MiscellaneousPurchaseDocument> miscellaneousPurchases = string.IsNullOrWhiteSpace(code)
                ? new List<MiscellaneousPurchaseDocument>()
                : MiscellaneousPurchaseService.LoadAll(false).Where(document =>
                    string.Equals(document.CustomerCode, code, StringComparison.Ordinal) &&
                    string.Equals(document.Currency, currency, StringComparison.Ordinal)).ToList();
            decimal miscellaneousTotal = miscellaneousPurchases.Sum(document => document.Total);
            decimal miscellaneousPaid = miscellaneousPurchases.Sum(document => document.Paid);
            decimal miscellaneousBalance = miscellaneousPurchases.Sum(document => document.Balance);
            decimal miscellaneousPending = miscellaneousPurchases.Sum(document => document.PendingAmount);
            if (!string.IsNullOrWhiteSpace(code))
                ReadBankLedger(code, currency, ref bankLedgerCount, ref sameCurrencyBankLedgerCount,
                    ref confirmedBankLedgerCount, ref pendingBankLedgerCount, ref confirmedCredits, ref confirmedDebits);

            var text = new StringBuilder();
            string party = string.IsNullOrWhiteSpace(current.CustomerName) ? "طرف‌حسابِ این فاکتور" : "طرف‌حساب «" + current.CustomerName.Trim() + "»";
            text.Append(party).Append(" در سوابقِ صادرشده ")
                .Append(Count(documents.Count)).Append(" فاکتور دارد؛ از این تعداد، ")
                .Append(Count(sameCurrencyCount)).Append(" فاکتور با واحد ").Append(currency)
                .Append(" و ").Append(Count(otherCurrencyCount)).Append(" فاکتور با واحد پول دیگر ثبت شده است.");

            text.Append(" در واحد ").Append(currency).Append("، ارزش قابل‌پرداخت خریدها ")
                .Append(Money(purchase.Payable, currency)).Append(" (محاسبه بر پایهٔ ")
                .Append(Count(purchase.InvoiceCount)).Append(" فاکتور) و ارزش قابل‌پرداخت فروش‌ها ")
                .Append(Money(sale.Payable, currency)).Append(" (بر پایهٔ ")
                .Append(Count(sale.InvoiceCount)).Append(" فاکتور) است؛ پرداخت/وصول تأییدشدهٔ ثبت‌شده به‌ترتیب ")
                .Append(Money(purchase.ConfirmedPayments, currency)).Append(" و ")
                .Append(Money(sale.ConfirmedPayments, currency)).Append(" است.");

            text.Append(" ماندهٔ محاسباتی خریدها: ").Append(Balance(purchase.Balance, "purchase", currency))
                .Append("؛ ماندهٔ محاسباتی فروش‌ها: ").Append(Balance(sale.Balance, "sale", currency)).Append('.');

            text.Append(" جداگانه، دفتر مستقل خرید متفرقه برای کد طرف‌حساب و واحد پول «").Append(currency).Append("» شامل ")
                .Append(Count(miscellaneousPurchases.Count)).Append(" سند صادرشده با جمع کل ").Append(Money(miscellaneousTotal, currency))
                .Append("، پرداخت/تخصیص تأییدشدهٔ ").Append(Money(miscellaneousPaid, currency))
                .Append(" و ").Append(Balance(miscellaneousBalance, "purchase", currency));
            if (miscellaneousPending > 0m)
                text.Append("؛ مبلغ در انتظار تأیید ").Append(Money(miscellaneousPending, currency));
            text.Append(" دارد؛ این ارقام از فاکتورهای خرید و جمع وزن/سبد جدا هستند و در مبالغ فاکتوری بالا ادغام نشده‌اند.");

            text.Append(" در کل پرونده، وزن خالص دقیق ").Append(InternalPrintLayout.Weight(rawNetWeight))
                .Append("، وزن قابل‌محاسبه ").Append(InternalPrintLayout.Weight(billableWeight))
                .Append(" و تعداد سبد ").Append(Count(basketCount)).Append(" است.");

            text.Append(" ریز اسناد تسویه شامل ").Append(Count(paymentRows)).Append(" ردیف پرداخت")
                .Append(" (تأییدشده: ").Append(Count(confirmedPaymentRows))
                .Append("، در انتظار: ").Append(Count(pendingPaymentRows))
                .Append("، قدیمی و نیازمند تطبیق: ").Append(Count(legacyPaymentRows))
                .Append(")، و ").Append(Count(allocationRows)).Append(" ردیف تخصیص بانکی")
                .Append(" (پیوند فعال: ").Append(Count(activeAllocationRows)).Append(") دارد.");

            if (bankLedgerCount > 0)
            {
                text.Append(" دفتر مستقل بانک برای این کد شامل ").Append(Count(bankLedgerCount))
                    .Append(" تراکنش است؛ ").Append(Count(sameCurrencyBankLedgerCount))
                    .Append(" ردیف با واحد ").Append(currency).Append(" دارد؛ در کل دفتر ")
                    .Append(Count(confirmedBankLedgerCount)).Append(" تأییدشده و ")
                    .Append(Count(pendingBankLedgerCount)).Append(" در انتظار تأیید است.")
                    .Append(" جمع دریافت‌های تأییدشدهٔ دفتر بانک ").Append(Money(confirmedCredits, currency))
                    .Append(" و جمع پرداخت/برداشت تأییدشده ").Append(Money(confirmedDebits, currency))
                    .Append(" است؛ این مبالغ مستقل از تخصیص‌های فاکتورند و دوباره به ماندهٔ فاکتور افزوده نشده‌اند.");
            }
            else
            {
                text.Append(" برای کد این طرف‌حساب، تراکنشی در دفتر مستقل بانک پیدا نشد.");
            }

            List<Invoice> priorComparable = documents.Where(document =>
                document != null && !string.Equals(document.Status, "پیش‌نویس", StringComparison.Ordinal) &&
                !string.Equals(document.Uid, current.Uid, StringComparison.Ordinal) &&
                !document.Options.KindUnconfirmed &&
                string.Equals(document.Options.Kind, current.Options.Kind, StringComparison.Ordinal) &&
                string.Equals(document.Options.Currency, currency, StringComparison.Ordinal)).ToList();
            if (priorComparable.Count > 0)
            {
                decimal averagePayable = priorComparable.Average(document => document.Financial.Payable);
                decimal averageWeight = priorComparable.Average(document => document.NetWeight);
                decimal averageBaskets = priorComparable.Average(document => document.Lines.Sum(line => (decimal)line.BasketCount));
                text.Append(" در مقایسه با میانگین ").Append(Count(priorComparable.Count))
                    .Append(" فاکتور پیشینِ هم‌نوع و هم‌واحد، مبلغ این فاکتور ")
                    .Append(Money(current.Financial.Payable, currency)).Append(" در برابر میانگین ")
                    .Append(Money(averagePayable, currency)).Append(" است (").Append(Difference(current.Financial.Payable - averagePayable, currency))
                    .Append(")؛ وزن قابل‌محاسبهٔ جاری ").Append(InternalPrintLayout.Weight(current.NetWeight))
                    .Append(" در برابر میانگین ").Append(InternalPrintLayout.Weight(averageWeight))
                    .Append(" و تعداد سبد جاری ").Append(Count(current.Lines.Sum(line => (decimal)line.BasketCount)))
                    .Append(" در برابر میانگین ").Append(InternalPrintLayout.Number(averageBaskets)).Append(" است.");
            }
            else
            {
                text.Append(" برای مقایسهٔ مبلغ و وزن، فاکتور پیشینِ صادرشده با همین نوع عملیات و همین واحد پول ثبت نشده است؛ بنابراین میانگین تاریخی ساخته نشده است.");
            }

            if (unknownKindCount > 0)
                text.Append(" ").Append(Count(unknownKindCount)).Append(" فاکتور با نوع خرید/فروش نامشخص از جمع ارزش خرید و فروش کنار گذاشته شده است.");
            if (string.IsNullOrWhiteSpace(code) && current.CustomerId <= 0)
                text.Append(" به‌دلیل نبود کد یا شناسهٔ پایدار طرف‌حساب، سوابق جداگانهٔ دیگران به این پرونده پیوند داده نشد.");

            return text.ToString();
        }

        private static List<Invoice> LoadRelatedInvoices(Invoice current)
        {
            var result = new List<Invoice>();
            string code = current.CustomerCode ?? "";
            string identity;
            if (current.CustomerId > 0)
                identity = "CustomerId=@customerId" + (string.IsNullOrWhiteSpace(code) ? "" : " OR CustomerCode=@code");
            else if (!string.IsNullOrWhiteSpace(code))
                identity = "CustomerCode=@code";
            else
                identity = "1=0";

            var uids = new List<string>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Uid FROM Invoices WHERE Status<>@draft AND (Uid=@uid OR " + identity + ") ORDER BY IssueDate,InvoiceNumber";
                command.Parameters.AddWithValue("@draft", "پیش‌نویس");
                command.Parameters.AddWithValue("@uid", current.Uid ?? "");
                command.Parameters.AddWithValue("@customerId", current.CustomerId);
                command.Parameters.AddWithValue("@code", code);
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) uids.Add(reader.GetString(0));
            }

            foreach (string uid in uids.Distinct(StringComparer.Ordinal))
            {
                if (string.Equals(uid, current.Uid, StringComparison.Ordinal))
                {
                    result.Add(current);
                    continue;
                }
                Invoice loaded = Database.LoadInvoiceByUid(uid);
                if (loaded != null && !string.Equals(loaded.Status, "پیش‌نویس", StringComparison.Ordinal)) result.Add(loaded);
            }
            return result;
        }

        private static string ResolveCustomerCode(Invoice current)
        {
            if (!string.IsNullOrWhiteSpace(current.CustomerCode)) return current.CustomerCode.Trim();
            if (current.CustomerId <= 0) return "";
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Code FROM Customers WHERE Id=@id";
                command.Parameters.AddWithValue("@id", current.CustomerId);
                return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture) ?? "";
            }
        }

        private static void ReadBankLedger(string code, string currency, ref int totalCount, ref int currencyCount,
            ref int confirmedCount, ref int pendingCount, ref decimal credits, ref decimal debits)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT AmountExact,Currency,Direction,ConfirmationState FROM BankTransactions WHERE CustomerCode=@code";
                command.Parameters.AddWithValue("@code", code);
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        totalCount++;
                        string rowCurrency = reader.IsDBNull(1) ? "" : reader.GetString(1);
                        string direction = reader.IsDBNull(2) ? "" : reader.GetString(2);
                        string state = reader.IsDBNull(3) ? "" : reader.GetString(3);
                        if (string.Equals(rowCurrency, currency, StringComparison.Ordinal)) currencyCount++;
                        if (state == "pending") pendingCount++;
                        if (state != "confirmed") continue;
                        confirmedCount++;
                        if (!string.Equals(rowCurrency, currency, StringComparison.Ordinal)) continue;
                        string exact = reader.IsDBNull(0) ? "" : reader.GetString(0);
                        if (!decimal.TryParse(exact, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal amount)) continue;
                        if (direction == "credit") credits += amount;
                        else if (direction == "debit") debits += amount;
                    }
                }
            }
        }

        private static string Count(int value) => PersianText.Digits(value.ToString("#,0", CultureInfo.InvariantCulture));

        private static string Count(decimal value) => PersianText.Digits(value.ToString("#,0.##", CultureInfo.InvariantCulture));

        private static string Money(decimal value, string currency) => InternalPrintLayout.Money(value) + " " + currency;

        private static string Balance(decimal value, string kind, string currency)
        {
            if (value == 0m) return "تسویه · " + Money(0m, currency);
            return InvoiceFinance.CounterpartyBalanceLabel(kind, value) + " · " + Money(Math.Abs(value), currency);
        }

        private static string Difference(decimal delta, string currency)
        {
            if (delta == 0m) return "بدون اختلاف";
            return (delta > 0m ? "بالاتر به‌میزان " : "پایین‌تر به‌میزان ") + Money(Math.Abs(delta), currency);
        }
    }
}

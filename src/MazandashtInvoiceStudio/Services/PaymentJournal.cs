using System;
using System.Data;
using System.Globalization;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    // Projects invoice-owned payments, miscellaneous-purchase settlements and explicit bank allocations without merging source records.
    internal static class PaymentJournal
    {
        internal static DataTable Load(bool includeDrafts = false)
        {
            var table = new DataTable();
            foreach (string name in new[] { "تاریخ", "شماره سند", "کد حساب", "طرف حساب", "رویداد", "شرح", "واحد پول", "وضعیت", "شناسه سند" }) table.Columns.Add(name);
            table.Columns.Add("بدهکار", typeof(decimal)); table.Columns.Add("بستانکار", typeof(decimal));
            table.Columns.Add("مبلغ در انتظار", typeof(decimal)); table.Columns.Add("تاریخ مرتب‌سازی", typeof(DateTime));
            OperationalSnapshot snapshot = OperationalLedger.Read(includeDrafts);
            foreach (Invoice invoice in snapshot.Invoices)
            {
                if (invoice.Options.KindUnconfirmed)
                {
                    Add(table, invoice, invoice.IssueDate, "نوع نامشخص", "نوع خرید یا فروش سند قدیمی را تعیین کنید؛ در جمع بدهکار/بستانکار منظور نشده است.", 0, true, 0, "نیازمند تعیین نوع");
                    continue;
                }
                bool purchase = invoice.Options.Kind == "purchase"; var finance = invoice.Financial;
                // Discount is posted separately, keeping tax, charged extras and rounding in the invoice entry.
                Add(table, invoice, invoice.IssueDate, purchase ? "خرید" : "فروش", "مبلغ قبل از تخفیف", finance.Payable + finance.Discount, !purchase, 0, invoice.Status);
                if (finance.Discount != 0) Add(table, invoice, invoice.IssueDate, purchase ? "تخفیف خرید" : "تخفیف فروش", "کاهش مبلغ فاکتور", finance.Discount, purchase, 0, invoice.Status);
                foreach (var payment in invoice.Payments)
                {
                    string text = payment.Method + (string.IsNullOrWhiteSpace(payment.ChequeNumber) ? "" : " · چک " + payment.ChequeNumber) +
                        (string.IsNullOrWhiteSpace(payment.TrackingCode) ? "" : " · پیگیری " + payment.TrackingCode) +
                        (payment.DueDate.HasValue ? " · سررسید " + Date(payment.DueDate.Value) : "") +
                        (string.IsNullOrWhiteSpace(payment.Notes) ? "" : " · " + payment.Notes);
                    DateTime date = payment.IsConfirmed ? (payment.PaymentDate ?? invoice.IssueDate) : (payment.DueDate ?? invoice.IssueDate);
                    Add(table, invoice, date, purchase ? "پرداخت" : "دریافت", text,
                        payment.EffectiveAmount(invoice.Options.CalculateDecimals), purchase,
                        payment.IsConfirmed ? 0 : payment.Amount, payment.StateLabel);
                }
                if (invoice.Status != "پیش‌نویس")
                    foreach (var allocation in invoice.BankTransactionAllocations.Where(item => item.IsLinked))
                    {
                        string text = "دفتر تراکنش بانکی" + (string.IsNullOrWhiteSpace(allocation.Bank) ? "" : " · " + allocation.Bank) +
                            (string.IsNullOrWhiteSpace(allocation.Reference) ? "" : " · پیگیری " + allocation.Reference) + " · تراکنش " + allocation.TransactionId +
                            (string.IsNullOrWhiteSpace(allocation.Description) ? "" : " · " + allocation.Description);
                        Add(table, invoice, allocation.TransactionDate, purchase ? "پرداخت بانکی" : "دریافت بانکی", text,
                            allocation.EffectiveAmount(invoice.Options.CalculateDecimals), purchase, allocation.IsConfirmed ? 0 : allocation.Amount,
                            allocation.ConfirmationLabel);
                    }
            }

            foreach (MiscellaneousPurchaseDocument document in snapshot.MiscellaneousPurchases)
            {
                AddMiscellaneous(table, document, document.IssueDate, "خرید متفرقه", document.Description,
                    document.Total, false, 0, document.StatusLabel);
                foreach (MiscellaneousPurchasePayment payment in document.Payments)
                {
                    string text = payment.Method +
                        (string.IsNullOrWhiteSpace(payment.ChequeNumber) ? "" : " · چک " + payment.ChequeNumber) +
                        (string.IsNullOrWhiteSpace(payment.TrackingCode) ? "" : " · پیگیری " + payment.TrackingCode) +
                        (payment.DueDate.HasValue ? " · سررسید " + Date(payment.DueDate.Value) : "") +
                        (string.IsNullOrWhiteSpace(payment.Notes) ? "" : " · " + payment.Notes);
                    DateTime date = payment.IsConfirmed ? (payment.PaymentDate ?? document.IssueDate) : (payment.DueDate ?? document.IssueDate);
                    AddMiscellaneous(table, document, date, "پرداخت خرید متفرقه", text,
                        payment.IsConfirmed ? payment.Amount : 0m, true, payment.IsConfirmed ? 0m : payment.Amount,
                        payment.ConfirmationLabel);
                }
                foreach (MiscPurchaseBankAllocation allocation in document.BankAllocations.Where(item => item.IsLinked))
                {
                    string text = "تخصیص صریح دفتر بانک" + (string.IsNullOrWhiteSpace(allocation.Bank) ? "" : " · " + allocation.Bank) +
                        (string.IsNullOrWhiteSpace(allocation.Reference) ? "" : " · پیگیری " + allocation.Reference) +
                        " · تراکنش " + allocation.TransactionId +
                        (string.IsNullOrWhiteSpace(allocation.Description) ? "" : " · " + allocation.Description);
                    AddMiscellaneous(table, document, allocation.TransactionDate, "پرداخت بانکی خرید متفرقه", text,
                        allocation.IsConfirmed ? allocation.Amount : 0m, true, allocation.IsConfirmed ? 0m : allocation.Amount,
                        allocation.ConfirmationLabel);
                }
            }
            table.DefaultView.Sort = "[تاریخ مرتب‌سازی] DESC, [شماره سند] DESC";
            return table;
        }

        private static string Date(DateTime value)
        {
            var calendar = new PersianCalendar();
            return MazandashtInvoiceStudio.Core.PersianText.Digits(calendar.GetYear(value).ToString("0000") + "/" +
                calendar.GetMonth(value).ToString("00") + "/" + calendar.GetDayOfMonth(value).ToString("00"));
        }

        private static void Add(DataTable table, Invoice invoice, DateTime date, string kind, string text, decimal amount,
            bool debit, decimal pending, string status)
        {
            table.Rows.Add(Date(date), invoice.InvoiceNumber, invoice.CustomerCode, invoice.CustomerName, kind, text,
                invoice.Options.Currency, status, invoice.Uid, debit ? amount : 0m, debit ? 0m : amount, pending, date.Date);
        }

        private static void AddMiscellaneous(DataTable table, MiscellaneousPurchaseDocument document, DateTime date, string kind,
            string text, decimal amount, bool debit, decimal pending, string status)
        {
            table.Rows.Add(Date(date), document.DocumentNumber, document.CustomerCode, document.CustomerNameSnapshot, kind,
                text, document.Currency, status, MiscellaneousPurchaseService.BankDocumentPrefix + document.Uid,
                debit ? amount : 0m, debit ? 0m : amount, pending, date.Date);
        }
    }
}

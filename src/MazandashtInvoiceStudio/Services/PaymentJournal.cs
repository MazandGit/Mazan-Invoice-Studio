using System;
using System.Data;
using System.Globalization;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    // Projects source-owned financial events. Journal rows carry a stable source identity;
    // this table is always a read-only projection and never becomes a second source ledger.
    // Sales receipts need explicit confirmation and an actual date; historical purchase Legacy
    // rows keep their existing effective treatment until the source evidence is reconciled.
    internal static class PaymentJournal
    {
        internal static DataTable Load(bool includeDrafts = false)
        {
            var table = new DataTable("PaymentJournal");
            AddColumn(table, "تاریخ", typeof(string), "JOURNAL.DATE");
            AddColumn(table, "شماره سند", typeof(string), "JOURNAL.DOCUMENT_NUMBER");
            AddColumn(table, "کد حساب", typeof(string), "JOURNAL.PARTY_CODE");
            AddColumn(table, "طرف حساب", typeof(string), "JOURNAL.PARTY_NAME");
            AddColumn(table, "رویداد", typeof(string), "JOURNAL.EVENT");
            AddColumn(table, "شرح", typeof(string), "JOURNAL.DESCRIPTION");
            AddColumn(table, "واحد پول", typeof(string), "JOURNAL.CURRENCY");
            AddColumn(table, "وضعیت", typeof(string), "JOURNAL.STATUS");
            AddColumn(table, "شناسه رجیستر مبدأ", typeof(string), "JOURNAL.REGISTER_ID");
            AddColumn(table, "شناسه رکورد مبدأ", typeof(string), "JOURNAL.SOURCE_RECORD_ID");
            AddColumn(table, "شناسه رجیستر والد", typeof(string), "JOURNAL.SOURCE_PARENT_REGISTER_ID");
            AddColumn(table, "شناسه رکورد والد", typeof(string), "JOURNAL.SOURCE_PARENT_RECORD_ID");
            AddColumn(table, "شناسه نوع رویداد روزنامه", typeof(string), "JOURNAL.JOURNAL_ROW_ID");
            AddColumn(table, "شناسه سند", typeof(string), "JOURNAL.DOCUMENT_UID");
            AddColumn(table, "بدهکار", typeof(decimal), "JOURNAL.DEBIT");
            AddColumn(table, "بستانکار", typeof(decimal), "JOURNAL.CREDIT");
            AddColumn(table, "مبلغ در انتظار", typeof(decimal), "JOURNAL.PENDING");
            AddColumn(table, "تاریخ مرتب‌سازی", typeof(DateTime), "JOURNAL.SORT_DATE");

            OperationalSnapshot snapshot = OperationalLedger.Read(includeDrafts);
            foreach (Invoice invoice in snapshot.Invoices)
            {
                OperationalRegisterRecord common = OperationalRegisterCatalog.FromInvoice(invoice);
                string documentUid = invoice.Uid ?? "";
                if (invoice.Options.KindUnconfirmed)
                {
                    Add(table, common, invoice.InvoiceNumber, invoice.IssueDate, "نوع نامشخص",
                        "نوع خرید یا فروش سند قدیمی را تعیین کنید؛ در جمع بدهکار/بستانکار منظور نشده است.",
                        0m, false, 0m, "نیازمند تعیین نوع", "INVOICE", documentUid, "", "",
                        "JOURNAL.UNKNOWN_INVOICE", documentUid);
                    continue;
                }

                bool purchase = invoice.Options.Kind == "purchase";
                var finance = invoice.Financial;
                // Discount is posted separately, keeping tax, charged extras and rounding in the invoice entry.
                Add(table, common, invoice.InvoiceNumber, invoice.IssueDate,
                    purchase ? "خرید" : "فروش", "مبلغ قبل از تخفیف", finance.Payable + finance.Discount,
                    !purchase, 0m, invoice.Status, "INVOICE", documentUid, "", "",
                    purchase ? "JOURNAL.INVOICE.PURCHASE" : "JOURNAL.INVOICE.SALE", documentUid);
                if (finance.Discount != 0m)
                    Add(table, common, invoice.InvoiceNumber, invoice.IssueDate,
                        purchase ? "تخفیف خرید" : "تخفیف فروش", "کاهش مبلغ فاکتور", finance.Discount,
                        purchase, 0m, invoice.Status, "INVOICE", documentUid, "", "",
                        "JOURNAL.INVOICE.DISCOUNT", documentUid);

                foreach (var payment in invoice.Payments)
                {
                    string text = payment.Method + (string.IsNullOrWhiteSpace(payment.ChequeNumber) ? "" : " · چک " + payment.ChequeNumber) +
                        (string.IsNullOrWhiteSpace(payment.TrackingCode) ? "" : " · پیگیری " + payment.TrackingCode) +
                        (payment.DueDate.HasValue ? " · سررسید " + Date(payment.DueDate.Value) : "") +
                        (string.IsNullOrWhiteSpace(payment.Notes) ? "" : " · " + payment.Notes);
                    bool saleReceiptIncluded = !purchase && SalesReceiptPolicy.IsEligible(payment, DateTime.Today);
                    bool included = purchase ? payment.IsConfirmed : saleReceiptIncluded;
                    decimal postedAmount = included ? payment.EffectiveAmount(invoice.Options.CalculateDecimals) : 0m;
                    decimal pendingAmount = purchase
                        ? (payment.IsConfirmed ? 0m : payment.Amount)
                        : (included ? 0m : SalesReceiptPolicy.NormalizeAmount(payment.Amount, invoice.Options.CalculateDecimals));
                    string status = payment.StateLabel;
                    if (!purchase && !saleReceiptIncluded)
                    {
                        if (payment.ConfirmationState == "legacy")
                            status = "ثبت قدیمی؛ نیازمند تطبیق و خارج از دریافت قطعی";
                        else if (payment.ConfirmationState == "confirmed" && !payment.PaymentDate.HasValue)
                            status = "تأییدشده؛ تاریخ واقعی ثبت نشده و خارج از دریافت قطعی";
                        else if (payment.ConfirmationState == "confirmed")
                            status = "تاریخ آینده؛ خارج از دریافت قطعی";
                    }
                    DateTime date = purchase
                        ? payment.IsConfirmed ? (payment.PaymentDate ?? invoice.IssueDate) : (payment.DueDate ?? invoice.IssueDate)
                        : saleReceiptIncluded ? payment.PaymentDate.Value
                        : payment.ConfirmationState == "pending" ? (payment.DueDate ?? invoice.IssueDate)
                        : (payment.PaymentDate ?? payment.DueDate ?? invoice.IssueDate);
                    Add(table, common, invoice.InvoiceNumber, date, purchase ? "پرداخت" : "دریافت", text,
                        postedAmount, purchase, pendingAmount, status,
                        "INVOICE_PAYMENT", payment.EvidenceKey, "INVOICE", documentUid,
                        "JOURNAL.INVOICE_PAYMENT", documentUid);
                }

                if (invoice.Status != "پیش‌نویس")
                    foreach (var allocation in invoice.BankTransactionAllocations.Where(item => item.IsLinked))
                    {
                        string text = "دفتر تراکنش بانکی" + (string.IsNullOrWhiteSpace(allocation.Bank) ? "" : " · " + allocation.Bank) +
                            (string.IsNullOrWhiteSpace(allocation.Reference) ? "" : " · پیگیری " + allocation.Reference) + " · تراکنش " + allocation.TransactionId +
                            (string.IsNullOrWhiteSpace(allocation.Description) ? "" : " · " + allocation.Description);
                        bool validPurchaseAllocation = purchase;
                        decimal amount = validPurchaseAllocation && allocation.IsConfirmed
                            ? allocation.EffectiveAmount(invoice.Options.CalculateDecimals) : 0m;
                        decimal pending = validPurchaseAllocation
                            ? (allocation.IsConfirmed ? 0m : allocation.Amount)
                            : SalesReceiptPolicy.NormalizeAmount(allocation.Amount, invoice.Options.CalculateDecimals);
                        string status = validPurchaseAllocation
                            ? allocation.ConfirmationLabel : "تخصیص مستقیم بانکی به فروش نامعتبر است؛ نیازمند بازبینی";
                        Add(table, common, invoice.InvoiceNumber, allocation.TransactionDate,
                            purchase ? "پرداخت بانکی" : "تخصیص بانکی فروش", text,
                            amount, purchase, pending, status,
                            "BANK_ALLOCATION", allocation.AllocationId.ToString(CultureInfo.InvariantCulture),
                            "BANK_TRANSACTION", allocation.TransactionId,
                            "JOURNAL.BANK_ALLOCATION", documentUid);
                    }
            }

            foreach (MiscellaneousPurchaseDocument document in snapshot.MiscellaneousPurchases)
            {
                OperationalRegisterRecord common = OperationalRegisterCatalog.FromMiscellaneousPurchase(document);
                string documentUid = document.Uid ?? "";
                string journalDocumentUid = MiscellaneousPurchaseService.BankDocumentPrefix + documentUid;
                Add(table, common, document.DocumentNumber, document.IssueDate, "خرید متفرقه", document.Description,
                    document.Total, false, 0m, document.StatusLabel, "MISC_PURCHASE", documentUid, "", "",
                    "JOURNAL.MISC_PURCHASE", journalDocumentUid);

                foreach (MiscellaneousPurchasePayment payment in document.Payments)
                {
                    string text = payment.Method +
                        (string.IsNullOrWhiteSpace(payment.ChequeNumber) ? "" : " · چک " + payment.ChequeNumber) +
                        (string.IsNullOrWhiteSpace(payment.TrackingCode) ? "" : " · پیگیری " + payment.TrackingCode) +
                        (payment.DueDate.HasValue ? " · سررسید " + Date(payment.DueDate.Value) : "") +
                        (string.IsNullOrWhiteSpace(payment.Notes) ? "" : " · " + payment.Notes);
                    DateTime date = payment.IsConfirmed ? (payment.PaymentDate ?? document.IssueDate) : (payment.DueDate ?? document.IssueDate);
                    Add(table, common, document.DocumentNumber, date, "پرداخت خرید متفرقه", text,
                        payment.IsConfirmed ? payment.Amount : 0m, true,
                        payment.IsConfirmed ? 0m : payment.Amount, payment.ConfirmationLabel,
                        "MISC_PURCHASE_PAYMENT", payment.Id.ToString(CultureInfo.InvariantCulture),
                        "MISC_PURCHASE", documentUid, "JOURNAL.MISC_PURCHASE_PAYMENT", journalDocumentUid);
                }

                foreach (MiscPurchaseBankAllocation allocation in document.BankAllocations.Where(item => item.IsLinked))
                {
                    string text = "تخصیص صریح دفتر بانک" + (string.IsNullOrWhiteSpace(allocation.Bank) ? "" : " · " + allocation.Bank) +
                        (string.IsNullOrWhiteSpace(allocation.Reference) ? "" : " · پیگیری " + allocation.Reference) +
                        " · تراکنش " + allocation.TransactionId +
                        (string.IsNullOrWhiteSpace(allocation.Description) ? "" : " · " + allocation.Description);
                    Add(table, common, document.DocumentNumber, allocation.TransactionDate,
                        "پرداخت بانکی خرید متفرقه", text,
                        allocation.IsConfirmed ? allocation.Amount : 0m, true,
                        allocation.IsConfirmed ? 0m : allocation.Amount, allocation.ConfirmationLabel,
                        "MISC_BANK_ALLOCATION", allocation.AllocationId.ToString(CultureInfo.InvariantCulture),
                        "BANK_TRANSACTION", allocation.TransactionId,
                        "JOURNAL.MISC_BANK_ALLOCATION", journalDocumentUid);
                }
            }

            OperationalRegisterCatalog.ApplyJournalColumnOrder(table);
            table.DefaultView.Sort = "[تاریخ مرتب‌سازی] DESC, [شماره سند] DESC";
            return table;
        }

        private static void AddColumn(DataTable table, string name, Type type, string registerId)
        {
            DataColumn column = table.Columns.Add(name, type);
            column.ExtendedProperties["RegisterId"] = registerId;
        }

        private static string Date(DateTime value)
        {
            var calendar = new PersianCalendar();
            return MazandashtInvoiceStudio.Core.PersianText.Digits(calendar.GetYear(value).ToString("0000", CultureInfo.InvariantCulture) + "/" +
                calendar.GetMonth(value).ToString("00", CultureInfo.InvariantCulture) + "/" + calendar.GetDayOfMonth(value).ToString("00", CultureInfo.InvariantCulture));
        }

        private static void Add(DataTable table, OperationalRegisterRecord common, string documentNumber,
            DateTime date, string kind, string text, decimal amount, bool debit, decimal pending, string status,
            string sourceRegisterId, string sourceRecordId, string sourceParentRegisterId,
            string sourceParentRecordId, string journalRowId, string legacyDocumentUid)
        {
            table.Rows.Add(Date(date), documentNumber ?? "", common.PartyCode ?? "", common.PartyName ?? "",
                kind ?? "", text ?? "", common.Currency ?? "", status ?? "",
                sourceRegisterId ?? "", sourceRecordId ?? "", sourceParentRegisterId ?? "", sourceParentRecordId ?? "",
                journalRowId ?? "", legacyDocumentUid ?? "", debit ? amount : 0m, debit ? 0m : amount,
                pending, date.Date);
        }
    }
}

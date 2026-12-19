using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using MazandashtInvoiceStudio.Models;
namespace MazandashtInvoiceStudio.Services
{
    internal sealed class DashboardData
    {
        private sealed class RecentRecord
        {
            internal DateTime Date;
            internal string Number, Kind, Party, Status, Uid;
            internal decimal Amount, Balance;
        }

        internal decimal Purchases, MiscPurchases, Sales, Paid, Received, Receivables, Payables, GrossPurchased, NetPurchased;
        internal long Baskets; internal int DraftCount, UnknownCount, LegacyCount;
        internal readonly DataTable Recent = new DataTable(), Drafts = new DataTable(), Pending = new DataTable(), Products = new DataTable();
        internal DashboardData()
        {
            foreach (var table in new[] { Recent, Drafts }) foreach (string col in new[] { "شماره", "تاریخ", "نوع", "طرف حساب", "وضعیت", "شناسه" }) table.Columns.Add(col);
            foreach (var table in new[] { Recent, Drafts })
            {
                table.Columns.Add("مبلغ", typeof(decimal)); table.Columns.Add("مانده", typeof(decimal));
                table.Columns.Add("تاریخ مرتب‌سازی", typeof(DateTime));
            }
            foreach (string col in new[] { "شماره", "طرف حساب", "روش", "شماره چک", "سررسید", "شناسه" }) Pending.Columns.Add(col);
            Pending.Columns.Add("مبلغ", typeof(decimal));
            Products.Columns.Add("محصول"); Products.Columns.Add("سبد"); Products.Columns.Add("تعداد سبد", typeof(long));
            Products.Columns.Add("باسکول (کیلوگرم)", typeof(decimal)); Products.Columns.Add("خالص (کیلوگرم)", typeof(decimal));
        }

        internal static DashboardData Build(OperationalSnapshot snapshot, string currency, DateTime? start, DateTime? end)
        {
            var data = new DashboardData();
            var selected = snapshot.Invoices.Where(i => i.Options.Currency == currency &&
                (!start.HasValue || i.IssueDate.Date >= start.Value.Date) && (!end.HasValue || i.IssueDate.Date <= end.Value.Date)).ToList();
            var selectedMisc = snapshot.MiscellaneousPurchases.Where(document => document.Currency == currency &&
                (!start.HasValue || document.IssueDate.Date >= start.Value.Date) && (!end.HasValue || document.IssueDate.Date <= end.Value.Date)).ToList();
            var recent = new List<RecentRecord>();
            data.UnknownCount = selected.Count(i => i.Options.KindUnconfirmed);
            data.DraftCount = selected.Count(i => i.Status == "پیش‌نویس") + selectedMisc.Count(document => !document.IsIssued);

            foreach (var invoice in selected.OrderByDescending(i => i.IssueDate).ThenByDescending(i => i.InvoiceNumber, StringComparer.Ordinal))
            {
                bool draft = invoice.Status == "پیش‌نویس", purchase = invoice.Options.Kind == "purchase";
                string kind = invoice.Options.KindUnconfirmed ? "تعیین نشده" : purchase ? "خرید" : "فروش";
                string date = Core.PersianText.Digits(Core.JalaliDate.Format(invoice.IssueDate));
                recent.Add(new RecentRecord { Date = invoice.IssueDate.Date, Number = invoice.InvoiceNumber, Kind = kind,
                    Party = invoice.CustomerName, Status = invoice.Status, Uid = invoice.Uid, Amount = invoice.Total, Balance = invoice.Balance });
                if (draft)
                    data.Drafts.Rows.Add(invoice.InvoiceNumber, date, kind, invoice.CustomerName, invoice.Status, invoice.Uid,
                        invoice.Total, invoice.Balance, invoice.IssueDate.Date);
                if (draft || invoice.Options.KindUnconfirmed) continue;
                data.LegacyCount += invoice.Payments.Count(p => p.ConfirmationState == "legacy");
                if (purchase) { data.Purchases += invoice.Total; data.Paid += invoice.Paid; }
                else { data.Sales += invoice.Total; data.Received += invoice.Paid; }
                bool debtor = purchase ? invoice.Balance < 0 : invoice.Balance > 0;
                if (debtor) data.Receivables += Math.Abs(invoice.Balance); else data.Payables += Math.Abs(invoice.Balance);
                foreach (var payment in invoice.Payments.Where(p => !p.IsConfirmed))
                    data.Pending.Rows.Add(invoice.InvoiceNumber, invoice.CustomerName, payment.Method, payment.ChequeNumber,
                        payment.DueDate.HasValue ? Core.PersianText.Digits(Core.JalaliDate.Format(payment.DueDate.Value)) : "تعیین نشده", invoice.Uid, payment.Amount);
                foreach (var allocation in invoice.BankTransactionAllocations.Where(a => a.IsLinked && !a.IsConfirmed))
                    data.Pending.Rows.Add(invoice.InvoiceNumber, invoice.CustomerName, "تخصیص دفتر بانکی", allocation.Reference,
                        Core.PersianText.Digits(Core.JalaliDate.Format(allocation.TransactionDate)), invoice.Uid, allocation.Amount);
            }

            foreach (MiscellaneousPurchaseDocument document in selectedMisc.OrderByDescending(item => item.IssueDate).ThenByDescending(item => item.DocumentNumber, StringComparer.Ordinal))
            {
                string date = Core.PersianText.Digits(Core.JalaliDate.Format(document.IssueDate));
                string uid = MiscellaneousPurchaseService.BankDocumentPrefix + document.Uid;
                recent.Add(new RecentRecord { Date = document.IssueDate.Date, Number = document.DocumentNumber, Kind = "خرید متفرقه",
                    Party = document.CustomerNameSnapshot, Status = document.StatusLabel, Uid = uid, Amount = document.Total, Balance = document.Balance });
                if (!document.IsIssued)
                {
                    data.Drafts.Rows.Add(document.DocumentNumber, date, "خرید متفرقه", document.CustomerNameSnapshot,
                        document.StatusLabel, uid, document.Total, document.Balance, document.IssueDate.Date);
                    continue;
                }
                data.Purchases += document.Total;
                data.MiscPurchases += document.Total;
                data.Paid += document.Paid;
                if (document.Balance > 0m) data.Payables += document.Balance;
                else if (document.Balance < 0m) data.Receivables += Math.Abs(document.Balance);
                foreach (MiscellaneousPurchasePayment payment in document.Payments.Where(item => !item.IsConfirmed))
                    data.Pending.Rows.Add(document.DocumentNumber, document.CustomerNameSnapshot, payment.Method, payment.ChequeNumber,
                        payment.DueDate.HasValue ? Core.PersianText.Digits(Core.JalaliDate.Format(payment.DueDate.Value)) : "تعیین نشده",
                        uid, payment.Amount);
                foreach (MiscPurchaseBankAllocation allocation in document.BankAllocations.Where(item => item.IsLinked && !item.IsConfirmed))
                    data.Pending.Rows.Add(document.DocumentNumber, document.CustomerNameSnapshot, "تخصیص دفتر بانکی", allocation.Reference,
                        Core.PersianText.Digits(Core.JalaliDate.Format(allocation.TransactionDate)), uid, allocation.Amount);
            }

            foreach (RecentRecord row in recent.OrderByDescending(item => item.Date)
                .ThenByDescending(item => item.Number, StringComparer.Ordinal).Take(12))
                data.Recent.Rows.Add(row.Number, Core.PersianText.Digits(Core.JalaliDate.Format(row.Date)), row.Kind, row.Party,
                    row.Status, row.Uid, row.Amount, row.Balance, row.Date);
            data.Recent.DefaultView.Sort = "[تاریخ مرتب‌سازی] DESC, [شماره] DESC";
            data.Drafts.DefaultView.Sort = "[تاریخ مرتب‌سازی] DESC, [شماره] DESC";

            var purchases = new HashSet<string>(selected.Where(i => i.Status != "پیش‌نویس" && !i.Options.KindUnconfirmed && i.Options.Kind == "purchase").Select(i => i.Uid));
            foreach (var group in snapshot.Volumes.Values.Where(v => purchases.Contains(v.InvoiceUid))
                .GroupBy(v => new { v.ProductName, v.BasketName }).OrderByDescending(g => g.Sum(v => v.Net)))
            {
                decimal gross = group.Sum(v => v.Gross), net = group.Sum(v => v.Net); long baskets = group.Sum(v => v.Baskets);
                data.Products.Rows.Add(group.Key.ProductName, group.Key.BasketName, baskets, gross, net);
                data.GrossPurchased += gross; data.NetPurchased += net; data.Baskets = checked(data.Baskets + baskets);
            }
            return data;
        }
    }
}

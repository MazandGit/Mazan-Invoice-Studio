using System;
using System.Data;
using System.Globalization;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    // Projection of the authoritative invoice/payment records: there is no second payment ledger to drift.
    internal static class PaymentJournal
    {
        internal static DataTable Load(bool includeDrafts=false)
        {
            var table=new DataTable();
            foreach(string name in new[]{"تاریخ","شماره فاکتور","کد حساب","طرف حساب","رویداد","شرح","واحد پول","وضعیت","شناسه سند"})table.Columns.Add(name);
            table.Columns.Add("بدهکار",typeof(decimal));table.Columns.Add("بستانکار",typeof(decimal));table.Columns.Add("مبلغ در انتظار",typeof(decimal));table.Columns.Add("تاریخ مرتب‌سازی",typeof(DateTime));
            var uids=new System.Collections.Generic.List<string>();
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {q.CommandText=includeDrafts?"SELECT Uid FROM Invoices ORDER BY IssueDate,InvoiceNumber":"SELECT Uid FROM Invoices WHERE Status<>'پیش‌نویس' ORDER BY IssueDate,InvoiceNumber";using(var r=q.ExecuteReader())while(r.Read())uids.Add(r.GetString(0));}
            foreach(string uid in uids)
            {
                Invoice invoice=Database.LoadInvoiceByUid(uid);if(invoice==null)continue;
                bool purchase=invoice.Options.Kind=="purchase";var finance=invoice.Financial;
                // Discount is posted separately, keeping tax, charged extras and rounding in the invoice entry.
                Add(table,invoice,invoice.IssueDate,purchase?"خرید":"فروش","مبلغ قبل از تخفیف",finance.Payable+finance.Discount,!purchase,0,invoice.Status);
                if(finance.Discount!=0)Add(table,invoice,invoice.IssueDate,purchase?"تخفیف خرید":"تخفیف فروش","کاهش مبلغ فاکتور",finance.Discount,purchase,0,invoice.Status);
                foreach(var payment in invoice.Payments)
                {
                    string text=payment.Method+(string.IsNullOrWhiteSpace(payment.ChequeNumber)?"":" · چک "+payment.ChequeNumber)+(string.IsNullOrWhiteSpace(payment.TrackingCode)?"":" · پیگیری "+payment.TrackingCode)+(payment.DueDate.HasValue?" · سررسید "+Date(payment.DueDate.Value):"")+(string.IsNullOrWhiteSpace(payment.Notes)?"":" · "+payment.Notes);
                    DateTime date=payment.IsConfirmed?(payment.PaymentDate??invoice.IssueDate):(payment.DueDate??invoice.IssueDate);
                    Add(table,invoice,date,purchase?"پرداخت":"دریافت",text,payment.EffectiveAmount(invoice.Options.CalculateDecimals),purchase,payment.IsConfirmed?0:payment.Amount,payment.StateLabel);
                }
            }
            table.DefaultView.Sort="[تاریخ مرتب‌سازی] DESC, [شماره فاکتور] DESC";return table;
        }
        private static string Date(DateTime value)
        {var p=new PersianCalendar();return p.GetYear(value).ToString("0000")+"/"+p.GetMonth(value).ToString("00")+"/"+p.GetDayOfMonth(value).ToString("00");}
        private static void Add(DataTable table,Invoice invoice,DateTime date,string kind,string text,decimal amount,bool debit,decimal pending,string status)
        {table.Rows.Add(Date(date),invoice.InvoiceNumber,invoice.CustomerCode,invoice.CustomerName,kind,text,invoice.Options.Currency,status,invoice.Uid,debit?amount:0m,debit?0m:amount,pending,date.Date);}
    }
}

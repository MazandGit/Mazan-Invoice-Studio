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
            var invoices=ReadInvoices(includeDrafts);
            foreach(Invoice invoice in invoices)
            {
                if(invoice.Options.KindUnconfirmed)
                {
                    Add(table,invoice,invoice.IssueDate,"نوع نامشخص","نوع خرید یا فروش سند قدیمی را تعیین کنید؛ در جمع بدهکار/بستانکار منظور نشده است.",0,true,0,"نیازمند تعیین نوع");
                    continue;
                }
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
        private static System.Collections.Generic.List<Invoice> ReadInvoices(bool includeDrafts)
        {
            var invoices=new System.Collections.Generic.Dictionary<string,Invoice>(StringComparer.Ordinal);
            using(var c=Database.Open())using(var tx=c.BeginTransaction(System.Data.IsolationLevel.Serializable))
            {
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;q.CommandText="SELECT Uid,InvoiceNumber,IssueDate,CustomerCode,CustomerName,COALESCE(DiscountAmountExact,CAST(DiscountAmount AS TEXT)),COALESCE(ExtraCostExact,CAST(ExtraCost AS TEXT)),Status,OptionsJson FROM Invoices"+(includeDrafts?"":" WHERE Status<>'پیش‌نویس'");
                    using(var r=q.ExecuteReader())while(r.Read())
                    {
                        string uid=r.GetString(0);invoices.Add(uid,new Invoice{Uid=uid,InvoiceNumber=r.GetString(1),IssueDate=DateTime.ParseExact(r.GetString(2),"yyyy-MM-dd",CultureInfo.InvariantCulture),CustomerCode=r.IsDBNull(3)?"":r.GetString(3),CustomerName=r.IsDBNull(4)?"":r.GetString(4),DiscountAmount=Decimal(r.GetValue(5)),ExtraCost=Decimal(r.GetValue(6)),Status=r.GetString(7),Options=InvoiceOptions.FromJson(r.IsDBNull(8)?null:r.GetString(8))});
                    }
                }
                var amounts=new System.Collections.Generic.Dictionary<string,decimal>();
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;q.CommandText="SELECT InvoiceUid,COALESCE(AmountExact,CAST(Amount AS TEXT)) FROM InvoiceLines";
                    using(var r=q.ExecuteReader())while(r.Read())if(invoices.ContainsKey(r.GetString(0))){string uid=r.GetString(0);amounts.TryGetValue(uid,out decimal amount);amounts[uid]=amount+Decimal(r.GetValue(1));}
                }
                foreach(var amount in amounts){var aggregate=new InvoiceLine();aggregate.RestoreCalculatedValues(0,0,amount.Value);invoices[amount.Key].Lines.Add(aggregate);}
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;q.CommandText="SELECT InvoiceUid,Method,COALESCE(AmountExact,CAST(Amount AS TEXT)),PaymentDate,DueDate,ChequeNumber,TrackingCode,Notes,ConfirmationState FROM Payments ORDER BY Id";
                    using(var r=q.ExecuteReader())while(r.Read())if(invoices.TryGetValue(r.GetString(0),out Invoice invoice))
                        invoice.Payments.Add(new Payment{Method=r.IsDBNull(1)?"":r.GetString(1),Amount=Decimal(r.GetValue(2)),PaymentDate=r.IsDBNull(3)?(DateTime?)null:DateTime.Parse(r.GetString(3),CultureInfo.InvariantCulture),DueDate=r.IsDBNull(4)?(DateTime?)null:DateTime.Parse(r.GetString(4),CultureInfo.InvariantCulture),ChequeNumber=r.IsDBNull(5)?"":r.GetString(5),TrackingCode=r.IsDBNull(6)?"":r.GetString(6),Notes=r.IsDBNull(7)?"":r.GetString(7),ConfirmationState=r.GetString(8)});
                }
                tx.Commit();
            }
            return new System.Collections.Generic.List<Invoice>(invoices.Values);
        }
        private static decimal Decimal(object value)=>value==DBNull.Value?0m:decimal.Parse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture);
        private static string Date(DateTime value)
        {var p=new PersianCalendar();return MazandashtInvoiceStudio.Core.PersianText.Digits(p.GetYear(value).ToString("0000")+"/"+p.GetMonth(value).ToString("00")+"/"+p.GetDayOfMonth(value).ToString("00"));}
        private static void Add(DataTable table,Invoice invoice,DateTime date,string kind,string text,decimal amount,bool debit,decimal pending,string status)
        {table.Rows.Add(Date(date),invoice.InvoiceNumber,invoice.CustomerCode,invoice.CustomerName,kind,text,invoice.Options.Currency,status,invoice.Uid,debit?amount:0m,debit?0m:amount,pending,date.Date);}
    }
}

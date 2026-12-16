using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using MazandashtInvoiceStudio.Models;
namespace MazandashtInvoiceStudio.Services
{
    internal sealed class DashboardData
    {
        internal decimal Purchases,Sales,Paid,Received,Receivables,Payables,GrossPurchased,NetPurchased,GrossSold,NetSold,PendingAmount;
        internal long Baskets,BasketsSold;internal int DraftCount,UnknownCount,LegacyCount,OverduePendingCount,UpcomingDueCount,HighValuePendingCount;
        internal readonly DataTable Recent=new DataTable(),Drafts=new DataTable(),Pending=new DataTable(),Products=new DataTable();
        internal DashboardData()
        {
            foreach(var table in new[]{Recent,Drafts})foreach(string col in new[]{"شماره","تاریخ","نوع","طرف حساب","وضعیت","شناسه"})table.Columns.Add(col);
            foreach(var table in new[]{Recent,Drafts}){table.Columns.Add("مبلغ",typeof(decimal));table.Columns.Add("مانده",typeof(decimal));}
            foreach(string col in new[]{"شماره","طرف حساب","روش","شماره چک","سررسید","شناسه"})Pending.Columns.Add(col);Pending.Columns.Add("مبلغ",typeof(decimal));
            Products.Columns.Add("جهت");Products.Columns.Add("محصول");Products.Columns.Add("سبد");Products.Columns.Add("تعداد سبد",typeof(long));Products.Columns.Add("باسکول ناخالص (کیلوگرم)",typeof(decimal));Products.Columns.Add("خالص صورتحسابی (کیلوگرم)",typeof(decimal));
        }
        internal static DashboardData Build(OperationalSnapshot snapshot,string currency,DateTime? start,DateTime? end,int dueAlertDays=7,decimal highValueAlertThreshold=0m)
        {
            var data=new DashboardData();dueAlertDays=Math.Max(0,Math.Min(90,dueAlertDays));highValueAlertThreshold=Math.Max(0m,highValueAlertThreshold);
            var selected=snapshot.Invoices.Where(i=>i.Options.Currency==currency&&(!start.HasValue||i.IssueDate.Date>=start.Value.Date)&&(!end.HasValue||i.IssueDate.Date<=end.Value.Date)).ToList();
            data.UnknownCount=selected.Count(i=>i.Options.KindUnconfirmed);data.DraftCount=selected.Count(i=>i.Status=="پیش‌نویس");
            foreach(var invoice in selected.OrderByDescending(i=>i.IssueDate).ThenByDescending(i=>i.InvoiceNumber,StringComparer.Ordinal))
            {
                bool draft=invoice.Status=="پیش‌نویس",purchase=invoice.Options.Kind=="purchase";string kind=invoice.Options.KindUnconfirmed?"تعیین نشده":purchase?"خرید":"فروش";
                string date=Core.PersianText.Digits(Core.JalaliDate.Format(invoice.IssueDate));
                if(data.Recent.Rows.Count<12)data.Recent.Rows.Add(invoice.InvoiceNumber,date,kind,invoice.CustomerName,invoice.Status,invoice.Uid,invoice.Total,invoice.Balance);
                if(draft){data.Drafts.Rows.Add(invoice.InvoiceNumber,date,kind,invoice.CustomerName,invoice.Status,invoice.Uid,invoice.Total,invoice.Balance);continue;}
                if(invoice.Options.KindUnconfirmed)continue;
                data.LegacyCount+=invoice.Payments.Count(p=>p.ConfirmationState=="legacy");
                if(purchase){data.Purchases+=invoice.Total;data.Paid+=invoice.Paid;}else{data.Sales+=invoice.Total;data.Received+=invoice.Paid;}
                bool debtor=purchase?invoice.Balance<0:invoice.Balance>0;
                if(debtor)data.Receivables+=Math.Abs(invoice.Balance);else data.Payables+=Math.Abs(invoice.Balance);
                foreach(var payment in invoice.Payments.Where(p=>!p.IsConfirmed))
                {
                    data.Pending.Rows.Add(invoice.InvoiceNumber,invoice.CustomerName,payment.Method,payment.ChequeNumber,payment.DueDate.HasValue?Core.PersianText.Digits(Core.JalaliDate.Format(payment.DueDate.Value)):"تعیین نشده",invoice.Uid,payment.Amount);
                    data.PendingAmount+=payment.Amount;
                    if(payment.DueDate.HasValue)
                    {
                        int days=(payment.DueDate.Value.Date-DateTime.Today).Days;
                        if(days<0)data.OverduePendingCount++;
                        else if(days<=dueAlertDays)data.UpcomingDueCount++;
                    }
                    if(highValueAlertThreshold>0m&&payment.Amount>=highValueAlertThreshold)data.HighValuePendingCount++;
                }
                foreach(var allocation in invoice.BankTransactionAllocations.Where(a=>a.IsLinked && !a.IsConfirmed))
                {
                    data.Pending.Rows.Add(invoice.InvoiceNumber,invoice.CustomerName,"تخصیص دفتر بانکی",allocation.Reference,
                        Core.PersianText.Digits(Core.JalaliDate.Format(allocation.TransactionDate)),invoice.Uid,allocation.Amount);
                    data.PendingAmount+=allocation.Amount;
                    if(highValueAlertThreshold>0m&&allocation.Amount>=highValueAlertThreshold)data.HighValuePendingCount++;
                }
            }
            var directions=selected.Where(i=>i.Status!="پیش‌نویس"&&!i.Options.KindUnconfirmed)
                .ToDictionary(i=>i.Uid,i=>i.Options.Kind=="purchase"?"ورودی":"خروجی",StringComparer.Ordinal);
            foreach(var group in snapshot.Volumes.Values.Where(v=>directions.ContainsKey(v.InvoiceUid))
                .GroupBy(v=>new{Direction=directions[v.InvoiceUid],v.ProductName,v.BasketName})
                .OrderBy(g=>g.Key.Direction,StringComparer.Ordinal).ThenByDescending(g=>g.Sum(v=>v.Net)))
            {
                decimal gross=group.Sum(v=>v.Gross),net=group.Sum(v=>v.Net);long baskets=group.Sum(v=>v.Baskets);
                data.Products.Rows.Add(group.Key.Direction,group.Key.ProductName,group.Key.BasketName,baskets,gross,net);
                if(group.Key.Direction=="ورودی")
                {data.GrossPurchased+=gross;data.NetPurchased+=net;data.Baskets=checked(data.Baskets+baskets);}
                else
                {data.GrossSold+=gross;data.NetSold+=net;data.BasketsSold=checked(data.BasketsSold+baskets);}
            }
            return data;
        }
    }
}

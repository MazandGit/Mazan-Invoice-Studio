using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
namespace MazandashtInvoiceStudio.Services
{
    internal sealed class ProductVolume
    {
        internal string InvoiceUid,ProductName,BasketName;
        internal decimal Gross,Net;internal long Baskets;
    }
    internal sealed class OperationalSnapshot
    {
        internal readonly List<Invoice> Invoices=new List<Invoice>();
        internal readonly List<MiscellaneousPurchaseDocument> MiscellaneousPurchases=new List<MiscellaneousPurchaseDocument>();
        internal readonly Dictionary<string,ProductVolume> Volumes=new Dictionary<string,ProductVolume>(StringComparer.Ordinal);
    }
    internal static class OperationalLedger
    {
        internal static OperationalSnapshot Read(bool includeDrafts=true,bool includeVolumes=false)
        {
            var snapshot=new OperationalSnapshot();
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
                    q.Transaction=tx;q.CommandText="SELECT InvoiceUid,COALESCE(AmountExact,CAST(Amount AS TEXT))"+(includeVolumes?",COALESCE(GrossWeightExact,CAST(GrossWeight AS TEXT)),COALESCE(BillableNetWeightExact,CAST(BillableNetWeight AS TEXT)),BasketCount,ProductName,BasketName":"")+" FROM InvoiceLines";
                    using(var r=q.ExecuteReader())while(r.Read())if(invoices.ContainsKey(r.GetString(0))){string uid=r.GetString(0);amounts.TryGetValue(uid,out decimal amount);amounts[uid]=amount+Decimal(r.GetValue(1));
                            if(!includeVolumes)continue;
                            string name=r.IsDBNull(5)?"":r.GetString(5),basket=r.IsDBNull(6)?"":r.GetString(6);string key=OperationalVolumeKey.Create(uid,name,basket);
                            if(!snapshot.Volumes.TryGetValue(key,out ProductVolume volume)){volume=new ProductVolume {InvoiceUid=uid,ProductName=name,BasketName=basket};snapshot.Volumes.Add(key,volume);}
                            volume.Gross+=Decimal(r.GetValue(2));volume.Net+=Decimal(r.GetValue(3));volume.Baskets=checked(volume.Baskets+Convert.ToInt64(r.GetValue(4),CultureInfo.InvariantCulture));
                        }
                }
                foreach(var amount in amounts){var aggregate=new InvoiceLine();aggregate.RestoreCalculatedValues(0,0,amount.Value);invoices[amount.Key].Lines.Add(aggregate);}
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;q.CommandText="SELECT InvoiceUid,Method,COALESCE(AmountExact,CAST(Amount AS TEXT)),PaymentDate,DueDate,ChequeNumber,TrackingCode,Notes,ConfirmationState FROM Payments ORDER BY Id";
                    using(var r=q.ExecuteReader())while(r.Read())if(invoices.TryGetValue(r.GetString(0),out Invoice invoice))
                        invoice.Payments.Add(new Payment{Method=r.IsDBNull(1)?"":r.GetString(1),Amount=Decimal(r.GetValue(2)),PaymentDate=r.IsDBNull(3)?(DateTime?)null:DateTime.Parse(r.GetString(3),CultureInfo.InvariantCulture),DueDate=r.IsDBNull(4)?(DateTime?)null:DateTime.Parse(r.GetString(4),CultureInfo.InvariantCulture),ChequeNumber=r.IsDBNull(5)?"":r.GetString(5),TrackingCode=r.IsDBNull(6)?"":r.GetString(6),Notes=r.IsDBNull(7)?"":r.GetString(7),ConfirmationState=r.GetString(8)});
                }
                foreach(BankTransactionAllocation allocation in BankTransactionLedgerService.LoadAllActiveAllocations(c,tx))
                    if(invoices.TryGetValue(allocation.InvoiceUid,out Invoice allocationInvoice))allocationInvoice.BankTransactionAllocations.Add(allocation);
                snapshot.MiscellaneousPurchases.AddRange(MiscellaneousPurchaseService.ReadAll(c,tx,includeDrafts));
                tx.Commit();
            }
            snapshot.Invoices.AddRange(invoices.Values);return snapshot;
        }
        private static decimal Decimal(object value)=>value==DBNull.Value?0m:decimal.Parse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture);
    }
}

using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
namespace MazandashtInvoiceStudio.Models {
 public class Customer { public int Id{get;set;} public string Code{get;set;} public string Name{get;set;} public string Phone{get;set;} public override string ToString()=>Name; }
 public class Product { public int Id{get;set;} public string Name{get;set;} public string BasketName{get;set;} public decimal BasketTareKg{get;set;} public decimal DefaultLossPercent{get;set;} public decimal DefaultPrice{get;set;} public override string ToString()=>Name+(string.IsNullOrWhiteSpace(BasketName)?"":" — "+BasketName); }
 public class InvoiceLine:INotifyPropertyChanged {
  string product="",basket=""; int count; decimal gross,tare,loss,price,net,billable,amount,roundUnit; string roundDirection="nearest";
  public string ProductName{get=>product;set{product=value;Changed();Recalculate();}} public string BasketName{get=>basket;set{basket=value;Changed();}}
  public int BasketCount{get=>count;set{count=Math.Max(0,value);Changed();Recalculate();}} public decimal GrossWeight{get=>gross;set{gross=Math.Max(0,value);Changed();Recalculate();}}
  public decimal TarePerBasket{get=>tare;set{tare=Math.Max(0,value);Changed();Recalculate();}} public decimal LossPercent{get=>loss;set{loss=Math.Max(0,value);Changed();Recalculate();}}
  public decimal Price{get=>price;set{price=Math.Max(0,value);Changed();Recalculate();}} public decimal NetWeight{get=>net;private set{net=value;Changed();}}
  public decimal BillableNetWeight{get=>billable;private set{billable=value;Changed();}} public decimal Amount{get=>amount;private set{amount=value;Changed();}}
  public decimal BasketTareTotal=>BasketCount*TarePerBasket; public decimal WeightBeforeLoss=>Math.Max(0,GrossWeight-BasketTareTotal); public decimal LossWeight=>WeightBeforeLoss*LossPercent/100m;
  public void SetRounding(decimal unit,string direction){roundUnit=Math.Max(0,unit);roundDirection=direction??"nearest";Recalculate();}
  public void Recalculate(){NetWeight=Math.Max(0,WeightBeforeLoss-LossWeight);if(roundUnit<=0)BillableNetWeight=NetWeight;else{decimal q=NetWeight/roundUnit;decimal n=roundDirection=="up"?Math.Ceiling(q):roundDirection=="down"?Math.Floor(q):Math.Round(q,0,MidpointRounding.AwayFromZero);BillableNetWeight=Math.Max(0,n*roundUnit);}Amount=BillableNetWeight*Price;Changed(nameof(BasketTareTotal));Changed(nameof(WeightBeforeLoss));Changed(nameof(LossWeight));}
  public event PropertyChangedEventHandler PropertyChanged; void Changed([CallerMemberName]string n=null)=>PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(n));
 }
 public class Payment { public string Method{get;set;}="نقدی"; public decimal Amount{get;set;} public DateTime PaymentDate{get;set;}=DateTime.Now; public string Bank{get;set;} public string TrackingCode{get;set;} public string ChequeNumber{get;set;} public DateTime? DueDate{get;set;} public string Notes{get;set;} }
 public class Invoice {
  public string Uid{get;set;}=Guid.NewGuid().ToString("N"); public string InvoiceNumber{get;set;} public DateTime IssueDate{get;set;}=DateTime.Today;
  public int CustomerId{get;set;} public string CustomerName{get;set;} public string CustomerCode{get;set;} public string CustomerPhone{get;set;}
  public decimal DiscountAmount{get;set;} public decimal ExtraCost{get;set;} public decimal RoundingUnit{get;set;} public string RoundingDirection{get;set;}="nearest"; public string Notes{get;set;} public string Status{get;set;}="پیش‌نویس";
  public ObservableCollection<InvoiceLine> Lines{get;set;}=new ObservableCollection<InvoiceLine>(); public ObservableCollection<Payment> Payments{get;set;}=new ObservableCollection<Payment>();
  public decimal Subtotal{get{decimal v=0;foreach(var x in Lines)v+=x.Amount;return v;}} public decimal Total=>Math.Max(0,Subtotal-DiscountAmount+ExtraCost);
  public decimal Paid{get{decimal v=0;foreach(var x in Payments)v+=x.Amount;return v;}} public decimal Balance=>Total-Paid;
  public decimal NetWeight{get{decimal v=0;foreach(var x in Lines)v+=x.BillableNetWeight;return v;}} public decimal RawNetWeight{get{decimal v=0;foreach(var x in Lines)v+=x.NetWeight;return v;}}
  public void ApplyRounding(){foreach(var l in Lines)l.SetRounding(RoundingUnit,RoundingDirection);}
 }
}

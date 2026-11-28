using System;using System.IO;using System.Text;using ClosedXML.Excel;using MazandashtInvoiceStudio.Models;
namespace MazandashtInvoiceStudio.Services {
 public static class ExcelArchive {
  public static string DefaultPath=>Path.Combine(Database.DataDirectory,"InvoiceArchive.xlsx");
  public static string EffectivePath{get{var p=Database.GetSetting("ArchivePath","");return string.IsNullOrWhiteSpace(p)?DefaultPath:p;}}
  public static void Upsert(Invoice x){var path=EffectivePath;var dir=Path.GetDirectoryName(path);if(string.IsNullOrWhiteSpace(dir))throw new InvalidOperationException("مسیر آرشیو معتبر نیست.");Directory.CreateDirectory(dir);
   using(var wb=File.Exists(path)?new XLWorkbook(path):new XLWorkbook()){var ws=wb.Worksheets.Contains("فاکتورها")?wb.Worksheet("فاکتورها"):wb.Worksheets.Add("فاکتورها");string[] h={"شناسه یکتا","شماره فاکتور","تاریخ","کد شخص","نام شخص","تلفن","تعداد اقلام","شرح اقلام","مجموع تعداد سبد","وزن باسکول","وزن سبد","وزن افت","وزن خالص خام","وزن خالص صورتحسابی","جمع اقلام","تخفیف","هزینه اضافی","مبلغ نهایی","مجموع پرداخت","مانده","وضعیت","توضیحات"};for(int i=0;i<h.Length;i++)ws.Cell(1,i+1).Value=h[i];
    int row=0;foreach(var r in ws.RowsUsed())if(r.RowNumber()>1&&r.Cell(1).GetString()==x.Uid){row=r.RowNumber();break;}if(row==0)row=Math.Max(2,(ws.LastRowUsed()?.RowNumber()??1)+1);
    decimal baskets=0,gross=0,tare=0,loss=0;var d=new StringBuilder();foreach(var l in x.Lines){baskets+=l.BasketCount;gross+=l.GrossWeight;tare+=l.BasketTareTotal;loss+=l.LossWeight;if(d.Length>0)d.Append(" | ");d.Append(l.ProductName).Append(" / ").Append(l.BasketName).Append(" / ").Append(l.BillableNetWeight.ToString("0.##")).Append(" kg");}
    object[] v={x.Uid,x.InvoiceNumber,x.IssueDate.ToString("yyyy/MM/dd"),x.CustomerCode,x.CustomerName,x.CustomerPhone,x.Lines.Count,d.ToString(),baskets,gross,tare,loss,x.RawNetWeight,x.NetWeight,x.Subtotal,x.DiscountAmount,x.ExtraCost,x.Total,x.Paid,x.Balance,x.Status,x.Notes};
    for(int i=0;i<v.Length;i++){var c=ws.Cell(row,i+1);if(v[i] is int)c.Value=(int)v[i];else if(v[i] is decimal)c.Value=(decimal)v[i];else c.Value=Convert.ToString(v[i]??"");}
    ws.Row(1).Style.Font.Bold=true;ws.Row(1).Style.Fill.BackgroundColor=XLColor.FromHtml("#E8EEF1");ws.SheetView.FreezeRows(1);ws.Column(1).Width=34;ws.Column(8).Width=60;ws.Column(22).Width=36;ws.Columns(2,22).AdjustToContents(1,Math.Max(1,row));ws.Style.Alignment.Vertical=XLAlignmentVerticalValues.Center;wb.SaveAs(path);}}
  public static int RebuildAll()
  {
   var items=new System.Collections.Generic.List<Invoice>();
   using(var c=Database.Open())using(var q=c.CreateCommand()){
    q.CommandText="SELECT Uid,InvoiceNumber,IssueDate,CustomerId,CustomerName,CustomerCode,CustomerPhone,DiscountAmount,ExtraCost,RoundingUnit,RoundingDirection,Notes,Status FROM Invoices ORDER BY IssueDate,InvoiceNumber";
    using(var z=q.ExecuteReader())while(z.Read())items.Add(new Invoice{Uid=z.GetString(0),InvoiceNumber=z.GetString(1),IssueDate=DateTime.Parse(z.GetString(2)),CustomerId=z.IsDBNull(3)?0:Convert.ToInt32(z[3]),CustomerName=z.GetString(4),CustomerCode=z.IsDBNull(5)?"":z.GetString(5),CustomerPhone=z.IsDBNull(6)?"":z.GetString(6),DiscountAmount=Convert.ToDecimal(z[7]),ExtraCost=Convert.ToDecimal(z[8]),RoundingUnit=Convert.ToDecimal(z[9]),RoundingDirection=z.GetString(10),Notes=z.IsDBNull(11)?"":z.GetString(11),Status=z.GetString(12)});
   }
   foreach(var x in items)using(var c=Database.Open()){
    using(var q=c.CreateCommand()){q.CommandText="SELECT ProductName,BasketName,BasketCount,GrossWeight,TarePerBasket,LossPercent,Price FROM InvoiceLines WHERE InvoiceUid=@u ORDER BY SortOrder";q.Parameters.AddWithValue("@u",x.Uid);using(var z=q.ExecuteReader())while(z.Read()){var l=new InvoiceLine{ProductName=z.IsDBNull(0)?"":z.GetString(0),BasketName=z.IsDBNull(1)?"":z.GetString(1),BasketCount=Convert.ToInt32(z[2]),GrossWeight=Convert.ToDecimal(z[3]),TarePerBasket=Convert.ToDecimal(z[4]),LossPercent=Convert.ToDecimal(z[5]),Price=Convert.ToDecimal(z[6])};l.SetRounding(x.RoundingUnit,x.RoundingDirection);x.Lines.Add(l);}}
    using(var q=c.CreateCommand()){q.CommandText="SELECT Method,Amount,PaymentDate,Bank,TrackingCode,ChequeNumber,DueDate,Notes FROM Payments WHERE InvoiceUid=@u";q.Parameters.AddWithValue("@u",x.Uid);using(var z=q.ExecuteReader())while(z.Read())x.Payments.Add(new Payment{Method=z.IsDBNull(0)?"":z.GetString(0),Amount=Convert.ToDecimal(z[1]),PaymentDate=DateTime.Parse(z.GetString(2)),Bank=z.IsDBNull(3)?"":z.GetString(3),TrackingCode=z.IsDBNull(4)?"":z.GetString(4),ChequeNumber=z.IsDBNull(5)?"":z.GetString(5),DueDate=z.IsDBNull(6)?(DateTime?)null:DateTime.Parse(z.GetString(6)),Notes=z.IsDBNull(7)?"":z.GetString(7)});}
   }
   xApply(items);return items.Count;
  }
  static void xApply(System.Collections.Generic.List<Invoice> items){foreach(var x in items){x.ApplyRounding();Upsert(x);}}

 }
}

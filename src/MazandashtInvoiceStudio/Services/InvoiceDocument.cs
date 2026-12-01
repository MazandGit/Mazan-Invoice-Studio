using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
namespace MazandashtInvoiceStudio.Services
{
    public static class InvoiceDocument
    {
        private sealed class Column
        {
            public string Title;public int Style;public double Width;public Func<InvoiceLine,string> Value;
        }
        public static string Money(Invoice i,decimal value)
        {
            if(!i.Options.ShowDecimals)value=Math.Round(value,0,MidpointRounding.AwayFromZero);
            return PersianText.Digits(value.ToString(i.Options.ShowDecimals?"#,0.############################":"#,0",CultureInfo.InvariantCulture));
        }
        private static string Percent(decimal value)=>PersianText.Digits(value.ToString("0.############################",CultureInfo.InvariantCulture));
        public static FlowDocument Build(Invoice i)
        {
            if(i.Options.KindUnconfirmed)throw new InvalidOperationException("نوع خرید یا فروش این سند قدیمی هنوز تعیین نشده است.");
            // Print formatting used to open a SQLite connection for every table cell. Cache each
            // setting once per document so large invoices do not perform thousands of tiny reads.
            var settingCache=new Dictionary<string,string>(StringComparer.Ordinal);
            Func<string,string,string> getSetting=(key,fallback)=>
            {
                if(!settingCache.TryGetValue(key,out string value)){value=Database.GetSetting(key,fallback);settingCache.Add(key,value);}
                return value;
            };
            Func<string,bool> flag=key=>bool.TryParse(getSetting(key,bool.TrueString),out bool value)?value:true;
            Func<string,double,double> numberSetting=(key,fallback)=>double.TryParse(getSetting(key,fallback.ToString(CultureInfo.InvariantCulture)),NumberStyles.Any,CultureInfo.InvariantCulture,out double value)?value:fallback;
            bool a5=getSetting("PrintPaper","A4")=="A5",mono=flag("PrintMonochrome");
            double width=a5?559.37:793.7,height=a5?793.7:1122.5,margin=Math.Max(8,Math.Min(22,numberSetting("PrintMarginMm",12)))*96/25.4;
            double usable=width-2*margin-2,fs=Math.Max(9,Math.Min(18,numberSetting("PrintFontSize",12)))*(a5?.85:1),padding=a5?2:Math.Max(2,Math.Min(8,numberSetting("PrintRowPadding",4)));
            double titleSize=Math.Max(14,Math.Min(28,numberSetting("PrintTitleFontSize",19)))*(a5?.85:1);
            var doc=new FlowDocument {PageWidth=width,PageHeight=height,PagePadding=new Thickness(margin),ColumnWidth=10000,FontFamily=new FontFamily("Tahoma"),FontSize=fs,Foreground=Brushes.Black,Background=Brushes.White,FlowDirection=FlowDirection.RightToLeft};
            string kind=i.Options.Kind=="purchase"?"فاکتور خرید":"فاکتور فروش",mode=i.Options.Kind=="sale"?(i.Options.SaleMode=="consignment"?"فروش امانی":"فروش نقدی / عادی"):"خرید کالا";
            var header=Table(usable*.28,usable*.45,usable*.27);var hr=new TableRow();header.RowGroups[0].Rows.Add(hr);
            var identity=new StackPanel {HorizontalAlignment=HorizontalAlignment.Center};identity.Children.Add(new Image {Source=new BitmapImage(new Uri("pack://application:,,,/MazandashtInvoiceStudio;component/Assets/Logo_MazanDasht.png")),Width=a5?75:100,Height=a5?53:68,Stretch=Stretch.Uniform});
            var imageCell=new TableCell(new BlockUIContainer(identity)){Padding=new Thickness(2)};hr.Cells.Add(imageCell);
            var brand=new TableCell();brand.Blocks.Add(P(i.Options.IssuerName,titleSize,true,TextAlignment.Center));brand.Blocks.Add(P(getSetting("IssuerSlogan","دقت در وزن، شفافیت در حساب"),fs-1,false,TextAlignment.Center));brand.Blocks.Add(P(kind+" — "+mode,fs+2,true,TextAlignment.Center));string subtitle=getSetting("IssuerSubtitle","");
            if(!string.IsNullOrWhiteSpace(subtitle) && subtitle!="فاکتور فروش / خرید")brand.Blocks.Add(P(subtitle,fs-1,false,TextAlignment.Center));
            hr.Cells.Add(brand);
            var meta=new TableCell();meta.Blocks.Add(P("شماره: "+i.InvoiceNumber,fs-1,true));meta.Blocks.Add(P("تاریخ: "+JalaliDate.Format(i.IssueDate),fs,true));meta.Blocks.Add(P("واحد مبالغ: "+i.Options.Currency,fs-1,true));hr.Cells.Add(meta);doc.Blocks.Add(header);
            var parties=Table(usable*.5,usable*.5);var pr=new TableRow();parties.RowGroups[0].Rows.Add(pr);
            string ourRole=i.Options.Kind=="purchase"?"خریدار":"فروشنده",partyRole=i.Options.Kind=="purchase"?"فروشنده":"خریدار";
            Cell(pr,ourRole+": "+i.Options.IssuerName+"\n"+i.Options.IssuerDetails,true,padding);
            Cell(pr,partyRole+": "+i.CustomerName+"    کد: "+i.CustomerCode+(!flag("PrintShowCustomerPhone") || string.IsNullOrWhiteSpace(i.CustomerPhone)?"":"\nتلفن: "+i.CustomerPhone)+(string.IsNullOrWhiteSpace(i.Options.PartyDetails)?"":"\n"+i.Options.PartyDetails),true,padding);doc.Blocks.Add(parties);
            var columns=new List<Column> {
                new Column {Title="ردیف",Style=-1,Width=42,Value=l=>l.RowNumber.ToString(CultureInfo.InvariantCulture)},
                new Column {Title="شرح کالا / نوع بار",Style=0,Width=180,Value=l=>l.ProductName+(string.IsNullOrWhiteSpace(l.BasketName)?"":" — "+l.BasketName)} };
            if(flag("PrintShowBasketCount"))columns.Add(new Column {Title="تعداد سبد",Style=2,Width=65,Value=l=>Money(i,l.BasketCount)});
            if(flag("PrintShowGrossWeight"))columns.Add(new Column {Title="وزن باسکول",Style=3,Width=90,Value=l=>Money(i,l.GrossWeight)});
            columns.Add(new Column {Title="وزن خالص",Style=6,Width=90,Value=l=>Money(i,l.BillableNetWeight)});
            if(flag("PrintShowUnitPrice"))columns.Add(new Column {Title="فی",Style=7,Width=90,Value=l=>Money(i,i.Options.CalculateDecimals?l.Price:decimal.Truncate(l.Price))});
            if(flag("PrintShowAmount"))columns.Add(new Column {Title="مبلغ ردیف",Style=8,Width=110,Value=l=>Money(i,l.Amount)});
            var defaultWidths=new double[]{42,180,65,90,90,90,110};
            string paperWidths=getSetting(a5?"PrintColumnWidthsA5":"PrintColumnWidthsA4","");
            var widths=PrintColumnLayout.Parse(paperWidths,defaultWidths);
            foreach(var c in columns)c.Width=widths[PrintColumnLayout.PaperIndex(c.Style)];
            var items=Table(columns.Select(c=>usable*c.Width/columns.Sum(x=>x.Width)).ToArray());items.Margin=new Thickness(0,8,0,0);var ih=new TableRow();items.RowGroups[0].Rows.Add(ih);
            foreach(var c in columns)
            {
                var cell=Cell(ih,c.Title,true,padding);Style(cell,i,c.Style,a5,mono,getSetting,numberSetting);
                cell.Background=mono?Brushes.LightGray:(Brush)new BrushConverter().ConvertFromString("#176B5B");
                cell.Foreground=mono?Brushes.Black:Brushes.White;
            }
            int index=0;foreach(var line in i.Lines.Where(l=>!string.IsNullOrWhiteSpace(l.ProductName)))
            {
                var r=new TableRow();items.RowGroups[0].Rows.Add(r);++index;
                foreach(var c in columns)
                {
                    var cell=Cell(r,c.Style==-1?PersianText.Digits(index.ToString(CultureInfo.InvariantCulture)):c.Value(line),false,padding);
                    Style(cell,i,c.Style,a5,mono,getSetting,numberSetting);
                    if(index%2==0)cell.Background=(Brush)new BrushConverter().ConvertFromString(mono?"#F5F5F5":"#F0F6F3");
                }
            }
            var sum=new TableRow();items.RowGroups[0].Rows.Add(sum);
            foreach(var c in columns)
            {
                string value=c.Style==-1?"جمع":c.Style==0?"جمع ستون‌ها":c.Style==2?Money(i,i.Lines.Sum(l=>l.BasketCount)):c.Style==3?Money(i,i.Lines.Sum(l=>l.GrossWeight)):c.Style==6?Money(i,i.NetWeight):c.Style==8?Money(i,i.Subtotal):"—";
                Style(Cell(sum,value,true,padding),i,c.Style,a5,mono,getSetting,numberSetting);
            }
            doc.Blocks.Add(items);
            var f=i.Financial;var totals=Table(usable*.53,usable*.17,usable*.30);totals.Margin=new Thickness(0,8,0,5);
            Action<string,string,decimal,bool> total=(label,percent,value,strong)=>{var row=new TableRow();totals.RowGroups[0].Rows.Add(row);Cell(row,label,strong,padding);Cell(row,percent,strong,padding);var amount=Cell(row,Money(i,value)+" "+i.Options.Currency,strong,padding);if(label=="کل صورت‌حساب" || label=="مبلغ قابل پرداخت"){amount.FontWeight=FontWeights.Bold;amount.FontSize=label=="مبلغ قابل پرداخت"?fs+3:fs+1;amount.BorderBrush=Brushes.Black;amount.BorderThickness=new Thickness(1.2);amount.Blocks.Add(P(PersianMoneyWords.Format(value,i.Options.Currency,i.Options.ShowDecimals),fs-1,true,TextAlignment.Center));}};
            total("کل صورت‌حساب","",f.Subtotal,true);total(i.Options.Kind=="purchase"?"تخفیف خرید":"تخفیف فروش",i.Options.DiscountMode=="percent"?Percent(i.Options.DiscountValue)+"٪":"",-f.Discount,false);
            total("مالیات بر ارزش افزوده",i.Options.TaxEnabled?Percent(i.Options.TaxPercent)+"٪":"غیرفعال",f.Tax,false);
            if(i.ExtraCost!=0)total(i.Options.ExtraTitle+" — "+Treatment(i.Options.ExtraTreatment),"",i.ExtraCost,false);
            if(i.Options.Freight!=0)total("کرایه خودرو — "+Treatment(i.Options.FreightTreatment),"",i.Options.Freight,false);
            if(f.RoundingDifference!=0)total("تعدیل گردکردن مبلغ","",f.RoundingDifference,false);
            total("مبلغ قابل پرداخت","",f.Payable,true);
            if(i.Options.ShowPayments)total(i.Options.Kind=="purchase"?"پرداخت به فروشنده":"دریافت از خریدار","",f.Paid,false);
            if(i.Balance==0m)
            {
                var settled=new TableRow();totals.RowGroups[0].Rows.Add(settled);Cell(settled,"تسویه",true,padding);Cell(settled,"",true,padding);Cell(settled,"",true,padding);
            }
            else total(BalanceLabel(i),"",Math.Abs(i.Balance),true);
            doc.Blocks.Add(totals);
            if(i.Options.Kind=="sale" && i.Options.SaleMode=="consignment")
            {
                doc.Blocks.Add(P("صورت صاحب بار: "+i.Options.OwnerName,fs,true));
                doc.Blocks.Add(P("فروش پس از تخفیف: "+Money(i,f.Subtotal-f.Discount)+" | کارمزد ("+Money(i,i.Options.CommissionPercent)+"٪): "+Money(i,f.Commission)+" | خالص صاحب بار: "+Money(i,f.OwnerSettlement)+" "+i.Options.Currency,fs-1,true));
            }
            if(i.Options.ShowPayments && flag("PrintShowPayments") && i.Payments.Count>0)
            {
                doc.Blocks.Add(P("ریز پرداخت‌ها",fs,true));var payments=Table(usable*.18,usable*.22,usable*.24,usable*.36);var h=new TableRow();payments.RowGroups[0].Rows.Add(h);foreach(string t in new[]{"روش","مبلغ","تاریخ شمسی","بانک / چک / پیگیری"})Cell(h,t,true,padding);
                foreach(var pay in i.Payments){var r=new TableRow();payments.RowGroups[0].Rows.Add(r);Cell(r,pay.Method,false,padding);Cell(r,Money(i,i.Options.CalculateDecimals?pay.Amount:decimal.Truncate(pay.Amount)),false,padding);Cell(r,JalaliDate.Format(pay.PaymentDate),false,padding);Cell(r,(pay.Bank??"")+" "+(pay.ChequeNumber??"")+" "+(pay.TrackingCode??""),false,padding);}doc.Blocks.Add(payments);
            }
            if(!i.Options.ShowDecimals || !i.Options.CalculateDecimals)doc.Blocks.Add(P(i.Options.CalculateDecimals?"اعشار فقط در نمایش پنهان است؛ محاسبات با دقت کامل انجام شده‌اند.":"اعشار در محاسبه وزن صورتحساب، فی و مبالغ حذف شده است؛ درصدها و وزن سبد دقیق هستند.",fs-2,false));
            if(!string.IsNullOrWhiteSpace(i.Notes) && flag("PrintShowNotes"))doc.Blocks.Add(P("توضیحات: "+i.Notes,fs-1,false));
            doc.Blocks.Add(P(ReceiptAcknowledgement(i)+" تحویل کالا به‌تنهایی به معنی تسویه مالی نیست.",fs-2,false));
            doc.Blocks.Add(P("تأیید مالی: "+BalanceText(i)+"؛ مبنای تسویه، پرداخت‌های ثبت‌شده و وصول قطعی اسناد است؛ ثبت چک به‌تنهایی گواه وصول نیست.",fs-2,false));
            if(flag("PrintShowSignatures"))doc.Blocks.Add(P(SignatureCaption(i)+" ....................     تاریخ: ....................\nتأیید مالی / امضای طرفین: ........................................",fs-1,false,TextAlignment.Center));
            doc.Blocks.Add(P(getSetting("FooterText","از اعتماد و همراهی شما سپاسگزاریم."),fs-1,false,TextAlignment.Center));return doc;
        }
        public static string BalanceLabel(Invoice i)=>InvoiceFinance.CounterpartyBalanceLabel(i.Options.Kind,i.Balance,i.Options.IssuerName,i.CustomerName);
        public static string BalanceText(Invoice i)=>i.Balance==0m?"تسویه":BalanceLabel(i)+": "+Money(i,Math.Abs(i.Balance))+" "+i.Options.Currency;
        private static string ReceiptAcknowledgement(Invoice i)
        {
            string issuer=string.IsNullOrWhiteSpace(i.Options.IssuerName)?"مازندشت":i.Options.IssuerName.Trim();
            string party=string.IsNullOrWhiteSpace(i.CustomerName)?"................................":i.CustomerName.Trim();
            return i.Options.Kind=="purchase"
                ? "اینجانب "+issuer+" به‌عنوان خریدار، پس از بازبینی ردیف‌ها و ملاحظات این صورتحساب، اقلام مندرج را از "+party+" (فروشنده) صحیح و سالم تحویل گرفتم و مشخصات ثبت‌شده را می‌پذیرم."
                : "اینجانب "+party+" به‌عنوان خریدار، پس از بازبینی ردیف‌ها و ملاحظات این صورتحساب، محموله مندرج را از "+issuer+" (فروشنده) صحیح و سالم تحویل گرفتم و مشخصات ثبت‌شده را می‌پذیرم.";
        }
        private static string SignatureCaption(Invoice i)=>i.Options.Kind=="purchase"?"نام و امضای خریدار / تحویل‌گیرنده ("+(string.IsNullOrWhiteSpace(i.Options.IssuerName)?"مازندشت":i.Options.IssuerName)+")":"نام و امضای خریدار / تحویل‌گیرنده ("+(string.IsNullOrWhiteSpace(i.CustomerName)?"طرف حساب":i.CustomerName)+")";
        private static void Style(TableCell cell,Invoice i,int column,bool a5,bool mono,Func<string,string,string> getSetting,Func<string,double,double> numberSetting)
        {
            string key="Column."+i.Options.Kind+"."+(column<0?9:column)+".";cell.FontFamily=new FontFamily(getSetting(key+"font","Tahoma"));cell.FontSize=Math.Max(8,Math.Min(24,numberSetting(key+"size",numberSetting("PrintFontSize",12))*(a5?.85:1)));if(!mono)cell.Foreground=(Brush)new BrushConverter().ConvertFromString(getSetting(key+"color","#172536"));
        }
        private static string Treatment(string v)=>v=="buyer"?"افزوده به خریدار":v=="owner"?"کسر از صاحب بار":"ثبت بدون اثر در حساب";
        private static Paragraph P(string text,double size,bool bold,TextAlignment alignment=TextAlignment.Right)=>new Paragraph(new Run(PersianText.Digits(text??""))){FontSize=Math.Max(8,size),FontWeight=bold?FontWeights.Bold:FontWeights.Normal,Margin=new Thickness(0,3,0,3),TextAlignment=alignment};
        private static Table Table(params double[] widths){var t=new Table {CellSpacing=0};foreach(double w in widths)t.Columns.Add(new TableColumn {Width=new GridLength(w)});t.RowGroups.Add(new TableRowGroup());return t;}
        private static TableCell Cell(TableRow row,string text,bool strong,double padding)
        {var paragraph=P(text,12,strong,TextAlignment.Center);paragraph.ClearValue(TextElement.FontSizeProperty);var c=new TableCell(paragraph){Padding=new Thickness(padding),BorderBrush=Brushes.Gray,BorderThickness=new Thickness(.35),Background=strong?Brushes.LightGray:Brushes.White};row.Cells.Add(c);return c;}
        public static FlowDocument SinglePage(Invoice invoice){var d=Build(invoice);var p=((IDocumentPaginatorSource)d).DocumentPaginator;p.ComputePageCount();if(p.PageCount!=1)throw new InvalidOperationException("فاکتور در یک صفحه جا نمی‌شود؛ A4 انتخاب کنید یا اندازه فونت/تعداد اقلام/متن را کاهش دهید. هیچ بخشی حذف نشده است.");return d;}
    }
}

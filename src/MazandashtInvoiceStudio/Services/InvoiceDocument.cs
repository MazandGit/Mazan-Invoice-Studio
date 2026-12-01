using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Data;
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
        private static bool Flag(string key,bool fallback=true)=>bool.TryParse(Database.GetSetting(key,fallback.ToString()),out bool x)?x:fallback;
        private static double Setting(string key,double fallback)=>double.TryParse(Database.GetSetting(key,fallback.ToString(CultureInfo.InvariantCulture)),NumberStyles.Any,CultureInfo.InvariantCulture,out double x)?x:fallback;
        public static string Money(Invoice i,decimal value)
        {
            if(!i.Options.ShowDecimals)value=Math.Round(value,0,MidpointRounding.AwayFromZero);
            return PersianText.Digits(value.ToString(i.Options.ShowDecimals?"#,0.############################":"#,0",CultureInfo.InvariantCulture));
        }
        public static FlowDocument Build(Invoice i)
        {
            if(i.Options.KindUnconfirmed)throw new InvalidOperationException("نوع خرید یا فروش این سند قدیمی هنوز تعیین نشده است.");
            bool a5=Database.GetSetting("PrintPaper","A4")=="A5",mono=Flag("PrintMonochrome");
            double width=a5?559.37:793.7,height=a5?793.7:1122.5,margin=Math.Max(8,Math.Min(22,Setting("PrintMarginMm",12)))*96/25.4;
            double usable=width-2*margin-2,fs=Math.Max(9,Math.Min(18,Setting("PrintFontSize",12)))*(a5?.85:1),padding=a5?2:Math.Max(2,Math.Min(8,Setting("PrintRowPadding",4)));
            double titleSize=Math.Max(14,Math.Min(28,Setting("PrintTitleFontSize",19)))*(a5?.85:1);
            var doc=new FlowDocument {PageWidth=width,PageHeight=height,PagePadding=new Thickness(margin),ColumnWidth=10000,FontFamily=AppTypography.Resolve(),FontSize=fs,Foreground=Brushes.Black,Background=Brushes.White,FlowDirection=FlowDirection.RightToLeft};
            string kind=i.Options.Kind=="purchase"?"فاکتور خرید":"فاکتور فروش",mode=i.Options.Kind=="sale"?(i.Options.SaleMode=="consignment"?"فروش امانی":"فروش نقدی / عادی"):"خرید کالا";
            bool purchase=i.Options.Kind=="purchase";
            var header=Table(usable*.24,usable*.52,usable*.24);var hr=new TableRow();header.RowGroups[0].Rows.Add(hr);
            var identity=new StackPanel {HorizontalAlignment=HorizontalAlignment.Center};identity.Children.Add(new Image {Source=new BitmapImage(new Uri("pack://application:,,,/MazandashtInvoiceStudio;component/Assets/Logo_MazanDasht.png")),Width=a5?75:100,Height=a5?53:68,Stretch=Stretch.Uniform});
            var imageCell=new TableCell(new BlockUIContainer(identity)){Padding=new Thickness(2)};if(!purchase)hr.Cells.Add(imageCell);
            var brand=new TableCell();brand.Blocks.Add(P(i.Options.IssuerName,titleSize,true,TextAlignment.Center));brand.Blocks.Add(P(Database.GetSetting("IssuerSlogan","دقت در وزن، شفافیت در حساب"),fs-1,false,TextAlignment.Center));brand.Blocks.Add(P(Database.GetSetting(purchase?"PurchasePrintTitle":"SalePrintTitle",kind)+" — "+mode,fs+2,true,TextAlignment.Center));string subtitle=Database.GetSetting("IssuerSubtitle","");
            if(!string.IsNullOrWhiteSpace(subtitle) && subtitle!="فاکتور فروش / خرید")brand.Blocks.Add(P(subtitle,fs-1,false,TextAlignment.Center));
            if(!purchase)hr.Cells.Add(brand);
            var meta=new TableCell();meta.Blocks.Add(P("شماره: "+i.InvoiceNumber,fs-1,true));meta.Blocks.Add(P("تاریخ: "+JalaliDate.Format(i.IssueDate),fs,true));meta.Blocks.Add(P("واحد مبالغ: "+i.Options.Currency,fs-1,true));meta.Blocks.Add(P("نسخه مالی: "+(i.SettlementRevision==0?"ثبت اولیه":i.SettlementRevision.ToString(CultureInfo.InvariantCulture)),fs-2,false));if(purchase){hr.Cells.Add(meta);hr.Cells.Add(brand);hr.Cells.Add(imageCell);}else hr.Cells.Add(meta);
            doc.Blocks.Add(header);
            var parties=Table(usable*(purchase?.60:.40),usable*(purchase?.40:.60));var pr=new TableRow();parties.RowGroups[0].Rows.Add(pr);
            string ourRole=i.Options.Kind=="purchase"?"خریدار":"فروشنده",partyRole=i.Options.Kind=="purchase"?"فروشنده":"خریدار";
            string issuer=ourRole+": "+i.Options.IssuerName+"\n"+i.Options.IssuerDetails;
            string party=partyRole+": "+i.CustomerName+"    کد: "+i.CustomerCode+(!Flag("PrintShowCustomerPhone") || string.IsNullOrWhiteSpace(i.CustomerPhone)?"":"\nتلفن: "+i.CustomerPhone)+(string.IsNullOrWhiteSpace(i.Options.PartyDetails)?"":"\n"+i.Options.PartyDetails);
            Cell(pr,purchase?party:issuer,true,padding);Cell(pr,purchase?issuer:party,true,padding);doc.Blocks.Add(parties);
            var columns=new List<Column> {
                new Column {Title="ردیف",Style=-1,Width=42,Value=l=>l.RowNumber.ToString(CultureInfo.InvariantCulture)},
                new Column {Title="شرح کالا / نوع بار",Style=0,Width=180,Value=l=>l.ProductName+(string.IsNullOrWhiteSpace(l.BasketName)?"":"\nسبد: "+l.BasketName)+(Flag("PrintShowLossPercent")?" · افت: "+PersianText.Digits(l.LossPercent.ToString("0.############################",CultureInfo.InvariantCulture).Replace('.','٫'))+"٪":"")} };
            if(Flag("PrintShowBasketCount"))columns.Add(new Column {Title="تعداد سبد",Style=2,Width=65,Value=l=>Money(i,l.BasketCount)});
            if(Flag("PrintShowGrossWeight"))columns.Add(new Column {Title="وزن باسکول",Style=3,Width=90,Value=l=>Money(i,l.GrossWeight)});
            columns.Add(new Column {Title="وزن خالص",Style=6,Width=90,Value=l=>Money(i,l.BillableNetWeight)});
            if(Flag("PrintShowUnitPrice"))columns.Add(new Column {Title="فی",Style=7,Width=90,Value=l=>Money(i,i.Options.CalculateDecimals?l.Price:decimal.Truncate(l.Price))});
            if(Flag("PrintShowAmount"))columns.Add(new Column {Title="مبلغ ردیف",Style=8,Width=110,Value=l=>Money(i,l.Amount)});
            var defaultWidths=new double[]{42,180,65,90,90,90,110};
            string paperWidths=Database.GetSetting(a5?"PrintColumnWidthsA5":"PrintColumnWidthsA4","");
            var widths=PrintColumnLayout.Parse(paperWidths,defaultWidths);
            foreach(var c in columns)c.Width=widths[PrintColumnLayout.PaperIndex(c.Style)];
            var items=Table(columns.Select(c=>usable*c.Width/columns.Sum(x=>x.Width)).ToArray());items.Margin=new Thickness(0,8,0,0);var ih=new TableRow();items.RowGroups[0].Rows.Add(ih);
            foreach(var c in columns)
            {
                var cell=Cell(ih,c.Title,true,padding);Style(cell,i,c.Style,a5,mono);
                cell.Background=mono?Brushes.LightGray:(Brush)new BrushConverter().ConvertFromString(purchase?"#284F78":"#176B5B");
                cell.Foreground=mono?Brushes.Black:Brushes.White;
            }
            int index=0;foreach(var line in i.Lines.Where(l=>!string.IsNullOrWhiteSpace(l.ProductName)))
            {
                var r=new TableRow();items.RowGroups[0].Rows.Add(r);++index;
                foreach(var c in columns)
                {
                    var cell=Cell(r,c.Style==-1?PersianText.Digits(index.ToString(CultureInfo.InvariantCulture)):c.Value(line),false,padding);
                    Style(cell,i,c.Style,a5,mono);
                    if(index%2==0)cell.Background=(Brush)new BrushConverter().ConvertFromString(mono?"#F5F5F5":"#F0F6F3");
                }
            }
            var sum=new TableRow();items.RowGroups[0].Rows.Add(sum);
            foreach(var c in columns)
            {
                string value=c.Style==-1?"جمع":c.Style==0?"جمع ستون‌ها":c.Style==2?Money(i,i.Lines.Sum(l=>l.BasketCount)):c.Style==3?Money(i,i.Lines.Sum(l=>l.GrossWeight)):c.Style==6?Money(i,i.NetWeight):c.Style==8?Money(i,i.Subtotal):"—";
                Style(Cell(sum,value,true,padding),i,c.Style,a5,mono);
            }
            doc.Blocks.Add(items);
            var f=i.Financial;var totals=Table(usable*.53,usable*.17,usable*.30);totals.Margin=new Thickness(0,8,0,5);
            Action<string,string,decimal,bool> total=(label,percent,value,strong)=>{var row=new TableRow();totals.RowGroups[0].Rows.Add(row);Cell(row,label,strong,padding);Cell(row,percent,strong,padding);var amount=Cell(row,Money(i,value)+" "+i.Options.Currency,strong,padding);if(label=="کل صورت‌حساب" || label=="مبلغ قابل پرداخت"){amount.FontWeight=FontWeights.Bold;amount.FontSize=label=="مبلغ قابل پرداخت"?fs+3:fs+1;amount.BorderBrush=Brushes.Black;amount.BorderThickness=new Thickness(1.2);}};
            total("کل صورت‌حساب","",f.Subtotal,true);if(f.Discount!=0)total("تخفیف","",f.Discount,false);
            if(i.Options.TaxEnabled)total("مالیات بر ارزش افزوده",i.Options.TaxEnabled?Money(i,i.Options.TaxPercent)+"٪":"غیرفعال",f.Tax,false);
            if(i.ExtraCost!=0)total(i.Options.ExtraTitle+" — "+Treatment(i.Options.ExtraTreatment),"",i.ExtraCost,false);
            if(i.Options.Freight!=0)total("کرایه خودرو — "+Treatment(i.Options.FreightTreatment),"",i.Options.Freight,false);
            if(f.RoundingDifference!=0)total("تعدیل گردکردن مبلغ","",f.RoundingDifference,false);
            total("مبلغ قابل پرداخت","",f.Payable,true);
            if(i.Options.ShowPayments){total(i.Options.Kind=="purchase"?"پرداخت به فروشنده":"دریافت از خریدار","",f.Paid,false);total(BalanceLabel(i),"",Math.Abs(f.Balance),true);}
            doc.Blocks.Add(totals);doc.Blocks.Add(P("به حروف: "+PersianMoneyWords.Format(f.Payable,i.Options.Currency,i.Options.ShowDecimals),fs-1,true));
            if(i.Options.Kind=="sale" && i.Options.SaleMode=="consignment")
            {
                doc.Blocks.Add(P("صورت صاحب بار: "+i.Options.OwnerName,fs,true));
                doc.Blocks.Add(P("فروش پس از تخفیف: "+Money(i,f.Subtotal-f.Discount)+" | کارمزد ("+Money(i,i.Options.CommissionPercent)+"٪): "+Money(i,f.Commission)+" | خالص صاحب بار: "+Money(i,f.OwnerSettlement)+" "+i.Options.Currency,fs-1,true));
            }
            if(i.Options.ShowPayments && Flag("PrintShowPayments") && i.Payments.Count>0)
            {
                doc.Blocks.Add(P("ریز پرداخت‌ها — "+(purchase?"پرداخت به فروشنده":"دریافت از خریدار"),fs,true));
                var payments=Table(usable*.12,usable*.15,usable*.15,usable*.15,usable*.23,usable*.20);
                var h=new TableRow();payments.RowGroups[0].Rows.Add(h);
                foreach(string t in new[]{"روش","مبلغ","سررسید چک","پرداخت / وصول","بانک / شماره چک / پیگیری","وضعیت"})Cell(h,t,true,padding);
                foreach(var pay in i.Payments)
                {
                    var r=new TableRow();payments.RowGroups[0].Rows.Add(r);
                    Cell(r,pay.Method,false,padding);Cell(r,Money(i,i.Options.CalculateDecimals?pay.Amount:decimal.Truncate(pay.Amount)),false,padding);
                    Cell(r,pay.DueDate.HasValue?JalaliDate.Format(pay.DueDate.Value):"—",false,padding);
                    Cell(r,pay.PaymentDate.HasValue?JalaliDate.Format(pay.PaymentDate.Value):"ثبت نشده",false,padding);
                    Cell(r,(pay.Bank??"")+"\n"+(pay.ChequeNumber??"")+" "+(pay.TrackingCode??""),false,padding);
                    Cell(r,pay.StateLabel,false,padding);
                }
                doc.Blocks.Add(payments);
                if(i.Payments.Any(pay=>pay.ConfirmationState=="legacy"))doc.Blocks.Add(P("مبالغ دارای «ثبت قدیمی» برای حفظ سابقه در مانده لحاظ شده‌اند؛ این برچسب، تأیید جدید وصول نیست و نیازمند تطبیق است.",fs-2,false));
                decimal pending=i.Payments.Where(pay=>!pay.IsConfirmed).Sum(pay=>pay.Amount);
                if(pending>0)doc.Blocks.Add(P("اسناد در انتظار پرداخت / وصول: "+Money(i,pending)+" "+i.Options.Currency+" — در پرداخت قطعی لحاظ نشده‌اند.",fs-1,true));

            }
            if(!i.Options.ShowDecimals || !i.Options.CalculateDecimals)doc.Blocks.Add(P(i.Options.CalculateDecimals?"اعشار فقط در نمایش پنهان است؛ محاسبات با دقت کامل انجام شده‌اند.":"اعشار در محاسبه وزن صورتحساب، فی و مبالغ حذف شده است؛ درصدها و وزن سبد دقیق هستند.",fs-2,false));
            if(!string.IsNullOrWhiteSpace(i.Notes) && Flag("PrintShowNotes"))doc.Blocks.Add(P("توضیحات: "+i.Notes,fs-1,false));
            if(Flag("PrintShowSignatures"))
            {
                var consent=Table(usable*.50,usable*.50);consent.Margin=new Thickness(0,12,0,8);
                var row=new TableRow();consent.RowGroups[0].Rows.Add(row);
                var goods=new TableCell {Padding=new Thickness(10),BorderBrush=Brushes.Gray,BorderThickness=new Thickness(.7)};
                goods.Blocks.Add(P("بررسی فاکتور و تحویل / دریافت کالا",fs-1,true));
                goods.Blocks.Add(P(ReceiptWording.Goods(i.Options.Kind),fs-2,false));
                goods.Blocks.Add(P(ReceiptWording.GoodsCaveat,fs-2,false));
                goods.Blocks.Add(P("فاکتور: "+i.InvoiceNumber+" · نسخه مالی: "+(i.SettlementRevision==0?"ثبت اولیه":i.SettlementRevision.ToString(CultureInfo.InvariantCulture)),fs-2,true));
                goods.Blocks.Add(P("مغایرت / توضیح: ........................................\nنام، سمت و تاریخ: ........................................",fs-1,false));
                foreach(string signer in new[]{"خریدار / تحویل‌گیرنده","فروشنده / تحویل‌دهنده"})
                {
                    var space=P("امضای "+signer+":",fs-1,false);space.Margin=new Thickness(0,5,0,24);goods.Blocks.Add(space);
                }
                row.Cells.Add(goods);
                var financial=new TableCell {Padding=new Thickness(10),BorderBrush=Brushes.Gray,BorderThickness=new Thickness(.7)};
                financial.Blocks.Add(P("تأیید جداگانهٔ پرداخت‌ها و دریافت‌ها",fs-1,true));
                financial.Blocks.Add(P(i.Options.ShowPayments && Flag("PrintShowPayments")?ReceiptWording.Payments:"جزئیات پرداخت در این نسخه چاپ نشده است؛ تأیید پرداخت یا تسویه باید در رسید مالی جداگانه انجام شود.",fs-2,false));
                financial.Blocks.Add(P("نام و تاریخ تأیید: ........................................",fs-1,false));
                foreach(string signer in new[]{"پرداخت‌کننده","دریافت‌کننده"})
                {
                    var space=P("امضای "+signer+":",fs-1,false);space.Margin=new Thickness(0,5,0,24);financial.Blocks.Add(space);
                }
                row.Cells.Add(financial);doc.Blocks.Add(consent);
            }
            doc.Blocks.Add(P(Database.GetSetting("FooterText","از اعتماد و همراهی شما سپاسگزاریم."),fs-1,false,TextAlignment.Center));return doc;
        }
        public static string BalanceLabel(Invoice i)=>i.Balance==0?"تسویه — مانده صفر":i.Options.Kind=="purchase"?(i.Balance>0?"بدهی ما به فروشنده":"طلب ما از فروشنده"):(i.Balance>0?"بدهی خریدار":"بستانکاری خریدار");
        private static void Style(TableCell cell,Invoice i,int column,bool a5,bool mono)
        {
            string key="Column."+i.Options.Kind+"."+(column<0?9:column)+".";cell.FontFamily=AppTypography.Resolve(Database.GetSetting(key+"font","Vazirmatn"));cell.FontSize=Math.Max(8,Math.Min(24,Setting(key+"size",Setting("PrintFontSize",12))*(a5?.85:1)));if(!mono)cell.Foreground=(Brush)new BrushConverter().ConvertFromString(Database.GetSetting(key+"color","#172536"));
        }
        private static string Treatment(string v)=>v=="buyer"?"افزوده به خریدار":v=="owner"?"کسر از صاحب بار":"ثبت بدون اثر در حساب";
        private sealed class PrintLeading : IValueConverter
        {
            public object Convert(object value,Type targetType,object parameter,CultureInfo culture)=>Math.Max(12,System.Convert.ToDouble(value,CultureInfo.InvariantCulture)*1.45);
            public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)=>Binding.DoNothing;
        }
        private static readonly PrintLeading Leading=new PrintLeading();
        private static Paragraph P(string text,double size,bool bold,TextAlignment alignment=TextAlignment.Right)
        {
            var p=new Paragraph(new Run(PersianText.Digits(text??""))) {FontSize=Math.Max(8,size),FontWeight=bold?FontWeights.Bold:FontWeights.Normal,Margin=new Thickness(0,3,0,3),TextAlignment=alignment,LineStackingStrategy=LineStackingStrategy.BlockLineHeight};
            // Bundled Persian fonts have generous default metrics. Keep readable leading tied to the actual inherited/custom font size.
            p.SetBinding(Block.LineHeightProperty,new Binding("FontSize") {Source=p,Converter=Leading});
            return p;
        }
        private static Table Table(params double[] widths){var t=new Table {CellSpacing=0};foreach(double w in widths)t.Columns.Add(new TableColumn {Width=new GridLength(w)});t.RowGroups.Add(new TableRowGroup());return t;}
        private static TableCell Cell(TableRow row,string text,bool strong,double padding)
        {var paragraph=P(text,12,strong,TextAlignment.Center);paragraph.ClearValue(TextElement.FontSizeProperty);var c=new TableCell(paragraph){Padding=new Thickness(padding),BorderBrush=Brushes.Gray,BorderThickness=new Thickness(.35),Background=strong?Brushes.LightGray:Brushes.White};row.Cells.Add(c);return c;}
        public static FlowDocument Printable(Invoice invoice)
        {
            var document=Build(invoice);
            var paginator=((IDocumentPaginatorSource)document).DocumentPaginator;paginator.ComputePageCount();
            if(paginator.PageCount<1)throw new InvalidOperationException("صفحهٔ قابل چاپ تولید نشد.");
            return document;
        }
    }
}

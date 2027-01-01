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
        private sealed class PrintColumnStyle
        {
            public FontFamily FontFamily;public double FontSize;public Brush Foreground;
        }
        private static readonly Brush PurchaseAccent=FrozenBrush(40,79,120);
        private static readonly Brush SaleAccent=FrozenBrush(23,107,91);
        private static readonly Brush PurchaseTint=FrozenBrush(240,246,252);
        private static readonly Brush SaleTint=FrozenBrush(239,247,243);
        private static readonly Brush FinanceTint=FrozenBrush(246,248,250);
        private static readonly Brush PendingPaymentTint=FrozenBrush(255,241,184);
        private static readonly Brush PendingPaymentText=FrozenBrush(61,48,4);
        private static readonly Brush PendingPaymentStroke=FrozenBrush(166,125,16);
        private static readonly Brush MutedText=FrozenBrush(81,101,119);
        private static readonly Brush NeutralBorder=FrozenBrush(202,213,222);
        private static readonly Brush ColorAlternateRow=FrozenBrush(240,246,243);
        private static readonly Brush MonoAlternateRow=FrozenBrush(245,245,245);
        private static Brush FrozenBrush(byte red,byte green,byte blue)
        {var brush=new SolidColorBrush(Color.FromRgb(red,green,blue));brush.Freeze();return brush;}
        private static bool Flag(string key,bool fallback=true)=>bool.TryParse(Database.GetSetting(key,fallback.ToString()),out bool x)?x:fallback;
        private static double Setting(string key,double fallback)=>PrintLayout.ProfileNumber(key,fallback);
        private static Brush ResolveBrush(string value,Brush fallback)
        {try{var brush=(Brush)new BrushConverter().ConvertFromString(value);if(brush.CanFreeze)brush.Freeze();return brush;}catch{return fallback;}}
        public static string Money(Invoice i,decimal value)
        {
            if(!i.Options.ShowDecimals)value=Math.Round(value,0,MidpointRounding.AwayFromZero);
            return PersianText.Digits(value.ToString(i.Options.ShowDecimals?"#,0.############################":"#,0",CultureInfo.InvariantCulture));
        }
        private static string ExactWeight(decimal value)=>PersianText.Digits(value.ToString("#,0.############################",CultureInfo.InvariantCulture).Replace('.','٫'));
        public static FlowDocument Build(Invoice i)=>BuildAt(i,DateTimeOffset.UtcNow);
        private static FlowDocument BuildAt(Invoice i,DateTimeOffset printedAt)
        {
            if(i.Options.KindUnconfirmed)throw new InvalidOperationException("نوع خرید یا فروش این سند قدیمی هنوز تعیین نشده است.");
            string paperName=Database.GetSetting("PrintPaper","A4");
            bool a5=paperName=="A5",a4=paperName=="A4",mono=Flag("PrintMonochrome");
            var paper=PrintLayout.Paper();
            double width=paper.Width,height=paper.Height,margin=Math.Max(8,Math.Min(22,Setting("PrintMarginMm",12)))*96/25.4;
            double printFontSize=Setting("PrintFontSize",12);
            double usable=width-2*margin-2,fs=Math.Max(8,Math.Min(18,printFontSize))*(a5?.85:1),padding=Math.Max(0,Math.Min(8,Setting("PrintRowPadding",2)));
            double titleSize=Math.Max(14,Math.Min(28,Setting("PrintTitleFontSize",19)))*(a5?.85:1);
            var doc=new FlowDocument {PageWidth=width,PageHeight=height,PagePadding=new Thickness(margin),ColumnWidth=10000,FontFamily=AppTypography.Resolve(),FontSize=fs,Foreground=Brushes.Black,Background=Brushes.White,FlowDirection=FlowDirection.RightToLeft};
            string kind=i.Options.Kind=="purchase"?"فاکتور خرید":"فاکتور فروش",mode=i.Options.Kind=="sale"?(i.Options.SaleMode=="consignment"?"فروش امانی":i.Options.SaleMode=="settlement"?"فروش با صافی":"فروش نقدی / عادی"):"خرید کالا";
            bool purchase=i.Options.Kind=="purchase";
            bool settlementSale=!purchase && i.Options.SaleMode=="settlement";
            var header=Table(usable*.24,usable*.52,usable*.24);var hr=new TableRow();header.RowGroups[0].Rows.Add(hr);
            var identity=new StackPanel {HorizontalAlignment=HorizontalAlignment.Center};identity.Children.Add(new Image {Source=new BitmapImage(new Uri("pack://application:,,,/MazandashtInvoiceStudio;component/Assets/Logo_MazanDasht.png")),Width=a5?75:a4?120:100,Height=a5?53:a4?82:68,Stretch=Stretch.Uniform});
            var imageCell=new TableCell(new BlockUIContainer(identity)){Padding=new Thickness(2)};if(!purchase)hr.Cells.Add(imageCell);
            string issuerName=string.IsNullOrWhiteSpace(i.Options.IssuerName)?Database.GetSetting("IssuerName","مازندشت"):i.Options.IssuerName.Trim();
            string issuerDetails=BuildIssuerDetails(i.Options.IssuerDetails);
            var brand=new TableCell();brand.Blocks.Add(P(issuerName,titleSize,true,TextAlignment.Center));brand.Blocks.Add(P(Database.GetSetting("IssuerSlogan","دقت در وزن، شفافیت در حساب"),fs-1,false,TextAlignment.Center));
            string introduction=Database.GetSetting("IssuerDescription","همراه شما در خرید و فروش شفاف و دقیق محصولات کشاورزی.");
            if(!string.IsNullOrWhiteSpace(introduction))brand.Blocks.Add(P(introduction,fs-2,false,TextAlignment.Center));
            brand.Blocks.Add(P(Database.GetSetting(purchase?"PurchasePrintTitle":"SalePrintTitle",kind)+(i.Options.Kind=="sale" && i.Options.SaleMode!="cash"?" · "+mode:""),fs+2,true,TextAlignment.Center));string subtitle=Database.GetSetting("IssuerSubtitle","");
            if(!string.IsNullOrWhiteSpace(subtitle) && subtitle!="فاکتور فروش / خرید")brand.Blocks.Add(P(subtitle,fs-1,false,TextAlignment.Center));
            if(!string.IsNullOrWhiteSpace(issuerDetails))brand.Blocks.Add(P(issuerDetails,fs-2,false,TextAlignment.Center));
            if(!purchase)hr.Cells.Add(brand);
            var meta=new TableCell();meta.Blocks.Add(Meta("شماره",i.InvoiceNumber,fs-1,true));meta.Blocks.Add(Meta("تاریخ",JalaliDate.Format(i.IssueDate),fs,true));meta.Blocks.Add(P("واحد مبالغ: "+i.Options.Currency,fs-1,true));meta.Blocks.Add(P("نسخه مالی: "+(i.SettlementRevision==0?"ثبت اولیه":i.SettlementRevision.ToString(CultureInfo.InvariantCulture)),fs-2,false));if(purchase){hr.Cells.Add(meta);hr.Cells.Add(brand);hr.Cells.Add(imageCell);}else hr.Cells.Add(meta);
            doc.Blocks.Add(header);
            meta.Blocks.Add(Meta("زمان چاپ (تهران)",PrintLayout.Stamp(printedAt),fs-2,false));
            var parties=Table(usable*.50,usable*.50);parties.Margin=new Thickness(0,7,0,4);var pr=new TableRow();parties.RowGroups[0].Rows.Add(pr);
            string ourRole=i.Options.Kind=="purchase"?"خریدار":"فروشنده",partyRole=i.Options.Kind=="purchase"?"فروشنده":"خریدار";
            Brush partyAccent=mono?Brushes.Black:(purchase?PurchaseAccent:SaleAccent);
            Brush partyTint=mono?Brushes.White:(purchase?PurchaseTint:SaleTint);
            string partyPhone=Flag("PrintShowCustomerPhone")?i.CustomerPhone:"";
            if(SamePartyName(i.CustomerName,issuerName))
            {
                string combinedDetails=CombineDetails(issuerDetails,i.Options.PartyDetails);
                pr.Cells.Add(PartyCard("خریدار و فروشنده",issuerName,i.CustomerCode,partyPhone,combinedDetails,partyAccent,partyTint,fs,padding));
            }
            else
            {
                // In an RTL document the first cell is the prominent, right-hand card.
                // Put the counterparty first: seller on purchase invoices, buyer on sales invoices.
                pr.Cells.Add(PartyCard(partyRole,i.CustomerName,i.CustomerCode,partyPhone,i.Options.PartyDetails,partyAccent,partyTint,fs,padding));
                pr.Cells.Add(PartyCard(ourRole,issuerName,"","",issuerDetails,partyAccent,partyTint,fs,padding));
            }
            doc.Blocks.Add(parties);
            var columns=new List<Column> {
                new Column {Title="ردیف",Style=-1,Width=42,Value=l=>l.RowNumber.ToString(CultureInfo.InvariantCulture)},
                new Column {Title="شرح کالا / نوع بار",Style=0,Width=180,Value=l=>string.IsNullOrWhiteSpace(l.BasketName)?l.ProductName:(l.ProductName??"")+" · نوع سبد: "+l.BasketName} };
            if(i.Lines.Any(line=>!string.IsNullOrWhiteSpace(line.WeighbridgeEventDateFA)))
                columns.Add(new Column {Title="تاریخ باسکول",Style=11,Width=58,Value=l=>string.IsNullOrWhiteSpace(l.WeighbridgeEventDateFA)?"—":l.WeighbridgeEventDateLabel});
            if(Flag("PrintShowBasketCount"))columns.Add(new Column {Title="تعداد سبد",Style=2,Width=65,Value=l=>Money(i,l.BasketCount)});
            if(Flag("PrintShowGrossWeight"))columns.Add(new Column {Title="وزن باسکول",Style=3,Width=90,Value=l=>ExactWeight(l.GrossWeight)});
            columns.Add(new Column {Title="وزن خالص",Style=6,Width=90,Value=l=>ExactWeight(l.BillableNetWeight)});
            if(Flag("PrintShowUnitPrice"))columns.Add(new Column {Title=purchase?"فی خرید":"فی فروش",Style=7,Width=90,Value=l=>Money(i,i.Options.CalculateDecimals?l.Price:decimal.Truncate(l.Price))});
            if(Flag("PrintShowAmount"))columns.Add(new Column {Title="مبلغ ردیف",Style=8,Width=110,Value=l=>Money(i,l.Amount)});
            string paperWidths=Database.GetSetting(PrintColumnLayout.SettingKey(paperName),"");
            var widths=PrintColumnLayout.Parse(paperWidths,PrintColumnLayout.DefaultWidths(paperName));
            foreach(var c in columns)c.Width=widths[PrintColumnLayout.PaperIndex(c.Style)];
            // Resolve each column's persisted font, size and color once per document, not once per printed cell.
            var columnStyles=columns.ToDictionary(c=>c.Style,c=>BuildColumnStyle(i,c.Style,a5,mono,printFontSize));
            var items=Table(columns.Select(c=>usable*c.Width/columns.Sum(x=>x.Width)).ToArray());items.Margin=new Thickness(0,8,0,0);var ih=new TableRow();items.RowGroups[0].Rows.Add(ih);
            foreach(var c in columns)
            {
                var cell=Cell(ih,c.Title,true,padding);ApplyColumnStyle(cell,columnStyles[c.Style]);
                cell.Background=mono?Brushes.LightGray:(purchase?PurchaseAccent:SaleAccent);
                cell.Foreground=mono?Brushes.Black:Brushes.White;
            }
            int index=0;foreach(var line in i.Lines.Where(l=>!string.IsNullOrWhiteSpace(l.ProductName)))
            {
                var r=new TableRow();items.RowGroups[0].Rows.Add(r);++index;
                foreach(var c in columns)
                {
                    var cell=Cell(r,c.Style==-1?PersianText.Digits(index.ToString(CultureInfo.InvariantCulture)):c.Value(line),false,padding);
                    ApplyColumnStyle(cell,columnStyles[c.Style]);
                    if(index%2==0)cell.Background=mono?MonoAlternateRow:ColorAlternateRow;
                }
            }
            var sum=new TableRow();items.RowGroups[0].Rows.Add(sum);
            foreach(var c in columns)
            {
                string value=c.Style==-1?"جمع":c.Style==0?"جمع ستون‌ها":c.Style==2?Money(i,i.Lines.Sum(l=>l.BasketCount)):c.Style==3?ExactWeight(i.Lines.Sum(l=>l.GrossWeight)):c.Style==6?ExactWeight(i.NetWeight):c.Style==8?Money(i,i.Subtotal):"—";
                var totalCell=Cell(sum,value,true,padding);ApplyColumnStyle(totalCell,columnStyles[c.Style]);
            }
            doc.Blocks.Add(items);
            var f=i.Financial;var totals=Table(usable*.53,usable*.17,usable*.30);totals.Margin=new Thickness(0,8,0,5);
            Action<string,string,decimal,bool> total=(label,percent,value,strong)=>{var row=new TableRow();totals.RowGroups[0].Rows.Add(row);Cell(row,label,strong,padding);Cell(row,percent,strong,padding);var amount=Cell(row,(label=="بدهکار" || label=="بستانکار"?BalanceAmount(i):Money(i,value))+" "+i.Options.Currency,strong,padding);if(label=="کل صورت‌حساب" || label=="مبلغ قابل پرداخت"){amount.FontWeight=FontWeights.Bold;amount.FontSize=label=="مبلغ قابل پرداخت"?fs+3:fs+1;amount.BorderBrush=Brushes.Black;amount.BorderThickness=new Thickness(1.2);}};
            total(i.Options.Kind=="sale"?"جمع اقلام · اطلاعات تحلیلی":"کل صورت‌حساب","",f.Subtotal,i.Options.Kind!="sale");
            if(settlementSale)
            {
                total("تخفیف اقلام · جزئیات تحلیلی","",f.Discount,false);
                if(f.Commission!=0)total("کمیسیون فروش با صافی · جزئیات","",f.Commission,false);
                if(f.Extra!=0)total("سایر هزینه‌های فروش با صافی · جزئیات","",f.Extra,false);
                if(f.FreightCharged!=0)total("کرایهٔ حمل فروش با صافی · جزئیات","",f.FreightCharged,false);
                total("ارزش افزودهٔ محاسباتی · جزئیات",Money(i,i.Options.TaxEnabled?i.Options.TaxPercent:0)+"٪",f.Tax,false);
            }
            else
            {
                total(i.Options.Kind=="sale"?"تخفیف اقلام · جزئیات":"تخفیف","",f.Discount,false);
                total(i.Options.Kind=="sale"?"ارزش افزودهٔ محاسباتی · جزئیات":"مالیات بر ارزش افزوده",Money(i,i.Options.TaxEnabled?i.Options.TaxPercent:0)+"٪",f.Tax,false);
                if(i.ExtraCost!=0)total(i.Options.Kind=="sale"?i.Options.ExtraTitle+" · جزئیات":i.Options.ExtraTitle+" — "+Treatment(i.Options.ExtraTreatment),"",i.ExtraCost,false);
                if(i.Options.Freight!=0)total(i.Options.Kind=="sale"?"کرایهٔ حمل · جزئیات":"کرایه خودرو — "+Treatment(i.Options.FreightTreatment),"",i.Options.Freight,false);
            }
            if(f.RoundingDifference!=0)total("تعدیل گردکردن مبلغ","",f.RoundingDifference,false);
            total("مبلغ قابل پرداخت","",i.Total,true);
            if(i.Options.ShowPayments)
            {
                if(i.Options.Kind=="purchase")
                {
                    total("پرداخت به فروشنده","",f.Paid,false);
                    if(f.Balance!=0)total(BalanceLabel(i),"",Math.Abs(f.Balance),true);
                    else {var settled=new TableRow();totals.RowGroups[0].Rows.Add(settled);var label=Cell(settled,"وضعیت حساب",true,padding);label.ColumnSpan=2;Cell(settled,"تسویه",true,padding);}
                }
                else
                {
                    decimal accountReceipts=SalesReceiptPolicy.ConfirmedDatedAmount(i);
                    total("دریافت قطعیِ تأییدشده و تاریخ‌دار تا امروز برای حساب · بدون تخصیص به این فاکتور","",accountReceipts,false);
                }
            }
            doc.Blocks.Add(totals);
            if(i.Options.Kind=="sale")
            {
                string amountBasis=i.InvoiceAmountSnapshot.HasValue
                    ? "مبلغ قابل پرداخت از Snapshot مبلغ خالص مستقلِ ثبت‌شده در زمان صدور گرفته شده است؛ تحلیل باسکول و جمع اقلام آن را تغییر نمی‌دهند."
                    : i.Status=="پیش‌نویس" && i.ManualNetAmount.HasValue
                        ? "مبلغ خالص مستقل واردشده مبنای پیش‌نمایش است و هنگام صدور Snapshot می‌شود."
                        : i.Status=="پیش‌نویس"
                            ? "مبلغ خالص مستقل ثبت نشده است؛ مبلغ صورت‌حساب تا ثبت آن تعیین نمی‌شود."
                            : "این فاکتور قدیمی فاقد Snapshot مبلغ خالص مستقل است؛ رقم آن با محاسبات Legacy نمایش داده می‌شود.";
                doc.Blocks.Add(P(amountBasis,fs-2,true));
            }
            doc.Blocks.Add(P("به حروف: "+PersianMoneyWords.Format(i.Total,i.Options.Currency,i.Options.ShowDecimals),fs-1,true));
            if(i.Options.ShowPayments && Flag("PrintShowPayments") && i.Payments.Count>0)
            {
                var paymentFrame=Table(usable);paymentFrame.Margin=new Thickness(0,3,0,5);
                var frameRow=new TableRow();paymentFrame.RowGroups[0].Rows.Add(frameRow);
                var frame=new TableCell {Padding=new Thickness(7),BorderBrush=NeutralBorder,BorderThickness=new Thickness(1),Background=Brushes.White};
                string paymentTitle=purchase
                    ? "ریز همهٔ پرداخت‌ها و اسناد تسویه — پرداخت به فروشنده ("+i.Payments.Count.ToString(CultureInfo.InvariantCulture)+" ردیف)"
                    : "دریافت‌های ثبت‌شده برای طرف حساب · در گزارش تجمیعی منظور می‌شوند و به این فاکتور تخصیص ندارند ("+i.Payments.Count.ToString(CultureInfo.InvariantCulture)+" ردیف)";
                var heading=P(paymentTitle,fs,true);heading.Foreground=purchase?PurchaseAccent:SaleAccent;heading.Margin=new Thickness(0,0,0,4);frame.Blocks.Add(heading);
                double tableWidth=Math.Max(100,usable-16);
                var payments=Table(tableWidth*.11,tableWidth*.12,tableWidth*.12,tableWidth*.14,tableWidth*.12,tableWidth*.23,tableWidth*.16);
                var h=new TableRow();payments.RowGroups[0].Rows.Add(h);
                foreach(string title in new[]{"روش","مبلغ","سررسید چک / تعهد","تاریخ پرداخت / وصول","بانک","شماره چک، پیگیری و توضیحات","وضعیت"})
                {
                    var cell=Cell(h,title,true,padding);cell.Background=mono?Brushes.LightGray:(purchase?PurchaseAccent:SaleAccent);cell.Foreground=mono?Brushes.Black:Brushes.White;cell.BorderBrush=NeutralBorder;
                }
                foreach(var pay in i.Payments)
                {
                    bool unresolved=pay.ConfirmationState=="pending" || pay.ConfirmationState=="legacy";
                    string details=string.Join("\n",new[]{
                        string.IsNullOrWhiteSpace(pay.ChequeNumber)?"":"شمارهٔ چک: "+pay.ChequeNumber,
                        string.IsNullOrWhiteSpace(pay.TrackingCode)?"":"کد پیگیری: "+pay.TrackingCode,
                        string.IsNullOrWhiteSpace(pay.Notes)?"":"توضیحات: "+pay.Notes,
                        pay.HasReceiptEvidence?"تصویر رسید: پیوست شده":""
                    }.Where(value=>!string.IsNullOrWhiteSpace(value)));
                    if(string.IsNullOrWhiteSpace(details))details="—";
                    var r=new TableRow();payments.RowGroups[0].Rows.Add(r);
                    var cells=new[]{
                        Cell(r,pay.Method,false,padding),
                        Cell(r,Money(i,i.Options.CalculateDecimals?pay.Amount:decimal.Truncate(pay.Amount))+" "+i.Options.Currency,false,padding),
                        Cell(r,pay.DueDate.HasValue?JalaliDate.Format(pay.DueDate.Value):"—",false,padding),
                        Cell(r,pay.PaymentDate.HasValue?JalaliDate.Format(pay.PaymentDate.Value):"ثبت نشده",false,padding),
                        Cell(r,string.IsNullOrWhiteSpace(pay.Bank)?"—":pay.Bank,false,padding),
                        Cell(r,details,false,padding),
                        Cell(r,pay.StateLabel,false,padding)
                    };
                    foreach(var cell in cells)
                    {
                        cell.Background=unresolved?PendingPaymentTint:Brushes.White;
                        cell.Foreground=unresolved?PendingPaymentText:Brushes.Black;
                        cell.BorderBrush=unresolved?PendingPaymentStroke:NeutralBorder;
                        cell.BorderThickness=new Thickness(unresolved ? .75 : .35);
                    }
                }
                frame.Blocks.Add(payments);
                decimal pending=i.Payments.Where(pay=>pay.ConfirmationState=="pending").Sum(pay=>pay.Amount);
                int legacyCount=i.Payments.Count(pay=>pay.ConfirmationState=="legacy");
                if(pending>0)
                {
                    var pendingNote=P("مبلغ در انتظار پرداخت یا وصول: "+Money(i,pending)+" "+i.Options.Currency+"؛ تا ثبت و تأیید پرداخت واقعی، در مبلغ پرداخت‌شده منظور نمی‌شود.",fs-1,true);
                    pendingNote.Foreground=PendingPaymentText;pendingNote.Margin=new Thickness(0,4,0,0);frame.Blocks.Add(pendingNote);
                }
                if(legacyCount>0)
                {
                    var legacyNote=P(""+legacyCount.ToString(CultureInfo.InvariantCulture)+" ردیف با وضعیت «ثبت قدیمی» برای تأیید نهایی نیازمند تطبیق با اسناد مثبته است.",fs-2,false);
                    legacyNote.Foreground=PendingPaymentText;legacyNote.Margin=new Thickness(0,3,0,0);frame.Blocks.Add(legacyNote);
                }
                frameRow.Cells.Add(frame);doc.Blocks.Add(paymentFrame);
            }
            if(i.Options.Kind=="sale" && i.Options.SaleMode=="consignment")
            {
                doc.Blocks.Add(P("صورت صاحب بار: "+i.Options.OwnerName,fs,true));
                doc.Blocks.Add(P("فروش پس از تخفیف: "+Money(i,f.Subtotal-f.Discount)+" | کارمزد ("+Money(i,i.Options.CommissionPercent)+"٪): "+Money(i,f.Commission)+" | خالص صاحب بار: "+Money(i,f.OwnerSettlement)+" "+i.Options.Currency,fs-1,true));
            }
            if(settlementSale)
            {
                doc.Blocks.Add(P("مبنای کمیسیون: جمع ناخالص اقلام پیش از تخفیف · نرخ: "+Money(i,i.Options.CommissionPercent)+"٪ · مبلغ: "+Money(i,f.Commission)+" "+i.Options.Currency,fs-1,true));
                doc.Blocks.Add(P("کرایهٔ حمل و سایر هزینه‌ها از مبلغ قابل پرداخت خریدار کسر شده‌اند.",fs-2,false));
            }
            var bankAllocations=i.BankTransactionAllocations.Where(allocation=>allocation.IsLinked).ToList();
            if(i.Status!="پیش‌نویس" && i.Options.ShowPayments && Flag("PrintShowPayments") && bankAllocations.Count>0)
            {
                doc.Blocks.Add(P("تخصیص‌های دفتر تراکنش‌های بانکی",fs,true));
                var allocationsTable=Table(usable*.16,usable*.17,usable*.25,usable*.20,usable*.22);
                var allocationHeader=new TableRow();allocationsTable.RowGroups[0].Rows.Add(allocationHeader);
                foreach(string title in new[]{"تاریخ تراکنش","بانک","شناسه / پیگیری","مبلغ تخصیص","وضعیت"})Cell(allocationHeader,title,true,padding);
                foreach(var allocation in bankAllocations)
                {
                    var row=new TableRow();allocationsTable.RowGroups[0].Rows.Add(row);
                    Cell(row,allocation.DateLabel,false,padding);Cell(row,allocation.Bank,false,padding);
                    Cell(row,(string.IsNullOrWhiteSpace(allocation.Reference)?allocation.TransactionId:allocation.Reference+" · "+allocation.TransactionId),false,padding);
                    Cell(row,Money(i,allocation.Amount)+" "+allocation.Currency,false,padding);Cell(row,allocation.ConfirmationLabel,false,padding);
                }
                doc.Blocks.Add(allocationsTable);
                decimal pendingBank=bankAllocations.Where(allocation=>!allocation.IsConfirmed).Sum(allocation=>allocation.Amount);
                if(pendingBank>0)doc.Blocks.Add(P("تخصیص بانکی در انتظار تأیید: "+Money(i,pendingBank)+" "+i.Options.Currency+" — در مانده پرداخت‌شده منظور نشده است.",fs-1,true));
            }
            if(i.Options.ShowPayments && Flag("PrintShowPayments"))
            {
                var statement=P(SettlementParagraph(i),fs-1,false,TextAlignment.Justify);statement.Margin=new Thickness(1,5,1,4);doc.Blocks.Add(statement);
            }
            if(!i.Options.ShowDecimals || !i.Options.CalculateDecimals)doc.Blocks.Add(P(i.Options.CalculateDecimals?"اعشار فقط در نمایش پنهان است؛ محاسبات با دقت کامل انجام شده‌اند.":"وزن صورتحساب، فی و مبالغ طبق تنظیمات اعشار ثبت‌شده در سند محاسبه شده‌اند.",fs-2,false));
            if(!string.IsNullOrWhiteSpace(i.Notes) && Flag("PrintShowNotes"))doc.Blocks.Add(P("توضیحات: "+i.Notes,fs-1,false));
            if(i.Status!="پیش‌نویس" || Flag("PrintShowSignatures"))
            {
                var consent=Table(usable*.50,usable*.50);consent.Margin=new Thickness(0,12,0,8);
                var row=new TableRow();consent.RowGroups[0].Rows.Add(row);
                var accent=purchase?PurchaseAccent:SaleAccent;
                var goods=new TableCell {Padding=new Thickness(7),BorderBrush=accent,BorderThickness=new Thickness(1),Background=purchase?PurchaseTint:SaleTint};
                var goodsTitle=P("بررسی فاکتور و تحویل / دریافت کالا",fs-1,true,TextAlignment.Center);goodsTitle.Foreground=accent;goodsTitle.Margin=new Thickness(0,0,0,4);goods.Blocks.Add(goodsTitle);
                var goodsStatement=P(ReceiptWording.Goods(i.Options.Kind,i.CustomerName,i.Options.IssuerName),fs-2,false);goodsStatement.Margin=new Thickness(0,2,0,4);goods.Blocks.Add(goodsStatement);
                var invoiceCaveat=P(ReceiptWording.CustomerInvoiceCaveat,fs-2,false);invoiceCaveat.Foreground=MutedText;invoiceCaveat.Margin=new Thickness(0,1,0,3);goods.Blocks.Add(invoiceCaveat);
                goods.Blocks.Add(Meta("فاکتور",i.InvoiceNumber,fs-2,true));
                goods.Blocks.Add(P("نسخه مالی: "+(i.SettlementRevision==0?"ثبت اولیه":i.SettlementRevision.ToString(CultureInfo.InvariantCulture)),fs-2,false));
                row.Cells.Add(goods);
                var financial=new TableCell {Padding=new Thickness(7),BorderBrush=NeutralBorder,BorderThickness=new Thickness(1),Background=FinanceTint};
                var financialTitle=P("تأیید جداگانهٔ پرداخت‌ها و دریافت‌ها",fs-1,true,TextAlignment.Center);financialTitle.Foreground=accent;financialTitle.Margin=new Thickness(0,0,0,4);financial.Blocks.Add(financialTitle);
                var financialStatement=P(i.Options.ShowPayments && Flag("PrintShowPayments")?ReceiptWording.PaymentsFor(i.CustomerName):"جزئیات پرداخت در این نسخه چاپ نشده است؛ تأیید پرداخت یا تسویه باید در رسید مالی جداگانه انجام شود.",fs-2,false);financialStatement.Margin=new Thickness(0,2,0,4);financial.Blocks.Add(financialStatement);
                financial.Blocks.Add(P("تاریخ تأیید: ................",fs-1,false));
                string counterpartySignatureRole=purchase?"فروشنده / طرف حساب":"خریدار / طرف حساب";
                foreach(string signer in new[]{"امضای "+i.CustomerName+" · "+counterpartySignatureRole,"امضای حسابدار / نمایندهٔ مجموعه"})
                {
                    var space=P(signer+":",fs-1,true);space.Margin=new Thickness(0,3,0,Math.Max(5,Math.Min(30,Setting("PrintSignatureGapMm",12)))*96/25.4);financial.Blocks.Add(space);
                }
                row.Cells.Add(financial);doc.Blocks.Add(consent);
            }
            CompactSections(doc, i.Lines.Any(line => !string.IsNullOrWhiteSpace(line.BasketName)));
            string footerText=InvoiceFooterTemplate.Expand(Database.GetSetting("FooterText","از اعتماد و همراهی شما سپاسگزاریم."),FooterValues(i));
            foreach(string footerLine in footerText.Split(new[]{"\r\n","\n","\r"},StringSplitOptions.None))
            {
                if(string.IsNullOrWhiteSpace(footerLine))continue;
                var footerParagraph=P(footerLine,fs-1,false,TextAlignment.Center);footerParagraph.Margin=new Thickness(0,1,0,1);doc.Blocks.Add(footerParagraph);
            }
            ResolveLineHeights(doc.Blocks);((DynamicDocumentPaginator)((IDocumentPaginatorSource)doc).DocumentPaginator).IsBackgroundPaginationEnabled=false;return doc;
        }
        private static IDictionary<string,string> FooterValues(Invoice i)
        {
            var options=i.Options ?? new InvoiceOptions();
            var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            AddFooterValue(values,i.InvoiceNumber,"InvoiceNumber","InvoiceNo","Number","شماره","شماره فاکتور","شماره سند");
            AddFooterValue(values,JalaliDate.Format(i.IssueDate),"Date","IssueDate","InvoiceDate","تاریخ","تاریخ فاکتور","تاریخ صدور");
            AddFooterValue(values,i.CustomerName,"CustomerName","PartyName","Counterparty","نام طرف حساب","طرف حساب","نام مشتری");
            AddFooterValue(values,i.CustomerCode,"CustomerCode","PartyCode","کد طرف حساب","کد مشتری");
            AddFooterValue(values,i.CustomerPhone,"CustomerPhone","Phone","تلفن","تلفن طرف حساب","شماره تماس");
            string issuerName=string.IsNullOrWhiteSpace(options.IssuerName)?Database.GetSetting("IssuerName","مازندشت"):options.IssuerName.Trim();
            AddFooterValue(values,issuerName,"CompanyName","IssuerName","Company","نام مجموعه","نام شرکت","صادرکننده");
            AddFooterValue(values,options.IssuerDetails,"CompanyDetails","IssuerDetails","مشخصات مجموعه","مشخصات صادرکننده");
            AddFooterValue(values,options.PartyDetails,"CustomerDetails","PartyDetails","مشخصات طرف حساب");
            AddFooterValue(values,options.KindUnconfirmed?"نامشخص":options.Kind=="purchase"?"خرید":"فروش",
                "InvoiceType","Kind","نوع فاکتور","نوع سند");
            AddFooterValue(values,Money(i,i.Total),"Amount","Total","Payable","InvoiceAmount","مبلغ","مبلغ کل","مبلغ قابل پرداخت","جمع فاکتور");
            AddFooterValue(values,Money(i,i.Paid),"Paid","PaidAmount","مبلغ پرداخت‌شده","مبلغ پرداخت شده","پرداخت‌شده");
            AddFooterValue(values,Money(i,i.Balance),"Balance","مانده","مانده حساب");
            AddFooterValue(values,options.Currency,"Currency","CurrencyUnit","واحد پول","واحد مبلغ","ارز");
            AddFooterValue(values,ExactWeight(i.NetWeight)+" کیلوگرم","NetWeight","BillableNetWeight","وزن خالص","وزن صورتحساب");
            AddFooterValue(values,Money(i,i.Subtotal),"Subtotal","مجموع اولیه","جمع ردیف‌ها","جمع ردیفها");
            AddFooterValue(values,Money(i,i.DiscountAmount),"Discount","DiscountAmount","تخفیف","مبلغ تخفیف");
            AddFooterValue(values,Money(i,i.ExtraCost),"ExtraCost","AdditionalCosts","هزینه جانبی","هزینه‌های جانبی");
            AddFooterValue(values,i.Status,"Status","InvoiceStatus","وضعیت","وضعیت فاکتور");
            AddFooterValue(values,i.Notes,"Notes","Description","توضیحات","یادداشت");
            AddFooterValue(values,options.OwnerName,"OwnerName","نام مسئول");
            AddFooterValue(values,options.DriverName,"DriverName","نام راننده");
            AddFooterValue(values,options.DriverPhone,"DriverPhone","تلفن راننده");
            AddFooterValue(values,options.VehiclePlate,"VehiclePlate","پلاک خودرو","شماره پلاک");
            AddFooterValue(values,options.DestinationCity,"DestinationCity","شهر مقصد");
            return values;
        }

        private static void AddFooterValue(IDictionary<string,string> values,string value,params string[] keys)
        {
            foreach(string key in keys)values[key]=value ?? "";
        }

        private static string SettlementParagraph(Invoice i)
        {
            if(i.Options.Kind=="sale")
            {
                decimal pendingChecks=i.Payments.Where(payment=>payment.ConfirmationState=="pending" && payment.IsCheque)
                    .Sum(payment=>payment.Amount);
                string message="ماندهٔ فروش در این سند به‌تنهایی تعیین نمی‌شود. دریافت فاکتوری فقط با تأیید صریح و تاریخ واقعی تا امروز قطعی است؛ Legacy، بی‌تاریخ و آینده در مانده قطعی نمی‌آیند. مبلغ فروش، همین دریافت‌ها و واریزی‌های اعتباریِ تأییدشدهٔ دفتر بانکی در گزارش تجمیعی، به تفکیک کد حساب و ارز محاسبه می‌شوند؛ هیچ واریزی بانکی به این فاکتور تخصیص ندارد.";
                if(pendingChecks>0)message+=" چک pending به مبلغ "+Money(i,pendingChecks)+" "+i.Options.Currency+" جداگانه و بر اساس سررسید در پیش‌بینی گزارش می‌شود؛ در ماندهٔ قطعی منظور نیست.";
                return message;
            }
            decimal pending=i.Payments.Where(p=>p.ConfirmationState=="pending").Sum(p=>p.Amount);
            bool legacy=i.Payments.Any(p=>p.ConfirmationState=="legacy");
            string state=ReceiptWording.BalanceState(i.Options.Kind,i.Balance);
            string summary=i.Balance==0?"وضعیت حساب: تسویه.":"مانده حساب "+i.CustomerName+": "+state+" به مبلغ "+BalanceAmount(i)+" "+i.Options.Currency+".";
            if(legacy)summary+=" تأیید تسویه قطعی منوط به تطبیق پرداخت‌های ثبت قدیمی با اسناد مثبته است.";
            if(pending>0)summary+=" مبلغ "+Money(i,pending)+" "+i.Options.Currency+" اسناد وصول‌نشده در وجوه قطعی منظور نشده است؛ تعیین تکلیف این اسناد مستقل از مانده حساب الزامی است.";
            if(i.Balance!=0)summary+=state=="بدهکار"?" اینجانب "+i.CustomerName+"، بدهکاری مندرج را قبول داشته و متعهد به پرداخت برابر شرایط مورد توافق می‌باشم.":" اینجانب "+i.CustomerName+"، بستانکاری مندرج را بر مبنای اطلاعات ثبت‌شده این سند تأیید می‌نمایم.";
            return summary;
        }

        private static void CompactSections(FlowDocument doc, bool hasSavedBasketType)
        {
            double gapMillimeters=Math.Max(0,Math.Min(12,Setting("PrintSectionGapMm",2)));
            // A saved basket label adds detail to the item row; reclaim one millimeter from section gaps on that print.
            if(hasSavedBasketType)gapMillimeters=Math.Max(0,gapMillimeters-1);
            double gap=gapMillimeters*96/25.4;
            foreach(var block in doc.Blocks)if(block is Table table)table.Margin=new Thickness(0,gap,0,gap);
        }
        private static void ScaleBlocks(BlockCollection blocks,double scale)
        {
            foreach(Block b in blocks)
            {
                if(b.ReadLocalValue(TextElement.FontSizeProperty)!=DependencyProperty.UnsetValue)b.FontSize*=scale;
                b.Margin=new Thickness(b.Margin.Left*scale,b.Margin.Top*scale,b.Margin.Right*scale,b.Margin.Bottom*scale);
                if(b is Table t)foreach(var group in t.RowGroups)foreach(var row in group.Rows)foreach(var cell in row.Cells)
                {
                    if(cell.ReadLocalValue(TextElement.FontSizeProperty)!=DependencyProperty.UnsetValue)cell.FontSize*=scale;
                    var p=cell.Padding;cell.Padding=new Thickness(p.Left*scale,p.Top*scale,p.Right*scale,p.Bottom*scale);ScaleBlocks(cell.Blocks,scale);
                }
                else if(b is BlockUIContainer ui && ui.Child is StackPanel stack)foreach(var image in stack.Children.OfType<Image>()){image.Width*=scale;image.Height*=scale;}
            }
        }
        private static string BalanceAmount(Invoice i)=>!i.Options.ShowDecimals && i.Balance!=0 && Math.Round(Math.Abs(i.Balance),0,MidpointRounding.AwayFromZero)==0?ExactWeight(Math.Abs(i.Balance)):Money(i,Math.Abs(i.Balance));
        public static string BalanceLabel(Invoice i)=>ReceiptWording.BalanceState(i.Options.Kind,i.Balance);
        public static string BalanceSummaryText(Invoice i)=>i.Options.Kind=="sale"
            ? "ماندهٔ حساب فروش در گزارش تجمیعیِ کد حساب و ارز محاسبه می‌شود؛ دریافت‌ها به این فاکتور تخصیص ندارند."
            : i.Balance==0?"تسویه":BalanceLabel(i)+": "+BalanceAmount(i)+" "+i.Options.Currency;

        private static PrintColumnStyle BuildColumnStyle(Invoice invoice,int column,bool a5,bool mono,double defaultFontSize)
        {
            string key="Column."+invoice.Options.Kind+"."+(column<0?9:column)+".";
            return new PrintColumnStyle
            {
                FontFamily=AppTypography.Resolve(Database.GetSetting(key+"font","Vazirmatn")),
                FontSize=Math.Max(8,Math.Min(24,Setting(key+"size",defaultFontSize)*(a5?.85:1))),
                Foreground=mono?null:ResolveBrush(Database.GetSetting(key+"color","#172536"),Brushes.Black)
            };
        }
        private static void ApplyColumnStyle(TableCell cell,PrintColumnStyle style)
        {
            cell.FontFamily=style.FontFamily;cell.FontSize=style.FontSize;if(style.Foreground!=null)cell.Foreground=style.Foreground;
        }
        private static string Treatment(string v)=>v=="buyer"?"افزوده به خریدار":v=="owner"?"کسر از صاحب بار":"ثبت بدون اثر در حساب";
        private static void ResolveLineHeights(BlockCollection blocks)
        {
            foreach(Block block in blocks)
            {
                if(block is Paragraph paragraph)paragraph.LineHeight=Math.Max(12,paragraph.FontSize*1.45);
                else if(block is Table table)foreach(var group in table.RowGroups)foreach(var row in group.Rows)foreach(var cell in row.Cells)ResolveLineHeights(cell.Blocks);
            }
        }
        private static Paragraph Meta(string label,string value,double size,bool bold)
        {
            var paragraph=P("",size,bold);paragraph.Inlines.Clear();paragraph.Inlines.Add(new Run(PersianTypography.Digits(label+": ")));
            paragraph.Inlines.Add(new Span(new Run(PersianTypography.Digits(value??""))){FlowDirection=FlowDirection.LeftToRight});return paragraph;
        }
        private static string BuildIssuerDetails(string snapshot)
        {
            if (!string.IsNullOrWhiteSpace(snapshot)) return snapshot.Trim();
            return string.Join("\n", new[]
            {
                Database.GetSetting("IssuerAddress", ""),
                string.IsNullOrWhiteSpace(Database.GetSetting("IssuerPhone", "")) ? "" : "تلفن: " + Database.GetSetting("IssuerPhone", ""),
                Database.GetSetting("IssuerDetails", "")
            }.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).Distinct(StringComparer.Ordinal));
        }

        private static string CombineDetails(string first, string second)
        {
            return string.Join("\n", new[] { first ?? "", second ?? "" }
                .SelectMany(value => value.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                .Select(value => value.Trim()).Where(value => value.Length > 0).Distinct(StringComparer.Ordinal));
        }

        private static bool SamePartyName(string first, string second)
        {
            Func<string, string> key = value => new string((value ?? "").Trim().ToLowerInvariant()
                .Select(character => character == 'ي' ? 'ی' : character == 'ك' ? 'ک' : character)
                .Where(char.IsLetterOrDigit).ToArray());
            string firstKey = key(first), secondKey = key(second);
            return firstKey.Length > 0 && string.Equals(firstKey, secondKey, StringComparison.Ordinal);
        }

        private static Paragraph P(string text,double size,bool bold,TextAlignment alignment=TextAlignment.Right)
        {
            var p=new Paragraph(new Run(PersianTypography.Digits(text??""))) {FontSize=Math.Max(8,size),FontWeight=bold?FontWeights.Bold:FontWeights.Normal,Margin=new Thickness(0,3,0,3),TextAlignment=alignment,LineStackingStrategy=LineStackingStrategy.BlockLineHeight};
            // Final line heights are resolved after all cells inherit their print font sizes.
            return p;
        }
        private static Table Table(params double[] widths){var t=new Table {CellSpacing=0};foreach(double w in widths)t.Columns.Add(new TableColumn {Width=new GridLength(w)});t.RowGroups.Add(new TableRowGroup());return t;}
        private static TableCell Cell(TableRow row,string text,bool strong,double padding)
        {var paragraph=P(text,12,strong,TextAlignment.Center);paragraph.ClearValue(TextElement.FontSizeProperty);var c=new TableCell(paragraph){Padding=new Thickness(padding),BorderBrush=Brushes.Gray,BorderThickness=new Thickness(.35),Background=strong?Brushes.LightGray:Brushes.White};row.Cells.Add(c);return c;}
        private static TableCell PartyCard(string role,string name,string code,string phone,string details,Brush accent,Brush tint,double fontSize,double padding)
        {
            var card=new TableCell {Padding=new Thickness(Math.Max(2,padding)),BorderBrush=accent,BorderThickness=new Thickness(1.1),Background=tint};
            string headingText=role+": "+(name??"")+(string.IsNullOrWhiteSpace(code)?"":" · کد: "+code);
            var heading=P(headingText,fontSize,true);
            heading.Foreground=accent;heading.Margin=new Thickness(1,0,1,4);card.Blocks.Add(heading);
            if(!string.IsNullOrWhiteSpace(phone))card.Blocks.Add(Meta("تلفن",phone,fontSize-2,false));
            foreach(string line in (details??"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(value=>value.Trim()).Where(value=>value.Length>0))
            {
                var detail=P(line,fontSize-2,false);detail.Margin=new Thickness(1,1,1,1);card.Blocks.Add(detail);
            }
            return card;
        }
        public static FlowDocument Printable(Invoice invoice)
        {
            var stamp=DateTimeOffset.UtcNow;
            var document=BuildAt(invoice,stamp);
            var paginator=((IDocumentPaginatorSource)document).DocumentPaginator;paginator.ComputePageCount();
            if(paginator.PageCount<1)throw new InvalidOperationException("صفحهٔ قابل چاپ تولید نشد.");
            if(PrintLayout.ProfileFlag("PrintFitOnePage",false) && paginator.PageCount>1)
            {
                bool fitted=false;
                for(double scale=.95;scale>=.74;scale-=.05)
                {
                    var candidate=BuildAt(invoice,stamp);ScaleBlocks(candidate.Blocks,scale);candidate.FontSize*=scale;ResolveLineHeights(candidate.Blocks);
                    var pages=((IDocumentPaginatorSource)candidate).DocumentPaginator;pages.ComputePageCount();
                    if(pages.PageCount==1){document=candidate;fitted=true;break;}
                }
                if(!fitted)throw new InvalidOperationException("همه محتوا با اندازه خوانا در یک صفحه جا نمی‌شود؛ کاغذ بزرگ‌تر، فاصله کمتر یا چاپ چندصفحه‌ای را انتخاب کنید. هیچ ردیفی حذف نشده است.");
            }
            return document;
        }
    }
}

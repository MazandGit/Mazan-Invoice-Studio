using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private bool loadingPolicy;
        private WorkspaceView inlineSourceWindow;
        private object inlineSubpageReturnContent;
        private string inlineSubpageReturnTitle;
        private bool inlineSubpageActive;
        private bool ShowInline(object content,string title)
        {
            if(inlineSourceWindow!=null && !inlineSourceWindow.CanClose())return false;
            ClearInlineSubpage();
            if(dashboardActive)CancelDashboardFeedRefresh();
            if(inlineSourceWindow!=null){var old=inlineSourceWindow;inlineSourceWindow=null;old.Close();}
            if(InlinePanel.Visibility!=Visibility.Visible)returnToDashboard=dashboardActive;
            QuickPanel.Visibility=Visibility.Collapsed;
            dashboardActive=false;DashboardScroll.Visibility=Visibility.Collapsed;DashboardHost.Visibility=Visibility.Collapsed;InvoiceScroll.Visibility=Visibility.Collapsed;SetInvoiceToolsAvailable(false);PageCaption.Text="مدیریت";
            InvoiceWorkspace.Visibility=Visibility.Collapsed;
            InlineTitle.Text=title;InlineContent.Content=content;InlinePanel.Visibility=Visibility.Visible;AnimateInlinePanel();
            return true;
        }
        private bool ShowInlineWindow(WorkspaceView window)
        {
            if(window==null)throw new ArgumentNullException(nameof(window));
            object content=window.Content;window.Content=null;
            if(!ShowInline(content,window.Caption)){window.Content=content;return false;}
            window.Closed+=(s,e)=>{StopInlineAnimation();InlinePanel.Visibility=Visibility.Collapsed;RestoreWorkspaceRoute();LoadCustomers();ReloadCatalog();ApplyAppearance();};
            inlineSourceWindow=window;
            return true;
        }
        internal bool ShowInlineSubpage(FrameworkElement content,string title)
        {
            if(content==null)throw new ArgumentNullException(nameof(content));
            if(InlinePanel.Visibility!=Visibility.Visible)return ShowInline(content,title);
            if(inlineSubpageActive)CloseInlineSubpage();
            object previous=InlineContent.Content;
            if(previous==null)return ShowInline(content,title);
            inlineSubpageReturnContent=previous;inlineSubpageReturnTitle=InlineTitle.Text;inlineSubpageActive=true;
            var layout=new DockPanel {FlowDirection=FlowDirection.RightToLeft,Margin=new Thickness(2)};
            var toolbar=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(2,0,2,8)};
            var back=new Button {Content="بازگشت به بخش قبلی",MinWidth=150,MinHeight=34,Margin=new Thickness(3),Padding=new Thickness(10,4,10,4)};
            back.Click+=(s,e)=>CloseInlineSubpage();
            toolbar.Children.Add(back);DockPanel.SetDock(toolbar,Dock.Top);layout.Children.Add(toolbar);layout.Children.Add(content);
            InlineTitle.Text=title;InlineContent.Content=layout;return true;
        }
        internal void CloseInlineSubpage()
        {
            if(!inlineSubpageActive){InlineClose_Click(this,new RoutedEventArgs());return;}
            object previous=inlineSubpageReturnContent;string title=inlineSubpageReturnTitle;ClearInlineSubpage();
            InlineContent.Content=previous;InlineTitle.Text=title;
        }
        private void ClearInlineSubpage()
        {inlineSubpageReturnContent=null;inlineSubpageReturnTitle=null;inlineSubpageActive=false;}
        private bool TryCloseInline()
        {
            App.SetSmokeProgress("UI smoke: close inline: checking active view");
            if(inlineSourceWindow!=null && !inlineSourceWindow.CanClose())return false;
            App.SetSmokeProgress("UI smoke: close inline: clearing content and animation");
            ClearInlineSubpage();StopInlineAnimation();InlineContent.Content=null;
            if(inlineSourceWindow!=null){var old=inlineSourceWindow;inlineSourceWindow=null;old.Close();}
            InlinePanel.Visibility=Visibility.Collapsed;
            App.SetSmokeProgress("UI smoke: close inline: restoring workspace route");
            RestoreWorkspaceRoute();
            App.SetSmokeProgress("UI smoke: close inline: loading customers");
            LoadCustomers();
            App.SetSmokeProgress("UI smoke: close inline: reloading catalog");
            ReloadCatalog();
            App.SetSmokeProgress("UI smoke: close inline: applying appearance");
            ApplyAppearance();
            App.SetSmokeProgress("UI smoke: close inline: loading bank transactions");
            LoadInvoiceBankTransactions();
            App.SetSmokeProgress("UI smoke: close inline: complete");
            return true;
        }
        private void InlineClose_Click(object sender,RoutedEventArgs e)
        {
            App.SetSmokeProgress("UI smoke: inline close handler: starting ("+InlineTitle.Text+")");
            bool closed=TryCloseInline();
            App.SetSmokeProgress("UI smoke: inline close handler: returned ("+InlineTitle.Text+", closed="+closed+")");
        }
        private static TextBlock Label(string text)=>new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,9,4,3)};
        private static TextBox Edit(string value,double height=34)=>new TextBox {Text=value??"",MinHeight=height,AcceptsReturn=height>50,TextWrapping=height>50?TextWrapping.Wrap:TextWrapping.NoWrap};
        private static ComboBox Choice(string[] labels,int index=0)
        {var c=new ComboBox {ItemsSource=labels,SelectedIndex=index,MinWidth=130};return c;}
        private static CheckBox Check(string label,bool value)=>new CheckBox {Content=new TextBlock {Text=label,TextWrapping=TextWrapping.Wrap,MaxWidth=700},IsChecked=value,Margin=new Thickness(5,9,5,9)};
        private static string Number(decimal value)=>value.ToString(CultureInfo.InvariantCulture);
        private static decimal Read(TextBox box)
        {if(!LocalizedNumberParser.TryParseDecimal(box.Text,out decimal x))throw new ArgumentException("عدد معتبر وارد کنید: "+box.Text);return x;}
        private void Kind_Changed(object sender,SelectionChangedEventArgs e)
        {
            if(invoice==null || loadingPolicy)return;
            if(KindCombo.SelectedIndex<0)return;
            string nextKind=KindCombo.SelectedIndex==1?"purchase":"sale";
            if(!InvoiceWeighbridgeKindChangeAllowed(nextKind))return;
            invoice.Options.KindUnconfirmed=false;invoice.Options.Kind=nextKind;LoadPaymentTemplatePreference();UpdatePolicyLabels();ApplyAppearance();UpdateInvoiceHeader();RefreshTotals();LoadInvoiceWeighbridgeRows();LoadInvoiceBankTransactions();
        }
        private void Currency_Click(object sender,RoutedEventArgs e)
        {
            if(invoice==null)return;
            List<CurrencyDisplayRate> configuredRates=CurrencyDisplayService.LoadRates();
            string current=CurrencyDisplayService.ResolveDisplayUnit(configuredRates,Database.GetSetting("CurrencyUnit","تومان"));
            int currentIndex=configuredRates.FindIndex(rate=>string.Equals(rate.Name,current,StringComparison.Ordinal));
            string next=configuredRates[(currentIndex+1)%configuredRates.Count].Name;
            Database.SetSetting("CurrencyUnit",next);
            UpdatePolicyLabels();LinesGrid.Items.Refresh();PaymentsGrid.Items.Refresh();RefreshTotals();
        }
        private void UpdatePolicyLabels()
        {
            if(!dashboardActive && InlinePanel.Visibility!=Visibility.Visible)PageCaption.Text=invoice.Options.Kind=="purchase"?"خرید":"فروش";
            List<CurrencyDisplayRate> displayRates=CurrencyDisplayService.LoadRates();
            string displayUnit=CurrencyDisplayService.ResolveDisplayUnit(displayRates,Database.GetSetting("CurrencyUnit","تومان"));
            loadingPolicy=true;KindCombo.SelectedIndex=invoice.Options.KindUnconfirmed?-1:invoice.Options.Kind=="purchase"?1:0;CurrencyChipText.Text=displayUnit;CurrencyButton.ToolTip="واحد نمایشی فعلی: "+displayUnit+" · برای تغییر کلیک کنید";
            PartyLabel.Text=invoice.Options.Kind=="purchase"?"فروشنده / طرف حساب":"خریدار / طرف حساب";UpdateInvoiceHeader();loadingPolicy=false;
        }
        private InvoiceOptions NewPolicy(string requestedKind=null)
        {
            string selectedKind=requestedKind??invoice?.Options.Kind??"purchase";
            string json=Database.GetSetting("DefaultInvoicePolicy."+selectedKind,Database.GetSetting("DefaultInvoicePolicy",""));var o=InvoiceOptions.FromJson(json);if(string.IsNullOrWhiteSpace(json))o.Currency=Database.GetSetting("CurrencyUnit","تومان");
            o.Kind=selectedKind;o.IssuerName=Database.GetSetting("IssuerName","مازندشت");o.IssuerDetails=string.Join("\n",new[]{Database.GetSetting("IssuerAddress",""),string.IsNullOrWhiteSpace(Database.GetSetting("IssuerPhone",""))?"":"تلفن: "+Database.GetSetting("IssuerPhone",""),Database.GetSetting("IssuerDetails","")}.Where(v=>!string.IsNullOrWhiteSpace(v)));return o;
        }
        private void Finance_Click(object sender,RoutedEventArgs e)=>ShowInline(FinanceEditor(false),"پارامترهای همین فاکتور");
        private FrameworkElement FinanceEditor(bool defaultsMode)
        {
            var o=defaultsMode?NewPolicy():invoice.Options;var panel=new StackPanel {Margin=new Thickness(8)};
            panel.Children.Add(Label(defaultsMode ? "الگوی ثابت خرید/فروش برای فاکتورهای جدید؛ با ذخیرهٔ الگو، اسناد قبلی تغییر نمی‌کنند." : "پارامترهای مالی و مشخصات همین فاکتور — تغییرات فقط با دکمه اعمال ثبت می‌شود."));
            var kind=Choice(new[]{"فاکتور فروش","فاکتور خرید"},o.KindUnconfirmed?-1:o.Kind=="purchase"?1:0);panel.Children.Add(kind);
            var mode=Choice(new[]{"نقدی / عادی","امانی","فروش با صافی"},o.SaleMode=="consignment"?1:o.SaleMode=="settlement"?2:0);var modeLabel=Label("روش فروش");panel.Children.Add(modeLabel);panel.Children.Add(mode);
            var discountMode=Choice(new[]{"تخفیف مبلغی","تخفیف درصدی"},o.DiscountMode=="percent"?1:0);var discountValue=Edit(defaultsMode?Number(o.DiscountValue):DiscountBox.Text);NumericSpinner.Configure(discountValue,1m,0m);panel.Children.Add(Label("شیوه و مقدار تخفیف"));panel.Children.Add(discountMode);panel.Children.Add(discountValue);
            var weightStep=Choice(new[]{"بدون گردکردن وزن","۱ کیلوگرم","۲ کیلوگرم","۵ کیلوگرم"},o.WeightStep==1?1:o.WeightStep==2?2:o.WeightStep==5?3:0);weightStep.Tag="WeightRoundStep";
            var weightDirection=Choice(new[]{"وزن: معمولی","وزن: بالا","وزن: پایین"},o.WeightDirection=="up"?1:o.WeightDirection=="down"?2:0);weightDirection.Tag="WeightRoundDirection";
            panel.Children.Add(Label("گردکردن وزن خالص · روی هر ردیف فاکتور"));panel.Children.Add(weightStep);panel.Children.Add(weightDirection);
            var weightHelp=Label("گام و جهت روی وزن خالص خام هر ردیف، پیش از ضرب در فی، اعمال می‌شود؛ وزن خام در سند باقی می‌ماند. "+(defaultsMode?"این الگو فقط پیش‌فرض فاکتورهای جدید است.":"این انتخاب فقط به همین فاکتور تعلق دارد."));weightHelp.Foreground=Brushes.DimGray;panel.Children.Add(weightHelp);
            discountMode.Tag="DiscountMode";discountValue.Tag="DiscountValue";
            var issuer=Edit(o.IssuerName);panel.Children.Add(Label("نام مجموعه ما؛ در فروش=فروشنده، در خرید=خریدار"));panel.Children.Add(issuer);
            var ownDetails=Edit(o.IssuerDetails,75);panel.Children.Add(Label("مشخصات مجموعه: نشانی، کدپستی، شناسه ملی، اقتصادی، تلفن و هر شرح تکمیلی"));panel.Children.Add(ownDetails);
            var party=Edit(o.PartyDetails,75);panel.Children.Add(Label("مشخصات تکمیلی طرف حساب (روی همین فاکتور ذخیره می‌شود)"));panel.Children.Add(party);
            var owner=Edit(o.OwnerName);var ownerLabel=Label("نام صاحب بار در فروش امانی");panel.Children.Add(ownerLabel);panel.Children.Add(owner);
            var tax=Check("محاسبه مالیات بر ارزش افزوده",o.TaxEnabled);var rate=Edit(Number(o.TaxPercent));NumericSpinner.Configure(rate,0.1m,0m,100m);tax.Tag="TaxEnabled";rate.Tag="TaxPercent";rate.Width=75;rate.HorizontalAlignment=HorizontalAlignment.Right;
            panel.Children.Add(tax);panel.Children.Add(Label("نرخ مالیات ٪ — نرخ را خودتان تعیین کنید"));panel.Children.Add(rate);
            var taxCharges=Check("هزینه‌های افزوده به خریدار هم در پایه مالیات باشند",o.TaxOnCharges);panel.Children.Add(taxCharges);
            var freight=Edit(Number(o.Freight));NumericSpinner.Configure(freight,1m,0m);panel.Children.Add(Label("کرایه خودرو"));panel.Children.Add(freight);
            string[] treatments={"افزودن به مبلغ خریدار","کسر از حساب صاحب بار","فقط ثبت؛ بدون اثر در حساب"};
            Func<string,int> ti=v=>v=="buyer"?0:v=="owner"?1:2;Func<int,string> tv=i=>i==0?"buyer":i==1?"owner":"display";
            var freightTreatment=Choice(treatments,ti(o.FreightTreatment));panel.Children.Add(freightTreatment);
            var extraTitle=Edit(o.ExtraTitle);panel.Children.Add(Label("عنوان هزینه جانبی (تخلیه، بسته‌بندی، حق‌العمل و...)"));panel.Children.Add(extraTitle);
            var extra=Edit(defaultsMode?Number(o.DefaultExtra):ExtraCostBox.Text);NumericSpinner.Configure(extra,1m,0m);panel.Children.Add(extra);var extraTreatment=Choice(treatments,ti(o.ExtraTreatment));panel.Children.Add(extraTreatment);
            var commission=Edit(Number(o.CommissionPercent));NumericSpinner.Configure(commission,0.1m,0m,100m);var commissionLabel=Label("کارمزد فروش امانی ٪؛ فقط از حساب صاحب بار، روی مبلغ خریدار اثر ندارد");panel.Children.Add(commissionLabel);panel.Children.Add(commission);
            Action showSaleOptions=()=>
            {
                bool isSale=kind.SelectedIndex!=1;
                mode.Visibility=modeLabel.Visibility=isSale?Visibility.Visible:Visibility.Collapsed;
                bool isConsignment=isSale && mode.SelectedIndex==1;
                owner.Visibility=ownerLabel.Visibility=isConsignment?Visibility.Visible:Visibility.Collapsed;
                commission.Visibility=commissionLabel.Visibility=isConsignment?Visibility.Visible:Visibility.Collapsed;
            };
            kind.SelectionChanged+=(sender,args)=>showSaleOptions();
            mode.SelectionChanged+=(sender,args)=>showSaleOptions();
            showSaleOptions();
            var step=Edit(Number(o.MoneyRoundStep));NumericSpinner.Configure(step,1m,0m);step.Tag="MoneyRoundStep";panel.Children.Add(Label("گام گردکردن مبلغ نهایی، با واحد همین فاکتور؛ صفر=بدون گردکردن"));panel.Children.Add(step);
            var direction=Choice(new[]{"نزدیک‌ترین (نیم به بالا)","رو به بالا","رو به پایین"},o.MoneyRoundDirection=="up"?1:o.MoneyRoundDirection=="down"?2:0);direction.Tag="MoneyRoundDirection";panel.Children.Add(direction);
            var moneyHelp=Label("این قاعده یک‌بار پس از تخفیف، کرایه، هزینه و مالیات روی مبلغ قابل پرداخت اعمال می‌شود؛ مبالغ ردیف و پرداخت‌های ثبت‌شده را جداگانه گرد نمی‌کند. "+(defaultsMode?"الگو فقط به فاکتورهای جدید می‌رسد.":"تنظیم فقط برای همین فاکتور ذخیره می‌شود."));moneyHelp.Foreground=Brushes.DimGray;panel.Children.Add(moneyHelp);
            var show=Check("نمایش اعشار اعداد در چاپ (خاموش‌کردن فقط ظاهر را تغییر می‌دهد)",o.ShowDecimals);show.Tag="ShowDecimals";panel.Children.Add(show);
            var calculate=Check("محاسبه اعشار (خاموش: حذف اعشار وزن صورتحساب و فی پیش از ضرب، و حذف اعشار مبالغ/مالیات؛ وزن سبد و درصدها دقیق می‌مانند)",o.CalculateDecimals);((CheckBox)calculate).MaxWidth=720;calculate.Tag="CalculateDecimals";panel.Children.Add(calculate);
            var payments=Check("نمایش جدول و مبلغ پرداخت‌ها در چاپ",o.ShowPayments);panel.Children.Add(payments);
            var defaults=Check("این پارامترهای مالی، پیش‌فرض فاکتورهای جدید شوند",false);panel.Children.Add(defaults);
            var error=Label("");error.Foreground=Brushes.Firebrick;panel.Children.Add(error);
            var apply=new Button {Content=defaultsMode?"ذخیره الگوی ثابت":"اعمال به فاکتور",Margin=new Thickness(4,14,4,8)};apply.Tag=defaultsMode?"SaveDefaultPolicy":"ApplyInvoicePolicy";panel.Children.Add(apply);
            apply.Click+=(s,a)=>
            {
                try
                {
                    if(kind.SelectedIndex<0)throw new ArgumentException("نوع خرید یا فروش را انتخاب کنید.");var candidate=InvoiceOptions.FromJson(o.ToJson());candidate.KindUnconfirmed=false;candidate.Kind=kind.SelectedIndex==1?"purchase":"sale";candidate.SaleMode=mode.SelectedIndex==1?"consignment":mode.SelectedIndex==2?"settlement":"cash";
                    candidate.IssuerName=issuer.Text.Trim();candidate.IssuerDetails=ownDetails.Text;candidate.PartyDetails=party.Text;candidate.OwnerName=owner.Text.Trim();candidate.TaxEnabled=tax.IsChecked==true;candidate.TaxPercent=Read(rate);candidate.TaxOnCharges=taxCharges.IsChecked==true;
                    candidate.Freight=Read(freight);candidate.FreightTreatment=tv(freightTreatment.SelectedIndex);candidate.ExtraTreatment=tv(extraTreatment.SelectedIndex);candidate.ExtraTitle=extraTitle.Text.Trim();candidate.CommissionPercent=Read(commission);candidate.MoneyRoundStep=Read(step);candidate.MoneyRoundDirection=direction.SelectedIndex==1?"up":direction.SelectedIndex==2?"down":"nearest";candidate.DiscountMode=discountMode.SelectedIndex==1?"percent":"amount";candidate.DiscountValue=Read(discountValue);candidate.DefaultExtra=Read(extra);candidate.WeightStep=weightStep.SelectedIndex==1?1:weightStep.SelectedIndex==2?2:weightStep.SelectedIndex==3?5:0;candidate.WeightDirection=weightDirection.SelectedIndex==1?"up":weightDirection.SelectedIndex==2?"down":"nearest";if(candidate.DiscountValue<0 || candidate.DiscountMode=="percent" && candidate.DiscountValue>100)throw new ArgumentException("مقدار تخفیف نامعتبر است.");candidate.ShowDecimals=show.IsChecked==true;candidate.CalculateDecimals=calculate.IsChecked==true;candidate.ShowPayments=payments.IsChecked==true;
                    InvoiceFinance.Calculate(new FinanceInput {Subtotal=defaultsMode?0:invoice.Subtotal,Discount=defaultsMode?0:candidate.DiscountValue,DiscountMode=defaultsMode?"amount":candidate.DiscountMode,DiscountPercent=defaultsMode?0:candidate.DiscountValue,Extra=Read(extra),Consignment=candidate.Kind=="sale" && candidate.SaleMode=="consignment",ExtraTreatment=candidate.ExtraTreatment,Freight=candidate.Freight,FreightTreatment=candidate.FreightTreatment,TaxPercent=candidate.TaxPercent,TaxEnabled=candidate.TaxEnabled,CommissionPercent=candidate.CommissionPercent,CommissionAmount=candidate.CommissionAmount,CommissionInputMode=candidate.CommissionInputMode,SaleWithSettlement=candidate.Kind=="sale" && candidate.SaleMode=="settlement",RoundStep=candidate.MoneyRoundStep,RoundDirection=candidate.MoneyRoundDirection,CalculateDecimals=candidate.CalculateDecimals,Paid=defaultsMode?0:invoice.Paid});
                    if(defaultsMode){Database.SetSetting("DefaultInvoicePolicy."+candidate.Kind,candidate.ToJson());error.Text="الگوی ثابت ذخیره شد؛ روی فاکتورهای جدید اعمال می‌شود. اسناد قبلی تغییر نمی‌کنند.";return;}
                    invoice.Options=candidate;DiscountBox.Text=Number(candidate.DiscountValue);RoundingCombo.SelectedIndex=weightStep.SelectedIndex;RoundingDirectionCombo.SelectedIndex=weightDirection.SelectedIndex;ExtraCostBox.Text=Number(Read(extra));UpdatePolicyLabels();ApplyAppearance();RefreshTotals();LinesGrid.Items.Refresh();
                    if(defaults.IsChecked==true){var d=InvoiceOptions.FromJson(candidate.ToJson());d.PartyDetails="";d.OwnerName="";Database.SetSetting("DefaultInvoicePolicy."+d.Kind,d.ToJson());}
                    InlineClose_Click(this,new RoutedEventArgs());
                }catch(Exception ex){error.Text=ex.Message;}
            };
            return panel;
        }
        private void Appearance_Click(object sender,RoutedEventArgs e)=>ShowInline(AppearanceEditor(),"ظاهر و اندازه نمایش");
        private FrameworkElement AppearanceEditor()
        {
            var p=new StackPanel {Margin=new Thickness(8)};var scale=Edit(Database.GetSetting("UiScale","100"));NumericSpinner.Configure(scale,1m,65m,150m);p.Children.Add(Label("اندازه نمایش ٪ (۶۵ تا ۱۵۰)؛ با توجه به صفحه نمایش دستی وارد کنید"));p.Children.Add(scale);
            var row=Edit(Database.GetSetting("UiRowHeight","34"));NumericSpinner.Configure(row,1m,28m,90m);p.Children.Add(Label("حداقل ارتفاع ردیف‌ها (۲۸ تا ۹۰)"));p.Children.Add(row);
            var profilePanel=(StackPanel)VisualProfileEditor(out ComboBox animation);foreach(var child in profilePanel.Children.Cast<UIElement>().ToArray()){profilePanel.Children.Remove(child);p.Children.Add(child);}
            p.Children.Add(Label("واحد نمایش از تنظیمات ارزهای نمایشی می‌آید؛ تغییر آن هیچ مبلغ ثبت‌شده‌ای را ضرب یا تقسیم نمی‌کند."));
            var mono=Check("متن و جدول چاپ سیاه‌وسفید باشند؛ لوگو اصلی حفظ می‌شود",Database.GetSetting("PrintMonochrome","True")=="True");p.Children.Add(mono);
            var type=Choice(new[]{"ستون‌های فروش","ستون‌های خرید"},invoice.Options.Kind=="purchase"?1:0);p.Children.Add(type);
            var column=Choice(new[]{"نوع بار","سبد","تعداد سبد","وزن باسکول","وزن سبد","افت ٪","خالص","فی","مبلغ","وزن افت","گرید / درجه","تاریخ باسکول"});p.Children.Add(column);
            TextBox font=Edit("Vazirmatn"),size=Edit("12"),color=Edit("#172536"),width=Edit("100");NumericSpinner.Configure(size,1m,8m,24m);NumericSpinner.Configure(width,1m,40m,400m);p.Children.Add(Label("نام فونت نصب‌شده"));p.Children.Add(font);p.Children.Add(Label("اندازه فونت ستون (۸ تا ۲۴)"));p.Children.Add(size);p.Children.Add(Label("رنگ ستون به صورت کد؛ مثال #176B5B"));p.Children.Add(color);p.Children.Add(Label("عرض نسبی ستون (۴۰ تا ۴۰۰)"));p.Children.Add(width);
            Action load=()=>{string key="Column."+(type.SelectedIndex==1?"purchase":"sale")+"."+column.SelectedIndex+".";font.Text=Database.GetSetting(key+"font","Vazirmatn");size.Text=Database.GetSetting(key+"size","12");color.Text=Database.GetSetting(key+"color","#172536");width.Text=Database.GetSetting(key+"width",column.SelectedIndex==9?"40":column.SelectedIndex==11?"95":column.SelectedIndex<2?"160":"100");};type.SelectionChanged+=(s,e)=>load();column.SelectionChanged+=(s,e)=>load();load();
            var err=Label("");err.Foreground=Brushes.Firebrick;p.Children.Add(err);var save=new Button {Content="ذخیره ظاهر و ستون انتخابی"};p.Children.Add(save);
            save.Click+=(s,e)=>{try{decimal z=Read(scale),h=Read(row),fs=Read(size),w=Read(width);if(z<65 || z>150 || h<28 || h>90 || fs<8 || fs>24 || w<40 || w>400)throw new ArgumentException("اندازه‌ها خارج از محدوده هستند.");if(string.IsNullOrWhiteSpace(font.Text) || font.Text.Trim()!="Vazirmatn" && !Fonts.SystemFontFamilies.Any(f=>string.Equals(f.Source,font.Text.Trim(),StringComparison.OrdinalIgnoreCase)))throw new ArgumentException("نام یک فونت نصب‌شده را وارد کنید.");new BrushConverter().ConvertFromString(color.Text);string key="Column."+(type.SelectedIndex==1?"purchase":"sale")+"."+column.SelectedIndex+".";Database.SetSetting(key+"font",font.Text.Trim());Database.SetSetting(key+"size",Number(fs));Database.SetSetting(key+"color",color.Text.Trim());Database.SetSetting(key+"width",Number(w));Database.SetSetting("UiScale",Number(z));Database.SetSetting("UiRowHeight",Number(h));Database.SetSetting("AnimationLevel",animation.SelectedIndex.ToString(CultureInfo.InvariantCulture));Database.SetSetting("PrintMonochrome",(mono.IsChecked==true).ToString());ApplyAppearance();err.Text="تنظیمات ذخیره شد؛ برای ستون دیگر انتخاب و دوباره ذخیره کنید.";}catch(Exception ex){err.Text=ex.Message;}};
            return p;
        }
        private bool applyingAppearance,fittingWorkspace;
        private double workspaceScale=1;
        private static double AppearanceNumber(string key,double fallback,double min,double max)
        {
            if(!double.TryParse(Database.GetSetting(key,""),NumberStyles.Float,CultureInfo.InvariantCulture,out double value) || double.IsNaN(value) || double.IsInfinity(value))return fallback;
            return Math.Max(min,Math.Min(max,value));
        }
        private static Brush AppearanceBrush(string value)
        {
            try{return (Brush)new BrushConverter().ConvertFromString(value);}catch{return Brushes.Black;}
        }
        private void ApplyAppearance()
        {
            if(invoice==null || applyingAppearance)return;
            applyingAppearance=true;
            try
            {
                ApplyVisualProfile();
                workspaceScale=AppearanceNumber("UiScale",100,65,150)/100d;
                WorkspaceRoot.LayoutTransform=new ScaleTransform(workspaceScale,workspaceScale);
                LinesGrid.MinRowHeight=AppearanceNumber("UiRowHeight",34,28,90);LinesGrid.RowHeight=double.NaN;
                for(int i=0;i<LinesGrid.Columns.Count;i++)
                {
                    string key="Column."+invoice.Options.Kind+"."+i+".";
                    var style=new Style(typeof(DataGridCell),Application.Current.TryFindResource(typeof(DataGridCell)) as Style);
                    style.Setters.Add(new Setter(Control.FontFamilyProperty,AppTypography.Resolve(Database.GetSetting(key+"font","Vazirmatn"))));
                    style.Setters.Add(new Setter(Control.FontSizeProperty,AppearanceNumber(key+"size",12,8,24)));
                    style.Setters.Add(new Setter(Control.ForegroundProperty,AppearanceBrush(Database.GetSetting(key+"color","#18283B"))));
                    var selected=new Trigger {Property=DataGridCell.IsSelectedProperty,Value=true};selected.Setters.Add(new Setter(Control.BackgroundProperty,AppearanceBrush("#DCEEE7")));selected.Setters.Add(new Setter(Control.ForegroundProperty,AppearanceBrush("#143D32")));style.Triggers.Add(selected);
                    LinesGrid.Columns[i].CellStyle=style;
                    LinesGrid.Columns[i].Width=new DataGridLength(AppearanceNumber(key+"width",i==0?150:i==1?75:i==10?100:i==11?95:70,40,400),DataGridLengthUnitType.Star);
                }
                Application.Current.Resources["GlassTop"]=Brushes.Transparent;
                FitWorkspace();
            }
            finally {applyingAppearance=false;}
        }
        private void FitWorkspace()
        {
            if(fittingWorkspace || invoice==null)return;
            fittingWorkspace=true;
            try
            {
                double width=Math.Max(960,Math.Floor((WorkspaceScroll.ViewportWidth>0?WorkspaceScroll.ViewportWidth:ActualWidth)/workspaceScale));
                double height=Math.Max(420,Math.Floor((WorkspaceScroll.ViewportHeight>0?WorkspaceScroll.ViewportHeight:ActualHeight)/workspaceScale));
                if(double.IsNaN(WorkspaceRoot.Width) || Math.Abs(WorkspaceRoot.Width-width)>1)WorkspaceRoot.Width=width;
                if(double.IsNaN(WorkspaceRoot.Height) || Math.Abs(WorkspaceRoot.Height-height)>1)WorkspaceRoot.Height=height;
                WorkspaceRoot.MinHeight=420;InlinePanel.MaxHeight=height-20;
                LinesGrid.Columns[4].Visibility=width<1400?Visibility.Collapsed:Visibility.Visible;
            }
            finally {fittingWorkspace=false;}
        }
        private void Workspace_ScrollChanged(object sender,ScrollChangedEventArgs e)
        {if(e.Source==WorkspaceScroll && (Math.Abs(e.ViewportWidthChange)>1 || Math.Abs(e.ViewportHeightChange)>1))FitWorkspace();}
        private void Workspace_SizeChanged(object sender,SizeChangedEventArgs e)=>FitWorkspace();
        private void Date_LostFocus(object sender,RoutedEventArgs e)
        {
            if(invoice==null)return;
            if(JalaliDate.TryParse(IssueDateBox.Text,invoice.IssueDate,out DateTime value))
            {
                invoice.IssueDate=value;
                IssueDateBox.Text=PersianText.Digits(JalaliDate.Format(value));
                ClearIssueDateError();
                ArchiveStatus.Text="تاریخ شمسی معتبر";
            }
            else ShowIssueDateError("تاریخ نامعتبر است؛ مثال ۰۵۰۸ یا ۱۴۰۵/۰۵/۰۸. مقدار را اصلاح کنید؛ تاریخ قبلی حفظ شده است.");
        }
        private void Line_LoadingRow(object sender,DataGridRowEventArgs e)=>e.Row.Header=PersianText.Digits((e.Row.GetIndex()+1).ToString(CultureInfo.InvariantCulture));
    }
}

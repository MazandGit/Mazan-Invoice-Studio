using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private static string JournalMoney(decimal amount)
        {
            int decimals=FinancialLedgerService.DisplayCurrencyDecimals();
            string format=decimals>0?"#,0."+new string('0',decimals):
                string.Equals(InvoiceDocument.DisplayCurrencyCode(),"IRR",StringComparison.OrdinalIgnoreCase)?"#,0.################":"#,0";
            return MazandashtInvoiceStudio.Core.PersianText.Digits(amount.ToString(format,CultureInfo.InvariantCulture));
        }
        private System.Threading.Tasks.Task journalLoading;
        private void Journal_Click(object sender,RoutedEventArgs e)
        {
            var panel=new DockPanel {Margin=new Thickness(10)};var top=new StackPanel();
            top.Children.Add(Label("دفتر روزنامه · مبالغ از دید طرف حساب | چک‌های در انتظار در بدهکار و بستانکار منظور نمی‌شوند."));
            var bar=new WrapPanel();var search=new TextBox {Width=220,ToolTip="جست‌وجوی نام، کد حساب یا شماره فاکتور"};var from=new TextBox{Width=115,ToolTip="از تاریخ شمسی یا میلادی کامل"};var to=new TextBox{Width=115,ToolTip="تا تاریخ شمسی یا میلادی کامل"};var drafts=Check("نمایش پیش‌نویس‌ها",false);var refresh=new Button{Content="اعمال فیلتر / بازخوانی"};var open=new Button{Content="مشاهده سند و تسویه"};var import=new Button{Content="ورود پرداخت از فایل"};
            foreach(var element in new FrameworkElement[]{search,new TextBlock{Text="از",VerticalAlignment=VerticalAlignment.Center},from,new TextBlock{Text="تا",VerticalAlignment=VerticalAlignment.Center},to,drafts,refresh,open,import})bar.Children.Add(element);
            top.Children.Add(bar);var totals=Label("");top.Children.Add(totals);DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
            var grid=new DataGrid{IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,SelectionMode=DataGridSelectionMode.Single};
            grid.AutoGeneratingColumn+=ReadableTableColumn;
            grid.AutoGeneratingColumn+=(s,args)=>{if(args.PropertyName=="شناسه سند"||args.PropertyName=="تاریخ مرتب‌سازی")args.Cancel=true;};panel.Children.Add(grid);
            int requestVersion=0;
            Func<System.Threading.Tasks.Task> load=async()=>
            {
                try
                {
                    int version=++requestVersion;bool showDrafts=drafts.IsChecked==true;refresh.IsEnabled=false;totals.Text="در حال خواندن دفتر…";
                    var table=await System.Threading.Tasks.Task.Run(()=>PaymentJournal.Load(showDrafts));if(version!=requestVersion)return;DateTime? start=string.IsNullOrWhiteSpace(from.Text)?(DateTime?)null:FinancialImport.ParseDate(from.Text);DateTime? end=string.IsNullOrWhiteSpace(to.Text)?(DateTime?)null:FinancialImport.ParseDate(to.Text);
                    if(start.HasValue&&end.HasValue&&start>end)throw new FormatException("تاریخ آغاز بعد از پایان است.");
                    string needle=search.Text.Trim();string currency=InvoiceDocument.DisplayCurrencyLabel();string displayCode=InvoiceDocument.DisplayCurrencyCode();var filtered=table.Clone();
                    foreach(DataRow row in table.Rows)
                    {
                        DateTime rateDate=(DateTime)row["تاریخ مرتب‌سازی"];
                        row["واحد پول"]=currency;
                        foreach(string amountColumn in new[]{"بدهکار","بستانکار","مبلغ در انتظار"})
                            row[amountColumn]=FinancialLedgerService.ConvertRialForDisplay(Convert.ToDecimal(row[amountColumn],CultureInfo.InvariantCulture),displayCode,DateTime.Today);
                        if((!start.HasValue||rateDate>=start.Value)&&(!end.HasValue||rateDate<=end.Value)&&(needle.Length==0||new[]{"شماره فاکتور","طرف حساب","کد حساب"}.Any(col=>Convert.ToString(row[col]).IndexOf(needle,StringComparison.CurrentCultureIgnoreCase)>=0)))filtered.ImportRow(row);
                    }
                    filtered.DefaultView.Sort="[تاریخ مرتب‌سازی] DESC";grid.ItemsSource=filtered.DefaultView;
                    decimal debit=filtered.Rows.Cast<DataRow>().Sum(r=>(decimal)r["بدهکار"]),credit=filtered.Rows.Cast<DataRow>().Sum(r=>(decimal)r["بستانکار"]),pending=filtered.Rows.Cast<DataRow>().Sum(r=>(decimal)r["مبلغ در انتظار"]);
                    int unknown=filtered.Rows.Cast<DataRow>().Count(r=>Convert.ToString(r["وضعیت"])=="نیازمند تعیین نوع");
                    totals.Text=(unknown>0?unknown+" سند با نوع نامشخص از جمع خارج است | ":"")+filtered.Rows.Count+" رویداد | بدهکار: "+JournalMoney(debit)+" | بستانکار: "+JournalMoney(credit)+" | "+(debit==credit?"تسویه":(debit>credit?"مانده بدهکار: ":"مانده بستانکار: ")+JournalMoney(Math.Abs(debit-credit)))+" "+currency+" | در انتظار: "+JournalMoney(pending);
                }
                catch(Exception ex){grid.ItemsSource=null;totals.Text=ex.Message;}
                finally{refresh.IsEnabled=true;}
            };
            refresh.Click+=async(s,args)=>await load();open.Click+=(s,args)=>
            {
                if(!(grid.SelectedItem is DataRowView selected)){totals.Text="ابتدا یک رویداد را انتخاب کنید.";return;}
                try{OpenStoredInvoice(Convert.ToString(selected["شناسه سند"]));}
                catch(Exception ex){totals.Text=ex.Message;}
            };
            import.Click+=(s,args)=>{ShowSettingsHub(4);if(InlineContent.Content is TabControl hub && ((TabItem)hub.Items[4]).Content is TabControl transfer){transfer.SelectedIndex=1;var editor=((TabItem)transfer.Items[1]).Content as StackPanel;var group=editor?.Children.OfType<ComboBox>().SingleOrDefault(c=>c.Name=="FinancialImportGroup");if(group!=null)group.SelectedIndex=2;}};ShowInline(panel,"دفتر روزنامه و گردش پرداخت‌ها");journalLoading=load();
        }
    }
}

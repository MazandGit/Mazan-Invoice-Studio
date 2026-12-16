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
            var bankAccount=new ComboBox{Width=220,ToolTip="حساب بانکی برای مشاهده دفتر مستقل"};var bankBook=new Button{Content="دفتر بانک"};var statementOpening=new TextBox{Width=110,ToolTip="مانده اول دوره صورت‌حساب به ریال"};var statementClosing=new TextBox{Width=110,ToolTip="مانده پایان دوره صورت‌حساب به ریال"};var reconcile=new Button{Content="تطبیق ردیف‌های انتخاب‌شده"};var pnl=new Button{Content="سود و زیان"};var trial=new Button{Content="تراز آزمایشی"};
            try{bankAccount.ItemsSource=BankBookService.LoadAccounts().DefaultView;bankAccount.DisplayMemberPath="عنوان حساب";bankAccount.SelectedValuePath="Id";}catch{}
            foreach(var element in new FrameworkElement[]{search,new TextBlock{Text="از",VerticalAlignment=VerticalAlignment.Center},from,new TextBlock{Text="تا",VerticalAlignment=VerticalAlignment.Center},to,drafts,refresh,open,import,bankAccount,bankBook,statementOpening,statementClosing,reconcile,pnl,trial})bar.Children.Add(element);
            top.Children.Add(bar);var totals=Label("");top.Children.Add(totals);DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
            var grid=new DataGrid{IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,SelectionMode=DataGridSelectionMode.Extended};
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
            bankBook.Click+=(s,args)=>
            {
                if(bankAccount.SelectedValue==null){totals.Text="ابتدا حساب بانکی را انتخاب کنید.";return;}
                try
                {
                    DateTime start=string.IsNullOrWhiteSpace(from.Text)?DateTime.MinValue:FinancialImport.ParseDate(from.Text);
                    DateTime end=string.IsNullOrWhiteSpace(to.Text)?DateTime.MaxValue:FinancialImport.ParseDate(to.Text);
                    var rows=BankBookService.LoadStatement(Convert.ToInt64(bankAccount.SelectedValue),start,end);
                    string code=InvoiceDocument.DisplayCurrencyCode();
                    decimal opening=Convert.ToDecimal(rows.ExtendedProperties["OpeningBalanceRial"]??0m,CultureInfo.InvariantCulture);
                    decimal running=opening;
                    if(!rows.Columns.Contains("مانده ریال"))rows.Columns.Add("مانده ریال",typeof(decimal));
                    foreach(DataRow row in rows.Rows)
                    {
                        decimal amount=Convert.ToDecimal(row["مبلغ ریال"],CultureInfo.InvariantCulture);
                        running+=Convert.ToString(row["نوع"])=="واریز"?amount:-amount;
                        row["مبلغ ریال"]=FinancialLedgerService.ConvertRialForDisplay(amount,code,DateTime.Today);
                        row["مانده ریال"]=FinancialLedgerService.ConvertRialForDisplay(running,code,DateTime.Today);
                    }
                    rows.Columns["مبلغ ریال"].ColumnName="مبلغ "+InvoiceDocument.DisplayCurrencyLabel();
                    rows.Columns["مانده ریال"].ColumnName="مانده "+InvoiceDocument.DisplayCurrencyLabel();
                    grid.ItemsSource=rows.DefaultView;totals.Text="دفتر مستقل حساب بانکی · مانده پایان دوره: "+JournalMoney(FinancialLedgerService.ConvertRialForDisplay(running,code,DateTime.Today))+" "+InvoiceDocument.DisplayCurrencyLabel()+" · "+rows.Rows.Count+" تراکنش";
                }
                catch(Exception ex){totals.Text=ex.Message;}
            };
            reconcile.Click+=(s,args)=>
            {
                try
                {
                    if(bankAccount.SelectedValue==null)throw new InvalidOperationException("حساب بانکی را انتخاب کنید.");
                    if(!decimal.TryParse(statementOpening.Text,NumberStyles.Number,CultureInfo.InvariantCulture,out decimal opening)||!decimal.TryParse(statementClosing.Text,NumberStyles.Number,CultureInfo.InvariantCulture,out decimal closing))
                        throw new FormatException("مانده آغاز و پایان صورت‌حساب را به ریال و با ارقام لاتین وارد کنید.");
                    DateTime start=FinancialImport.ParseDate(from.Text),end=FinancialImport.ParseDate(to.Text);
                    var ids=grid.SelectedItems.Cast<object>().OfType<DataRowView>().Where(v=>v.Row.Table.Columns.Contains("Id")).Select(v=>Convert.ToInt64(v["Id"],CultureInfo.InvariantCulture)).ToList();
                    string uid=BankBookService.Reconcile(Convert.ToInt64(bankAccount.SelectedValue),start,end,opening,closing,ids,"تطبیق دستی صورت‌حساب بانکی");
                    totals.Text="جلسه تطبیق ثبت شد: "+uid+" · نتیجه در سوابق تطبیق محفوظ است.";
                }
                catch(Exception ex){totals.Text=ex.Message;}
            };
            pnl.Click+=(s,args)=>
            {
                try{DateTime start=string.IsNullOrWhiteSpace(from.Text)?DateTime.MinValue:FinancialImport.ParseDate(from.Text),end=string.IsNullOrWhiteSpace(to.Text)?DateTime.MaxValue:FinancialImport.ParseDate(to.Text);var result=FinancialLedgerService.GetProfitAndLoss(start,end);
                    string code=InvoiceDocument.DisplayCurrencyCode();decimal income=FinancialLedgerService.ConvertRialForDisplay(result.Income,code,end),expense=FinancialLedgerService.ConvertRialForDisplay(result.Expense,code,end),net=FinancialLedgerService.ConvertRialForDisplay(result.NetProfit,code,end);
                    var report=new DataTable();report.Columns.Add("شرح");report.Columns.Add("مبلغ "+InvoiceDocument.DisplayCurrencyLabel(),typeof(decimal));
                    report.Rows.Add("درآمد",income);report.Rows.Add("هزینه",expense);report.Rows.Add("سود / زیان خالص",net);grid.ItemsSource=report.DefaultView;
                    totals.Text="گزارش سود و زیان بر مبنای اسناد حسابداری ثبت‌شده · "+(net>=0?"سود خالص: ":"زیان خالص: ")+JournalMoney(net)+" "+InvoiceDocument.DisplayCurrencyLabel();
                }catch(Exception ex){totals.Text=ex.Message;}
            };
            trial.Click+=(s,args)=>
            {
                try{DateTime start=string.IsNullOrWhiteSpace(from.Text)?DateTime.MinValue:FinancialImport.ParseDate(from.Text),end=string.IsNullOrWhiteSpace(to.Text)?DateTime.MaxValue:FinancialImport.ParseDate(to.Text);var report=BankBookService.TrialBalance(start,end);string code=InvoiceDocument.DisplayCurrencyCode();
                    foreach(DataRow row in report.Rows){row["بدهکار ریال"]=FinancialLedgerService.ConvertRialForDisplay(Convert.ToDecimal(row["بدهکار ریال"],CultureInfo.InvariantCulture),code,end);row["بستانکار ریال"]=FinancialLedgerService.ConvertRialForDisplay(Convert.ToDecimal(row["بستانکار ریال"],CultureInfo.InvariantCulture),code,end);}
                    report.Columns["بدهکار ریال"].ColumnName="بدهکار "+InvoiceDocument.DisplayCurrencyLabel();report.Columns["بستانکار ریال"].ColumnName="بستانکار "+InvoiceDocument.DisplayCurrencyLabel();grid.ItemsSource=report.DefaultView;
                    totals.Text="تراز آزمایشی · مبنای ثبت ریال · "+report.Rows.Count+" سرفصل";
                }catch(Exception ex){totals.Text=ex.Message;}
            };
            import.Click+=(s,args)=>{ShowSettingsHub(4);if(InlineContent.Content is TabControl hub && ((TabItem)hub.Items[4]).Content is TabControl transfer){transfer.SelectedIndex=1;var editor=((TabItem)transfer.Items[1]).Content as StackPanel;var group=editor?.Children.OfType<ComboBox>().SingleOrDefault(c=>c.Name=="FinancialImportGroup");if(group!=null)group.SelectedIndex=2;}};ShowInline(panel,"دفتر روزنامه و گردش پرداخت‌ها");journalLoading=load();
        }
    }
}

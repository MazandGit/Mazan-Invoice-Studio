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
        private void Journal_Click(object sender,RoutedEventArgs e)
        {
            var panel=new DockPanel {Margin=new Thickness(10)};var top=new StackPanel();
            top.Children.Add(Label("دفتر روزنامه · مبالغ از دید طرف حساب | چک‌های در انتظار در بدهکار و بستانکار منظور نمی‌شوند."));
            var bar=new WrapPanel();var search=new TextBox {Width=220,ToolTip="جست‌وجوی نام، کد حساب یا شماره فاکتور"};var unit=Choice(new[]{"تومان","ریال"});var from=new TextBox{Width=115,ToolTip="از تاریخ شمسی یا میلادی کامل"};var to=new TextBox{Width=115,ToolTip="تا تاریخ شمسی یا میلادی کامل"};var drafts=Check("نمایش پیش‌نویس‌ها",false);var refresh=new Button{Content="اعمال فیلتر / بازخوانی"};var open=new Button{Content="مشاهده سند و تسویه"};var import=new Button{Content="ورود پرداخت از فایل"};
            foreach(var element in new FrameworkElement[]{search,unit,new TextBlock{Text="از",VerticalAlignment=VerticalAlignment.Center},from,new TextBlock{Text="تا",VerticalAlignment=VerticalAlignment.Center},to,drafts,refresh,open,import})bar.Children.Add(element);
            top.Children.Add(bar);var totals=Label("");top.Children.Add(totals);DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
            var grid=new DataGrid{IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,SelectionMode=DataGridSelectionMode.Single};
            grid.AutoGeneratingColumn+=(s,args)=>{if(args.PropertyName=="شناسه سند"||args.PropertyName=="تاریخ مرتب‌سازی")args.Cancel=true;};panel.Children.Add(grid);
            Action load=()=>
            {
                try
                {
                    var table=PaymentJournal.Load(drafts.IsChecked==true);DateTime? start=string.IsNullOrWhiteSpace(from.Text)?(DateTime?)null:FinancialImport.ParseDate(from.Text);DateTime? end=string.IsNullOrWhiteSpace(to.Text)?(DateTime?)null:FinancialImport.ParseDate(to.Text);
                    if(start.HasValue&&end.HasValue&&start>end)throw new FormatException("تاریخ آغاز بعد از پایان است.");
                    string needle=search.Text.Trim(),currency=Convert.ToString(unit.SelectedItem);var filtered=table.Clone();
                    foreach(DataRow row in table.Rows)
                        if(Convert.ToString(row["واحد پول"])==currency&&(!start.HasValue||(DateTime)row["تاریخ مرتب‌سازی"]>=start.Value)&&(!end.HasValue||(DateTime)row["تاریخ مرتب‌سازی"]<=end.Value)&&(needle.Length==0||new[]{"شماره فاکتور","طرف حساب","کد حساب"}.Any(col=>Convert.ToString(row[col]).IndexOf(needle,StringComparison.CurrentCultureIgnoreCase)>=0)))filtered.ImportRow(row);
                    filtered.DefaultView.Sort="[تاریخ مرتب‌سازی] DESC";grid.ItemsSource=filtered.DefaultView;
                    decimal debit=filtered.Rows.Cast<DataRow>().Sum(r=>(decimal)r["بدهکار"]),credit=filtered.Rows.Cast<DataRow>().Sum(r=>(decimal)r["بستانکار"]),pending=filtered.Rows.Cast<DataRow>().Sum(r=>(decimal)r["مبلغ در انتظار"]);
                    totals.Text=filtered.Rows.Count+" رویداد | بدهکار: "+debit.ToString("N2")+" | بستانکار: "+credit.ToString("N2")+" | "+(debit==credit?"تسویه":(debit>credit?"مانده بدهکار: ":"مانده بستانکار: ")+Math.Abs(debit-credit).ToString("N2"))+" "+currency+" | در انتظار: "+pending.ToString("N2");
                }
                catch(Exception ex){grid.ItemsSource=null;totals.Text=ex.Message;}
            };
            refresh.Click+=(s,args)=>load();open.Click+=(s,args)=>
            {
                if(!(grid.SelectedItem is DataRowView selected)){totals.Text="ابتدا یک رویداد را انتخاب کنید.";return;}
                try{var saved=Database.LoadInvoiceByUid(Convert.ToString(selected["شناسه سند"]));if(saved==null)throw new InvalidOperationException("سند پیدا نشد.");InlineClose_Click(s,args);LoadDraft(saved);}
                catch(Exception ex){totals.Text=ex.Message;}
            };
            import.Click+=(s,args)=>ShowSettingsHub(4);load();ShowInline(panel,"دفتر روزنامه و گردش پرداخت‌ها");
        }
    }
}

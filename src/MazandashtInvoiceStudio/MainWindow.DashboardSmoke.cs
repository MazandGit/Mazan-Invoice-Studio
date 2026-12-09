using System;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        internal void RunDashboardSmoke()
        {
            WaitForImport(()=>dashboardLoading.IsCompleted);Pump();
            IntPtr handle = new WindowInteropHelper(this).Handle;
            var monitor = new MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetWindowRect(handle, out NativeRect window) ||
                !GetMonitorInfo(MonitorFromWindow(handle, 2), ref monitor) ||
                window.Left < monitor.WorkArea.Left || window.Top < monitor.WorkArea.Top ||
                window.Right > monitor.WorkArea.Right || window.Bottom > monitor.WorkArea.Bottom ||
                !CloseApplicationButton.IsVisible)
                throw new InvalidOperationException("The initial window or close action does not fit on screen.");
            if(!dashboardActive||DashboardScroll.Visibility!=Visibility.Visible||InvoiceScroll.Visibility!=Visibility.Collapsed||InvoiceControls.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Startup is not the independent dashboard.");
            var railPoint=NavigationRail.PointToScreen(new Point(0,0));var railOther=NavigationRail.PointToScreen(new Point(NavigationRail.ActualWidth,0));var badge=BrandBadge.PointToScreen(new Point(BrandBadge.ActualWidth/2,BrandBadge.ActualHeight/2));
            if(BrandBadge.ActualWidth!=96||BrandBadge.ActualHeight!=96||Math.Abs(badge.X-Math.Min(railPoint.X,railOther.X))>3)throw new InvalidOperationException("Brand badge is not twice size and centered across the rail/workspace boundary.");
            NavigationScroll.ScrollToBottom();Pump();
            var menuTop=NavigationScroll.PointToScreen(new Point(0,0));var logoBottom=BrandBadge.PointToScreen(new Point(0,BrandBadge.ActualHeight));
            if(menuTop.Y<logoBottom.Y+3)throw new InvalidOperationException("Scrolling navigation can move controls under the brand badge.");NavigationScroll.ScrollToTop();Pump();
            var buy=new Invoice {InvoiceNumber="DASH-PURCHASE",CustomerName="فروشندهٔ آزمایشی",Status="صادرشده"};buy.Options.Kind="purchase";
            buy.Lines.Add(new InvoiceLine {ProductName="تامسون ممتاز",BasketName="سبد آزمایشی",BasketCount=10,TarePerBasket=.5m,GrossWeight=105.25m,Price=1000m});buy.Payments.Add(new Payment {Amount=20000m});buy.Payments.Add(new Payment {Method="چک",Amount=40000m,ChequeNumber="DASH-001",DueDate=DateTime.Today.AddDays(10)});Database.SaveInvoice(buy);
            var sell=new Invoice {InvoiceNumber="DASH-SALE",CustomerName="خریدار آزمایشی",Status="صادرشده"};sell.Lines.Add(new InvoiceLine {ProductName="پرتقال ممتاز",GrossWeight=10m,Price=2000m});sell.Payments.Add(new Payment {Amount=25000m});Database.SaveInvoice(sell);
            var draft=new Invoice {InvoiceNumber="DASH-DRAFT",CustomerName="پیش‌نویس آزمایشی"};draft.Options.Kind="purchase";draft.Lines.Add(new InvoiceLine {ProductName="پیش‌نویس",GrossWeight=500m,Price=500m});Database.SaveInvoice(draft);
            var rial=new Invoice {InvoiceNumber="DASH-RIAL",CustomerName="واحد پول آزمایشی",Status="صادرشده"};rial.Options.Kind="purchase";rial.Options.Currency="ریال";rial.Lines.Add(new InvoiceLine {ProductName="ریال",GrossWeight=200m,Price=10000m});Database.SaveInvoice(rial);
            var snapshot=OperationalLedger.Read(true,true);var subset=new OperationalSnapshot();subset.Invoices.AddRange(snapshot.Invoices.Where(i=>new[]{buy.Uid,sell.Uid,draft.Uid,rial.Uid}.Contains(i.Uid)));foreach(var volume in snapshot.Volumes)if(subset.Invoices.Any(i=>i.Uid==volume.Value.InvoiceUid))subset.Volumes.Add(volume.Key,volume.Value);
            var metrics=DashboardData.Build(subset,"تومان",null,null);
            if(metrics.Purchases!=100250m||metrics.Paid!=20000m||metrics.Sales!=20000m||metrics.Received!=25000m||metrics.NetPurchased!=100.25m||metrics.GrossPurchased!=105.25m||metrics.Baskets!=10||metrics.Payables!=85250m||metrics.Receivables!=0||metrics.DraftCount!=1||metrics.Pending.Rows.Count!=1)throw new InvalidOperationException("Dashboard mixed pending payments, drafts, currencies or counterparty balances.");
            var archive=Database.LoadInvoices().Rows.Cast<DataRow>().Single(r=>Convert.ToString(r["شناسه یکتا"])==buy.Uid);if((decimal)archive["پرداخت"]!=20000m)throw new InvalidOperationException("Archive still counts unconfirmed cheque as paid.");
            dashboardPeriod.SelectedIndex=2;dashboardLoading=RefreshDashboard();WaitForImport(()=>dashboardLoading.IsCompleted);if(dashboardData==null)throw new InvalidOperationException("Dashboard refresh failed.");
            ShowSettingsHub(3);InlineClose_Click(this,new RoutedEventArgs());if(!dashboardActive)throw new InvalidOperationException("Closing a dashboard tool returned to invoice instead of dashboard.");
            invoice=null;if(!TryNewInvoice("purchase"))throw new InvalidOperationException("New purchase route was cancelled.");ShowInvoiceEditor();if(dashboardActive||InvoiceScroll.Visibility!=Visibility.Visible||invoice.Options.Kind!="purchase")throw new InvalidOperationException("Invoice registration route failed.");
            PaymentsExpander.IsExpanded=true;Pump();if(InvoiceRowsCard.Visibility!=Visibility.Visible)throw new InvalidOperationException("Opening payments hid invoice lines.");PaymentsExpander.IsExpanded=false;
            OpenQuick("basket");ShowDashboard();if(QuickPanel.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Quick editor remained over the dashboard.");ShowInvoiceEditor();
        }
    }
}

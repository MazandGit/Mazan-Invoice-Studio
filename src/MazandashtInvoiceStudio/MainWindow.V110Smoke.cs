using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        internal void RunV110Smoke()
        {
            string previous=Database.GetSetting("AnimationLevel","1");
            try
            {
                Database.SetSetting("AnimationLevel","0");
                double workspaceWidth=InvoiceScroll.ActualWidth;
                TransferNavButton.Focus();OpenNavigation(TransferNavButton);Pump();
                if(navigationFlyout?.IsOpen!=true||navigationAction==null||navigationAction.ActualWidth!=216||NavigationRail.ActualWidth!=64||InvoiceScroll.ActualWidth!=workspaceWidth)throw new InvalidOperationException("Navigation flyout changed workspace size or failed to expand.");
                var actionLeft=navigationAction.PointToScreen(new Point(0,0));var ownerLeft=TransferNavButton.PointToScreen(new Point(0,0));
                if(actionLeft.X>=ownerLeft.X-100)throw new InvalidOperationException("RTL navigation did not expand to the physical left.");
                var image=new RenderTargetBitmap(216,48,96,96,PixelFormats.Pbgra32);image.Render(navigationAction);
                using(var output=File.Create(Path.Combine(Database.DataDirectory,"v110-navigation-flyout.png"))){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));png.Save(output);}
                navigationAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
                if(navigationFlyout.IsOpen||!(InlineContent.Content is TabControl hub)||hub.SelectedIndex!=4)throw new InvalidOperationException("Expanded navigation action did not route to import workspace.");
                var transfer=((TabItem)hub.Items[4]).Content as TabControl;
                if(transfer==null||transfer.Items.Count!=2)throw new InvalidOperationException("Import workspace has no separate financial path.");
                transfer.SelectedIndex=1;Pump();
                var finance=((TabItem)transfer.Items[1]).Content as StackPanel;
                var schema=finance?.Children.OfType<ComboBox>().SingleOrDefault(c=>c.Name=="FinancialImportGroup");
                if(schema==null||schema.Items.Count!=3||!finance.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).Any(b=>b.Name=="StageFinancialImportButton"))throw new InvalidOperationException("Financial schemas or explicit staging are missing.");
                SaveWorkspaceImage("v110-financial-import.png");
                InlineClose_Click(this,new RoutedEventArgs());Journal_Click(this,new RoutedEventArgs());
                var until=DateTime.UtcNow.AddSeconds(15);while(journalLoading!=null&&!journalLoading.IsCompleted&&DateTime.UtcNow<until){Pump();System.Threading.Thread.Sleep(10);}Pump();
                if(journalLoading==null||!journalLoading.IsCompleted)throw new InvalidOperationException("Journal did not finish loading.");
                if(!InlineTitle.Text.Contains("روزنامه")||Application.Current.Windows.Count!=1)throw new InvalidOperationException("Journal failed to open inline.");
                SaveWorkspaceImage("v110-journal.png");InlineClose_Click(this,new RoutedEventArgs());
                FullScreenButton.Focus();Pump();if(navigationOwner!=FullScreenButton||navigationFlyout.IsOpen!=true)throw new InvalidOperationException("Keyboard focus did not expose the icon label.");
                CloseNavigation();
                Database.SetSetting("AnimationLevel","2");ProductNavButton.Focus();OpenNavigation(ProductNavButton);Pump();
                if(!navigationAction.HasAnimatedProperties)throw new InvalidOperationException("Enabled navigation animation was not started.");
                CloseNavigation();
            }
            finally{CloseNavigation();Database.SetSetting("AnimationLevel",previous);}
        }
    }
}

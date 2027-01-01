using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace MazandashtInvoiceStudio
{
    internal static class UiNotice
    {
        internal static MessageBoxResult Show(string message,string caption="پیام",MessageBoxButton buttons=MessageBoxButton.OK,MessageBoxImage image=MessageBoxImage.None,MessageBoxResult defaultResult=MessageBoxResult.None)
        {
            var main=Application.Current?.MainWindow as MainWindow;
            return main==null?MessageBox.Show(message,caption,buttons,image,defaultResult):main.ShowNotice(message,caption,buttons);
        }
    }
    public partial class MainWindow
    {
        internal MessageBoxResult ShowNotice(string message,string caption,MessageBoxButton buttons)
        {
            bool reopenInvoiceTools=InvoiceControls?.Visibility==Visibility.Visible;
            if(reopenInvoiceTools)CloseInvoiceTools_Click(this,new RoutedEventArgs());
            NoticeTitle.Text=caption;NoticeText.Text=message;NoticeButtons.Children.Clear();var frame=new DispatcherFrame();MessageBoxResult result=MessageBoxResult.Cancel;
            Action<string,MessageBoxResult> add=(label,value)=>{var button=new Button {Content=label,MinWidth=95};button.Click+=(s,e)=>{result=value;frame.Continue=false;};NoticeButtons.Children.Add(button);};
            if(buttons==MessageBoxButton.YesNo || buttons==MessageBoxButton.YesNoCancel){add("بله",MessageBoxResult.Yes);add("خیر",MessageBoxResult.No);if(buttons==MessageBoxButton.YesNoCancel)add("انصراف",MessageBoxResult.Cancel);}
            else {add("تأیید",MessageBoxResult.OK);if(buttons==MessageBoxButton.OKCancel)add("انصراف",MessageBoxResult.Cancel);}
            NoticeLayer.Visibility=Visibility.Visible;((Button)NoticeButtons.Children[NoticeButtons.Children.Count-1]).Focus();
            EventHandler closed=(s,e)=>frame.Continue=false;Closed+=closed;
            try{Dispatcher.PushFrame(frame);}finally
            {
                Closed-=closed;NoticeLayer.Visibility=Visibility.Collapsed;
                if(reopenInvoiceTools && IsLoaded && IsVisible && InvoiceScroll.Visibility==Visibility.Visible)
                    InvoiceToolsToggle_Click(this,new RoutedEventArgs());
            }
            return result;
        }
    }
}

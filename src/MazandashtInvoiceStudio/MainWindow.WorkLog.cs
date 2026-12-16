using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MazandashtInvoiceStudio.Views;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void WorkLog_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var window = new WorkLogWindow { Owner = this };
                window.ShowDialog();
            }
            catch (Exception ex)
            {
                UiNotice.Show("دفتر کارکرد باز نشد: " + ex.Message, "دفتر روزانهٔ کارکرد");
            }
        }

        internal void RunWorkLogWindowSmoke()
        {
            var window = new WorkLogWindow { Owner = this };
            if (!(window.Content is ScrollViewer scroll) || !(scroll.Content is StackPanel root) ||
                root.Children.OfType<Border>().Count() != 5 || root.Children.OfType<DataGrid>().Count() != 1)
                throw new InvalidOperationException("The work-log window is missing its four entry groups, calculation card or ledger grid.");
            window.Show();
            Pump();
            if (!window.IsVisible || window.ActualWidth < 980 || window.ActualHeight < 680)
                throw new InvalidOperationException("The work-log window did not render at its usable minimum size.");
            window.Close();
            Pump();
        }
    }
}

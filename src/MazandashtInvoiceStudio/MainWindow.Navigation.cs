using System;
using System.Windows;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void NavigationWindow_Deactivated(object sender, EventArgs e)
        {
            if (InvoiceControls?.Visibility == Visibility.Visible) CloseInvoiceTools_Click(this, new RoutedEventArgs());
        }
    }
}

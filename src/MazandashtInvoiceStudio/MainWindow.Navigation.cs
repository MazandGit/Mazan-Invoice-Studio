using System;
using System.Windows;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void NavigationWindow_Deactivated(object sender, EventArgs e)
        {
            if (InvoiceToolsPopup?.IsOpen == true) CloseInvoiceTools_Click(this, new RoutedEventArgs());
        }
    }
}

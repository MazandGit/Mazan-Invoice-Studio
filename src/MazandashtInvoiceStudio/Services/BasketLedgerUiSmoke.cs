using System;
using System.IO;
using System.Text;
using System.Windows;
using MazandashtInvoiceStudio.Views;

namespace MazandashtInvoiceStudio.Services
{
    internal static class BasketLedgerUiSmoke
    {
        internal static void Run(MainWindow mainWindow)
        {
            if (mainWindow == null) throw new ArgumentNullException(nameof(mainWindow));
            if (mainWindow.FlowDirection != FlowDirection.RightToLeft)
                throw new InvalidOperationException("The main workspace is not configured for a Persian RTL basket-ledger entry point.");

            var ledger = new BasketLedgerWindow { Owner = mainWindow };
            if (ledger.FlowDirection != FlowDirection.RightToLeft || ledger.LedgerGrid.Columns.Count < 14 || !ledger.LedgerGrid.IsReadOnly)
                throw new InvalidOperationException("The independent basket-ledger window did not initialize its RTL read-only ledger grid.");

            string csv = Path.Combine(Path.GetTempPath(), "basket-ledger-ui-smoke-" + Guid.NewGuid().ToString("N") + ".csv");
            try
            {
                File.WriteAllText(csv,
                    "Date,Type,Account Code,Account Name,Basket,Qty,Quantity Unit,Amount,Currency,External Id,Notes,Balance\r\n" +
                    "1405/02/03,تحویل سبد به شخص,UI-SMOKE,طرف حساب رابط,سبد سبز,2,سبد,125.50,تومان,UI-EXT-1,یادداشت,4500\r\n",
                    new UTF8Encoding(true));
                var importer = new BasketTransactionImportWindow(csv) { Owner = mainWindow };
                if (importer.FlowDirection != FlowDirection.RightToLeft || !importer.HasPreview ||
                    !importer.CanStagePreview || importer.MappingGrid.Items.Count != 12 || importer.PreviewGrid.ItemsSource == null)
                    throw new InvalidOperationException("The basket file-import preview, column mapping, or RTL layout did not initialize.");
                importer.Close();

                var users = new UserManagementWindow { Owner = mainWindow };
                if (users.FlowDirection != FlowDirection.RightToLeft || users.UsersGrid.Columns.Count != 6 ||
                    Convert.ToString(users.UsersGrid.Columns[1].Header) != "کاربر در ساختار" ||
                    Convert.ToString(users.UsersGrid.Columns[2].Header) != "مدیر بالادست")
                    throw new InvalidOperationException("The local user hierarchy/permission management view did not initialize in RTL.");
                users.Close();
                ledger.Close();
            }
            finally
            {
                try { if (File.Exists(csv)) File.Delete(csv); } catch { }
            }
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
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

            var ledger = new BasketLedgerWindow();
            string[] basketFields = { "تاریخ", "ساعت", "نوع عملیات", "کد طرف حساب", "نام طرف حساب", "نوع سبد", "تعداد سبد", "فی واحد" };
            if (ledger.FlowDirection != FlowDirection.RightToLeft || ledger.LedgerGrid.Columns.Count != basketFields.Length ||
                !basketFields.SequenceEqual(ledger.LedgerGrid.Columns.Select(column => Convert.ToString(column.Header))) || !ledger.LedgerGrid.IsReadOnly ||
                ledger.BasketEventDateInput == null || ledger.BasketEventTimeInput == null || ledger.BasketOperationInput == null ||
                ledger.BasketAccountCodeInput == null || ledger.BasketAccountNameInput == null || ledger.BasketTypeInput == null ||
                ledger.BasketCountInput == null || ledger.BasketUnitPriceInput == null ||
                !ledger.BasketOperationInput.Items.Contains(BasketTransactionImportWizard.BuyOperation))
                throw new InvalidOperationException("The embedded basket ledger must show only the requested event fields in its RTL read-only grid and expose matching manual entry controls.");

            string csv = Path.Combine(Path.GetTempPath(), "basket-ledger-ui-smoke-" + Guid.NewGuid().ToString("N") + ".csv");
            string bankCsv = Path.Combine(Path.GetTempPath(), "bank-import-ui-smoke-" + Guid.NewGuid().ToString("N") + ".csv");
            try
            {
                File.WriteAllText(csv,
                    "Date,Type,Account Code,Account Name,Basket,Qty,Quantity Unit,Amount,Currency,External Id,Notes,Balance\r\n" +
                    "1405/02/03,تحویل سبد به شخص,UI-SMOKE,طرف حساب رابط,سبد سبز,2,سبد,125.50,تومان,UI-EXT-1,یادداشت,4500\r\n",
                    new UTF8Encoding(true));
                var importer = new BasketTransactionImportWindow(csv);
                WaitForInitialization(importer.InitializationTask, TimeSpan.FromSeconds(30));
                if (importer.FlowDirection != FlowDirection.RightToLeft || !importer.HasPreview ||
                    !importer.CanStagePreview || importer.MappingGrid.Items.Count != BasketTransactionImportWizard.MappingTargets.Count - 1 || importer.PreviewGrid.ItemsSource == null)
                    throw new InvalidOperationException("The basket file-import preview, column mapping, or RTL layout did not initialize.");
                importer.Close();

                File.WriteAllText(bankCsv,
                    "Date,Account Code,Account Name,Deposit,External Id,Description\r\n" +
                    "2026-03-21,BANK-UI-SMOKE,حساب آزمون رابط,100,UI-BANK-EXT-1,پیش‌نمایش\r\n",
                    new UTF8Encoding(true));
                var bankImporter = new BankTransactionImportWindow(bankCsv);
                WaitForInitialization(bankImporter.InitializationTask, TimeSpan.FromSeconds(30));
                if (bankImporter.FlowDirection != FlowDirection.RightToLeft || !bankImporter.HasPreview || !bankImporter.CanStagePreview)
                    throw new InvalidOperationException("The bank file-import preview or asynchronous initialization did not complete.");
                bankImporter.Close();

                var users = new UserManagementWindow();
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
                try { if (File.Exists(bankCsv)) File.Delete(bankCsv); } catch { }
            }
        }

        private static void WaitForInitialization(Task task, TimeSpan timeout)
        {
            DateTime deadline = DateTime.UtcNow.Add(timeout);
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (sender, args) =>
            {
                if (task.IsCompleted || DateTime.UtcNow >= deadline)
                {
                    timer.Stop();
                    frame.Continue = false;
                }
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
            timer.Stop();
            if (!task.IsCompleted) throw new TimeoutException("The basket-ledger file preview did not complete within the UI smoke timeout.");
            task.GetAwaiter().GetResult();
        }
    }
}

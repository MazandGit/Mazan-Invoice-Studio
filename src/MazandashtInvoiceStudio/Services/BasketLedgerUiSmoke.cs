using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
            string[] basketFields = { "تاریخ", "ساعت", "نوع عملیات", "کد طرف حساب", "نام طرف حساب", "نوع سبد", "تعداد سبد", "فی واحد", "مبلغ", "واحد پول" };
            if (ledger.FlowDirection != FlowDirection.RightToLeft || ledger.LedgerGrid.Columns.Count < basketFields.Length ||
                !basketFields.SequenceEqual(ledger.LedgerGrid.Columns.Take(basketFields.Length).Select(column => Convert.ToString(column.Header))) || !ledger.LedgerGrid.IsReadOnly ||
                ledger.BasketEventDateInput == null || ledger.BasketEventTimeInput == null || ledger.BasketOperationInput == null ||
                ledger.BasketAccountCodeInput == null || ledger.BasketAccountNameInput == null || ledger.BasketTypeInput == null ||
                ledger.BasketCountInput == null || ledger.BasketUnitPriceInput == null || ledger.BasketAmountInput == null || ledger.BasketCurrencyInput == null ||
                ledger.BasketSaveButton == null || Convert.ToString(ledger.BasketSaveButton.Content) != "✓" || ledger.BasketAddExtraFieldButton == null ||
                ledger.BasketAddExtraFieldButton.IsEnabled || ledger.BasketOperationInput.SelectedItem != null ||
                ledger.BasketOperationFieldsPanel.Visibility != Visibility.Collapsed ||
                !ledger.BasketOperationInput.Items.Contains(BasketTransactionImportWizard.BuyOperation))
                throw new InvalidOperationException("The basket ledger must open with only base manual fields and reveal a rounded operation-specific field set beside the green register action.");

            ledger.BasketOperationInput.SelectedItem = BasketTransactionImportWizard.BuyOperation;
            if (ledger.BasketOperationFieldsPanel.Visibility != Visibility.Visible ||
                ledger.BasketCountFieldBubble.Visibility != Visibility.Visible || ledger.BasketPriceFieldBubble.Visibility != Visibility.Visible ||
                ledger.BasketMoneyFieldBubble.Visibility != Visibility.Collapsed ||
                (UserSecurityService.HasPermission(AppPermission.EditBasketLedger) && !ledger.BasketAddExtraFieldButton.IsEnabled))
                throw new InvalidOperationException("Selecting an actual basket purchase must immediately reveal basket count and price but not financial-only amount fields.");
            if (ledger.BasketOperationInput.Items.Contains(BasketTransactionImportWizard.TipOperation))
            {
                ledger.BasketOperationInput.SelectedItem = BasketTransactionImportWizard.TipOperation;
                if (ledger.BasketMoneyFieldBubble.Visibility != Visibility.Visible || ledger.BasketCurrencyFieldBubble.Visibility != Visibility.Visible ||
                    ledger.BasketCountFieldBubble.Visibility != Visibility.Collapsed)
                    throw new InvalidOperationException("Selecting a tip must immediately reveal amount and currency fields only.");
            }
            ledger.BasketOperationInput.SelectedIndex = -1;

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
                int basketDestinationCount = BasketTransactionImportWizard.MappingTargets.Count(pair => pair.Key != BasketTransactionImportWizard.ExtraFieldKey);
                if (importer.FlowDirection != FlowDirection.RightToLeft || !importer.HasPreview ||
                    !importer.CanStagePreview || importer.MappingCardsPanel.Children.Count != basketDestinationCount || importer.PreviewGrid.ItemsSource == null)
                    throw new InvalidOperationException("The basket file-import preview, destination cards, or RTL layout did not initialize.");
                AssertMappingCards(importer.MappingCardsPanel, basketDestinationCount, "basket ledger");
                importer.Close();

                File.WriteAllText(bankCsv,
                    "Date,Account Code,Account Name,Deposit,External Id,Description\r\n" +
                    "2026-03-21,BANK-UI-SMOKE,حساب آزمون رابط,100,UI-BANK-EXT-1,پیش‌نمایش\r\n",
                    new UTF8Encoding(true));
                var bankImporter = new BankTransactionImportWindow(bankCsv);
                WaitForInitialization(bankImporter.InitializationTask, TimeSpan.FromSeconds(30));
                int bankDestinationCount = BankTransactionImportWizard.MappingTargets.Count(pair => pair.Key != BankTransactionImportWizard.ExtraFieldKey);
                if (bankImporter.FlowDirection != FlowDirection.RightToLeft || !bankImporter.HasPreview || !bankImporter.CanStagePreview ||
                    bankImporter.MappingCardsPanel.Children.Count != bankDestinationCount)
                    throw new InvalidOperationException("The bank file-import preview, destination cards, or asynchronous initialization did not complete.");
                AssertMappingCards(bankImporter.MappingCardsPanel, bankDestinationCount, "bank ledger", true);
                bankImporter.Close();

                var users = new UserManagementWindow();
                if (users.FlowDirection != FlowDirection.RightToLeft || users.UsersGrid.Columns.Count != 7 ||
                    Convert.ToString(users.UsersGrid.Columns[1].Header) != "کاربر در ساختار" ||
                    Convert.ToString(users.UsersGrid.Columns[2].Header) != "مدیر بالادست" ||
                    Convert.ToString(users.UsersGrid.Columns[4].Header) != "ویرایش فاکتور صادرشده")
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

        private static void AssertMappingCards(WrapPanel panel, int expectedCount, string surface, bool allowMultipleSources = false)
        {
            if (panel == null || panel.Children.Count != expectedCount)
                throw new InvalidOperationException("The " + surface + " mapping cards do not match the fixed destination fields.");

            foreach (UIElement element in panel.Children)
            {
                var card = element as Border;
                var fields = card?.Child as StackPanel;
                var targetHeader = fields != null && fields.Children.Count >= 2 ? fields.Children[0] as Border : null;
                var headerBackground = targetHeader?.Background as SolidColorBrush;
                bool selectorValid;
                if (allowMultipleSources)
                {
                    var selector = fields != null && fields.Children.Count == 3 ? fields.Children[1] as ListBox : null;
                    var required = fields != null && fields.Children.Count == 3 ? fields.Children[2] as CheckBox : null;
                    selectorValid = selector != null && selector.SelectionMode == SelectionMode.Multiple &&
                        selector.ItemsSource != null && selector.Items.Count >= 2 && required != null &&
                        Convert.ToString(required.Content).Contains("بازبینی");
                }
                else
                {
                    var selector = fields != null && fields.Children.Count == 2 ? fields.Children[1] as ComboBox : null;
                    selectorValid = selector != null && selector.ItemsSource != null && selector.Items.Count >= 2;
                }

                if (card == null || targetHeader == null || !selectorValid ||
                    !string.Equals(Convert.ToString(targetHeader.Tag), ImportMappingCardUi.FixedTargetHeaderTag, StringComparison.Ordinal) ||
                    headerBackground == null || headerBackground.Color != ImportMappingCardUi.FixedTargetHeaderBackgroundColor)
                    throw new InvalidOperationException("The " + surface + " mapping card must show a fixed destination, source selector, and review-required choice.");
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

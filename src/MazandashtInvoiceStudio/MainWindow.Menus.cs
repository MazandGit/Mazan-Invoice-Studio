using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void ConfigureMenuPermissions()
        {
            InvoiceToolsPopup.PlacementTarget = ClockWidget;
            bool canEditInvoices = UserSecurityService.HasPermission(AppPermission.EditInvoices);
            NewSaleInvoiceMenuItem.Visibility = canEditInvoices ? Visibility.Visible : Visibility.Collapsed;
            NewPurchaseInvoiceMenuItem.Visibility = canEditInvoices ? Visibility.Visible : Visibility.Collapsed;
            InvoiceOperationsMenu.Visibility = Visibility.Collapsed;
            CurrentInvoiceMenuItem.Visibility = Visibility.Collapsed;
            InvoiceToolsMenuItem.Visibility = Visibility.Collapsed;
            AddInvoiceLineMenuItem.Visibility = canEditInvoices ? Visibility.Visible : Visibility.Collapsed;
            AddInvoicePaymentMenuItem.Visibility = canEditInvoices ? Visibility.Visible : Visibility.Collapsed;
            InvoiceAnalysisMenuItem.Visibility = UserSecurityService.HasPermission(AppPermission.ViewReports) && UserSecurityService.HasPermission(AppPermission.ViewInvoices)
                ? Visibility.Visible : Visibility.Collapsed;
            PurchaseAnalysisMenuItem.Visibility = UserSecurityService.HasPermission(AppPermission.ViewReports) ? Visibility.Visible : Visibility.Collapsed;
            FinancialAnalysisMenuItem.Visibility = UserSecurityService.HasPermission(AppPermission.ViewReports) ? Visibility.Visible : Visibility.Collapsed;
            BankAnalysisMenuItem.Visibility = UserSecurityService.HasPermission(AppPermission.ManageBankLedger) ? Visibility.Visible : Visibility.Collapsed;
            JournalMenuItem.Visibility = UserSecurityService.HasPermission(AppPermission.ViewReports) || UserSecurityService.HasPermission(AppPermission.ManageBankLedger)
                ? Visibility.Visible : Visibility.Collapsed;
            BankTransactionsMenuItem.Visibility = UserSecurityService.HasPermission(AppPermission.ManageBankLedger) ? Visibility.Visible : Visibility.Collapsed;
            BasketLedgerMenuItem.Visibility = UserSecurityService.HasPermission(AppPermission.ViewBasketLedger) ? Visibility.Visible : Visibility.Collapsed;
            MiscPurchaseMenuItem.Visibility = UserSecurityService.HasPermission(AppPermission.ViewMiscPurchases) ? Visibility.Visible : Visibility.Collapsed;
            EmployeeBookMenuItem.Visibility = UserSecurityService.HasPermission(AppPermission.ViewEmployees) ? Visibility.Visible : Visibility.Collapsed;
            EmployeeWorkLedgerMenuItem.Visibility = UserSecurityService.HasPermission(AppPermission.ViewEmployeeLedger) ? Visibility.Visible : Visibility.Collapsed;
            UserManagementMenuItem.Visibility = UserSecurityService.HasPermission(AppPermission.ManageUsers) ? Visibility.Visible : Visibility.Collapsed;
            ImportDataMenuItem.Visibility = UserSecurityService.HasPermission(AppPermission.ImportData) ||
                UserSecurityService.HasPermission(AppPermission.ImportBasketLedger) ||
                UserSecurityService.HasPermission(AppPermission.ImportWeighbridgeLedger)
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void NewSaleInvoice_Click(object sender, RoutedEventArgs e) => StartInvoiceEntry("sale");
        private void NewPurchaseInvoice_Click(object sender, RoutedEventArgs e) => StartInvoiceEntry("purchase");

        private void OpenRegistrationEntries_Click(object sender, RoutedEventArgs e) => OpenRegistrationHubAt(0);
        private void OpenRegistrationImports_Click(object sender, RoutedEventArgs e) => OpenRegistrationHubAt(1);
        private void OpenRegistrationReference_Click(object sender, RoutedEventArgs e) => OpenRegistrationHubAt(2);

        private void InvoiceAnalysisMenu_Click(object sender, RoutedEventArgs e)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ViewReports))
            {
                UiNotice.Show("این حساب اجازهٔ مشاهدهٔ گزارش‌های فاکتور را ندارد.", "دسترسی محدود");
                return;
            }
            OpenInvoiceBookAt(1);
        }

        private void PurchaseAnalysisMenu_Click(object sender, RoutedEventArgs e)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ViewReports))
            {
                UiNotice.Show("این حساب اجازهٔ مشاهدهٔ تحلیل خرید را ندارد.", "دسترسی محدود");
                return;
            }
            OpenPurchaseBookAt(1);
        }

        private void OpenJournalMenu_Click(object sender, RoutedEventArgs e) => OpenFinancialBankBook(0);

        private void OpenBankTransactionsMenu_Click(object sender, RoutedEventArgs e)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ManageBankLedger))
            {
                UiNotice.Show("این حساب اجازهٔ مدیریت تراکنش‌های بانکی را ندارد.", "دسترسی محدود");
                return;
            }
            OpenFinancialBankBook(1);
        }

        private void OpenFinancialAnalysisMenu_Click(object sender, RoutedEventArgs e)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ViewReports))
            {
                UiNotice.Show("این حساب اجازهٔ مشاهدهٔ تحلیل مالی را ندارد.", "دسترسی محدود");
                return;
            }
            OpenFinancialBankBook(UserSecurityService.HasPermission(AppPermission.ManageBankLedger) ? 2 : 1);
        }

        private void OpenBankAnalysisMenu_Click(object sender, RoutedEventArgs e)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ManageBankLedger))
            {
                UiNotice.Show("این حساب اجازهٔ مشاهدهٔ تحلیل گردش بانک را ندارد.", "دسترسی محدود");
                return;
            }
            int selectedTab = 1 + (UserSecurityService.HasPermission(AppPermission.ManageBankLedger) ? 1 : 0) +
                (UserSecurityService.HasPermission(AppPermission.ViewReports) ? 1 : 0);
            OpenFinancialBankBook(selectedTab);
        }

        private void OpenCatalogMenuSection_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is MenuItem item) || !int.TryParse(Convert.ToString(item.Tag, CultureInfo.InvariantCulture), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out int section) || section < 0 || section >= CatalogTransfer.Schemas.Length)
                return;

            ShowSettingsHub(0, section);
            if (section == 0) LoadCustomers();
            if (section == 5)
            {
                PaymentMethods.Reload();
                BankMethods.Reload();
            }
        }

        private void OpenSettingsMenuSection_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is MenuItem item) || !int.TryParse(Convert.ToString(item.Tag, CultureInfo.InvariantCulture), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out int section))
                return;
            ShowSettingsHub(section);
        }

        private void OpenInvoicePayments_Click(object sender, RoutedEventArgs e)
        {
            if (InvoiceScroll.Visibility != Visibility.Visible)
            {
                UiNotice.Show("برای بازکردن جزئیات پرداخت، ابتدا یک فاکتور را باز کنید.", "فاکتور جاری در دسترس نیست");
                return;
            }
            CloseInvoiceTools_Click(this, new RoutedEventArgs());
            PaymentsExpander.IsExpanded = true;
            PaymentsExpander.BringIntoView();
        }

        private void OpenInvoiceBankTransactions_Click(object sender, RoutedEventArgs e)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ManageBankLedger))
            {
                UiNotice.Show("این حساب اجازهٔ تخصیص تراکنش بانکی را ندارد.", "دسترسی محدود");
                return;
            }
            if (InvoiceScroll.Visibility != Visibility.Visible)
            {
                UiNotice.Show("برای تخصیص تراکنش بانکی، ابتدا یک فاکتور را باز کنید.", "فاکتور جاری در دسترس نیست");
                return;
            }
            CloseInvoiceTools_Click(this, new RoutedEventArgs());
            BankTransactionsExpander.IsExpanded = true;
            BankTransactionsExpander.BringIntoView();
        }

        private void OpenInvoiceWeighbridge_Click(object sender, RoutedEventArgs e)
        {
            if (InvoiceScroll.Visibility != Visibility.Visible)
            {
                UiNotice.Show("برای پیوند ریزتراکنش باسکول، ابتدا یک فاکتور را باز کنید.", "فاکتور جاری در دسترس نیست");
                return;
            }
            CloseInvoiceTools_Click(this, new RoutedEventArgs());
            OpenInvoiceDataPicker_Click(sender, e);
        }

        private void SetInvoiceToolsAvailable(bool available)
        {
            if (InvoiceToolsPopup != null) InvoiceToolsPopup.IsOpen = false;
            if (InvoiceControls != null) InvoiceControls.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
            if (InvoiceOperationsMenu != null) InvoiceOperationsMenu.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
            if (CurrentInvoiceMenuItem != null) CurrentInvoiceMenuItem.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
            if (InvoiceToolsMenuItem != null) InvoiceToolsMenuItem.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
            if (InvoiceToolsToggleButton != null)
            {
                InvoiceToolsToggleButton.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
                InvoiceToolsToggleButton.Content = "بازکردن ابزار فاکتور";
            }
            if (InvoiceToolsHintText != null) InvoiceToolsHintText.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        }

        private void CloseInvoiceTools_Click(object sender, RoutedEventArgs e)
        {
            if (InvoiceToolsPopup != null) InvoiceToolsPopup.IsOpen = false;
            if (InvoiceToolsToggleButton != null) InvoiceToolsToggleButton.Content = "بازکردن ابزار فاکتور";
        }

        private void InvoiceToolsToggle_Click(object sender, RoutedEventArgs e)
        {
            if (InvoiceToolsPopup.IsOpen)
            {
                CloseInvoiceTools_Click(sender, e);
                return;
            }
            if (InvoiceControls.Visibility != Visibility.Visible)
            {
                UiNotice.Show("ابزارهای فی، افت، گردکردن و هزینه فقط هنگام ویرایش فاکتور در دسترس‌اند.", "ابزار فاکتور");
                return;
            }
            if (!InvoiceControls.IsEnabled)
            {
                UiNotice.Show("فاکتور صادرشده فقط برای بازبینی است؛ ابزارهای محاسبه روی پیش‌نویس قابل‌ویرایش باز می‌شوند.", "فاکتور فقط‌خواندنی");
                return;
            }

            double headerHeight = WorkspaceRoot.RowDefinitions[0].ActualHeight;
            Point clockOrigin = ClockWidget.TransformToAncestor(WorkspaceRoot).Transform(new Point(0, 0));
            double preferredTop = clockOrigin.Y + ClockWidget.ActualHeight + 8;
            double availableHeight = Math.Max(260, ActualHeight - preferredTop - 12);
            double panelHeight = Math.Max(260, Math.Min(720, availableHeight));
            InvoiceControls.Height = panelHeight;
            InvoiceControls.MaxHeight = panelHeight;
            InvoiceToolsPopup.CustomPopupPlacementCallback = (popupSize, targetSize, offset) =>
            {
                Point currentClockOrigin = ClockWidget.TransformToAncestor(WorkspaceRoot).Transform(new Point(0, 0));
                double belowClock = currentClockOrigin.Y + ClockWidget.ActualHeight + 8;
                double visibleTop = Math.Max(headerHeight + 10, Math.Min(belowClock, ActualHeight - popupSize.Height - 12));
                double verticalOffset = visibleTop - currentClockOrigin.Y;
                return new[]
                {
                    new CustomPopupPlacement(new Point(0, verticalOffset), PopupPrimaryAxis.Vertical),
                    new CustomPopupPlacement(new Point(targetSize.Width - popupSize.Width, verticalOffset), PopupPrimaryAxis.Vertical)
                };
            };
            InvoiceControls.Visibility = Visibility.Visible;
            InvoiceToolsPopup.IsOpen = true;
            InvoiceToolsToggleButton.Content = "پنهان‌کردن ابزار فاکتور";
        }
    }
}

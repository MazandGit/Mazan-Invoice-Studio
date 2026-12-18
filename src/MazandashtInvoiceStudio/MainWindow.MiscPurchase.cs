using System;
using System.Windows;
using MazandashtInvoiceStudio.Services;
using MazandashtInvoiceStudio.Views;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void MiscPurchaseLedger_Click(object sender, RoutedEventArgs e) => OpenMiscPurchaseWindow(null);

        internal void RunMiscPurchaseWindowSmoke()
        {
            var window = new MiscellaneousPurchaseWindow { Owner = this };
            if (window.Content == null || window.Width < 1000 || window.Height < 700)
                throw new InvalidOperationException("The miscellaneous-purchase window did not initialize its workspace.");
            window.Show();
            window.UpdateLayout();
            if (!window.IsVisible) throw new InvalidOperationException("The miscellaneous-purchase ledger did not appear.");
            window.Close();
        }

        private void OpenMiscPurchaseWindow(string documentUid)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ViewMiscPurchases))
            {
                UiNotice.Show("این حساب اجازهٔ مشاهدهٔ دفتر خرید متفرقه را ندارد.", "دسترسی محدود");
                return;
            }
            try
            {
                var window = new MiscellaneousPurchaseWindow(documentUid) { Owner = this };
                window.ShowDialog();
                if (dashboardActive) dashboardLoading = RefreshDashboard();
            }
            catch (Exception ex) { UiNotice.Show("دفتر خرید متفرقه باز نشد: " + ex.Message, "خطای دفتر"); }
        }
    }
}

using System;
using System.Windows;
using MazandashtInvoiceStudio.Services;
using MazandashtInvoiceStudio.Views;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void BasketLedger_Click(object sender, RoutedEventArgs e)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ViewBasketLedger))
            {
                UiNotice.Show("این حساب اجازهٔ مشاهدهٔ دفتر مستقل گردش سبد را ندارد.", "دسترسی محدود");
                return;
            }
            try
            {
                var window = new BasketLedgerWindow { Owner = this };
                window.ShowDialog();
            }
            catch (Exception ex) { UiNotice.Show("دفتر گردش سبد باز نشد: " + ex.Message, "خطای دفتر"); }
        }

        private void UserManagement_Click(object sender, RoutedEventArgs e)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ManageUsers))
            {
                UiNotice.Show("فقط مدیر سامانه می‌تواند حساب‌ها و مجوزها را مدیریت کند.", "دسترسی محدود");
                return;
            }
            try
            {
                var window = new UserManagementWindow { Owner = this };
                window.ShowDialog();
            }
            catch (Exception ex) { UiNotice.Show("مدیریت کاربران باز نشد: " + ex.Message, "خطای دسترسی"); }
        }
    }
}

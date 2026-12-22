using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private bool minimizedByUser;
        private bool restoreMaximizeQueued;

        private void MainWindow_StateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized)
            {
                minimizedByUser = true;
                return;
            }
            if (WindowState == WindowState.Maximized)
            {
                minimizedByUser = false;
                restoreMaximizeQueued = false;
                return;
            }
            if (!minimizedByUser || restoreMaximizeQueued) return;

            restoreMaximizeQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
            {
                restoreMaximizeQueued = false;
                if (IsVisible && WindowState == WindowState.Normal) WindowState = WindowState.Maximized;
                minimizedByUser = false;
            }));
        }

        private void MinimizeWindow_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (e.Cancel) return;
            if (!ConfirmPendingDraftClose()) e.Cancel = true;
        }

        internal bool ConfirmPendingDraftClose()
        {
            if (!HasPendingInvoiceContent()) return true;

            MessageBoxResult choice = UiNotice.Show(
                "پیش‌نویس بازشده تغییرات دارد.\n\nبله: ذخیرهٔ پیش‌نویس و خروج\nخیر: خروج بدون ذخیره\nانصراف: ادامهٔ کار",
                "بستن نرم‌افزار", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
            if (choice == MessageBoxResult.Yes) return TrySaveDraft(showSuccessNotice: false);
            return choice == MessageBoxResult.No;
        }
    }
}

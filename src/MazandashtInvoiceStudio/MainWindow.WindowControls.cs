using System;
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
            CloseNavigation();
            WindowState = WindowState.Minimized;
        }

        private void CloseWindow_Click(object sender, RoutedEventArgs e)
        {
            CloseNavigation();
            if (HasPendingInvoiceContent() && UiNotice.Show(
                    "این پیش‌نویس تغییرات ذخیره‌نشده دارد. با بستن نرم‌افزار، این تغییرات کنار گذاشته می‌شوند. با وجود این ببندم؟",
                    "بستن نرم‌افزار", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            Close();
        }
    }
}

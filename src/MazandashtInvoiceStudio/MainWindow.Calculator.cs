using System;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void OpenCalculator_Click(object sender, RoutedEventArgs e)
        {
            string executable = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MazandashtCalculator.exe");
            if (!File.Exists(executable))
            {
                UiNotice.Show("فایل ماشین‌حساب مستقل کنار برنامه پیدا نشد. نصب را تعمیر کنید یا هر دو پروژهٔ WPF را بسازید.",
                    "ماشین‌حساب در دسترس نیست", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = executable,
                    WorkingDirectory = Path.GetDirectoryName(executable),
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                UiNotice.Show("اجرای ماشین‌حساب مستقل ناموفق بود: " + ex.Message,
                    "اجرای ماشین‌حساب", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}

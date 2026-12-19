using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MazandashtInvoiceStudio.Models;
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
            var preview = window.CreatePrintPreviewContent(new MiscellaneousPurchaseDocument
            {
                DocumentNumber = "MP-UI-SMOKE", IssueDate = DateTime.Today,
                Description = "سند آزمایشی چاپ خرید متفرقه", Total = 250m,
                Currency = "تومان", Status = "صادرشده"
            });
            var previewToolbar = preview.Children.OfType<WrapPanel>().SingleOrDefault();
            var previewViewer = preview.Children.OfType<FlowDocumentPageViewer>().SingleOrDefault();
            if (previewToolbar == null || previewViewer?.Document == null ||
                !previewToolbar.Children.OfType<Button>().Any(button => Convert.ToString(button.Content) == "چاپ…") ||
                !previewToolbar.Children.OfType<Button>().Any(button => Convert.ToString(button.Content) == "تناسب با پهنای صفحه") ||
                !previewToolbar.Children.OfType<TextBlock>().Any(label => Convert.ToString(label.Text).Contains("کاغذ:")))
                throw new InvalidOperationException("Miscellaneous-purchase print preview did not include print, paper-size and zoom controls.");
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

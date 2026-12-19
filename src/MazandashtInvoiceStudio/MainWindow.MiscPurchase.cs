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
            var view = new MiscellaneousPurchaseView();
            if (view.Content == null || view.MinWidth < 1000 || view.MinHeight < 700)
                throw new InvalidOperationException("The miscellaneous-purchase workspace did not initialize its embedded view.");
            int windowCount = Application.Current?.Windows.Count ?? 0;
            if (!ShowInlineWindow(view))
                throw new InvalidOperationException("The miscellaneous-purchase view could not be shown in the main workspace.");
            UpdateLayout();
            if (InlinePanel.Visibility != Visibility.Visible || InlineContent.Content == null ||
                (Application.Current?.Windows.Count ?? 0) != windowCount)
                throw new InvalidOperationException("The miscellaneous-purchase ledger opened a separate window instead of the main workspace.");

            var preview = view.CreatePrintPreviewContent(new MiscellaneousPurchaseDocument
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
            InlineClose_Click(this, new RoutedEventArgs());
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
                var view = new MiscellaneousPurchaseView(documentUid);
                ShowInlineWindow(view);
            }
            catch (Exception ex) { UiNotice.Show("دفتر خرید متفرقه باز نشد: " + ex.Message, "خطای دفتر"); }
        }
    }
}

using System;
using System.Windows;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void OpenCalculator_Click(object sender, RoutedEventArgs e)
        {
            try { CalculatorIntegrationService.OpenIndependent(this); }
            catch (Exception ex)
            {
                UiNotice.Show("اجرای ماشین‌حساب مستقل ناموفق بود: " + ex.Message,
                    "اجرای ماشین‌حساب", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OpenCalculatorForPanelPrice_Click(object sender, RoutedEventArgs e)
        {
            if (!CanEditInvoice()) return;
            InvoiceLine targetRow = LinesGrid.CurrentItem as InvoiceLine ?? LinesGrid.SelectedItem as InvoiceLine;
            if (targetRow == null)
            {
                UiNotice.Show("ابتدا یک ردیف پیش‌نویس را انتخاب کنید.", "ماشین‌حساب فاکتور", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string sourceInvoiceUid = invoice?.Uid ?? "";
            string initialExpression = PanelPriceBox?.Text ?? "";
            try
            {
                CalculatorIntegrationService.OpenForForm(this, initialExpression, "فیلد فی قلم", value =>
                {
                    // The invoice/row may have changed while the independent calculator was open.
                    // In that case the result is rejected rather than applied to a different row.
                    InvoiceLine currentRow = LinesGrid.CurrentItem as InvoiceLine ?? LinesGrid.SelectedItem as InvoiceLine;
                    if (invoice == null || invoice.Status != "پیش‌نویس" || !invoice.Lines.Contains(targetRow) ||
                        !string.Equals(invoice.Uid, sourceInvoiceUid, StringComparison.Ordinal) || !ReferenceEquals(currentRow, targetRow) ||
                        !string.Equals(PanelPriceBox?.Text ?? "", initialExpression, StringComparison.Ordinal))
                        throw new InvalidOperationException("فاکتور، ردیف یا مقدار فیلد مبدأ هنگام محاسبه تغییر کرده است؛ نتیجه اعمال نشد.");
                    if (value < 0m) throw new ArgumentOutOfRangeException(nameof(value), "فی باید نامنفی باشد.");
                    PanelPriceBox.Text = PersianText.Digits(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    PanelPriceBox.Focus();
                    PanelPriceBox.SelectAll();
                    PanelErrorText.Text = "نتیجه فقط در فیلد آماده قرار گرفت؛ برای تغییر ردیف، «اعمال به ردیف منتخب» را جداگانه بزنید.";
                });
            }
            catch (Exception ex)
            {
                UiNotice.Show("ماشین‌حساب برای فیلد فی اجرا نشد: " + ex.Message,
                    "ماشین‌حساب فاکتور", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}

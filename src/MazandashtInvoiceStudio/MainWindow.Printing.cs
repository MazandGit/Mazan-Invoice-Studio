using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void PreviewManagement_Click(object sender, RoutedEventArgs e)
        {
            if (invoice == null || invoice.Status == "پیش‌نویس")
            {
                ArchiveStatus.Text = "برای پیش‌نمایش مدیریتی، ابتدا فاکتور را صادر کنید.";
                return;
            }
            try
            {
                Invoice saved = Database.LoadInvoiceByUid(invoice.Uid);
                if (saved == null) throw new InvalidOperationException("سند ثبت‌شده پیدا نشد.");
                var window = new WorkspaceView
                {
                    Caption = "پیش‌نمایش داخلی مدیریت · " + saved.InvoiceNumber,
                    Width = 1100,
                    Height = 900,
                    MinWidth = 720,
                    MinHeight = 540
                };
                FlowDocument document = ManagementPrintDocument.Printable(saved);
                var layout = new DockPanel { FlowDirection = FlowDirection.RightToLeft, Margin = new Thickness(12) };
                var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
                var viewer = new FlowDocumentPageViewer
                {
                    Document = document,
                    Height = Math.Max(500, ActualHeight - 190),
                    MinWidth = 680,
                    Zoom = 85
                };
                AddPreviewZoomControls(toolbar, viewer, document);
                toolbar.Children.Add(CreatePreviewPrintButton(document, "Management Invoice " + saved.InvoiceNumber));
                DockPanel.SetDock(toolbar, Dock.Top);
                layout.Children.Add(toolbar);
                layout.Children.Add(viewer);
                window.Content = layout;
                ShowInlineWindow(window);
            }
            catch (Exception ex) { UiNotice.Show(ex.Message, "پیش‌نمایش مدیریتی"); }
        }

        private void PrintManagement_Click(object sender, RoutedEventArgs e)
        {
            if (invoice == null || invoice.Status == "پیش‌نویس")
            {
                ArchiveStatus.Text = "برای چاپ مدیریتی، ابتدا فاکتور را صادر کنید.";
                return;
            }
            try
            {
                Invoice saved = Database.LoadInvoiceByUid(invoice.Uid);
                if (saved == null) throw new InvalidOperationException("سند ثبت‌شده پیدا نشد.");
                PrintFlowDocument(ManagementPrintDocument.Printable(saved), "Management Invoice " + saved.InvoiceNumber);
            }
            catch (Exception ex) { UiNotice.Show(ex.Message, "چاپ مدیریتی انجام نشد"); }
        }

        private void PreviewPaymentReceipt(Invoice source, Payment payment, DataGrid editingGrid = null)
        {
            try
            {
                if (!TryLoadStoredPayment(source, payment, editingGrid, out Invoice saved, out Payment stored)) return;
                ShowPrintPreview(PaymentReceiptDocument.Printable(saved, stored), "پیش‌نمایش رسید · " + saved.InvoiceNumber);
            }
            catch (Exception ex) { UiNotice.Show(ex.Message, "پیش‌نمایش رسید پرداخت / دریافت"); }
        }

        private void PrintPaymentReceipt(Invoice source, Payment payment, DataGrid editingGrid = null)
        {
            try
            {
                if (!TryLoadStoredPayment(source, payment, editingGrid, out Invoice saved, out Payment stored)) return;
                PrintFlowDocument(PaymentReceiptDocument.Printable(saved, stored), "Payment Receipt " + saved.InvoiceNumber);
            }
            catch (Exception ex) { UiNotice.Show(ex.Message, "چاپ رسید پرداخت / دریافت"); }
        }

        private bool TryLoadStoredPayment(Invoice source, Payment payment, DataGrid editingGrid, out Invoice saved, out Payment stored)
        {
            saved = null;
            stored = null;
            if (editingGrid != null && !editingGrid.IsReadOnly && !CommitGrid(editingGrid)) return false;
            if (source == null || payment == null) throw new InvalidOperationException("ردیف پرداخت انتخاب‌شده پیدا نشد.");
            if (source.Status == "پیش‌نویس") throw new InvalidOperationException("رسید قابل امضا را پس از صدور فاکتور و ثبت ردیف پرداخت چاپ کنید؛ ردیف پیش‌نویس هنوز سند نهایی نیست.");
            if (source.Options.KindUnconfirmed) throw new InvalidOperationException("نوع خرید یا فروش فاکتور را پیش از چاپ رسید مشخص کنید.");
            saved = Database.LoadInvoiceByUid(source.Uid);
            bool unchanged = saved != null && saved.Payments.Count == source.Payments.Count;
            if (unchanged)
                for (int index = 0; index < source.Payments.Count; index++)
                    if (!SamePaymentContent(source.Payments[index], saved.Payments[index])) { unchanged = false; break; }
            int rowIndex = source.Payments.IndexOf(payment);
            if (!unchanged || rowIndex < 0)
                throw new InvalidOperationException("این ردیف نسبت به نسخهٔ ذخیره‌شده تغییر کرده است؛ ابتدا تغییرات تسویه را ثبت کنید، سپس رسید را باز یا چاپ کنید.");
            stored = saved.Payments[rowIndex];
            return true;
        }

        private static bool SamePaymentContent(Payment left, Payment right)
        {
            return left != null && right != null &&
                string.Equals(left.EvidenceKey ?? "", right.EvidenceKey ?? "", StringComparison.Ordinal) &&
                string.Equals(left.Method ?? "", right.Method ?? "", StringComparison.Ordinal) &&
                left.Amount == right.Amount && left.PaymentDate == right.PaymentDate && left.DueDate == right.DueDate &&
                string.Equals(left.Bank ?? "", right.Bank ?? "", StringComparison.Ordinal) &&
                string.Equals(left.TrackingCode ?? "", right.TrackingCode ?? "", StringComparison.Ordinal) &&
                string.Equals(left.ChequeNumber ?? "", right.ChequeNumber ?? "", StringComparison.Ordinal) &&
                string.Equals(left.Notes ?? "", right.Notes ?? "", StringComparison.Ordinal) &&
                string.Equals(left.ConfirmationState ?? "", right.ConfirmationState ?? "", StringComparison.Ordinal) &&
                left.HasReceiptEvidence == right.HasReceiptEvidence;
        }

        private void PreviewBankAllocationReceipt(Invoice source, BankTransactionAllocation allocation)
        {
            try
            {
                if (!TryLoadStoredBankAllocation(source, allocation, out Invoice saved, out BankTransactionAllocation stored)) return;
                ShowPrintPreview(PaymentReceiptDocument.Printable(saved, stored), "پیش‌نمایش تخصیص بانکی · " + saved.InvoiceNumber);
            }
            catch (Exception ex) { UiNotice.Show(ex.Message, "پیش‌نمایش برگهٔ تخصیص بانکی"); }
        }

        private void PrintBankAllocationReceipt(Invoice source, BankTransactionAllocation allocation)
        {
            try
            {
                if (!TryLoadStoredBankAllocation(source, allocation, out Invoice saved, out BankTransactionAllocation stored)) return;
                PrintFlowDocument(PaymentReceiptDocument.Printable(saved, stored), "Bank Allocation " + saved.InvoiceNumber);
            }
            catch (Exception ex) { UiNotice.Show(ex.Message, "چاپ برگهٔ تخصیص بانکی"); }
        }

        private bool TryLoadStoredBankAllocation(Invoice source, BankTransactionAllocation allocation, out Invoice saved, out BankTransactionAllocation stored)
        {
            saved = null;
            stored = null;
            if (source == null || allocation == null) throw new InvalidOperationException("ردیف تخصیص بانکی انتخاب‌شده پیدا نشد.");
            if (source.Status == "پیش‌نویس") throw new InvalidOperationException("برگهٔ تخصیص را پس از صدور فاکتور چاپ کنید؛ تخصیصِ پیش‌نویس هنوز در ماندهٔ قطعی نیست.");
            saved = Database.LoadInvoiceByUid(source.Uid);
            stored = saved?.BankTransactionAllocations.SingleOrDefault(item => item.AllocationId == allocation.AllocationId);
            if (stored == null) throw new InvalidOperationException("تخصیص انتخاب‌شده دیگر در پرونده وجود ندارد؛ فهرست را بازخوانی کنید.");
            if (!SameBankAllocationContent(allocation, stored)) throw new InvalidOperationException("اطلاعات تخصیص پس از بارگذاری این فهرست تغییر کرده است؛ پنل را دوباره باز کنید.");
            return true;
        }

        private static bool SameBankAllocationContent(BankTransactionAllocation left, BankTransactionAllocation right)
        {
            return left != null && right != null && left.AllocationId == right.AllocationId &&
                string.Equals(left.TransactionId ?? "", right.TransactionId ?? "", StringComparison.Ordinal) &&
                string.Equals(left.InvoiceUid ?? "", right.InvoiceUid ?? "", StringComparison.Ordinal) &&
                string.Equals(left.InvoiceNumber ?? "", right.InvoiceNumber ?? "", StringComparison.Ordinal) &&
                string.Equals(left.CustomerCode ?? "", right.CustomerCode ?? "", StringComparison.Ordinal) &&
                left.TransactionDate == right.TransactionDate &&
                string.Equals(left.Direction ?? "", right.Direction ?? "", StringComparison.Ordinal) &&
                left.Amount == right.Amount && string.Equals(left.Currency ?? "", right.Currency ?? "", StringComparison.Ordinal) &&
                string.Equals(left.Bank ?? "", right.Bank ?? "", StringComparison.Ordinal) &&
                string.Equals(left.Reference ?? "", right.Reference ?? "", StringComparison.Ordinal) &&
                string.Equals(left.Description ?? "", right.Description ?? "", StringComparison.Ordinal) &&
                string.Equals(left.ConfirmationState ?? "", right.ConfirmationState ?? "", StringComparison.Ordinal) &&
                left.IsLinked == right.IsLinked;
        }

        private void ShowPrintPreview(FlowDocument document, string caption)
        {
            var window = new WorkspaceView
            {
                Caption = caption,
                Width = 1000,
                Height = 850,
                MinWidth = 680,
                MinHeight = 520
            };
            var layout = new DockPanel { FlowDirection = FlowDirection.RightToLeft, Margin = new Thickness(12) };
            var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
            var viewer = new FlowDocumentPageViewer
            {
                Document = document,
                Height = Math.Max(500, ActualHeight - 190),
                MinWidth = 600,
                Zoom = 85
            };
            AddPreviewZoomControls(toolbar, viewer, document);
            toolbar.Children.Add(CreatePreviewPrintButton(document, caption));
            DockPanel.SetDock(toolbar, Dock.Top);
            layout.Children.Add(toolbar);
            layout.Children.Add(viewer);
            window.Content = layout;
            ShowInlineWindow(window);
        }

        internal static Button CreatePreviewPrintButton(FlowDocument document, string jobName)
        {
            var print = new Button
            {
                Content = "چاپ…", MinWidth = 100, MinHeight = 36, Margin = new Thickness(3),
                Padding = new Thickness(12, 5, 12, 5),
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(23, 107, 91)),
                Foreground = System.Windows.Media.Brushes.White, FontWeight = FontWeights.SemiBold,
                ToolTip = "چاپ با اندازه و جهت انتخاب‌شده در تنظیمات چاپ"
            };
            print.Click += (sender, args) =>
            {
                try
                {
                    if (!PrintFlowDocument(document, jobName)) return;
                    UiNotice.Show("سند به صف چاپ ویندوز ارسال شد.", "چاپ پیش‌نمایش");
                }
                catch (Exception ex) { UiNotice.Show(ex.Message, "چاپ پیش‌نمایش انجام نشد"); }
            };
            return print;
        }

        internal static void AddPreviewZoomControls(Panel toolbar, FlowDocumentPageViewer viewer, FlowDocument document)
        {
            if (toolbar == null || viewer == null || document == null) return;
            bool fitToWidth = true;
            var zoomLabel = new TextBlock
            {
                Text = "۸۵٪",
                Width = 54,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = FontWeights.SemiBold,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(42, 73, 59)),
                Margin = new Thickness(3, 0, 3, 0)
            };
            var minus = new Button { Content = "−", ToolTip = "کوچک‌نمایی پیش‌نمایش", MinWidth = 36, MinHeight = 32, Margin = new Thickness(2), Padding = new Thickness(8, 3, 8, 3) };
            var plus = new Button { Content = "+", ToolTip = "بزرگ‌نمایی پیش‌نمایش", MinWidth = 36, MinHeight = 32, Margin = new Thickness(2), Padding = new Thickness(8, 3, 8, 3) };
            var fit = new Button { Content = "تناسب با پهنای صفحه", ToolTip = "بزرگ‌نمایی متناسب با اندازهٔ کاغذ و عرض پنجره", MinHeight = 32, Margin = new Thickness(4, 2, 8, 2), Padding = new Thickness(10, 3, 10, 3) };
            var paper = new TextBlock
            {
                Text = PrintLayout.PaperDescription(),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(82, 98, 89)),
                Margin = new Thickness(8, 2, 8, 2)
            };

            Action updateLabel = () => zoomLabel.Text = PersianText.Digits(Math.Round(viewer.Zoom).ToString("0", CultureInfo.InvariantCulture) + "٪");
            Action fitWidth = () =>
            {
                if (viewer.ActualWidth < 120 || document.PageWidth <= 0) return;
                double availableWidth = Math.Max(100, viewer.ActualWidth - 56);
                viewer.Zoom = Math.Max(35, Math.Min(200, availableWidth / document.PageWidth * 100));
                updateLabel();
            };
            Action<double> setManualZoom = value =>
            {
                fitToWidth = false;
                viewer.Zoom = Math.Max(35, Math.Min(200, value));
                updateLabel();
            };

            minus.Click += (sender, args) => setManualZoom(viewer.Zoom - 10);
            plus.Click += (sender, args) => setManualZoom(viewer.Zoom + 10);
            fit.Click += (sender, args) => { fitToWidth = true; fitWidth(); };
            viewer.Loaded += (sender, args) => fitWidth();
            viewer.SizeChanged += (sender, args) => { if (fitToWidth) fitWidth(); };

            toolbar.Children.Add(paper);
            toolbar.Children.Add(fit);
            toolbar.Children.Add(minus);
            toolbar.Children.Add(zoomLabel);
            toolbar.Children.Add(plus);
        }

        internal static bool PrintFlowDocument(FlowDocument document, string jobName)
        {
            var dialog = new PrintDialog();
            PrintLayout.Configure(dialog);
            if (dialog.ShowDialog() != true) return false;
            PrintLayout.Validate(dialog, document);
            if (dialog.PrintableAreaWidth < document.PageWidth - document.PagePadding.Left - document.PagePadding.Right ||
                dialog.PrintableAreaHeight < document.PageHeight - document.PagePadding.Top - document.PagePadding.Bottom)
                throw new InvalidOperationException("اندازه کاغذ و فضای قابل چاپ چاپگر را بررسی کنید.");
            dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, jobName);
            return true;
        }
    }
}

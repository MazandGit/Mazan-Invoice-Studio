using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private sealed class PrintPreviewMetadata
        {
            internal bool IsPrintable;
            internal int PageCount;
            internal Action BeforePrint;
            internal Action AfterPrint;
        }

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
                Action beforePrint = () => RecordInvoicePrintAttempt(saved);
                Action afterPrint = () => RecordInvoicePrintSubmission(saved);
                viewer.Tag = new PrintPreviewMetadata
                {
                    IsPrintable = true,
                    BeforePrint = beforePrint,
                    AfterPrint = afterPrint
                };
                toolbar.Children.Add(CreatePreviewPrintButton(document, "Management Invoice " + saved.InvoiceNumber,
                    afterPrint, beforePrint: beforePrint));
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
                if (PrintFlowDocument(ManagementPrintDocument.Printable(saved), "Management Invoice " + saved.InvoiceNumber,
                    beforePrint: () => RecordInvoicePrintAttempt(saved)))
                    RecordInvoicePrintSubmission(saved);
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

        internal static Button CreatePreviewPrintButton(FlowDocument document, string jobName, Action afterPrint = null,
            bool? landscapeOverride = null, Action beforePrint = null)
        {
            var print = new Button
            {
                Content = "چاپ…", MinWidth = 100, MinHeight = 36, Margin = new Thickness(3),
                Padding = new Thickness(12, 5, 12, 5),
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(23, 107, 91)),
                Foreground = System.Windows.Media.Brushes.White, FontWeight = FontWeights.SemiBold,
                ToolTip = "چاپ با اندازه و جهت نمایش‌داده‌شده در پیش‌نمایش"
            };
            System.Windows.Automation.AutomationProperties.SetName(print, "چاپ سند پیش‌نمایش");
            print.Click += (sender, args) =>
            {
                try
                {
                    if (!PrintFlowDocument(document, jobName, landscapeOverride, beforePrint)) return;
                    afterPrint?.Invoke();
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
            bool updatingControls = false;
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
            var zoomSlider = new Slider
            {
                Minimum = 35,
                Maximum = 200,
                Value = Math.Max(35, Math.Min(200, viewer.Zoom)),
                Width = 118,
                MinHeight = 30,
                SmallChange = 5,
                LargeChange = 10,
                TickFrequency = 5,
                IsSnapToTickEnabled = false,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 2, 4, 2),
                ToolTip = "بزرگ‌نمایی دستی پیش‌نمایش؛ از ۳۵ تا ۲۰۰ درصد"
            };
            var paper = new TextBlock
            {
                Text = ReportPrintDocument.TryGetLandscape(document, out bool reportLandscape)
                    ? PrintLayout.PaperDescription(reportLandscape)
                    : PrintLayout.PaperDescription(),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(82, 98, 89)),
                Margin = new Thickness(8, 2, 8, 2)
            };
            System.Windows.Automation.AutomationProperties.SetName(minus, "کوچک‌نمایی پیش‌نمایش چاپ");
            System.Windows.Automation.AutomationProperties.SetName(plus, "بزرگ‌نمایی پیش‌نمایش چاپ");
            System.Windows.Automation.AutomationProperties.SetName(fit, "تناسب پیش‌نمایش با پهنای صفحه");
            System.Windows.Automation.AutomationProperties.SetName(zoomSlider, "درجهٔ بزرگ‌نمایی پیش‌نمایش چاپ");
            System.Windows.Automation.AutomationProperties.SetName(zoomLabel, "درصد بزرگ‌نمایی پیش‌نمایش چاپ");

            Action updateControls = () =>
            {
                updatingControls = true;
                try
                {
                    double current = Math.Max(35, Math.Min(200, viewer.Zoom));
                    if (Math.Abs(zoomSlider.Value - current) > 0.1) zoomSlider.Value = current;
                    zoomLabel.Text = PersianText.Digits(Math.Round(current).ToString("0", CultureInfo.InvariantCulture) + "٪");
                }
                finally { updatingControls = false; }
            };
            Action<double> setManualZoom = value =>
            {
                fitToWidth = false;
                double next = Math.Max(35, Math.Min(200, value));
                if (Math.Abs(viewer.Zoom - next) > 0.1) viewer.Zoom = next;
                if (viewer.IsLoaded) viewer.UpdateLayout();
                viewer.InvalidateVisual();
                updateControls();
            };
            Action fitWidth = () =>
            {
                if (viewer.ActualWidth < 120 || double.IsNaN(document.PageWidth) ||
                    double.IsInfinity(document.PageWidth) || document.PageWidth <= 0) return;
                double availableWidth = Math.Max(100, viewer.ActualWidth - 56);
                double next = Math.Max(35, Math.Min(200, availableWidth / document.PageWidth * 100));
                if (Math.Abs(viewer.Zoom - next) > 0.1) viewer.Zoom = next;
                viewer.InvalidateVisual();
                updateControls();
            };

            zoomSlider.ValueChanged += (sender, args) =>
            {
                if (!updatingControls) setManualZoom(args.NewValue);
            };
            minus.Click += (sender, args) => setManualZoom(viewer.Zoom - 10);
            plus.Click += (sender, args) => setManualZoom(viewer.Zoom + 10);
            fit.Click += (sender, args) => { fitToWidth = true; fitWidth(); };
            viewer.Loaded += (sender, args) => fitWidth();
            viewer.SizeChanged += (sender, args) => { if (fitToWidth) fitWidth(); };
            viewer.PreviewMouseWheel += (sender, args) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.Control) return;
                setManualZoom(viewer.Zoom + (args.Delta > 0 ? 10 : -10));
                args.Handled = true;
            };

            toolbar.Children.Add(paper);
            toolbar.Children.Add(fit);
            toolbar.Children.Add(minus);
            toolbar.Children.Add(zoomLabel);
            toolbar.Children.Add(plus);
            toolbar.Children.Add(zoomSlider);
        }

        internal static int GetDocumentPageCount(FlowDocument document)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            DocumentPaginator paginator = ((IDocumentPaginatorSource)document).DocumentPaginator;
            paginator.ComputePageCount();
            if (paginator.PageCount < 1) throw new InvalidOperationException("صفحهٔ قابل پیش‌نمایش پیدا نشد.");
            return paginator.PageCount;
        }

        internal static void AddInvoicePageNavigationControls(Panel toolbar, FlowDocumentPageViewer viewer, int pageCount)
        {
            if (toolbar == null || viewer == null) return;
            int totalPages = Math.Max(1, pageCount);
            int currentPage = 1;
            var pageLabel = new TextBlock
            {
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 112,
                FontWeight = FontWeights.SemiBold,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(42, 73, 59)),
                Margin = new Thickness(6, 2, 6, 2),
                ToolTip = "پیش‌نمایش صفحه‌بندی‌شدهٔ کل فاکتور؛ چاپ همهٔ صفحه‌ها انجام می‌شود."
            };
            Button MakePageButton(string caption, string accessibleName, string tooltip)
            {
                var button = new Button
                {
                    Content = caption,
                    MinWidth = 66,
                    MinHeight = 32,
                    Margin = new Thickness(2),
                    Padding = new Thickness(8, 3, 8, 3),
                    ToolTip = tooltip
                };
                System.Windows.Automation.AutomationProperties.SetName(button, accessibleName);
                return button;
            }
            var first = MakePageButton("اول", "رفتن به صفحهٔ اول فاکتور", "نمایش صفحهٔ اول فاکتور");
            var previous = MakePageButton("قبلی", "رفتن به صفحهٔ قبلی فاکتور", "نمایش صفحهٔ قبلی");
            var next = MakePageButton("بعدی", "رفتن به صفحهٔ بعدی فاکتور", "نمایش صفحهٔ بعدی");
            var last = MakePageButton("آخر", "رفتن به صفحهٔ آخر فاکتور", "نمایش صفحهٔ آخر فاکتور");
            System.Windows.Automation.AutomationProperties.SetName(pageLabel, "شماره و تعداد صفحه‌های پیش‌نمایش فاکتور");

            Action updateControls = () =>
            {
                pageLabel.Text = "صفحهٔ " + PersianText.Digits(currentPage.ToString(CultureInfo.InvariantCulture)) +
                    " از " + PersianText.Digits(totalPages.ToString(CultureInfo.InvariantCulture));
                first.IsEnabled = previous.IsEnabled = currentPage > 1;
                next.IsEnabled = last.IsEnabled = currentPage < totalPages;
            };
            Action<int> navigate = page =>
            {
                currentPage = Math.Max(1, Math.Min(totalPages, page));
                viewer.GoToPage(currentPage);
                updateControls();
            };
            first.Click += (sender, args) => navigate(1);
            previous.Click += (sender, args) => navigate(currentPage - 1);
            next.Click += (sender, args) => navigate(currentPage + 1);
            last.Click += (sender, args) => navigate(totalPages);
            viewer.PreviewKeyDown += (sender, args) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.None) return;
                if (args.Key == Key.PageUp) { navigate(currentPage - 1); args.Handled = true; }
                else if (args.Key == Key.PageDown) { navigate(currentPage + 1); args.Handled = true; }
                else if (args.Key == Key.Home) { navigate(1); args.Handled = true; }
                else if (args.Key == Key.End) { navigate(totalPages); args.Handled = true; }
            };
            viewer.PreviewMouseWheel += (sender, args) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.None) return;
                navigate(currentPage + (args.Delta < 0 ? 1 : -1));
                args.Handled = true;
            };
            viewer.Loaded += (sender, args) => { viewer.GoToPage(currentPage); updateControls(); };
            updateControls();
            toolbar.Children.Add(pageLabel);
            toolbar.Children.Add(first);
            toolbar.Children.Add(previous);
            toolbar.Children.Add(next);
            toolbar.Children.Add(last);
        }

        private FrameworkElement BuildInlineReportPreview(FlowDocument document, string caption)
        {
            var layout = new DockPanel { FlowDirection = FlowDirection.RightToLeft, Margin = new Thickness(4) };
            var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
            var viewer = new FlowDocumentPageViewer
            {
                Document = document,
                Height = Math.Max(500, ActualHeight - 240),
                MinWidth = 620,
                Zoom = 85
            };
            AddPreviewZoomControls(toolbar, viewer, document);
            bool? landscapeOverride = ReportPrintDocument.TryGetLandscape(document, out bool reportLandscape)
                ? reportLandscape : (bool?)null;
            toolbar.Children.Add(CreatePreviewPrintButton(document, caption, null, landscapeOverride));
            DockPanel.SetDock(toolbar, Dock.Top);
            layout.Children.Add(toolbar);
            layout.Children.Add(viewer);
            return layout;
        }

        private void PrintInlinePage_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!(InlineContent.Content is FrameworkElement content))
                    throw new InvalidOperationException("صفحهٔ فعالی برای چاپ وجود ندارد.");
                FlowDocumentPageViewer activeViewer = ReportPrintDocument.FindActivePageViewer(content);
                if (activeViewer?.Document is FlowDocument activeDocument)
                {
                    var previewMetadata = activeViewer.Tag as PrintPreviewMetadata;
                    if (previewMetadata != null && !previewMetadata.IsPrintable)
                    {
                        UiNotice.Show("این پیش‌نمایش مربوط به پیش‌نویس است؛ پس از صدور فاکتور می‌توانید آن را چاپ کنید.", "چاپ پیش‌نویس مجاز نیست");
                        return;
                    }
                    bool? landscapeOverride = ReportPrintDocument.TryGetLandscape(activeDocument, out bool reportLandscape)
                        ? reportLandscape : (bool?)null;
                    if (!PrintFlowDocument(activeDocument, "Report " + InlineTitle.Text, landscapeOverride,
                        previewMetadata?.BeforePrint)) return;
                    previewMetadata?.AfterPrint?.Invoke();
                    UiNotice.Show("سند به صف چاپ ویندوز ارسال شد.", "چاپ صفحهٔ جاری");
                    return;
                }

                FlowDocument report = ReportPrintDocument.Printable(content, InlineTitle.Text);
                string caption = string.IsNullOrWhiteSpace(InlineTitle.Text) ? "گزارش" : InlineTitle.Text;
                FrameworkElement preview = BuildInlineReportPreview(report, caption);
                if (!ShowInlineSubpage(preview, "پیش‌نمایش چاپ · " + caption))
                    throw new InvalidOperationException("پیش‌نمایش گزارش باز نشد؛ صفحهٔ فعلی را دوباره انتخاب کنید.");
            }
            catch (Exception ex) { UiNotice.Show(ex.Message, "چاپ صفحهٔ جاری انجام نشد"); }
        }

        internal static bool PrintFlowDocument(FlowDocument document, string jobName, bool? landscapeOverride = null,
            Action beforePrint = null)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            var dialog = new PrintDialog();
            if (landscapeOverride.HasValue) PrintLayout.Configure(dialog, landscapeOverride);
            else PrintLayout.Configure(dialog);
            if (dialog.ShowDialog() != true) return false;
            PrintLayout.Validate(dialog, document);
            if (dialog.PrintableAreaWidth < document.PageWidth - document.PagePadding.Left - document.PagePadding.Right ||
                dialog.PrintableAreaHeight < document.PageHeight - document.PagePadding.Top - document.PagePadding.Bottom)
                throw new InvalidOperationException("اندازه کاغذ و فضای قابل چاپ چاپگر را بررسی کنید.");
            DocumentPaginator paginator = ((IDocumentPaginatorSource)document).DocumentPaginator;
            paginator.ComputePageCount();
            if (paginator.PageCount < 1) throw new InvalidOperationException("هیچ صفحه‌ای برای چاپ وجود ندارد.");
            beforePrint?.Invoke();
            dialog.PrintDocument(paginator, jobName);
            return true;
        }
    }
}

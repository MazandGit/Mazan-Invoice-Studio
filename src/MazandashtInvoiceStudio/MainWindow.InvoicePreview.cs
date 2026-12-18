using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Win32;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void ShowInvoicePreview(Invoice previewInvoice, FlowDocument document, bool markPrintedAfterJob)
        {
            if (previewInvoice == null) throw new ArgumentNullException(nameof(previewInvoice));
            if (document == null) throw new ArgumentNullException(nameof(document));

            var window = new WorkspaceView
            {
                Caption = "پیش‌نمایش فاکتور · " + (previewInvoice.InvoiceNumber ?? ""),
                Width = 1100,
                Height = 900,
                MinWidth = 700,
                MinHeight = 540
            };
            var layout = new DockPanel { FlowDirection = FlowDirection.RightToLeft, LastChildFill = true };
            var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
            var printButton = new Button { Content = "چاپ…", MinWidth = 100, MinHeight = 39, Margin = new Thickness(3), Padding = new Thickness(12, 6, 12, 6), Background = new SolidColorBrush(Color.FromRgb(23, 107, 91)), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold };
            var imageButton = new Button { Content = "ذخیرهٔ تصویر PNG", MinWidth = 150, MinHeight = 39, Margin = new Thickness(3), Padding = new Thickness(12, 6, 12, 6) };
            var pdfButton = new Button { Content = "ذخیرهٔ PDF", MinWidth = 120, MinHeight = 39, Margin = new Thickness(3), Padding = new Thickness(12, 6, 12, 6) };
            var hint = new TextBlock
            {
                Text = "تصویر همهٔ صفحه‌ها ذخیره می‌شود؛ PDF با حفظ دقیق چیدمان چاپ به‌صورت تصویرمحور ساخته می‌شود.",
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(83, 103, 93)),
                Margin = new Thickness(10, 4, 10, 4)
            };
            printButton.IsEnabled = !string.Equals(previewInvoice.Status, "پیش‌نویس", StringComparison.Ordinal);
            printButton.ToolTip = printButton.IsEnabled ? "بازکردن پنجرهٔ چاپ ویندوز" : "برای چاپ، ابتدا فاکتور را صادر کنید.";
            toolbar.Children.Add(printButton);
            toolbar.Children.Add(imageButton);
            toolbar.Children.Add(pdfButton);
            toolbar.Children.Add(hint);
            DockPanel.SetDock(toolbar, Dock.Top);
            layout.Children.Add(toolbar);

            var viewer = new FlowDocumentPageViewer
            {
                Document = document,
                Height = Math.Max(500, ActualHeight - 220),
                MinWidth = 620,
                Zoom = 85
            };
            AddPreviewZoomControls(toolbar, viewer, document);
            layout.Children.Add(viewer);
            window.Content = layout;

            printButton.Click += (sender, args) =>
            {
                try
                {
                    if (!PrintFlowDocument(document, "Invoice " + (previewInvoice.InvoiceNumber ?? ""))) return;
                    if (markPrintedAfterJob) RecordInvoicePrintSubmission(previewInvoice);
                    UiNotice.Show("سند به صف چاپ ویندوز ارسال شد.", "چاپ فاکتور");
                }
                catch (Exception ex) { UiNotice.Show(ex.Message, "چاپ فاکتور انجام نشد"); }
            };
            imageButton.Click += (sender, args) => ExportInvoicePreviewImage(document, previewInvoice);
            pdfButton.Click += (sender, args) => ExportInvoicePreviewPdf(document, previewInvoice);
            ShowInlineWindow(window);
        }

        private void ExportInvoicePreviewImage(FlowDocument document, Invoice previewInvoice)
        {
            var dialog = new SaveFileDialog
            {
                Title = "ذخیرهٔ صفحه‌های پیش‌نمایش به‌صورت PNG",
                Filter = "تصویر PNG (*.png)|*.png",
                DefaultExt = ".png",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = "Invoice-" + SafeInvoiceFileName(previewInvoice) + ".png"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                int pages = InvoiceDocumentExporter.SavePngPages(document, dialog.FileName);
                string output = pages == 1 ? dialog.FileName : Path.GetFileNameWithoutExtension(dialog.FileName) + "-page-01.png … -page-" + pages.ToString("D2") + ".png";
                UiNotice.Show("خروجی تصویر ذخیره شد: " + output, "ذخیرهٔ تصویر فاکتور");
            }
            catch (Exception ex) { UiNotice.Show(ex.Message, "ذخیرهٔ تصویر فاکتور انجام نشد"); }
        }

        private void ExportInvoicePreviewPdf(FlowDocument document, Invoice previewInvoice)
        {
            var dialog = new SaveFileDialog
            {
                Title = "ذخیرهٔ پیش‌نمایش فاکتور به‌صورت PDF",
                Filter = "سند PDF (*.pdf)|*.pdf",
                DefaultExt = ".pdf",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = "Invoice-" + SafeInvoiceFileName(previewInvoice) + ".pdf"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                int pages = InvoiceDocumentExporter.SavePdf(document, dialog.FileName);
                UiNotice.Show("خروجی PDF با " + pages + " صفحه ذخیره شد:\n" + dialog.FileName, "ذخیرهٔ PDF فاکتور");
            }
            catch (Exception ex) { UiNotice.Show(ex.Message, "ذخیرهٔ PDF فاکتور انجام نشد"); }
        }

        private void RecordInvoicePrintSubmission(Invoice previewInvoice)
        {
            Invoice saved = Database.LoadInvoiceByUid(previewInvoice.Uid);
            if (saved == null) throw new InvalidOperationException("فاکتور ذخیره‌شده پیدا نشد.");
            saved.Status = "ارسال‌شده برای چاپ";
            Database.SaveInvoice(saved);
            invoice = saved;
            LoadDraft(saved);
            try { ExcelArchive.Upsert(saved); }
            catch (Exception ex) { ArchiveStatus.Text = "چاپ ارسال شد؛ همگام‌سازی آرشیو Excel ناموفق بود: " + ex.Message; }
            StatusText.Text = saved.Status;
        }

        private static string SafeInvoiceFileName(Invoice invoiceValue)
        {
            string value = string.IsNullOrWhiteSpace(invoiceValue?.InvoiceNumber) ? "invoice" : invoiceValue.InvoiceNumber.Trim();
            foreach (char invalid in Path.GetInvalidFileNameChars()) value = value.Replace(invalid, '-');
            return string.IsNullOrWhiteSpace(value) ? "invoice" : value;
        }
    }
}

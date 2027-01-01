using System;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Win32;
using MazandashtInvoiceStudio.Core;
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
            int pageCount = GetDocumentPageCount(document);
            string localizedPageCount = PersianText.Digits(pageCount.ToString(CultureInfo.InvariantCulture));
            Action beforePrint = markPrintedAfterJob ? (Action)(() => RecordInvoicePrintAttempt(previewInvoice)) : null;
            Action afterPrint = markPrintedAfterJob ? (Action)(() => RecordInvoicePrintSubmission(previewInvoice)) : null;
            var printButton = CreatePreviewPrintButton(document, "Invoice " + (previewInvoice.InvoiceNumber ?? ""),
                afterPrint, beforePrint: beforePrint);
            printButton.Content = "چاپ کل فاکتور · " + localizedPageCount + " صفحه";
            printButton.MinWidth = 220;
            printButton.MinHeight = 39;
            printButton.Padding = new Thickness(12, 6, 12, 6);
            System.Windows.Automation.AutomationProperties.SetName(printButton, "چاپ کل فاکتور و همهٔ صفحه‌ها");
            var imageButton = new Button { Content = "ذخیرهٔ تصویر PNG", MinWidth = 150, MinHeight = 39, Margin = new Thickness(3), Padding = new Thickness(12, 6, 12, 6) };
            var pdfButton = new Button { Content = "ذخیرهٔ PDF", MinWidth = 120, MinHeight = 39, Margin = new Thickness(3), Padding = new Thickness(12, 6, 12, 6) };
            var hint = new TextBlock
            {
                Text = "پیش‌نمایش کل فاکتور: " + localizedPageCount + " صفحه. با کنترل‌های صفحه جابه‌جا شوید؛ چاپ، PDF و تصویر PNG همهٔ صفحه‌ها را شامل می‌شوند.",
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(83, 103, 93)),
                Margin = new Thickness(10, 4, 10, 4)
            };
            printButton.IsEnabled = !string.Equals(previewInvoice.Status, "پیش‌نویس", StringComparison.Ordinal);
            printButton.ToolTip = printButton.IsEnabled
                ? "ارسال همهٔ " + localizedPageCount + " صفحهٔ کامل فاکتور به صف چاپ ویندوز"
                : "برای چاپ، ابتدا فاکتور را صادر کنید.";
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
                Zoom = 85,
                Tag = new PrintPreviewMetadata
                {
                    IsPrintable = !string.Equals(previewInvoice.Status, "پیش‌نویس", StringComparison.Ordinal),
                    PageCount = pageCount,
                    BeforePrint = beforePrint,
                    AfterPrint = afterPrint
                }
            };
            AddPreviewZoomControls(toolbar, viewer, document);
            AddInvoicePageNavigationControls(toolbar, viewer, pageCount);
            layout.Children.Add(viewer);
            window.Content = layout;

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

        private void RecordInvoicePrintAttempt(Invoice previewInvoice)
        {
            if (previewInvoice == null || string.IsNullOrWhiteSpace(previewInvoice.Uid) || previewInvoice.Status == "پیش‌نویس") return;

            Database.RecordInvoicePrintAttempt(previewInvoice.Uid);
            Invoice attempted = Database.LoadInvoiceByUid(previewInvoice.Uid);
            if (attempted == null || !string.Equals(attempted.Status, "ارسال‌شده برای چاپ", StringComparison.Ordinal))
                throw new InvalidOperationException("سابقهٔ پیش از چاپ ثبت نشد؛ سند به چاپگر واگذار نشد.");

            if (invoice != null && string.Equals(invoice.Uid, attempted.Uid, StringComparison.Ordinal))
            {
                invoice = attempted;
                LoadDraft(attempted);
                if (StatusText != null) StatusText.Text = attempted.Status;
            }
            else if (ArchiveStatus != null)
            {
                ArchiveStatus.Text = "درخواست چاپ در پایگاه داده ثبت شد؛ سند جاری تغییر نکرد.";
            }

            try { ExcelArchive.Upsert(attempted); }
            catch (Exception ex)
            {
                if (ArchiveStatus != null)
                    ArchiveStatus.Text = "درخواست چاپ در SQLite ثبت شد؛ همگام‌سازی آرشیو Excel ناموفق بود: " + ex.Message;
            }
        }

        private void RecordInvoicePrintSubmission(Invoice previewInvoice)
        {
            if (previewInvoice == null || string.IsNullOrWhiteSpace(previewInvoice.Uid) || previewInvoice.Status == "پیش‌نویس") return;
            try
            {
                Database.RecordInvoicePrintSubmission(previewInvoice.Uid);
                Invoice saved = Database.LoadInvoiceByUid(previewInvoice.Uid);
                if (saved == null) throw new InvalidOperationException("فاکتور پس از ثبت ارسال به چاپ پیدا نشد.");
                if (invoice != null && string.Equals(invoice.Uid, saved.Uid, StringComparison.Ordinal))
                {
                    invoice = saved;
                    LoadDraft(saved);
                }
                else if (ArchiveStatus != null)
                {
                    ArchiveStatus.Text = "فاکتور به صف چاپ ارسال شد؛ سند جاری تغییر نکرد.";
                }
                try { ExcelArchive.Upsert(saved); }
                catch (Exception ex) { ArchiveStatus.Text = "چاپ ارسال شد؛ همگام‌سازی آرشیو Excel ناموفق بود: " + ex.Message; }
                if (StatusText != null && invoice != null && string.Equals(invoice.Uid, saved.Uid, StringComparison.Ordinal))
                    StatusText.Text = saved.Status;
            }
            catch (Exception ex)
            {
                if (ArchiveStatus != null) ArchiveStatus.Text = "سند چاپ شد، اما وضعیت فاکتور به‌روزرسانی نشد: " + ex.Message;
            }
        }

        private static string SafeInvoiceFileName(Invoice invoiceValue)
        {
            string value = string.IsNullOrWhiteSpace(invoiceValue?.InvoiceNumber) ? "invoice" : invoiceValue.InvoiceNumber.Trim();
            foreach (char invalid in Path.GetInvalidFileNameChars()) value = value.Replace(invalid, '-');
            return string.IsNullOrWhiteSpace(value) ? "invoice" : value;
        }
    }
}

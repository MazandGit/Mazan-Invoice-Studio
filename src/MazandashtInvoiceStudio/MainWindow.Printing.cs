using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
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
                window.Content = new FlowDocumentPageViewer
                {
                    Document = ManagementPrintDocument.Printable(saved),
                    Height = Math.Max(500, ActualHeight - 140),
                    MinWidth = 680,
                    Zoom = 80
                };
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
            window.Content = new FlowDocumentPageViewer
            {
                Document = document,
                Height = Math.Max(500, ActualHeight - 140),
                MinWidth = 600,
                Zoom = 85
            };
            ShowInlineWindow(window);
        }

        private bool PrintFlowDocument(FlowDocument document, string jobName)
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

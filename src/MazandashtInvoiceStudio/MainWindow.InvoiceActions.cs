using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void RefreshInvoice_Click(object sender, RoutedEventArgs e)
        {
            if (invoice == null) return;
            try
            {
                Invoice saved = Database.LoadInvoiceByUid(invoice.Uid);
                if (saved != null)
                {
                    if (UiNotice.Show(
                            "نسخهٔ ذخیره‌شده از پایگاه داده بارگذاری می‌شود؛ هر ویرایش ذخیره‌نشدهٔ این صفحه کنار گذاشته خواهد شد. ادامه می‌دهید؟",
                            "بازخوانی فاکتور", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                        return;
                    LoadCustomers();
                    ReloadCatalog();
                    LoadDraft(saved);
                    ArchiveStatus.Text = "فاکتور و اطلاعات پایه از پایگاه دادهٔ محلی بازخوانی شدند.";
                    return;
                }

                LoadCustomers();
                ReloadCatalog();
                RefreshTotals();
                LoadInvoiceWeighbridgeRows();
                LoadInvoiceBankTransactions();
                ArchiveStatus.Text = "اطلاعات پایه، ردیف‌های باسکول و تراکنش‌های سازگار بازخوانی شدند؛ پیش‌نویس ذخیره‌نشده حفظ شد.";
            }
            catch (Exception ex)
            {
                UiNotice.Show("بازخوانی فاکتور انجام نشد: " + ex.Message, "خطای بازخوانی");
            }
        }

        private void DeleteInvoice_Click(object sender, RoutedEventArgs e)
        {
            if (invoice == null) return;
            if (!UserSecurityService.HasPermission(AppPermission.EditInvoices) ||
                !UserSecurityService.HasPermission(AppPermission.DeleteDrafts))
            {
                UiNotice.Show("مجوز ویرایش فاکتورها و حذف پیش‌نویس برای این عملیات لازم است.", "عدم دسترسی");
                return;
            }
            if (!string.Equals(invoice.Status, "پیش‌نویس", StringComparison.Ordinal))
            {
                UiNotice.Show("فاکتور صادرشده یا چاپ‌شده حذف نمی‌شود؛ نسخهٔ صادرشده برای حفظ سابقهٔ مالی باقی می‌ماند.", "حذف فاکتور");
                return;
            }

            string kind = invoice.Options.Kind;
            try
            {
                Invoice saved = Database.LoadInvoiceByUid(invoice.Uid);
                if (saved == null)
                {
                    if (UiNotice.Show(
                            "این فاکتور هنوز در پایگاه داده ذخیره نشده است. ورودی فعلی پاک و یک پیش‌نویس تازه آماده می‌شود. ادامه می‌دهید؟",
                            "پاک‌کردن پیش‌نویس", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                        return;
                    NewInvoice(kind);
                    ArchiveStatus.Text = "پیش‌نویس ذخیره‌نشده پاک شد؛ یک فاکتور تازه آمادهٔ ورود است.";
                    return;
                }

                if (!string.Equals(saved.Status, "پیش‌نویس", StringComparison.Ordinal))
                {
                    UiNotice.Show("وضعیت سند در پایگاه داده تغییر کرده است؛ برای جلوگیری از حذف سند صادرشده، ابتدا فاکتور را بازخوانی کنید.", "وضعیت فاکتور تغییر کرده است");
                    return;
                }
                if (saved.Payments.Count > 0 || saved.BankTransactionAllocations.Count > 0 ||
                    saved.Lines.Any(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId)) ||
                    Database.HasFinancialImportReference(saved.Uid))
                {
                    UiNotice.Show("این فاکتور پرداخت، سابقهٔ تخصیص بانکی، پیوند باسکول یا شناسهٔ واردسازی خارجی دارد. برای حفظ رسید و سابقهٔ مالی/عملیاتی، حذف کامل مجاز نیست.", "فاکتور دارای سابقه");
                    return;
                }

                if (UiNotice.Show(
                        "پیش‌نویس «" + saved.InvoiceNumber + "» و اقلام آن به‌صورت قطعی از پایگاه داده حذف می‌شود. نسخهٔ پشتیبان تهیه و رویداد حذف در سابقه ممیزی نگه داشته می‌شود. ادامه می‌دهید؟",
                        "حذف پیش‌نویس فاکتور", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return;

                string backup = Database.DeleteDraftInvoice(saved.Uid);
                string archiveWarning = "";
                try
                {
                    if (ExcelArchive.RemoveInvoice(saved.Uid)) archiveWarning = " نسخهٔ Excel نیز به‌روزرسانی شد.";
                }
                catch (Exception archiveError)
                {
                    archiveWarning = " پایگاه داده حذف شد اما آرشیو Excel بازنویسی نشد؛ آن را بعداً همگام‌سازی کنید: " + archiveError.Message;
                }

                NewInvoice(kind);
                ArchiveStatus.Text = "پیش‌نویس حذف شد؛ یک فاکتور تازه آماده است. پشتیبان: " + System.IO.Path.GetFileName(backup) + archiveWarning;
            }
            catch (Exception ex)
            {
                UiNotice.Show("حذف فاکتور انجام نشد: " + ex.Message, "خطای حذف");
            }
        }
    }
}

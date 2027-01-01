using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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

        private void ReturnInvoiceToDraft_Click(object sender, RoutedEventArgs e)
        {
            if (invoice == null) return;
            if (!UserSecurityService.HasPermission(AppPermission.EditInvoices) ||
                !UserSecurityService.HasPermission(AppPermission.EditIssuedInvoices))
            {
                UiNotice.Show("مجوز صریح ویرایش فاکتور صادرشده برای این عملیات لازم است.", "عدم دسترسی");
                return;
            }
            if (!string.Equals(invoice.Status, "صادرشده", StringComparison.Ordinal))
            {
                UiNotice.Show("فقط فاکتور با وضعیت دقیق «صادرشده» و پیش از ارسال به صف چاپ بررسی می‌شود.", "بازگرداندن به پیش‌نویس");
                return;
            }

            Invoice saved;
            try { saved = Database.LoadInvoiceByUid(invoice.Uid); }
            catch (Exception ex)
            {
                UiNotice.Show("وضعیت ذخیره‌شدهٔ فاکتور خوانده نشد؛ هیچ تغییری انجام نشد: " + ex.Message,
                    "بازگرداندن به پیش‌نویس");
                return;
            }
            if (saved == null || !string.Equals(saved.Status, "صادرشده", StringComparison.Ordinal))
            {
                UiNotice.Show("وضعیت فاکتور ذخیره‌شده دیگر قابل بازگشت نیست؛ ابتدا آن را بازخوانی کنید.", "وضعیت فاکتور تغییر کرده است");
                return;
            }

            if (UiNotice.Show(
                    "سند «" + saved.InvoiceNumber + "» فقط در صورت نبود چاپ/ارسال به چاپ، پرداخت یا چک، تخصیص بانکی، شناسهٔ واردسازی و پیوند/سابقهٔ باسکول قابل بازگشت است. تغییرات ذخیره‌نشدهٔ این صفحه کنار گذاشته می‌شوند؛ نسخهٔ پشتیبان و دو ردپای ممیزی ثبت می‌شود و Snapshot مبلغ فروش پاک خواهد شد. ادامه می‌دهید؟",
                    "بازگرداندن سند صادرشده", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;

            string reason = PromptInvoiceReversalReason();
            if (reason == null) return;

            string backup;
            try { backup = IssuedInvoiceReversalService.ReturnToDraft(saved.Uid, reason); }
            catch (Exception ex)
            {
                UiNotice.Show("بازگرداندن انجام نشد و وضعیت فاکتور تغییر نکرد: " + ex.Message,
                    "بازگرداندن به پیش‌نویس");
                return;
            }

            Invoice restored;
            try
            {
                restored = Database.LoadInvoiceByUid(saved.Uid);
                if (restored == null || !string.Equals(restored.Status, "پیش‌نویس", StringComparison.Ordinal))
                    throw new InvalidOperationException("وضعیت ذخیره‌شده پس از عملیات پیش‌نویس نیست.");
                LoadDraft(restored);
            }
            catch (Exception ex)
            {
                ArchiveStatus.Text = "بازگشت در SQLite ثبت شد؛ بازخوانی صفحه انجام نشد. پشتیبان: " + backup;
                UiNotice.Show("بازگشت در پایگاه داده ثبت شد، اما صفحه بازخوانی نشد. فاکتور را با شناسهٔ «" +
                    saved.Uid + "» دوباره از دفتر باز کنید. پشتیبان: " + backup + "\n" + ex.Message,
                    "بازخوانی پس از بازگشت ناموفق بود");
                return;
            }

            string archiveWarning = "";
            try { ExcelArchive.Upsert(restored); }
            catch (Exception ex)
            {
                archiveWarning = " آرشیو Excel همگام نشد و باید بعداً از SQLite بازسازی شود: " + ex.Message;
            }
            ArchiveStatus.Text = "فاکتور با همان شناسه به پیش‌نویس بازگشت؛ پشتیبان: " + System.IO.Path.GetFileName(backup) + archiveWarning;
            UiNotice.Show("فاکتور با همان شناسه به پیش‌نویس بازگشت. Snapshot فروش پاک شد؛ برای صدور دوباره، مبلغ را بازبینی و دوباره ثبت کنید.\nپشتیبان: " +
                backup + (string.IsNullOrWhiteSpace(archiveWarning) ? "" : "\n" + archiveWarning), "بازگشت به پیش‌نویس");
        }

        private string PromptInvoiceReversalReason()
        {
            var dialog = new Window
            {
                Title = "دلیل بازگرداندن فاکتور به پیش‌نویس",
                Width = 520,
                Height = 300,
                MinWidth = 480,
                MinHeight = 280,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                FlowDirection = FlowDirection.RightToLeft,
                Background = Brushes.White
            };
            var layout = new Grid { Margin = new Thickness(18) };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var instruction = new TextBlock
            {
                Text = "دلیل اصلاح را برای سابقهٔ ممیزی بنویسید (۵ تا ۵۰۰ نویسه). این متن به شناسهٔ کاربر و مسیر نسخهٔ پشتیبان پیوند می‌خورد.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10),
                Foreground = new SolidColorBrush(Color.FromRgb(44, 70, 57))
            };
            Grid.SetRow(instruction, 0);
            layout.Children.Add(instruction);

            var reasonBox = new TextBox
            {
                Name = "InvoiceReversalReason",
                MaxLength = 500,
                MinHeight = 80,
                AcceptsReturn = false,
                TextWrapping = TextWrapping.Wrap,
                VerticalContentAlignment = VerticalAlignment.Center,
                FlowDirection = FlowDirection.RightToLeft,
                TextAlignment = TextAlignment.Right,
                Padding = new Thickness(9),
                Margin = new Thickness(0, 0, 0, 7)
            };
            Grid.SetRow(reasonBox, 1);
            layout.Children.Add(reasonBox);

            var validation = new TextBlock
            {
                Foreground = Brushes.Firebrick,
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 0, 8)
            };
            Grid.SetRow(validation, 2);
            layout.Children.Add(validation);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            var accept = new Button { Content = "ثبت دلیل و ادامه", MinWidth = 132, Margin = new Thickness(0, 2, 6, 0), IsDefault = true, Padding = new Thickness(9, 5, 9, 5) };
            var cancel = new Button { Content = "انصراف", MinWidth = 88, Margin = new Thickness(0, 2, 0, 0), IsCancel = true, Padding = new Thickness(9, 5, 9, 5) };
            accept.Click += (sender, args) =>
            {
                string value = (reasonBox.Text ?? "").Trim();
                if (value.Length < 5 || value.Length > 500 || value.Any(char.IsControl))
                {
                    validation.Text = "دلیل را با ۵ تا ۵۰۰ نویسهٔ بدون شکست‌خط وارد کنید.";
                    validation.Visibility = Visibility.Visible;
                    reasonBox.Focus();
                    return;
                }
                dialog.DialogResult = true;
            };
            buttons.Children.Add(accept);
            buttons.Children.Add(cancel);
            Grid.SetRow(buttons, 3);
            layout.Children.Add(buttons);
            dialog.Content = layout;
            dialog.Loaded += (sender, args) => reasonBox.Focus();
            return dialog.ShowDialog() == true ? (reasonBox.Text ?? "").Trim() : null;
        }
    }
}

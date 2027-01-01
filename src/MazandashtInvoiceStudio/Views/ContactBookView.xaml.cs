using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class ContactBookView : WorkspaceView
    {
        private ContactImportPlan importPlan;
        private DataView contactsView;
        private readonly bool canImport;

        public ContactBookView()
        {
            InitializeComponent();
            canImport = UserSecurityService.HasPermission(AppPermission.ManageAccounts);
            ImportContactsButton.IsEnabled = canImport;
            CommitContactImportButton.IsEnabled = canImport;
            foreach (var column in ContactsGrid.Columns.OfType<DataGridTextColumn>())
            {
                if (new[] { "شناسه", "شماره تماس", "ایمیل" }.Contains(Convert.ToString(column.Header)))
                {
                    var style = new Style(typeof(TextBlock));
                    style.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty, FlowDirection.LeftToRight));
                    style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center));
                    column.ElementStyle = style;
                }
            }
            RefreshContacts();
        }

        private void RefreshContacts()
        {
            DataTable table = ContactBookService.Load();
            contactsView = table.DefaultView;
            ContactsGrid.ItemsSource = contactsView;
            ApplySearch();
            ContactStatusText.Text = "تعداد مخاطبان ثبت‌شده: " + MazandashtInvoiceStudio.Core.PersianText.Digits(contactsView.Count.ToString());
        }

        private void ApplySearch()
        {
            if (contactsView == null) return;
            string value = (ContactSearchBox?.Text ?? "").Trim();
            if (value.Length == 0)
            {
                contactsView.RowFilter = "";
                return;
            }
            string escaped = value.Replace("'", "''").Replace("[", "[[]");
            string pattern = "LIKE '%" + escaped + "%'";
            contactsView.RowFilter = "[شناسه] " + pattern + " OR [نام] " + pattern +
                " OR [شماره تماس] " + pattern + " OR [ایمیل] " + pattern +
                " OR [نشانی] " + pattern + " OR [اطلاعات تکمیلی] " + pattern + " OR [نوع مخاطب] " + pattern;
        }

        private void ContactSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            try { ApplySearch(); }
            catch (Exception ex) { ContactStatusText.Text = "عبارت جست‌وجو معتبر نیست: " + ex.Message; }
        }

        private void RefreshContacts_Click(object sender, RoutedEventArgs e)
        {
            try { RefreshContacts(); ContactStatusText.Text = "دفترچه تلفن از حساب‌های ثبت‌شده بازخوانی شد."; }
            catch (Exception ex) { ContactStatusText.Text = "بازخوانی دفترچه انجام نشد: " + ex.Message; }
        }

        private async void ImportContacts_Click(object sender, RoutedEventArgs e)
        {
            if (!canImport) return;
            var dialog = new OpenFileDialog
            {
                Title = "انتخاب CSV دفترچه تلفن",
                Filter = "CSV UTF-8 (*.csv)|*.csv|All files (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog(Application.Current.MainWindow) != true) return;

            string path = dialog.FileName;
            ImportContactsButton.IsEnabled = false;
            CommitContactImportButton.IsEnabled = false;
            ContactPreviewGrid.ItemsSource = null;
            ContactPreviewCard.Visibility = Visibility.Collapsed;
            ContactStatusText.Text = "در حال خواندن و اعتبارسنجی CSV در پس‌زمینه…";
            try
            {
                ContactImportPlan nextPlan = await Task.Run(() => ContactBookService.PrepareImportCsv(path));
                if (!IsLoaded) return;

                importPlan = nextPlan;
                int totalRows = importPlan.PreviewRowCount;
                ContactPreviewGrid.ItemsSource = ImportPreviewRows.FirstRows(importPlan.Preview).DefaultView;
                ContactPreviewCard.Visibility = Visibility.Visible;
                CommitContactImportButton.IsEnabled = canImport && !importPlan.HasErrors && importPlan.Updated > 0;
                string previewNote = totalRows > ImportPreviewRows.MaximumDisplayedRows
                    ? " · فقط " + MazandashtInvoiceStudio.Core.PersianText.Digits(ImportPreviewRows.MaximumDisplayedRows.ToString()) +
                      " ردیف نخست نمایش داده می‌شود؛ بررسی و آمار کامل " + MazandashtInvoiceStudio.Core.PersianText.Digits(totalRows.ToString()) + " ردیف را پوشش می‌دهد."
                    : "";
                string errorExamples = importPlan.ErrorExamples.Count > 0
                    ? " نمونه خطاها: " + string.Join(" | ", importPlan.ErrorExamples)
                    : "";
                string additionalErrors = importPlan.ErrorExamplesBeyondPreview.Count > 0
                    ? " | خطا پس از محدودهٔ پیش‌نمایش نیز وجود دارد" +
                      (importPlan.ErrorExamplesBeyondPreview.Except(importPlan.ErrorExamples, StringComparer.Ordinal).Any()
                        ? ": " + string.Join(" | ", importPlan.ErrorExamplesBeyondPreview.Except(importPlan.ErrorExamples, StringComparer.Ordinal))
                        : ".")
                    : "";
                ContactPreviewTitle.Text = (importPlan.HasErrors
                    ? "پیش‌نمایش دارای خطاست؛ " + MazandashtInvoiceStudio.Core.PersianText.Digits(importPlan.ErrorRows.ToString()) + " ردیف خطادار است و تا اصلاح فایل هیچ تغییری ثبت نمی‌شود." + errorExamples + additionalErrors
                    : "پیش‌نمایش معتبر · تغییر: " + importPlan.Updated.ToString() + " · بدون تغییر: " + importPlan.Unchanged.ToString()) + previewNote;
                ContactStatusText.Text = importPlan.HasErrors
                    ? "ورود متوقف شد؛ ردیف‌های خطادار را در فایل اصلاح و دوباره بخوانید." + errorExamples + additionalErrors + previewNote
                    : importPlan.Updated == 0 ? "فایل معتبر است و همهٔ ردیف‌ها با دفترچه یکسان‌اند؛ نیازی به ثبت نیست." + previewNote
                    : "فایل بررسی شد. برای اعمال شماره و ایمیل‌ها، ثبت تغییرات پیش‌نمایش را انتخاب کنید." + previewNote;
            }
            catch (Exception ex)
            {
                if (!IsLoaded) return;
                importPlan = null;
                ContactPreviewCard.Visibility = Visibility.Collapsed;
                CommitContactImportButton.IsEnabled = false;
                ContactStatusText.Text = "فایل CSV خوانده نشد: " + ex.Message;
            }
            finally
            {
                ImportContactsButton.IsEnabled = canImport;
            }
        }

        private void CommitContacts_Click(object sender, RoutedEventArgs e)
        {
            if (!canImport || importPlan == null || importPlan.HasErrors || importPlan.Updated == 0) return;
            if (UiNotice.Show("فقط شماره و ایمیل حساب‌های موجود به‌روزرسانی می‌شود؛ نام و کد حساب تغییر نمی‌کند. پیش از ثبت پشتیبان ساخته خواهد شد. ادامه می‌دهید؟",
                    "تأیید ورود دفترچه تلفن", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
            try
            {
                string backup = ContactBookService.Commit(importPlan);
                int changed = importPlan.Updated;
                importPlan = null;
                ContactPreviewCard.Visibility = Visibility.Collapsed;
                CommitContactImportButton.IsEnabled = false;
                RefreshContacts();
                ContactStatusText.Text = "ورود انجام شد؛ " + changed.ToString() + " حساب به‌روزرسانی شد. پشتیبان: " + backup;
            }
            catch (Exception ex)
            {
                ContactStatusText.Text = "ورود ثبت نشد: " + ex.Message;
            }
        }

        private void CancelContacts_Click(object sender, RoutedEventArgs e)
        {
            importPlan = null;
            ContactPreviewGrid.ItemsSource = null;
            ContactPreviewCard.Visibility = Visibility.Collapsed;
            CommitContactImportButton.IsEnabled = false;
            ContactStatusText.Text = "پیش‌نمایش CSV لغو شد؛ دفترچه تغییری نکرد.";
        }

        private void ExportContacts_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                Title = "ذخیره دفترچه تلفن به CSV",
                Filter = "CSV UTF-8 (*.csv)|*.csv",
                DefaultExt = ".csv",
                AddExtension = true,
                FileName = "Mazan-Contacts.csv",
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(Application.Current.MainWindow) != true) return;
            try
            {
                ContactBookService.ExportCsv(dialog.FileName);
                ContactStatusText.Text = "خروجی UTF-8 با BOM ذخیره شد: " + dialog.FileName;
            }
            catch (Exception ex) { ContactStatusText.Text = "خروجی CSV انجام نشد: " + ex.Message; }
        }

        internal void RunContactBookUiSmoke()
        {
            if (ContactsGrid.Columns.Count != 7 || ContactsGrid.Items.Count == 0 ||
                !ContactsGrid.Columns.Any(column => Convert.ToString(column.Header) == "ایمیل") ||
                !ContactsGrid.Columns.Any(column => Convert.ToString(column.Header) == "نشانی") ||
                !ContactsGrid.Columns.Any(column => Convert.ToString(column.Header) == "نوع مخاطب") ||
                !ExportContactsButton.IsEnabled || ImportContactsButton.IsEnabled != canImport)
                throw new InvalidOperationException("The contact-book view is missing unified account, employee and driver contact data or its CSV controls.");
            ContactSearchBox.Text = "نامی که وجود ندارد";
            if (ContactsGrid.Items.Count != 0)
                throw new InvalidOperationException("Contact-book search did not filter account rows.");
            ContactSearchBox.Clear();
        }
    }
}

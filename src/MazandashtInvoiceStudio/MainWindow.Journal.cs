using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private static string JournalMoney(decimal amount) => MazandashtInvoiceStudio.Core.PersianText.Digits(amount.ToString("#,0.############################", CultureInfo.InvariantCulture));
        private System.Threading.Tasks.Task journalLoading;

        private void Journal_Click(object sender, RoutedEventArgs e)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ViewReports) &&
                !UserSecurityService.HasPermission(AppPermission.ManageBankLedger))
            {
                UiNotice.Show("این حساب اجازهٔ مشاهدهٔ دفتر روزنامه را ندارد.", "دسترسی محدود");
                return;
            }
            ShowInline(BuildJournalPage(), "دفتر روزنامه و گردش پرداخت‌ها");
        }

        private FrameworkElement BuildJournalPage()
        {
            var panel = new DockPanel { Margin = new Thickness(10) };
            var top = new StackPanel();
            top.Children.Add(Label("دفتر روزنامه · مبالغ از دید طرف حساب | چک‌های در انتظار در بدهکار و بستانکار منظور نمی‌شوند."));
            var bar = new WrapPanel();
            var search = new TextBox { Width = 220, ToolTip = "جست‌وجوی نام، کد حساب، شماره سند یا شرح" };
            var unit = Choice(new[] { "تومان", "ریال" });
            var from = new TextBox { Width = 115, ToolTip = "از تاریخ شمسی یا میلادی کامل" };
            var to = new TextBox { Width = 115, ToolTip = "تا تاریخ شمسی یا میلادی کامل" };
            var drafts = Check("نمایش پیش‌نویس‌ها", false);
            var refresh = new Button { Content = "اعمال فیلتر / بازخوانی" };
            var open = new Button { Content = "بازکردن منبع / ویرایش" };
            var import = new Button { Content = "ورود پرداخت از فایل" };
            foreach (var element in new FrameworkElement[] { search, unit, new TextBlock { Text = "از", VerticalAlignment = VerticalAlignment.Center }, from,
                new TextBlock { Text = "تا", VerticalAlignment = VerticalAlignment.Center }, to, drafts, refresh, open, import }) bar.Children.Add(element);
            top.Children.Add(bar);
            var totals = Label("");
            top.Children.Add(totals);
            DockPanel.SetDock(top, Dock.Top);
            panel.Children.Add(top);

            var grid = new DataGrid { IsReadOnly = true, AutoGenerateColumns = true, CanUserAddRows = false, SelectionMode = DataGridSelectionMode.Single };
            DataTable journalTableForColumns = null;
            grid.AutoGeneratingColumn += ReadableTableColumn;
            grid.AutoGeneratingColumn += (sender, args) =>
            {
                if (journalTableForColumns != null && journalTableForColumns.Columns.Contains(args.PropertyName))
                {
                    DataColumn column = journalTableForColumns.Columns[args.PropertyName];
                    if (column.ExtendedProperties.Contains("JournalVisible") &&
                        !Convert.ToBoolean(column.ExtendedProperties["JournalVisible"], CultureInfo.InvariantCulture))
                        args.Cancel = true;
                }
                if (new[] { "شناسه سند", "شناسه رجیستر مبدأ", "شناسه رکورد مبدأ", "شناسه رجیستر والد", "شناسه رکورد والد",
                    "شناسه نوع رویداد روزنامه", "تاریخ مرتب‌سازی" }.Contains(args.PropertyName, StringComparer.Ordinal))
                    args.Cancel = true;
            };
            panel.Children.Add(grid);
            int requestVersion = 0;
            Func<System.Threading.Tasks.Task> load = async () =>
            {
                try
                {
                    int version = ++requestVersion;
                    bool showDrafts = drafts.IsChecked == true;
                    refresh.IsEnabled = false;
                    totals.Text = "در حال خواندن دفتر…";
                    var table = await System.Threading.Tasks.Task.Run(() => PaymentJournal.Load(showDrafts));
                    if (version != requestVersion) return;
                    DateTime? start = string.IsNullOrWhiteSpace(from.Text) ? (DateTime?)null : FinancialImport.ParseDate(from.Text);
                    DateTime? end = string.IsNullOrWhiteSpace(to.Text) ? (DateTime?)null : FinancialImport.ParseDate(to.Text);
                    if (start.HasValue && end.HasValue && start > end) throw new FormatException("تاریخ آغاز بعد از پایان است.");
                    string needle = search.Text.Trim(), currency = Convert.ToString(unit.SelectedItem);
                    var filtered = table.Clone();
                    foreach (DataColumn sourceColumn in table.Columns)
                    {
                        DataColumn filteredColumn = filtered.Columns[sourceColumn.ColumnName];
                        foreach (string propertyName in new[] { "RegisterId", "JournalVisible" })
                            if (sourceColumn.ExtendedProperties.Contains(propertyName))
                                filteredColumn.ExtendedProperties[propertyName] = sourceColumn.ExtendedProperties[propertyName];
                    }
                    foreach (DataRow row in table.Rows)
                    {
                        DateTime date = (DateTime)row["تاریخ مرتب‌سازی"];
                        if (Convert.ToString(row["واحد پول"]) == currency && (!start.HasValue || date >= start.Value) && (!end.HasValue || date <= end.Value) &&
                            (needle.Length == 0 || new[] { "شماره سند", "طرف حساب", "کد حساب", "شرح" }.Any(column => Convert.ToString(row[column]).IndexOf(needle, StringComparison.CurrentCultureIgnoreCase) >= 0)))
                            filtered.ImportRow(row);
                    }
                    filtered.DefaultView.Sort = "[تاریخ مرتب‌سازی] DESC";
                    journalTableForColumns = filtered;
                    grid.ItemsSource = filtered.DefaultView;
                    decimal debit = filtered.Rows.Cast<DataRow>().Sum(row => (decimal)row["بدهکار"]);
                    decimal credit = filtered.Rows.Cast<DataRow>().Sum(row => (decimal)row["بستانکار"]);
                    decimal pending = filtered.Rows.Cast<DataRow>().Sum(row => (decimal)row["مبلغ در انتظار"]);
                    int unknown = filtered.Rows.Cast<DataRow>().Count(row => Convert.ToString(row["وضعیت"]) == "نیازمند تعیین نوع");
                    totals.Text = (unknown > 0 ? unknown + " سند با نوع نامشخص از جمع خارج است | " : "") + filtered.Rows.Count + " رویداد | بدهکار: " + JournalMoney(debit) +
                        " | بستانکار: " + JournalMoney(credit) + " | " + (debit == credit ? "تسویه" : (debit > credit ? "مانده بدهکار: " : "مانده بستانکار: ") + JournalMoney(Math.Abs(debit - credit))) +
                        " " + currency + " | در انتظار: " + JournalMoney(pending);
                }
                catch (Exception ex) { grid.ItemsSource = null; totals.Text = ex.Message; }
                finally { refresh.IsEnabled = true; }
            };
            refresh.Click += async (sender, args) => await load();
            open.Click += (sender, args) =>
            {
                if (!(grid.SelectedItem is DataRowView selected)) { totals.Text = "ابتدا یک رویداد را انتخاب کنید."; return; }
                try
                {
                    string sourceRegister = Convert.ToString(selected["شناسه رجیستر مبدأ"]);
                    string sourceRecord = Convert.ToString(selected["شناسه رکورد مبدأ"]);
                    string parentRegister = Convert.ToString(selected["شناسه رجیستر والد"]);
                    string parentRecord = Convert.ToString(selected["شناسه رکورد والد"]);
                    string legacyUid = Convert.ToString(selected["شناسه سند"]);

                    if (sourceRegister == "BANK_TRANSACTION" || parentRegister == "BANK_TRANSACTION")
                    {
                        string bankId = sourceRegister == "BANK_TRANSACTION" ? sourceRecord : parentRecord;
                        if (UserSecurityService.HasPermission(AppPermission.ManageBankLedger))
                            ShowInline(BankLedgerManager(bankId), "دفتر تراکنش‌های بانکی · منبع ردیف روزنامه");
                        else if (sourceRegister == "BANK_ALLOCATION" && !string.IsNullOrWhiteSpace(legacyUid))
                            OpenStoredInvoice(legacyUid);
                        else if (sourceRegister == "MISC_BANK_ALLOCATION" &&
                            legacyUid.StartsWith(MiscellaneousPurchaseService.BankDocumentPrefix, StringComparison.Ordinal))
                            OpenMiscPurchaseWindow(legacyUid.Substring(MiscellaneousPurchaseService.BankDocumentPrefix.Length));
                        else if (parentRegister == "INVOICE" && !string.IsNullOrWhiteSpace(parentRecord))
                            OpenStoredInvoice(parentRecord);
                        else totals.Text = "این حساب اجازهٔ بازکردن دفتر بانکی را ندارد؛ شناسهٔ منبع حفظ شد: " + bankId;
                    }
                    else if (sourceRegister == "BASKET")
                    {
                        if (UserSecurityService.HasPermission(AppPermission.ViewBasketLedger))
                            ShowInlineWindow(new MazandashtInvoiceStudio.Views.BasketLedgerWindow(sourceRecord));
                        else totals.Text = "این حساب اجازهٔ مشاهدهٔ دفتر سبد را ندارد؛ شناسهٔ منبع حفظ شد: " + sourceRecord;
                    }
                    else if (sourceRegister == "WEIGH")
                    {
                        if (UserSecurityService.HasPermission(AppPermission.ViewWeighbridgeLedger))
                            ShowInline(WeighbridgeTemplateEditor(sourceRecord), "دفتر باسکول · منبع ردیف روزنامه");
                        else totals.Text = "این حساب اجازهٔ مشاهدهٔ دفتر باسکول را ندارد؛ شناسهٔ منبع حفظ شد: " + sourceRecord;
                    }
                    else if (sourceRegister == "MISC_PURCHASE" || parentRegister == "MISC_PURCHASE")
                        OpenMiscPurchaseWindow(sourceRegister == "MISC_PURCHASE" ? sourceRecord : parentRecord);
                    else if (sourceRegister == "INVOICE" || parentRegister == "INVOICE")
                        OpenStoredInvoice(sourceRegister == "INVOICE" ? sourceRecord : parentRecord);
                    else if (legacyUid.StartsWith(MiscellaneousPurchaseService.BankDocumentPrefix, StringComparison.Ordinal))
                        OpenMiscPurchaseWindow(legacyUid.Substring(MiscellaneousPurchaseService.BankDocumentPrefix.Length));
                    else OpenStoredInvoice(legacyUid);
                }
                catch (Exception ex) { totals.Text = ex.Message; }
            };
            import.Click += (sender, args) => OpenFinancialImportFromSettings();
            search.TextChanged += (sender, args) => { if (panel.IsLoaded) journalLoading = load(); };
            drafts.Checked += (sender, args) => { if (panel.IsLoaded) journalLoading = load(); };
            drafts.Unchecked += (sender, args) => { if (panel.IsLoaded) journalLoading = load(); };
            unit.SelectionChanged += (sender, args) => { if (panel.IsLoaded) journalLoading = load(); };
            from.LostFocus += (sender, args) => { if (panel.IsLoaded) journalLoading = load(); };
            to.LostFocus += (sender, args) => { if (panel.IsLoaded) journalLoading = load(); };
            journalLoading = load();
            return panel;
        }

        private void OpenFinancialImportFromSettings()
        {
            if (!UserSecurityService.HasPermission(AppPermission.ImportData))
            {
                UiNotice.Show("این حساب اجازهٔ واردسازی اطلاعات مالی را ندارد.", "دسترسی محدود");
                return;
            }
            ShowSettingsHub(4);
            if (!(InlineContent.Content is TabControl hub) || hub.Items.Count <= 4 || !(((TabItem)hub.Items[4]).Content is TabControl transfer) || transfer.Items.Count <= 1) return;
            transfer.SelectedIndex = 1;
            if (((TabItem)transfer.Items[1]).Content is StackPanel editor)
            {
                var group = editor.Children.OfType<ComboBox>().SingleOrDefault(combo => combo.Name == "FinancialImportGroup");
                if (group != null) group.SelectedIndex = 2;
            }
        }
    }
}

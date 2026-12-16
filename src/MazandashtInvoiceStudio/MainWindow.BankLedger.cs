using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
using Microsoft.Win32;
using System.Windows.Media;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private bool refreshingBankTransactionLists;

        private void BankLedger_Click(object sender, RoutedEventArgs e)
        {
            ShowInline(BankLedgerManager(), "دفتر تراکنش‌های بانکی");
        }

        private void BankTransactionsPane_Changed(object sender, RoutedEventArgs e)
        {
            if (BankTransactionsExpander?.IsExpanded == true) LoadInvoiceBankTransactions();
        }

        private void BankTransactionsRefresh_Click(object sender, RoutedEventArgs e) => LoadInvoiceBankTransactions();

        private void LoadInvoiceBankTransactions()
        {
            if (invoice == null || BankTransactionsGrid == null || refreshingBankTransactionLists) return;
            refreshingBankTransactionLists = true;
            try
            {
                var selectedParty = CustomerCombo.SelectedItem as Customer;
                string code = selectedParty?.Code;
                if (string.IsNullOrWhiteSpace(code) && !string.IsNullOrWhiteSpace(invoice.CustomerCode)) code = invoice.CustomerCode;
                string currency = invoice.Options?.Currency ?? "";
                string kind = invoice.Options?.Kind ?? "";
                List<BankTransaction> eligible = invoice.Options?.KindUnconfirmed == true
                    ? new List<BankTransaction>()
                    : BankTransactionLedgerService.LoadEligible(code, currency, kind, invoice.Uid);
                List<BankTransactionAllocation> allocations = BankTransactionLedgerService.LoadAllocations(invoice.Uid);

                invoice.BankTransactionAllocations.Clear();
                foreach (BankTransactionAllocation allocation in allocations)
                    invoice.BankTransactionAllocations.Add(allocation);

                BankTransactionsGrid.ItemsSource = eligible;
                BankAllocationsGrid.ItemsSource = allocations;
                if (invoice.Options?.KindUnconfirmed == true)
                    BankTransactionsStatus.Text = "نوع خرید یا فروش این فاکتور مشخص نشده است؛ پیش از تخصیص بانکی، نوع سند را تعیین کنید.";
                else if (string.IsNullOrWhiteSpace(code))
                    BankTransactionsStatus.Text = "برای نمایش تراکنش‌ها، یک طرف حساب ثبت‌شده انتخاب کنید؛ تطبیق بر اساس کد دقیق طرف حساب انجام می‌شود.";
                else if (eligible.Count == 0)
                    BankTransactionsStatus.Text = "تراکنش آزاد با همین کد طرف حساب، واحد پول و جهت فاکتور پیدا نشد. پیوندهای فعال این پیش‌نویس: " +
                        PersianText.Digits(allocations.Count.ToString(CultureInfo.InvariantCulture)) + " ردیف.";
                else
                    BankTransactionsStatus.Text = PersianText.Digits(eligible.Count.ToString(CultureInfo.InvariantCulture)) +
                        " تراکنش با باقیماندهٔ آزاد نمایش داده شد. مبالغ پیوندخورده به پیش‌نویس تا زمان صدور در مانده محاسبه نمی‌شوند.";
            }
            catch (Exception ex)
            {
                invoice.BankTransactionAllocations.Clear();
                BankTransactionsGrid.ItemsSource = null;
                BankAllocationsGrid.ItemsSource = null;
                BankTransactionsStatus.Text = "بارگذاری دفتر بانکی ناموفق بود: " + ex.Message;
            }
            finally
            {
                refreshingBankTransactionLists = false;
                UpdateBankAllocationButtons();
                RefreshTotals();
            }
        }

        private void BankTransactionsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!refreshingBankTransactionLists && BankTransactionsGrid.SelectedItem is BankTransaction selected)
                BankAllocationAmountBox.Text = PersianText.Digits(selected.AvailableAmount.ToString("0.############################", CultureInfo.InvariantCulture));
            UpdateBankAllocationButtons();
        }

        private void BankAllocationsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateBankAllocationButtons();

        private void UpdateBankAllocationButtons()
        {
            if (LinkBankTransactionButton == null || UnlinkBankAllocationButton == null) return;
            bool editable = invoice != null && invoice.Status == "پیش‌نویس";
            bool hasParty = CustomerCombo?.SelectedItem is Customer || !string.IsNullOrWhiteSpace(invoice?.CustomerCode);
            var selectedTransaction = BankTransactionsGrid?.SelectedItem as BankTransaction;
            var selectedAllocation = BankAllocationsGrid?.SelectedItem as BankTransactionAllocation;
            LinkBankTransactionButton.IsEnabled = editable && hasParty && selectedTransaction != null && selectedTransaction.AvailableAmount > 0m;
            UnlinkBankAllocationButton.IsEnabled = editable && selectedAllocation != null && selectedAllocation.IsLinked;
            if (BankAllocationAmountBox != null) BankAllocationAmountBox.IsEnabled = editable;
            if (BankTransactionsRefreshButton != null) BankTransactionsRefreshButton.IsEnabled = true;
            if (ManageBankLedgerButton != null) ManageBankLedgerButton.IsEnabled = true;
        }

        private string SyncBankTransactionInvoicesToArchive(string transactionId)
        {
            foreach (string invoiceUid in BankTransactionLedgerService.LoadActiveInvoiceUids(transactionId))
            {
                try
                {
                    Invoice affected = Database.LoadInvoiceByUid(invoiceUid);
                    if (affected != null) ExcelArchive.Upsert(affected);
                }
                catch (Exception ex)
                {
                    return "\nهمگام‌سازی آرشیو Excel برای فاکتورهای تخصیص‌یافته ناموفق بود: " + ex.Message;
                }
            }
            return "";
        }

        private void BankTransactionLink_Click(object sender, RoutedEventArgs e)
        {
            if (!CanEditInvoice()) return;
            var selected = BankTransactionsGrid.SelectedItem as BankTransaction;
            if (selected == null) { BankTransactionsStatus.Text = "ابتدا یک تراکنش دارای باقیماندهٔ آزاد را انتخاب کنید."; return; }
            try
            {
                if (!ValidateInvoice()) return;
                decimal amount = Read(BankAllocationAmountBox);
                Database.SaveInvoice(invoice);
                string backup = BankTransactionLedgerService.Allocate(selected.TransactionId, invoice.Uid, amount);
                LoadInvoiceBankTransactions();
                RefreshTotals();
                ArchiveStatus.Text = "مبلغ از دفتر بانکی به پیش‌نویس پیوند خورد؛ باقیماندهٔ آزاد برای تخصیص بعدی محفوظ است. پشتیبان: " + System.IO.Path.GetFileName(backup);
            }
            catch (Exception ex) { BankTransactionsStatus.Text = ex.Message; }
        }

        private void BankAllocationUnlink_Click(object sender, RoutedEventArgs e)
        {
            if (!CanEditInvoice()) return;
            var selected = BankAllocationsGrid.SelectedItem as BankTransactionAllocation;
            if (selected == null) { BankTransactionsStatus.Text = "ابتدا یک پیوند فعال همین پیش‌نویس را انتخاب کنید."; return; }
            try
            {
                if (!ValidateInvoice()) return;
                Database.SaveInvoice(invoice);
                string backup = BankTransactionLedgerService.Unlink(selected.AllocationId, invoice.Uid);
                LoadInvoiceBankTransactions();
                RefreshTotals();
                ArchiveStatus.Text = "پیوند از این پیش‌نویس لغو شد؛ مبلغ دوباره در باقیماندهٔ آزاد تراکنش قرار گرفت. پشتیبان: " + System.IO.Path.GetFileName(backup);
            }
            catch (Exception ex) { BankTransactionsStatus.Text = ex.Message; }
        }

        private FrameworkElement BankLedgerManager()
        {
            var root = new DockPanel { Margin = new Thickness(10) };
            var top = new StackPanel();
            top.Children.Add(Label("این دفتر مستقل از پرداخت‌های فاکتور است. تراکنش کاملِ دارای طرف حساب، جهت، مبلغ و واحد پول می‌تواند جداگانه به پیش‌نویس تخصیص یابد؛ ردیف ناقص واردشده هم با فیلدهای خالی و برچسب «ناقص» نگهداری می‌شود و قابل تخصیص نیست. وضعیت تأیید از وضعیت تکمیل جداست."));

            var form = new StackPanel { Margin = new Thickness(3, 4, 3, 8) };
            var firstRow = new WrapPanel();
            var customer = new ComboBox { ItemsSource = customers, DisplayMemberPath = "Name", SelectedValuePath = "Code", MinWidth = 220, ToolTip = "طرف حساب ثبت‌شده؛ کد آن در زمان تخصیص دقیقاً تطبیق داده می‌شود." };
            var date = Edit(PersianText.Digits(JalaliDate.Format(DateTime.Today))); date.Width = 130; date.ToolTip = "تاریخ شمسی کامل یا میلادی کامل";
            var direction = Choice(new[] { "دریافت / واریز", "پرداخت / برداشت" }); direction.SelectedIndex = 0;
            firstRow.Children.Add(Label("طرف حساب")); firstRow.Children.Add(customer);
            firstRow.Children.Add(Label("تاریخ تراکنش")); firstRow.Children.Add(date);
            firstRow.Children.Add(Label("جهت")); firstRow.Children.Add(direction);
            form.Children.Add(firstRow);

            var secondRow = new WrapPanel();
            var amount = Edit("0"); amount.Width = 145; amount.FlowDirection = FlowDirection.LeftToRight;
            var currency = Choice(new[] { "تومان", "ریال" }); currency.SelectedItem = invoice?.Options?.Currency ?? Database.GetSetting("CurrencyUnit", "تومان");
            var bank = Edit(""); bank.Width = 160;
            var reference = Edit(""); reference.Width = 180;
            var state = Choice(new[] { "در انتظار تأیید", "تأییدشده" }); state.SelectedIndex = 0;
            secondRow.Children.Add(Label("مبلغ")); secondRow.Children.Add(amount);
            secondRow.Children.Add(currency); secondRow.Children.Add(Label("بانک / حساب")); secondRow.Children.Add(bank);
            secondRow.Children.Add(Label("شناسه / پیگیری")); secondRow.Children.Add(reference);
            secondRow.Children.Add(state);
            form.Children.Add(secondRow);

            var description = Edit("", 56); description.AcceptsReturn = true; description.TextWrapping = TextWrapping.Wrap;
            form.Children.Add(Label("شرح تراکنش")); form.Children.Add(description);

            var actions = new WrapPanel();
            var add = new Button { Name = "NewBankTransactionButton", Content = "تراکنش جدید", MinWidth = 110 };
            var save = new Button { Name = "SaveBankTransactionButton", Content = "ثبت / ویرایش تراکنش", MinWidth = 155 };
            var toggle = new Button { Name = "ToggleBankTransactionConfirmationButton", Content = "تغییر وضعیت تأیید", MinWidth = 145 };
            var delete = new Button { Name = "DeleteBankTransactionButton", Content = "حذف تراکنش بدون تخصیص", MinWidth = 165 };
            var receipt = new Button { Name = "BankTransactionReceiptEvidenceButton", Content = "تصویر رسید تراکنش", MinWidth = 140, IsEnabled = false };
            var import = new Button { Name = "ImportBankTransactionsButton", Content = "واردسازی از فایل بانکی", MinWidth = 150 };
            var refresh = new Button { Name = "RefreshBankLedgerButton", Content = "بازخوانی دفتر", MinWidth = 115 };
            actions.Children.Add(add); actions.Children.Add(save); actions.Children.Add(toggle); actions.Children.Add(delete); actions.Children.Add(receipt); actions.Children.Add(import); actions.Children.Add(refresh);
            form.Children.Add(actions);
            var message = Label("برای فاکتورهای صادرشده، تغییر وضعیت تأیید تراکنش‌های تخصیص‌یافته می‌تواند مانده را به‌روزرسانی کند.");
            message.TextWrapping = TextWrapping.Wrap;
            form.Children.Add(message);
            DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
            DockPanel.SetDock(form, Dock.Top); root.Children.Add(form);

            var grid = new DataGrid
            {
                Name = "BankTransactionManagerGrid", AutoGenerateColumns = false, IsReadOnly = false,
                CanUserAddRows = false, CanUserDeleteRows = false, SelectionMode = DataGridSelectionMode.Single,
                RowHeight = 36, MinHeight = 260, HeadersVisibility = DataGridHeadersVisibility.Column,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            var protectedIdentityColumns = new System.Collections.Generic.HashSet<DataGridColumn>();
            DataGridTextColumn editableText(string header, string property, double width, bool identity = false)
            {
                var column = new DataGridTextColumn
                {
                    Header = header,
                    Binding = new Binding(property) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
                    IsReadOnly = false,
                    Width = new DataGridLength(width),
                    MinWidth = Math.Max(65, width - 20)
                };
                var display = new Style(typeof(TextBlock));
                display.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty, FlowDirection.LeftToRight));
                column.ElementStyle = display;
                var editor = new Style(typeof(TextBox));
                editor.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty, FlowDirection.LeftToRight));
                column.EditingElementStyle = editor;
                grid.Columns.Add(column);
                if (identity) protectedIdentityColumns.Add(column);
                return column;
            }
            DataGridComboBoxColumn editableChoice(string header, string property, string[] choices, double width, bool identity = false)
            {
                var column = new DataGridComboBoxColumn
                {
                    Header = header, ItemsSource = choices,
                    SelectedItemBinding = new Binding(property) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
                    IsReadOnly = false, Width = new DataGridLength(width), MinWidth = Math.Max(65, width - 20)
                };
                grid.Columns.Add(column);
                if (identity) protectedIdentityColumns.Add(column);
                return column;
            }
            var dateBinding = new Binding("TransactionDate")
            {
                Mode = BindingMode.TwoWay, Converter = new JalaliDateConverter(), UpdateSourceTrigger = UpdateSourceTrigger.LostFocus,
                ValidatesOnExceptions = true
            };
            dateBinding.ValidationRules.Add(new JalaliDateValidationRule());
            var transactionDateColumn = new DataGridTextColumn
            {
                Header = "تاریخ", Binding = dateBinding, IsReadOnly = false, Width = new DataGridLength(105), MinWidth = 85
            };
            grid.Columns.Add(transactionDateColumn); protectedIdentityColumns.Add(transactionDateColumn);
            editableText("ساعت", "TransactionTime", 75, true);
            editableText("عملیات", "OperationType", 105, true);
            editableText("طرف حساب", "CustomerName", 145, true);
            editableText("کد حساب", "CustomerCode", 105, true);
            editableText("گروه", "GroupName", 95, true);
            editableText("زیرگروه", "SubgroupName", 100, true);
            editableChoice("جهت", "DirectionChoice", new[] { "", "دریافت / واریز", "پرداخت / برداشت" }, 125, true);
            editableText("بانک", "Bank", 105);
            editableText("شناسه / پیگیری", "Reference", 125);
            editableText("واریز دقیق", "DepositExact", 100, true);
            editableText("برداشت دقیق", "WithdrawalExact", 100, true);
            editableText("مانده دقیق", "SourceBalanceExact", 110, true);
            var amountBinding = new Binding("Amount")
            {
                Mode = BindingMode.TwoWay, Converter = new LocalizedNumberConverter(),
                UpdateSourceTrigger = UpdateSourceTrigger.LostFocus, ValidatesOnExceptions = true
            };
            amountBinding.ValidationRules.Add(new LocalizedNumberValidationRule());
            var amountColumn = new DataGridTextColumn
            {
                Header = "مبلغ قابل تخصیص", Binding = amountBinding, IsReadOnly = false,
                Width = new DataGridLength(125), MinWidth = 100
            };
            grid.Columns.Add(amountColumn); protectedIdentityColumns.Add(amountColumn);
            AddBankLedgerColumn(grid, "تخصیص فعال", "AllocatedAmountLabel", 115);
            AddBankLedgerColumn(grid, "آزاد", "AvailableAmountLabel", 105);
            editableChoice("واحد", "Currency", new[] { "", "تومان", "ریال" }, 85, true);
            editableChoice("وضعیت تأیید", "ConfirmationChoice", new[] { "", "در انتظار تأیید", "تأییدشده" }, 125);
            AddBankLedgerCompletionColumn(grid);
            AddBankLedgerColumn(grid, "ردیف تراکنش", "SourceRecordNumber", 90);
            AddBankLedgerColumn(grid, "شناسه مبدأ", "ExternalTransactionId", 125);
            AddBankLedgerColumn(grid, "فایل مبدأ", "SourceFileName", 145);
            AddBankLedgerColumn(grid, "شیت مبدأ", "SourceSheet", 100);
            AddBankLedgerColumn(grid, "ردیف فایل", "SourceRowNumber", 80);
            editableText("شرح و ستون‌های مکمل", "Description", 260);
            editableText("هشدار واردسازی", "ImportWarnings", 240);

            string selectedId = "";
            Action reloadLedger = null;
            Func<BankTransaction, System.Threading.Tasks.Task> saveLedgerRowAsync = null;
            var bankRowStyle = new Style(typeof(DataGridRow), (Style)FindResource(typeof(DataGridRow)));
            var allocatedTrigger = new DataTrigger { Binding = new Binding("HasActiveAllocation"), Value = true };
            allocatedTrigger.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(237, 240, 242))));
            allocatedTrigger.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(Color.FromRgb(112, 122, 130))));
            allocatedTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, .78d));
            bankRowStyle.Triggers.Add(allocatedTrigger);
            var selectedAllocated = new MultiDataTrigger();
            selectedAllocated.Conditions.Add(new Condition(new Binding("HasActiveAllocation"), true));
            selectedAllocated.Conditions.Add(new Condition(new Binding("IsSelected") { RelativeSource = new RelativeSource(RelativeSourceMode.Self) }, true));
            selectedAllocated.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(237, 240, 242))));
            selectedAllocated.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(Color.FromRgb(112, 122, 130))));
            bankRowStyle.Triggers.Add(selectedAllocated);
            grid.RowStyle = bankRowStyle;
            grid.BeginningEdit += (sender, args) =>
            {
                var row = args.Row.Item as BankTransaction;
                if (row == null || !row.IsEditing || row.HasActiveAllocation ||
                    (row.HasAllocationHistory && protectedIdentityColumns.Contains(args.Column)))
                    args.Cancel = true;
            };

            var actionTemplate = new DataTemplate();
            var actionPanel = new FrameworkElementFactory(typeof(StackPanel));
            actionPanel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            var editButton = new FrameworkElementFactory(typeof(Button));
            editButton.Name = "BankLedgerEditButton";
            editButton.SetValue(ContentControl.ContentProperty, "✎");
            editButton.SetValue(Control.ToolTipProperty, "ویرایش همین ردیف");
            editButton.SetValue(Control.WidthProperty, 30d); editButton.SetValue(Control.HeightProperty, 27d);
            editButton.SetValue(Control.PaddingProperty, new Thickness(2)); editButton.SetValue(Control.MarginProperty, new Thickness(1));
            editButton.SetBinding(FrameworkElement.TagProperty, new Binding());
            editButton.SetBinding(UIElement.IsEnabledProperty, new Binding("CanEdit"));
            editButton.AddHandler(Button.ClickEvent, new RoutedEventHandler((sender, args) =>
            {
                var row = (sender as Button)?.Tag as BankTransaction;
                if (row == null || !row.CanEdit) return;
                row.IsEditing = true;
                grid.SelectedItem = row;
                DataGridColumn first = grid.Columns.FirstOrDefault(column => !column.IsReadOnly &&
                    (!row.HasAllocationHistory || !protectedIdentityColumns.Contains(column)));
                if (first != null)
                {
                    grid.CurrentCell = new DataGridCellInfo(row, first);
                    Dispatcher.BeginInvoke(new Action(() => { grid.Focus(); grid.BeginEdit(); }), System.Windows.Threading.DispatcherPriority.Input);
                }
            }));
            var confirmButton = new FrameworkElementFactory(typeof(Button));
            confirmButton.Name = "BankLedgerConfirmButton";
            confirmButton.SetValue(ContentControl.ContentProperty, "✓");
            confirmButton.SetValue(Control.ToolTipProperty, "ثبت تغییرات همین ردیف");
            confirmButton.SetValue(Control.WidthProperty, 30d); confirmButton.SetValue(Control.HeightProperty, 27d);
            confirmButton.SetValue(Control.PaddingProperty, new Thickness(2)); confirmButton.SetValue(Control.MarginProperty, new Thickness(1));
            confirmButton.SetValue(Control.ForegroundProperty, Brushes.ForestGreen);
            confirmButton.SetValue(Control.FontWeightProperty, FontWeights.Bold);
            confirmButton.SetBinding(FrameworkElement.TagProperty, new Binding());
            confirmButton.SetBinding(UIElement.IsEnabledProperty, new Binding("CanEdit"));
            confirmButton.AddHandler(Button.ClickEvent, new RoutedEventHandler((sender, args) =>
            {
                var row = (sender as Button)?.Tag as BankTransaction;
                if (row != null && row.IsEditing && saveLedgerRowAsync != null) _ = saveLedgerRowAsync(row);
            }));
            var cancelButton = new FrameworkElementFactory(typeof(Button));
            cancelButton.Name = "BankLedgerCancelButton";
            cancelButton.SetValue(ContentControl.ContentProperty, "↶");
            cancelButton.SetValue(Control.ToolTipProperty, "لغو ویرایش و بازخوانی ردیف");
            cancelButton.SetValue(Control.WidthProperty, 30d); cancelButton.SetValue(Control.HeightProperty, 27d);
            cancelButton.SetValue(Control.PaddingProperty, new Thickness(2)); cancelButton.SetValue(Control.MarginProperty, new Thickness(1));
            cancelButton.SetBinding(FrameworkElement.TagProperty, new Binding());
            cancelButton.AddHandler(Button.ClickEvent, new RoutedEventHandler((sender, args) =>
            {
                var row = (sender as Button)?.Tag as BankTransaction;
                if (row == null) return;
                row.IsEditing = false;
                if (reloadLedger != null) reloadLedger();
                message.Text = "ویرایش ردیف لغو شد؛ اطلاعات ذخیره‌شده دوباره بارگذاری شدند.";
            }));
            actionPanel.AppendChild(editButton); actionPanel.AppendChild(confirmButton); actionPanel.AppendChild(cancelButton);
            actionTemplate.VisualTree = actionPanel;
            var editingTrigger = new DataTrigger { Binding = new Binding("IsEditing"), Value = true };
            editingTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, "BankLedgerEditButton"));
            actionTemplate.Triggers.Add(editingTrigger);
            var notEditingTrigger = new DataTrigger { Binding = new Binding("IsEditing"), Value = false };
            notEditingTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, "BankLedgerConfirmButton"));
            notEditingTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, "BankLedgerCancelButton"));
            actionTemplate.Triggers.Add(notEditingTrigger);
            grid.Columns.Add(new DataGridTemplateColumn { Header = "ویرایش", CellTemplate = actionTemplate, IsReadOnly = true, Width = new DataGridLength(104), MinWidth = 100 });

            string selectedUpdatedAt = "";
            decimal selectedAllocatedAmount = 0m;
            string selectedConfirmationState = "";
            Action setFormAccess = () =>
            {
                var selected = grid.SelectedItem as BankTransaction;
                bool canEdit = selected == null || !selected.HasActiveAllocation;
                customer.IsEnabled = canEdit; date.IsEnabled = canEdit; direction.IsEnabled = canEdit;
                amount.IsEnabled = canEdit; currency.IsEnabled = canEdit; bank.IsEnabled = canEdit;
                reference.IsEnabled = canEdit; state.IsEnabled = canEdit; description.IsEnabled = canEdit;
                save.IsEnabled = selected == null || (!selected.IsImported && canEdit);
                toggle.IsEnabled = selected != null && canEdit &&
                    (selected.ConfirmationState == "pending" || selected.ConfirmationState == "confirmed");
                delete.IsEnabled = selected != null && canEdit && !selected.HasAllocationHistory;
                receipt.IsEnabled = selected != null;
            };
            grid.SelectionChanged += (sender, args) =>
            {
                if (!(grid.SelectedItem is BankTransaction selected)) { setFormAccess(); return; }
                customer.SelectedValue = selected.CustomerCode;
                date.Text = selected.TransactionDate.HasValue ? PersianText.Digits(JalaliDate.Format(selected.TransactionDate.Value)) : "";
                direction.SelectedIndex = selected.Direction == "debit" ? 1 : 0;
                amount.Text = PersianText.Digits(selected.Amount.ToString("0.############################", CultureInfo.InvariantCulture));
                currency.SelectedItem = selected.Currency;
                bank.Text = selected.Bank;
                reference.Text = selected.Reference;
                state.SelectedIndex = selected.IsConfirmed ? 1 : 0;
                description.Text = selected.Description;
                selectedId = selected.TransactionId;
                save.IsEnabled = !selected.IsImported;
                toggle.IsEnabled = selected.ConfirmationState == "pending" || selected.ConfirmationState == "confirmed";
                receipt.IsEnabled = true;
                receipt.Content = selected.ReceiptEvidenceLabel;
                selectedUpdatedAt = selected.UpdatedAt;
                selectedAllocatedAmount = selected.AllocatedAmount;
                selectedConfirmationState = selected.ConfirmationState;
                message.Text = selected.IsIncomplete
                    ? "این ردیف «ناقص» است و تا تکمیل فیلدهای لازم قابل تخصیص نیست. وضعیت تأیید («" + selected.ConfirmationLabel + "») جداگانه نگهداری می‌شود. " + selected.CompletionLabel +
                      (string.IsNullOrWhiteSpace(selected.ImportWarnings) ? "" : " هشدارها: " + selected.ImportWarnings)
                    : selected.AllocatedAmount > 0m
                        ? "این تراکنش تخصیص فعال دارد؛ مبلغ، تاریخ، طرف حساب، جهت و واحد آن قفل است. تغییر وضعیت تأیید بر ماندهٔ فاکتورهای صادرشده اثر می‌گذارد."
                        : selected.HasAllocationHistory
                        ? "این تراکنش اکنون تخصیص فعال ندارد، اما سابقهٔ تخصیص، مبلغ، تاریخ، طرف حساب، جهت و واحد پول آن را قفل می‌کند."
                        : "تراکنش انتخاب‌شده تخصیص فعال ندارد و آمادهٔ ویرایش امن است.";
                setFormAccess();
            };
            DockPanel.SetDock(grid, Dock.Bottom); root.Children.Add(grid);
            Action clearForm = () =>
            {
                selectedId = ""; receipt.IsEnabled = false; receipt.Content = "تصویر رسید تراکنش"; save.IsEnabled = true; toggle.IsEnabled = false; delete.IsEnabled = false; selectedUpdatedAt = ""; selectedAllocatedAmount = 0m; selectedConfirmationState = ""; grid.SelectedItem = null; customer.SelectedItem = null;
                date.Text = PersianText.Digits(JalaliDate.Format(DateTime.Today)); direction.SelectedIndex = 0;
                amount.Text = "0"; currency.SelectedItem = invoice?.Options?.Currency ?? Database.GetSetting("CurrencyUnit", "تومان");
                bank.Clear(); reference.Clear(); description.Clear(); state.SelectedIndex = 0;
                setFormAccess();
                message.Text = "تراکنش جدید آماده است؛ ثبت، آن را فقط در دفتر بانکی ذخیره می‌کند و پرداخت فاکتوری نمی‌سازد.";
            };
            Action reload = () =>
            {
                string keep = selectedId;
                List<BankTransaction> rows = BankTransactionLedgerService.LoadAll();
                grid.ItemsSource = null;
                grid.ItemsSource = rows;
                grid.SelectedItem = rows.FirstOrDefault(row => row.TransactionId == keep);
                setFormAccess();
                if (rows.Count == 0) message.Text = "دفتر بانکی خالی است؛ برای شروع «تراکنش جدید» را بزنید.";
            };
            reloadLedger = reload;
            root.Tag = (Action)reload;
            saveLedgerRowAsync = async row =>
            {
                if (row == null || !row.IsEditing) return;
                if (!grid.CommitEdit(DataGridEditingUnit.Cell, true) || !grid.CommitEdit(DataGridEditingUnit.Row, true))
                {
                    message.Text = "مقدار ویرایشی معتبر نیست؛ سلول مشخص‌شده را اصلاح کنید.";
                    return;
                }
                root.IsEnabled = false;
                try
                {
                    string backup = await System.Threading.Tasks.Task.Run(() => BankTransactionLedgerService.UpdateFromLedger(row));
                    row.IsEditing = false;
                    selectedId = row.TransactionId;
                    reload();
                    message.Text = "ویرایش ردیف دفتر بانکی ثبت شد؛ فرادادهٔ مبدأ و پیوندهای امن حفظ شدند. پشتیبان: " + System.IO.Path.GetFileName(backup);
                }
                catch (Exception ex) { message.Text = ex.Message; }
                finally { root.IsEnabled = true; }
            };
            import.Click += (sender, args) =>
            {
                var file = new OpenFileDialog
                {
                    Title = "انتخاب فایل صورت‌حساب بانکی",
                    Filter = "فایل‌های Excel، CSV و HTML|*.xlsx;*.xlsm;*.csv;*.html;*.htm|Excel Workbook (*.xlsx;*.xlsm)|*.xlsx;*.xlsm|CSV (*.csv)|*.csv|HTML table (*.html;*.htm)|*.html;*.htm",
                    CheckFileExists = true,
                    Multiselect = false
                };
                if (file.ShowDialog(this) != true) return;
                try
                {
                    var importWindow = new BankTransactionImportWindow(file.FileName) { Owner = this };
                    if (importWindow.ShowDialog() == true)
                    {
                        reload();
                        BankTransactionImportResult result = importWindow.Result;
                        message.Text = "واردسازی دفتر بانکی انجام شد: " + PersianText.Digits(result.InsertedRows.ToString(CultureInfo.InvariantCulture)) +
                            " ردیف جدید؛ " + PersianText.Digits(result.IncompleteRows.ToString(CultureInfo.InvariantCulture)) +
                            " ردیف ناقص. تکراری: " + PersianText.Digits(result.AlreadyImportedRows.ToString(CultureInfo.InvariantCulture)) +
                            "؛ تعارض شناسه مبدأ: " + PersianText.Digits(result.ConflictingRows.ToString(CultureInfo.InvariantCulture)) +
                            ". پشتیبان: " + (string.IsNullOrWhiteSpace(result.BackupPath) ? "لازم نبود" : System.IO.Path.GetFileName(result.BackupPath));
                    }
                }
                catch (Exception ex) { message.Text = "واردسازی انجام نشد: " + ex.Message; }
            };
            receipt.Click += (sender, args) =>
            {
                string directionLabel = direction.SelectedIndex == 1 ? "پرداخت / برداشت" : "دریافت / واریز";
                OpenBankTransactionEvidenceEditor(selectedId, directionLabel, reload);
            };
            add.Click += (sender, args) => clearForm();
            refresh.Click += (sender, args) =>
            {
                try { reload(); }
                catch (Exception ex) { message.Text = ex.Message; }
            };
            save.Click += (sender, args) =>
            {
                try
                {
                    var account = customer.SelectedItem as Customer;
                    if (account == null) throw new ArgumentException("طرف حساب ثبت‌شده را انتخاب کنید.");
                    DateTime transactionDate = FinancialImport.ParseDate(date.Text);
                    var item = new BankTransaction
                    {
                        TransactionId = selectedId,
                        UpdatedAt = selectedUpdatedAt,
                        CustomerCode = account.Code,
                        CustomerName = account.Name,
                        TransactionDate = transactionDate,
                        Direction = direction.SelectedIndex == 1 ? "debit" : "credit",
                        Amount = Read(amount), Currency = Convert.ToString(currency.SelectedItem),
                        Bank = bank.Text, Reference = reference.Text, Description = description.Text,
                        ConfirmationState = state.SelectedIndex == 1 ? "confirmed" : "pending"
                    };
                    if (selectedAllocatedAmount > 0m && selectedConfirmationState != item.ConfirmationState &&
                        UiNotice.Show("وضعیت تأیید تغییر کند؟ ماندهٔ فاکتورهای صادرشده با این تخصیص‌ها به‌روزرسانی می‌شود.", "تغییر تأیید تراکنش", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    string backup = BankTransactionLedgerService.Save(item);
                    selectedId = item.TransactionId;
                    reload();
                    message.Text = "تراکنش بانکی در منبع مستقل ذخیره شد. پشتیبان: " + System.IO.Path.GetFileName(backup) + SyncBankTransactionInvoicesToArchive(selectedId);
                }
                catch (Exception ex) { message.Text = ex.Message; }
            };
            toggle.Click += (sender, args) =>
            {
                if (string.IsNullOrWhiteSpace(selectedId)) { message.Text = "ابتدا یک تراکنش را انتخاب کنید."; return; }
                try
                {
                    string next = selectedConfirmationState == "confirmed" ? "pending" : "confirmed";
                    if (selectedAllocatedAmount > 0m &&
                        UiNotice.Show("وضعیت تأیید تغییر کند؟ ماندهٔ فاکتورهای صادرشده با این تخصیص‌ها به‌روزرسانی می‌شود.", "تغییر تأیید تراکنش", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    string backup = BankTransactionLedgerService.SetConfirmationState(selectedId, next, selectedUpdatedAt);
                    reload();
                    message.Text = "وضعیت تراکنش تغییر کرد. پشتیبان: " + System.IO.Path.GetFileName(backup) + SyncBankTransactionInvoicesToArchive(selectedId);
                }
                catch (Exception ex) { message.Text = ex.Message; }
            };
            delete.Click += (sender, args) =>
            {
                if (string.IsNullOrWhiteSpace(selectedId)) { message.Text = "ابتدا یک تراکنش را انتخاب کنید."; return; }
                if (UiNotice.Show("تراکنش بانکی انتخاب‌شده حذف شود؟ فقط تراکنش بدون هیچ سابقهٔ تخصیص قابل حذف است.", "حذف تراکنش بانکی", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                try
                {
                    string backup = BankTransactionLedgerService.Delete(selectedId, selectedUpdatedAt);
                    clearForm(); reload();
                    message.Text = "تراکنش حذف شد. پشتیبان: " + System.IO.Path.GetFileName(backup);
                }
                catch (Exception ex) { message.Text = ex.Message; }
            };

            try { reload(); }
            catch (Exception ex) { message.Text = ex.Message; }
            return root;
        }

        private static void AddBankLedgerColumn(DataGrid grid, string header, string property, double width)
        {
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = header, Binding = new Binding(property), IsReadOnly = true,
                Width = new DataGridLength(width), MinWidth = Math.Max(65, width - 20)
            });
        }

        private static void AddBankLedgerCompletionColumn(DataGrid grid)
        {
            var style = new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromRgb(35, 122, 75))));
            style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
            var incomplete = new DataTrigger { Binding = new Binding("IsIncomplete"), Value = true };
            incomplete.Setters.Add(new Setter(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromRgb(176, 42, 55))));
            incomplete.Setters.Add(new Setter(TextBlock.BackgroundProperty, new SolidColorBrush(Color.FromRgb(255, 239, 239))));
            incomplete.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.SemiBold));
            style.Triggers.Add(incomplete);
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "وضعیت تکمیل", Binding = new Binding("CompletionLabel"), IsReadOnly = true,
                Width = new DataGridLength(240), MinWidth = 180, ElementStyle = style
            });
        }
    }
}

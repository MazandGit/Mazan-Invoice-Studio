using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private bool restoringWeighbridgeParty;
        private bool refreshingInvoiceWeighbridgeRows;

        private void InvoicePartySelectionChanged()
        {
            if (invoice == null || restoringWeighbridgeParty || loadingInvoice) return;
            Customer selected = CustomerCombo.SelectedItem as Customer;
            string selectedCode = selected == null ? "" : selected.Code ?? "";
            bool hasLinkedRow = invoice.Lines.Any(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId));
            bool hasBankAllocations = invoice.BankTransactionAllocations.Any(allocation => allocation.IsLinked);
            if ((hasLinkedRow || hasBankAllocations) && !string.Equals(selectedCode, invoice.CustomerCode ?? "", StringComparison.Ordinal))
            {
                restoringWeighbridgeParty = true;
                CustomerCombo.SelectedItem = customers.FirstOrDefault(customer =>
                    string.Equals(customer.Code, invoice.CustomerCode, StringComparison.Ordinal));
                if (CustomerCombo.SelectedItem == null) CustomerCombo.Text = invoice.CustomerName ?? "";
                restoringWeighbridgeParty = false;
                UiNotice.Show(hasLinkedRow
                    ? "برای تغییر طرف حساب، ابتدا پیوند ردیف باسکول را با دکمهٔ «لغو پیوند» بردارید."
                    : "برای تغییر طرف حساب، ابتدا تخصیص بانکی فعال را لغو کنید.", "پیوند فعال با طرف حساب");
                LoadInvoiceWeighbridgeRows();
                LoadInvoiceBankTransactions();
                return;
            }

            if (selected != null)
            {
                invoice.CustomerId = selected.Id;
                invoice.CustomerCode = selected.Code;
                invoice.CustomerName = selected.Name;
                invoice.CustomerPhone = selected.Phone;
                invoice.Options.PartyDetails = PartyDetailsFor(selected);
            }
            else if (CustomerCombo.IsKeyboardFocusWithin && !hasLinkedRow && !hasBankAllocations)
            {
                invoice.CustomerId = 0;
                invoice.CustomerCode = "";
                invoice.CustomerPhone = "";
                invoice.CustomerName = CustomerCombo.Text.Trim();
                invoice.Options.PartyDetails = "";
            }

            LoadInvoiceWeighbridgeRows();
        }

        private static string PartyDetailsFor(Customer customer) => ContactDetailsFormatter.ForParty(customer);

        private bool InvoiceWeighbridgeKindChangeAllowed(string nextKind)
        {
            if (invoice == null) return true;
            if (invoice.BankTransactionAllocations.Any(allocation => allocation.IsLinked &&
                !string.Equals(allocation.Direction, BankTransactionLedgerService.DirectionForKind(nextKind), StringComparison.Ordinal)))
            {
                loadingPolicy = true;
                KindCombo.SelectedIndex = string.Equals(invoice.Options.Kind, "purchase", StringComparison.Ordinal) ? 1 : 0;
                InvoiceKindTabs.SelectedIndex = KindCombo.SelectedIndex;
                loadingPolicy = false;
                UiNotice.Show("نوع خرید/فروش با جهت تراکنش بانکی پیوندخورده سازگار نیست. ابتدا تخصیص بانکی را لغو کنید.", "تغییر نوع فاکتور");
                return false;
            }
            List<InvoiceLine> linkedLines = invoice.Lines
                .Where(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId)).ToList();
            if (linkedLines.Count == 0) return true;
            List<WeighbridgeLedgerRecord> sourceRows = WeighbridgeLedgerService.LoadRows();
            string expectedOperation = string.Equals(nextKind, "purchase", StringComparison.Ordinal) ? "خرید" : "فروش";
            bool allLinksMatch = linkedLines.All(line => sourceRows.Any(row =>
                string.Equals(row.RecordId, line.WeighbridgeRecordId, StringComparison.Ordinal) &&
                string.Equals(row.OperationDisplay, expectedOperation, StringComparison.Ordinal)));
            if (allLinksMatch) return true;

            loadingPolicy = true;
            KindCombo.SelectedIndex = string.Equals(invoice.Options.Kind, "purchase", StringComparison.Ordinal) ? 1 : 0;
            InvoiceKindTabs.SelectedIndex = KindCombo.SelectedIndex;
            loadingPolicy = false;
            UiNotice.Show("نوع خرید/فروش با یکی از ردیف‌های باسکول پیوندخورده سازگار نیست. ابتدا پیوند ناسازگار را لغو کنید.", "تغییر نوع فاکتور");
            return false;
        }

        private void LoadInvoiceWeighbridgeRows()
        {
            if (invoice == null || refreshingInvoiceWeighbridgeRows || InvoiceWeighbridgeRowsCombo == null) return;
            refreshingInvoiceWeighbridgeRows = true;
            try
            {
                List<InvoiceLine> linkedLines = invoice.Lines
                    .Where(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId)).ToList();
                InvoiceLine selectedLine = LinesGrid?.SelectedItem as InvoiceLine;
                InvoiceLine linked = selectedLine != null && !string.IsNullOrWhiteSpace(selectedLine.WeighbridgeRecordId)
                    ? selectedLine
                    : linkedLines.FirstOrDefault();
                string accountCode = (CustomerCombo.SelectedItem as Customer)?.Code;
                if (string.IsNullOrWhiteSpace(accountCode) && linked != null) accountCode = invoice.CustomerCode;
                var rows = WeighbridgeInvoiceLinkService.LoadRowsForAccount(accountCode, invoice.Uid, invoice.Options?.Kind);
                InvoiceWeighbridgeRowsCombo.ItemsSource = rows;

                InvoiceWeighbridgeRowsCombo.SelectedItem = linked == null
                    ? null
                    : rows.FirstOrDefault(row => string.Equals(row.RecordId, linked.WeighbridgeRecordId, StringComparison.Ordinal));

                if (linked != null)
                {
                    InvoiceWeighbridgeStatus.Text = "ردیف باسکول پیوندخورده: " + linkedLines.Count.ToString(CultureInfo.InvariantCulture) +
                        " · انتخاب فعلی «" + linked.WeighbridgeRecordId + "» · سبد حمل فقط برای کسر تاره از وزن محصول است و تراکنش دفتر سبد نمی‌سازد." +
                        " ویرایش قلم پیوندخورده با ذخیره به همان ردیف باسکول منتقل می‌شود.";
                }
                else if (string.IsNullOrWhiteSpace(accountCode))
                {
                    InvoiceWeighbridgeStatus.Text = "برای بارگذاری ردیف‌های باسکول، یک طرف حساب ثبت‌شده انتخاب کنید.";
                }
                else if (rows.Count == 0)
                {
                    InvoiceWeighbridgeStatus.Text = "ردیف آزاد باسکول برای این طرف حساب و نوع فاکتور پیدا نشد.";
                }
                else
                {
                    InvoiceWeighbridgeStatus.Text = rows.Count.ToString(CultureInfo.InvariantCulture) +
                        " ردیف باسکول آزاد برای این طرف حساب آمادهٔ انتخاب است.";
                }
            }
            catch (Exception ex)
            {
                InvoiceWeighbridgeRowsCombo.ItemsSource = null;
                InvoiceWeighbridgeStatus.Text = "بارگذاری دفتر باسکول ناموفق بود: " + ex.Message;
            }
            finally
            {
                refreshingInvoiceWeighbridgeRows = false;
                UpdateInvoiceWeighbridgeButtons();
            }
        }

        private void UpdateInvoiceWeighbridgeButtons()
        {
            if (invoice == null || InvoiceWeighbridgePanel == null) return;
            bool editable = invoice.Status == "پیش‌نویس" && UserSecurityService.HasPermission(AppPermission.EditInvoices);
            bool canEditWeighbridge = editable && UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger);
            OpenInvoiceDataPickerButton.IsEnabled = editable;
            bool hasLink = invoice.Lines.Any(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId));
            Customer account = CustomerCombo.SelectedItem as Customer;
            bool registeredAccountMatchesInvoice = account != null &&
                !string.IsNullOrWhiteSpace(account.Code) &&
                string.Equals(account.Code, invoice.CustomerCode, StringComparison.Ordinal);
            WeighbridgeLedgerRecord selectedRecord = InvoiceWeighbridgeRowsCombo.SelectedItem as WeighbridgeLedgerRecord;
            bool operationConfirmed = invoice.Options != null && !invoice.Options.KindUnconfirmed &&
                (invoice.Options.Kind == "purchase" || invoice.Options.Kind == "sale");
            AddInvoiceWeighbridgeRowButton.IsEnabled = canEditWeighbridge && CanAttachInvoiceWeighbridgeRecord(selectedRecord);
            QuickInvoiceWeighbridgeRowButton.IsEnabled = canEditWeighbridge && operationConfirmed && registeredAccountMatchesInvoice;
            UnlinkInvoiceWeighbridgeRowButton.IsEnabled = canEditWeighbridge && hasLink;
            RefreshInvoiceWeighbridgeRowsButton.IsEnabled = true;
        }

        private void InvoiceLineSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (invoice == null) return;
            InvoiceLine selectedLine = LinesGrid?.SelectedItem as InvoiceLine;
            if (selectedLine != null && !string.IsNullOrWhiteSpace(selectedLine.WeighbridgeRecordId))
            {
                var rows = InvoiceWeighbridgeRowsCombo.ItemsSource as IEnumerable<WeighbridgeLedgerRecord>;
                InvoiceWeighbridgeRowsCombo.SelectedItem = rows?.FirstOrDefault(row =>
                    string.Equals(row.RecordId, selectedLine.WeighbridgeRecordId, StringComparison.Ordinal));
            }
            UpdateInvoiceWeighbridgeButtons();
        }

        private void InvoiceWeighbridgeRows_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!refreshingInvoiceWeighbridgeRows) UpdateInvoiceWeighbridgeButtons();
        }

        private void InvoiceWeighbridgeRefresh_Click(object sender, RoutedEventArgs e)
        {
            LoadInvoiceWeighbridgeRows();
        }

        private void OpenInvoiceDataPicker_Click(object sender, RoutedEventArgs e)
        {
            if (invoice == null || !CanEditInvoice()) return;
            LoadInvoiceWeighbridgeRows();

            var root = new Grid { Margin = new Thickness(8), MinHeight = 460, FlowDirection = FlowDirection.RightToLeft };
            Action finishPicker = null;
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var intro = new TextBlock
            {
                Text = "ردیف‌های باسکول، پرداخت‌های فاکتوری و تراکنش‌های دفتر بانکی در بخش‌های جدا نمایش داده می‌شوند. ردیف باسکول فقط با حساب و نوع عملیات سازگار پیوند می‌خورد. پرداخت pending فقط از پیش‌نویس هم‌حساب/هم‌نوع/هم‌ارز و با تأیید شما منتقل می‌شود؛ وضعیت‌های legacy/نامشخص فقط برای بازبینی سند مبدأ باز می‌شوند. تراکنش نامشخص بانکی قابل تخصیص نیست تا در دفتر بررسی شود.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(69, 89, 78)),
                Margin = new Thickness(2, 0, 2, 10)
            };
            Grid.SetRow(intro, 0);
            root.Children.Add(intro);

            var tabs = new TabControl { Margin = new Thickness(0, 0, 0, 8) };
            var weighGrid = new DataGrid
            {
                AutoGenerateColumns = false,
                IsReadOnly = true,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Single,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                RowHeight = 38,
                ItemsSource = InvoiceWeighbridgeRowsCombo.ItemsSource,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            AddInvoicePickerColumn(weighGrid, "تاریخ", nameof(WeighbridgeLedgerRecord.EventDateFA), 105);
            AddInvoicePickerColumn(weighGrid, "ساعت", nameof(WeighbridgeLedgerRecord.EventTime), 80);
            AddInvoicePickerColumn(weighGrid, "عملیات", nameof(WeighbridgeLedgerRecord.OperationDisplay), 95);
            AddInvoicePickerColumn(weighGrid, "طرف حساب", nameof(WeighbridgeLedgerRecord.AccountDisplay), 150);
            AddInvoicePickerColumn(weighGrid, "محصول", nameof(WeighbridgeLedgerRecord.ProductDisplay), 145);
            AddInvoicePickerPlateColumn(weighGrid, "پلاک ایرانی");
            AddInvoicePickerColumn(weighGrid, "شهر مقصد", nameof(WeighbridgeLedgerRecord.DestinationCity), 110);
            AddInvoicePickerColumn(weighGrid, "فاکتور پیوندخورده", nameof(WeighbridgeLedgerRecord.InvoiceNumber), 125);
            AddInvoicePickerColumn(weighGrid, "نوع سبد حمل", nameof(WeighbridgeLedgerRecord.BasketTypeDisplay), 120);
            AddInvoicePickerColumn(weighGrid, "تعداد سبد", nameof(WeighbridgeLedgerRecord.BasketCount), 75);
            AddInvoicePickerColumn(weighGrid, "تارهٔ دستی هر سبد (kg)", nameof(WeighbridgeLedgerRecord.ManualTareKg), 125);
            AddInvoicePickerColumn(weighGrid, "وزن باسکول", nameof(WeighbridgeLedgerRecord.GrossWeight), 105);
            AddInvoicePickerColumn(weighGrid, "وضعیت دفتر", nameof(WeighbridgeLedgerRecord.WorkflowStatus), 145);
            var weighStatus = new TextBlock { Text = InvoiceWeighbridgeStatus.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 6, 4, 2) };
            var addWeigh = new Button { Content = "افزودن ردیف منتخب به فاکتور", MinWidth = 205, Margin = new Thickness(3) };
            var refreshWeigh = new Button { Content = "بازخوانی ردیف‌های باسکول", Margin = new Thickness(3) };
            var weighActions = new WrapPanel();
            weighActions.Children.Add(addWeigh);
            weighActions.Children.Add(refreshWeigh);
            var weighPanel = new DockPanel { Margin = new Thickness(8) };
            DockPanel.SetDock(weighActions, Dock.Bottom);
            DockPanel.SetDock(weighStatus, Dock.Bottom);
            weighPanel.Children.Add(weighActions);
            weighPanel.Children.Add(weighStatus);
            weighPanel.Children.Add(weighGrid);
            tabs.Items.Add(Tab("ردیف‌های دفتر باسکول", weighPanel, "weighbridge"));

            var paymentGrid = new DataGrid
            {
                AutoGenerateColumns = false,
                IsReadOnly = true,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Single,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                RowHeight = 40,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            AddInvoicePickerColumn(paymentGrid, "فاکتور مبدأ", nameof(PendingPaymentCandidate.SourceInvoiceNumber), 125);
            AddInvoicePickerColumn(paymentGrid, "طرف حساب", nameof(PendingPaymentCandidate.SourceCustomerName), 145);
            AddInvoicePickerColumn(paymentGrid, "نوع / واحد", nameof(PendingPaymentCandidate.SourceKind), 85);
            AddInvoicePickerColumn(paymentGrid, "روش", nameof(PendingPaymentCandidate.MethodLabel), 105);
            AddInvoicePickerColumn(paymentGrid, "مبلغ", nameof(PendingPaymentCandidate.AmountLabel), 120);
            AddInvoicePickerColumn(paymentGrid, "سررسید", nameof(PendingPaymentCandidate.DueDateLabel), 105);
            AddInvoicePickerColumn(paymentGrid, "وضعیت پرداخت", nameof(PendingPaymentCandidate.StateLabel), 165);
            AddInvoicePickerColumn(paymentGrid, "بررسی / سازگاری", nameof(PendingPaymentCandidate.ReviewLabel), 300);
            var paymentStatus = new TextBlock { Text = "پرداخت‌های در انتظار و قدیمیِ فاکتورها، از جمله فاکتور جاری، بارگذاری می‌شوند.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 6, 4, 2) };
            var paymentAction = new Button { Content = "انتقال / بازکردن سند مبدأ", MinWidth = 190, Margin = new Thickness(3), IsEnabled = false };
            var paymentRefresh = new Button { Content = "بازخوانی پرداخت‌ها", Margin = new Thickness(3) };
            var paymentActions = new WrapPanel();
            paymentActions.Children.Add(paymentAction);
            paymentActions.Children.Add(paymentRefresh);
            var paymentPanel = new DockPanel { Margin = new Thickness(8) };
            DockPanel.SetDock(paymentActions, Dock.Bottom);
            DockPanel.SetDock(paymentStatus, Dock.Bottom);
            paymentPanel.Children.Add(paymentActions);
            paymentPanel.Children.Add(paymentStatus);
            paymentPanel.Children.Add(paymentGrid);

            var bankGrid = new DataGrid
            {
                AutoGenerateColumns = false,
                IsReadOnly = true,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Single,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                RowHeight = 40,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            AddInvoicePickerColumn(bankGrid, "تاریخ", nameof(BankTransaction.DateLabel), 105);
            AddInvoicePickerColumn(bankGrid, "طرف حساب", nameof(BankTransaction.CustomerName), 145);
            AddInvoicePickerColumn(bankGrid, "جهت", nameof(BankTransaction.DirectionLabel), 125);
            AddInvoicePickerColumn(bankGrid, "مبلغ", nameof(BankTransaction.AmountLabel), 125);
            AddInvoicePickerColumn(bankGrid, "ماندهٔ آزاد", nameof(BankTransaction.AvailableAmountLabel), 125);
            AddInvoicePickerColumn(bankGrid, "واحد پول", nameof(BankTransaction.Currency), 85);
            AddInvoicePickerColumn(bankGrid, "بانک", nameof(BankTransaction.Bank), 115);
            AddInvoicePickerColumn(bankGrid, "وضعیت تأیید", nameof(BankTransaction.ConfirmationLabel), 135);
            AddInvoicePickerColumn(bankGrid, "تکمیل", nameof(BankTransaction.CompletionLabel), 210);
            AddInvoicePickerColumn(bankGrid, "فایل / شیت / ردیف", nameof(BankTransaction.SourceLocation), 190);
            var bankStatus = new TextBlock { Text = "ردیف‌های pending و وضعیت‌های نامشخصِ دفتر بانکی برای بازبینی نمایش داده می‌شوند.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 6, 4, 2) };
            var bankAction = new Button { Content = "بازکردن ردیف در دفتر بانکی", MinWidth = 220, Margin = new Thickness(3), IsEnabled = false };
            var bankRefresh = new Button { Content = "بازخوانی دفتر بانکی", Margin = new Thickness(3) };
            var bankActions = new WrapPanel();
            bankActions.Children.Add(bankAction);
            bankActions.Children.Add(bankRefresh);
            var bankPanel = new DockPanel { Margin = new Thickness(8) };
            DockPanel.SetDock(bankActions, Dock.Bottom);
            DockPanel.SetDock(bankStatus, Dock.Bottom);
            bankPanel.Children.Add(bankActions);
            bankPanel.Children.Add(bankStatus);
            bankPanel.Children.Add(bankGrid);

            var paymentSourceTabs = new TabControl();
            paymentSourceTabs.Items.Add(Tab("پرداخت‌های درون فاکتورها", paymentPanel, "finance"));
            paymentSourceTabs.Items.Add(Tab("دفتر تراکنش‌های بانکی", bankPanel, "finance"));
            tabs.Items.Add(Tab("پرداخت‌های در انتظار / نامشخص", paymentSourceTabs, "finance"));
            Grid.SetRow(tabs, 1);
            root.Children.Add(tabs);

            var close = new Button { Content = "بستن پنل", MinWidth = 110, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(3) };
            close.Click += (sender,args) => finishPicker?.Invoke();
            Grid.SetRow(close, 2);
            root.Children.Add(close);

            Action refreshWeighRows = () =>
            {
                LoadInvoiceWeighbridgeRows();
                weighGrid.ItemsSource = InvoiceWeighbridgeRowsCombo.ItemsSource;
                weighStatus.Text = InvoiceWeighbridgeStatus.Text;
                addWeigh.IsEnabled = CanAttachInvoiceWeighbridgeRecord(weighGrid.SelectedItem as WeighbridgeLedgerRecord);
            };
            weighGrid.SelectionChanged += (s, args) =>
                addWeigh.IsEnabled = CanAttachInvoiceWeighbridgeRecord(weighGrid.SelectedItem as WeighbridgeLedgerRecord);
            // Keep the application wording explicit in the status; the internal status text may have been set by a prior refresh.
            refreshWeighRows();
            refreshWeigh.Click += (s, args) => refreshWeighRows();
            addWeigh.Click += (s, args) =>
            {
                var selected = weighGrid.SelectedItem as WeighbridgeLedgerRecord;
                InvoiceWeighbridgeRowsCombo.SelectedItem = selected;
                if (TryAddInvoiceWeighbridgeRecord(selected))
                {
                    bool analyzeSettlement = invoice.Options.Kind == "sale" && invoice.Options.SaleMode == "settlement";
                    if (!analyzeSettlement)
                    {
                        weighStatus.Text = InvoiceWeighbridgeStatus.Text;
                        finishPicker?.Invoke();
                    }
                    else if (TrySaveDraft(showSuccessNotice: false))
                    {
                        weighStatus.Text = "ردیف باسکول پیوند و پیش‌نویس ذخیره شد؛ پنل تحلیل صافی باز می‌شود.";
                        finishPicker?.Invoke();
                        Dispatcher.BeginInvoke(new Action(() => OpenWeighbridgeSettlementEditor(selected.RecordId)),
                            System.Windows.Threading.DispatcherPriority.Background);
                    }
                    else
                    {
                        weighStatus.Text = "ردیف پیوند خورد اما پیش‌نویس ذخیره نشد؛ خطاهای فاکتور را اصلاح کنید. " + InvoiceWeighbridgeStatus.Text;
                    }
                }
            };

            List<PendingPaymentCandidate> pendingPayments;
            try { pendingPayments = PendingPaymentTransferService.LoadCandidates(invoice); }
            catch (Exception ex) { pendingPayments = new List<PendingPaymentCandidate>(); paymentStatus.Text = "خواندن پرداخت‌های در انتظار ناموفق بود: " + ex.Message; }
            paymentGrid.ItemsSource = pendingPayments;
            List<BankTransaction> pendingBankTransactions;
            try
            {
                pendingBankTransactions = BankTransactionLedgerService.LoadAll()
                    .Where(transaction => !string.Equals(transaction.ConfirmationState, "confirmed", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                bankGrid.ItemsSource = pendingBankTransactions;
                bankStatus.Text = pendingBankTransactions.Count == 0
                    ? "تراکنش بانکیِ در انتظار یا نامشخصی پیدا نشد."
                    : "تراکنش‌های pending/نامشخص دفتر بانکی نمایش داده شدند؛ ردیف ناقص یا ناسازگار فقط برای بازبینی باز می‌شود.";
            }
            catch (Exception ex)
            {
                pendingBankTransactions = new List<BankTransaction>();
                bankStatus.Text = "خواندن دفتر بانکی ناموفق بود: " + ex.Message;
            }
            string followupInvoiceUid = "";
            string followupBankTransactionId = "";
            bool openSettlementAfter = false;
            bool openBankLedgerAfter = false;
            Func<BankTransaction, bool> canSelectBankTransaction = transaction =>
            {
                if (transaction == null || invoice == null || invoice.Status != "پیش‌نویس" || invoice.Options?.KindUnconfirmed == true ||
                    !string.Equals(invoice.Options?.Kind, "purchase", StringComparison.Ordinal)) return false;
                Customer selectedAccount = CustomerCombo.SelectedItem as Customer;
                if (selectedAccount == null || string.IsNullOrWhiteSpace(invoice.CustomerCode) ||
                    !string.Equals(selectedAccount.Code, invoice.CustomerCode, StringComparison.Ordinal) ||
                    !string.Equals(transaction.CustomerCode, invoice.CustomerCode, StringComparison.Ordinal) ||
                    !string.Equals(transaction.Currency, invoice.Options.Currency, StringComparison.Ordinal) ||
                    !transaction.CanAllocate || transaction.AvailableAmount <= 0m) return false;
                try { return transaction.Direction == BankTransactionLedgerService.DirectionForKind(invoice.Options.Kind); }
                catch { return false; }
            };
            Action updateBankAction = () =>
            {
                var selected = bankGrid.SelectedItem as BankTransaction;
                if (selected == null)
                {
                    bankAction.Content = "بازکردن ردیف در دفتر بانکی";
                    bankAction.IsEnabled = false;
                    return;
                }
                bool eligible = canSelectBankTransaction(selected);
                bankAction.Content = eligible ? "رفتن به تخصیص این تراکنش" : "بازکردن دفتر برای بازبینی";
                bankAction.IsEnabled = !string.IsNullOrWhiteSpace(selected.TransactionId);
                bankStatus.Text = selected.ConfirmationLabel + " · " + selected.CompletionLabel + " · کد حساب: " + selected.CustomerCode +
                    " · واحد: " + selected.Currency + " · آزاد: " + selected.AvailableAmountLabel +
                    (eligible ? " · برای تخصیص، مبلغ را در پنل اصلی تأیید کنید." : " · هنوز برای این فاکتور قابل تخصیص نیست.");
            };
            bankGrid.SelectionChanged += (s, args) => updateBankAction();
            bankRefresh.Click += (s, args) =>
            {
                try
                {
                    pendingBankTransactions = BankTransactionLedgerService.LoadAll()
                        .Where(transaction => !string.Equals(transaction.ConfirmationState, "confirmed", StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    bankGrid.ItemsSource = pendingBankTransactions;
                    bankStatus.Text = pendingBankTransactions.Count == 0 ? "تراکنش بانکیِ در انتظار یا نامشخصی پیدا نشد." : "فهرست دفتر بانکی بازخوانی شد؛ ردیف‌های pending و نامشخص مستقل باقی می‌مانند.";
                    updateBankAction();
                }
                catch (Exception ex) { bankStatus.Text = "بازخوانی دفتر بانکی ناموفق بود: " + ex.Message; }
            };
            bankAction.Click += (s, args) =>
            {
                var selected = bankGrid.SelectedItem as BankTransaction;
                if (selected == null) return;
                if (canSelectBankTransaction(selected)) followupBankTransactionId = selected.TransactionId;
                else openBankLedgerAfter = true;
                finishPicker?.Invoke();
            };
            Action updatePaymentAction = () =>
            {
                var selected = paymentGrid.SelectedItem as PendingPaymentCandidate;
                if (selected == null)
                {
                    paymentAction.IsEnabled = false;
                    paymentAction.Content = "انتقال / بازکردن سند مبدأ";
                    return;
                }
                paymentStatus.Text = selected.ReviewLabel + " · منبع: " + selected.SourceInvoiceNumber +
                    " · طرف حساب: " + selected.SourceCustomerName + " · واحد: " + selected.SourceCurrency;
                if (selected.IsCurrentInvoice)
                {
                    paymentAction.Content = "رفتن به پرداخت در همین فاکتور";
                    paymentAction.IsEnabled = string.IsNullOrWhiteSpace(selected.SourcePaymentKey) ||
                        invoice.Payments.Any(payment => payment.EvidenceKey == selected.SourcePaymentKey);
                }
                else if (selected.CanTransfer)
                {
                    paymentAction.Content = "انتقال به پیش‌نویس جاری…";
                    paymentAction.IsEnabled = invoice.Status == "پیش‌نویس" &&
                        UserSecurityService.HasPermission(AppPermission.EditInvoices) &&
                        UserSecurityService.HasPermission(AppPermission.ManagePayments);
                }
                else
                {
                    paymentAction.Content = "بازکردن فاکتور مبدأ";
                    paymentAction.IsEnabled = !string.IsNullOrWhiteSpace(selected.SourceInvoiceUid);
                }
            };
            paymentGrid.SelectionChanged += (s, args) => updatePaymentAction();
            paymentRefresh.Click += (s, args) =>
            {
                try
                {
                    pendingPayments = PendingPaymentTransferService.LoadCandidates(invoice);
                    paymentGrid.ItemsSource = pendingPayments;
                    paymentStatus.Text = pendingPayments.Count == 0 ? "پرداخت تأییدنشده یا نیازمند تطبیق پیدا نشد." : "فهرست پرداخت‌ها بازخوانی شد؛ هر ردیف مبدأ و وضعیت خود را حفظ می‌کند.";
                    updatePaymentAction();
                }
                catch (Exception ex) { paymentStatus.Text = "بازخوانی پرداخت‌ها ناموفق بود: " + ex.Message; }
            };
            paymentAction.Click += (s, args) =>
            {
                var selected = paymentGrid.SelectedItem as PendingPaymentCandidate;
                if (selected == null) return;
                if (selected.IsCurrentInvoice)
                {
                    var existing = string.IsNullOrWhiteSpace(selected.SourcePaymentKey) ? null :
                        invoice.Payments.FirstOrDefault(payment => payment.EvidenceKey == selected.SourcePaymentKey);
                    if (existing == null && !string.IsNullOrWhiteSpace(selected.SourcePaymentKey))
                    { paymentStatus.Text = "ردیف دیگر در این فاکتور موجود نیست؛ فهرست را بازخوانی کنید."; return; }
                    PaymentsExpander.IsExpanded = true;
                    if (existing != null)
                    {
                        PaymentsGrid.SelectedItem = existing;
                        PaymentsGrid.ScrollIntoView(existing);
                    }
                    else PaymentsGrid.Focus();
                    finishPicker?.Invoke();
                    return;
                }
                if (selected.CanTransfer)
                {
                    if (!CanEditInvoice() || !UserSecurityService.HasPermission(AppPermission.ManagePayments))
                    {
                        paymentStatus.Text = "برای انتقال پرداختِ در انتظار، مجوز مدیریت پرداخت‌ها لازم است.";
                        return;
                    }
                    if (!CommitGrid(PaymentsGrid)) return;
                    string confirmation = "پرداختِ در انتظار «" + selected.MethodLabel + " · " + selected.AmountLabel + " " + selected.SourceCurrency +
                        "» از پیش‌نویس «" + selected.SourceInvoiceNumber + "» به «" + invoice.InvoiceNumber +
                        "» منتقل می‌شود. ردیف از سند مبدأ برداشته و در مقصد همچنان در انتظار می‌ماند؛ سابقهٔ هر دو سند و نسخهٔ پشتیبان ثبت می‌شود. ادامه می‌دهید؟";
                    if (UiNotice.Show(confirmation, "انتقال پرداخت در انتظار", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    try
                    {
                        PendingPaymentTransferResult result = PendingPaymentTransferService.Transfer(invoice, selected);
                        invoice.Payments.Add(result.Payment);
                        RefreshTotals();
                        PaymentsExpander.IsExpanded = true;
                        PaymentsGrid.SelectedItem = result.Payment;
                        PaymentsGrid.ScrollIntoView(result.Payment);
                        ArchiveStatus.Text = "پرداختِ در انتظار از «" + result.SourceInvoiceNumber + "» منتقل شد؛ تا تأیید در پرداخت‌های فاکتور باقی می‌ماند. پشتیبان: " + System.IO.Path.GetFileName(result.BackupPath);
                        finishPicker?.Invoke();
                    }
                    catch (Exception ex) { paymentStatus.Text = "انتقال انجام نشد؛ هیچ نسخهٔ تکراری ساخته نشد: " + ex.Message; }
                    return;
                }
                followupInvoiceUid = selected.SourceInvoiceUid;
                openSettlementAfter = selected.SourceStatus != "پیش‌نویس";
                finishPicker?.Invoke();
            };

            if (pendingPayments.Count == 0 && paymentStatus.Text.StartsWith("پرداخت‌های تأییدنشده", StringComparison.Ordinal))
                paymentStatus.Text = "پرداخت تأییدنشده یا نیازمند تطبیق پیدا نشد.";
            tabs.SelectedIndex = 0;
            paymentSourceTabs.SelectedIndex = 0;
            finishPicker = () =>
            {
                InlineClose_Click(this, new RoutedEventArgs());
                if (!string.IsNullOrWhiteSpace(followupBankTransactionId))
                {
                    BankTransactionsExpander.IsExpanded = true;
                    LoadInvoiceBankTransactions();
                    var eligible = BankTransactionsGrid.ItemsSource as IEnumerable<BankTransaction>;
                    BankTransaction selected = eligible?.FirstOrDefault(transaction =>
                        string.Equals(transaction.TransactionId, followupBankTransactionId, StringComparison.Ordinal));
                    if (selected != null)
                    {
                        BankTransactionsGrid.SelectedItem = selected;
                        BankTransactionsGrid.ScrollIntoView(selected);
                        BankAllocationAmountBox.Text = PersianText.Digits(selected.AvailableAmount.ToString("0.############################", CultureInfo.InvariantCulture));
                    }
                    else BankTransactionsStatus.Text = "تراکنش پس از بازخوانی دیگر با فاکتور جاری سازگار نیست؛ هیچ تخصیصی انجام نشد.";
                }
                if (openBankLedgerAfter)
                    ShowInline(BankLedgerManager(), "دفتر تراکنش‌های بانکی · بازبینی وضعیت نامشخص");
                if (!string.IsNullOrWhiteSpace(followupInvoiceUid) && OpenStoredInvoice(followupInvoiceUid))
                {
                    PaymentsExpander.IsExpanded = true;
                    if (openSettlementAfter && invoice.Status != "پیش‌نویس") Settlement_Click(this, new RoutedEventArgs());
                    else PaymentsGrid.Focus();
                }
            };
            ShowInline(root, "انتخاب از دفتر باسکول و پرداخت‌های در انتظار");
        }

        private static void AddInvoicePickerColumn(DataGrid grid, string title, string property, double width)
        {
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = title,
                Binding = new System.Windows.Data.Binding(property),
                IsReadOnly = true,
                Width = new DataGridLength(width),
                MinWidth = Math.Max(65, width * 0.55)
            });
        }

        private static void AddInvoicePickerPlateColumn(DataGrid grid, string title)
        {
            var template = new DataTemplate();
            var plate = new FrameworkElementFactory(typeof(IranianPlateControl));
            plate.SetValue(IranianPlateControl.IsReadOnlyProperty, true);
            plate.SetBinding(IranianPlateControl.PlateProperty,
                new System.Windows.Data.Binding(nameof(WeighbridgeLedgerRecord.VehiclePlate)) { Mode = BindingMode.OneWay });
            template.VisualTree = plate;
            grid.Columns.Add(new DataGridTemplateColumn
            {
                Header = title, CellTemplate = template, IsReadOnly = true,
                Width = new DataGridLength(194), MinWidth = 186
            });
        }

        private void InvoiceWeighbridgeAdd_Click(object sender, RoutedEventArgs e)
        {
            TryAddInvoiceWeighbridgeRecord(InvoiceWeighbridgeRowsCombo.SelectedItem as WeighbridgeLedgerRecord);
        }

        private bool CanAttachInvoiceWeighbridgeRecord(WeighbridgeLedgerRecord record)
        {
            if (invoice == null || invoice.Status != "پیش‌نویس" || invoice.Options == null || invoice.Options.KindUnconfirmed || record == null)
                return false;
            string expectedOperation = invoice.Options.Kind == "purchase" ? "خرید" :
                invoice.Options.Kind == "sale" ? "فروش" : "";
            Customer account = CustomerCombo.SelectedItem as Customer;
            return !string.IsNullOrWhiteSpace(expectedOperation) && account != null &&
                !string.IsNullOrWhiteSpace(account.Code) &&
                string.Equals(account.Code, invoice.CustomerCode, StringComparison.Ordinal) &&
                string.Equals(account.Code, record.AccountCode, StringComparison.Ordinal) &&
                string.Equals(record.OperationDisplay, expectedOperation, StringComparison.Ordinal) &&
                (string.IsNullOrWhiteSpace(record.InvoiceUid) || string.Equals(record.InvoiceUid, invoice.Uid, StringComparison.Ordinal)) &&
                !string.IsNullOrWhiteSpace(record.PayloadHash) &&
                !invoice.Lines.Any(line => string.Equals(line.WeighbridgeRecordId, record.RecordId, StringComparison.Ordinal));
        }

        private bool TryAddInvoiceWeighbridgeRecord(WeighbridgeLedgerRecord record)
        {
            if (!CanEditInvoice()) return false;
            if (!UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger))
            {
                UiNotice.Show("مجوز ویرایش دفتر باسکول برای پیوند ردیف لازم است.", "دسترسی محدود");
                return false;
            }
            if (record == null)
            {
                ArchiveStatus.Text = "ابتدا یک ردیف باسکول را انتخاب کنید.";
                return false;
            }
            if (invoice.Lines.Any(line => string.Equals(line.WeighbridgeRecordId, record.RecordId, StringComparison.Ordinal)))
            {
                ArchiveStatus.Text = "این ردیف باسکول از قبل به یکی از اقلام همین فاکتور پیوند خورده است.";
                return false;
            }
            if (!CanAttachInvoiceWeighbridgeRecord(record))
            {
                ArchiveStatus.Text = "برای پیوند، فاکتور باید پیش‌نویس باشد و طرف حساب و نوع عملیات ردیف باسکول با آن سازگار باشند.";
                return false;
            }
            if (!CommitGrid(LinesGrid)) return false;

            try
            {
                InvoiceLine line = AttachWeighbridgeRecord(record);
                LinesGrid.Items.Refresh();
                LinesGrid.SelectedItem = line;
                LinesGrid.ScrollIntoView(line);
                RefreshTotals();
                LoadInvoiceWeighbridgeRows();
                ArchiveStatus.Text = "ردیف باسکول به قلم فاکتور پیوند خورد؛ برای ثبت پایدار، پیش‌نویس را ذخیره کنید.";
                return true;
            }
            catch (Exception ex)
            {
                UiNotice.Show(ex.Message, "پیوند باسکول");
                return false;
            }
        }

        private InvoiceLine AttachWeighbridgeRecord(WeighbridgeLedgerRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            if (invoice?.Options == null || invoice.Options.KindUnconfirmed ||
                (invoice.Options.Kind != "purchase" && invoice.Options.Kind != "sale"))
                throw new InvalidOperationException("نوع خرید/فروش فاکتور را پیش از پیوند باسکول تأیید کنید.");
            if (string.IsNullOrWhiteSpace(invoice.CustomerCode) ||
                !string.Equals(invoice.CustomerCode, record.AccountCode, StringComparison.Ordinal))
                throw new InvalidOperationException("ردیف باسکول به طرف حساب انتخاب‌شده تعلق ندارد.");
            string expectedOperation = invoice.Options.Kind == "purchase" ? "خرید" : "فروش";
            if (!string.Equals(record.OperationDisplay, expectedOperation, StringComparison.Ordinal))
                throw new InvalidOperationException("نوع عملیات باسکول با نوع فاکتور یکسان نیست.");
            if (!string.IsNullOrWhiteSpace(record.InvoiceUid) && !string.Equals(record.InvoiceUid, invoice.Uid, StringComparison.Ordinal))
                throw new InvalidOperationException("این ردیف قبلاً به فاکتور دیگری پیوند خورده است.");
            if (string.IsNullOrWhiteSpace(record.PayloadHash))
                throw new InvalidOperationException("مهر یکپارچگی ردیف باسکول در دسترس نیست؛ فهرست را بازخوانی کنید.");
            if (invoice.Lines.Any(item => string.Equals(item.WeighbridgeRecordId, record.RecordId, StringComparison.Ordinal)))
                throw new InvalidOperationException("این ردیف باسکول از قبل به یکی از اقلام همین فاکتور پیوند خورده است.");

            InvoiceLine selectedLine = LinesGrid?.SelectedItem as InvoiceLine;
            InvoiceLine line = selectedLine != null && invoice.Lines.Contains(selectedLine) &&
                string.IsNullOrWhiteSpace(selectedLine.WeighbridgeRecordId)
                ? selectedLine
                : invoice.Lines.FirstOrDefault(item => string.IsNullOrWhiteSpace(item.WeighbridgeRecordId) &&
                    string.Equals((item.ProductName ?? "").Trim(), (record.ProductDisplay ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
            if (line == null)
                line = invoice.Lines.FirstOrDefault(item => string.IsNullOrWhiteSpace(item.WeighbridgeRecordId) &&
                    string.IsNullOrWhiteSpace(item.ProductName));
            if (line == null)
            {
                line = new InvoiceLine();
                invoice.Lines.Add(line);
            }

            int? previousCargoId = line.CargoId;
            line.WeighbridgeRecordId = record.RecordId;
            line.WeighbridgePayloadHashSnapshot = record.PayloadHash;
            line.WeighbridgeInvoiceUidSnapshot = record.InvoiceUid ?? "";
            line.WeighbridgeEventDateFA = record.EventDateFA ?? "";
            WeighbridgeInvoiceProductResolver.ApplyToLine(line, record, Catalog.Products(), Catalog.Baskets(),
                invoice.RoundingUnit, invoice.RoundingDirection, invoice.Options.CalculateDecimals);
            if (previousCargoId.HasValue && previousCargoId != line.CargoId) line.GradeSnapshot = "";
            return line;
        }

        private void InvoiceWeighbridgeUnlink_Click(object sender, RoutedEventArgs e)
        {
            if (!CanEditInvoice()) return;
            if (invoice.Status != "پیش‌نویس" || !UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger))
            {
                UiNotice.Show("لغو پیوند فقط در پیش‌نویس و با مجوز ویرایش دفتر باسکول مجاز است.", "دسترسی محدود");
                return;
            }
            InvoiceLine selectedLine = LinesGrid?.SelectedItem as InvoiceLine;
            WeighbridgeLedgerRecord selectedRecord = InvoiceWeighbridgeRowsCombo.SelectedItem as WeighbridgeLedgerRecord;
            InvoiceLine linked = selectedLine != null && !string.IsNullOrWhiteSpace(selectedLine.WeighbridgeRecordId)
                ? selectedLine
                : selectedRecord == null ? null : invoice.Lines.FirstOrDefault(line =>
                    string.Equals(line.WeighbridgeRecordId, selectedRecord.RecordId, StringComparison.Ordinal));
            if (linked == null)
            {
                List<InvoiceLine> linkedLines = invoice.Lines.Where(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId)).ToList();
                if (linkedLines.Count == 1) linked = linkedLines[0];
                else if (linkedLines.Count > 1)
                {
                    ArchiveStatus.Text = "برای لغو پیوند، قلم فاکتور یا ردیف باسکول موردنظر را انتخاب کنید.";
                    return;
                }
            }
            if (linked == null) return;
            if (UiNotice.Show("تغییرات ردیف پیوندخورده ابتدا ذخیره، سپس پیوند آن از همین فاکتور برداشته می‌شود. ادامه می‌دهید?",
                    "لغو پیوند باسکول", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;

            string uid = invoice.Uid;
            try
            {
                if (!CommitGrid(LinesGrid) || !ValidateInvoice()) return;
                invoice.Status = "پیش‌نویس";
                // Save the current line first so the source row receives its final values; the next save performs the distinct detach.
                Database.SaveInvoice(invoice);
                linked.WeighbridgeRecordId = "";
                linked.WeighbridgePayloadHashSnapshot = null;
                linked.WeighbridgeInvoiceUidSnapshot = null;
                Database.SaveInvoiceAfterWeighbridgeUnlink(invoice);
                LinesGrid.Items.Refresh();
                LoadInvoiceWeighbridgeRows();
                RefreshTotals();
                MarkInvoiceDraftBaseline(true);
                ArchiveStatus.Text = "ویرایش‌های باسکول ذخیره و پیوند از فاکتور برداشته شد؛ ردیف آزاد دوباره قابل انتخاب است.";
            }
            catch (Exception ex)
            {
                Invoice restored = Database.LoadInvoiceByUid(uid);
                if (restored != null) LoadDraft(restored);
                UiNotice.Show("لغو پیوند انجام نشد: " + ex.Message, "ردیف باسکول");
            }
        }

        private void InvoiceWeighbridgeQuickAdd_Click(object sender, RoutedEventArgs e)
        {
            if (!CanEditInvoice()) return;
            if (invoice.Status != "پیش‌نویس" || !UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger))
            {
                UiNotice.Show("ثبت سریع باسکول فقط در پیش‌نویس و با مجوز ویرایش دفتر باسکول مجاز است.", "دسترسی محدود");
                return;
            }
            if (invoice.Options == null || invoice.Options.KindUnconfirmed ||
                (invoice.Options.Kind != "purchase" && invoice.Options.Kind != "sale"))
            {
                UiNotice.Show("نوع خرید/فروش فاکتور را پیش از ثبت باسکول تأیید کنید.", "تأیید نوع فاکتور");
                return;
            }
            Customer account = CustomerCombo.SelectedItem as Customer;
            if (account == null || string.IsNullOrWhiteSpace(account.Code) ||
                !string.Equals(account.Code, invoice.CustomerCode, StringComparison.Ordinal))
            {
                UiNotice.Show("برای ثبت سریع باسکول، طرف حساب ثبت‌شدهٔ همین فاکتور را انتخاب کنید.", "طرف حساب لازم است");
                CustomerCombo.Focus();
                return;
            }

            WeighbridgeLedgerEntry entry = WeighbridgeInvoiceLinkService.CreateQuickEntry(
                account.Code, account.Name, invoice.Options.Kind, DateTime.Now,
                invoice.Options.VehiclePlate, invoice.Options.DestinationCity);
            PromptQuickWeighbridgeEntry(entry, completed =>
            {
                if (completed != null) SaveQuickWeighbridgeEntry(completed, account);
            });
        }

        private void SaveQuickWeighbridgeEntry(WeighbridgeLedgerEntry entry, Customer account)
        {
            if (invoice == null || invoice.Status != "پیش‌نویس" || !CanEditInvoice() ||
                !UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger)) return;
            if (!CommitGrid(LinesGrid)) return;
            InvoiceLine attachedLine = null;
            bool invoiceSaved = false;
            try
            {
                string backup = WeighbridgeLedgerService.SaveManual(entry, out string recordId);
                WeighbridgeLedgerRecord record = WeighbridgeLedgerService.LoadRows().FirstOrDefault(row =>
                    string.Equals(row.RecordId, recordId, StringComparison.Ordinal));
                if (record == null) throw new InvalidOperationException("ردیف باسکول با شناسهٔ بازگشتی ثبت شد اما برای پیوند دوباره خوانده نشد؛ آن را از فهرست دفتر انتخاب کنید.");

                attachedLine = AttachWeighbridgeRecord(record);
                if (!ValidateInvoice())
                {
                    attachedLine.WeighbridgeRecordId = "";
                    attachedLine.WeighbridgePayloadHashSnapshot = null;
                    attachedLine.WeighbridgeInvoiceUidSnapshot = null;
                    LoadInvoiceWeighbridgeRows();
                    return;
                }
                invoice.Status = "پیش‌نویس";
                Database.SaveInvoice(invoice);
                invoiceSaved = true;
                StatusText.Text = invoice.Status;
                LinesGrid.Items.Refresh();
                LinesGrid.SelectedItem = attachedLine;
                LinesGrid.ScrollIntoView(attachedLine);
                LoadInvoiceWeighbridgeRows();
                RefreshTotals();
                MarkInvoiceDraftBaseline(true);
                ArchiveStatus.Text = "ردیف باسکول با حساب «" + account.Name + "» ثبت و به پیش‌نویس پیوند خورد. پشتیبان: " + backup;
            }
            catch (Exception ex)
            {
                if (!invoiceSaved && attachedLine != null)
                {
                    attachedLine.WeighbridgeRecordId = "";
                    attachedLine.WeighbridgePayloadHashSnapshot = null;
                    attachedLine.WeighbridgeInvoiceUidSnapshot = null;
                }
                LoadInvoiceWeighbridgeRows();
                UiNotice.Show("ثبت سریع یا پیوند ردیف باسکول انجام نشد: " + ex.Message +
                    "\nاگر ردیف دفتر ثبت شده باشد، بدون تغییر مالی در فهرست باسکول همان طرف حساب باقی می‌ماند.", "ثبت سریع باسکول");
            }
        }

        private void PromptQuickWeighbridgeEntry(WeighbridgeLedgerEntry defaults, Action<WeighbridgeLedgerEntry> completed)
        {
            var body = new StackPanel { Margin = new Thickness(14) };
            body.Children.Add(Label("طرف حساب، تاریخ و ساعت آماده‌اند. ثبت پلاک و مشخصات راننده برای هر ردیف باسکول اختیاری است؛ با واردکردن پلاک، آخرین رانندهٔ شناخته‌شده پیشنهاد می‌شود. این ثبت به‌تنهایی سند مالی یا پرداخت نمی‌سازد."));

            TextBox date = Edit(defaults.EventDateFA);
            TextBox time = Edit(defaults.EventTime);
            TextBox operation = Edit(defaults.OperationDisplay);
            TextBox account = Edit(defaults.AccountDisplay);
            date.IsReadOnly = time.IsReadOnly = operation.IsReadOnly = account.IsReadOnly = true;
            body.Children.Add(Label("تاریخ شمسی / ساعت جاری"));
            body.Children.Add(date);
            body.Children.Add(time);
            body.Children.Add(Label("نوع عملیات / طرف حساب خودکار"));
            body.Children.Add(operation);
            body.Children.Add(account);

            TextBox product = Edit("");
            TextBox basketCount = Edit("0");
            NumericSpinner.Configure(basketCount, 1m, 0m);
            TextBox grossWeight = Edit("");
            NumericSpinner.Configure(grossWeight, 0.1m, 0m);
            var vehiclePlate = new IranianPlateControl { Plate = defaults.VehiclePlate ?? "", MinWidth = 279, Margin = new Thickness(2) };
            TextBox driverName = Edit(defaults.DriverName ?? "", 34);
            driverName.MaxLength = 200;
            TextBox driverPhone = Edit(defaults.DriverPhone ?? "", 34);
            driverPhone.MaxLength = 20;
            driverPhone.FlowDirection = FlowDirection.LeftToRight;
            driverPhone.TextAlignment = TextAlignment.Left;
            string autoFilledDriverPlate = "";
            string autoFilledDriverName = "";
            string autoFilledDriverPhone = "";
            bool applyingDriverLookup = false;
            bool driverWasEdited = false;
            if (!string.IsNullOrWhiteSpace(defaults.DriverName) || !string.IsNullOrWhiteSpace(defaults.DriverPhone))
            {
                autoFilledDriverPlate = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(defaults.VehiclePlate);
                autoFilledDriverName = defaults.DriverName ?? "";
                autoFilledDriverPhone = defaults.DriverPhone ?? "";
            }
            Action lookupDriverForPlate = () =>
            {
                string normalized;
                try { normalized = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(vehiclePlate.Plate); }
                catch (FormatException) { return; }
                if (string.Equals(normalized, autoFilledDriverPlate, StringComparison.Ordinal)) return;
                if (autoFilledDriverPlate.Length > 0 && !driverWasEdited &&
                    string.Equals(driverName.Text, autoFilledDriverName, StringComparison.Ordinal) &&
                    string.Equals(driverPhone.Text, autoFilledDriverPhone, StringComparison.Ordinal))
                {
                    applyingDriverLookup = true;
                    driverName.Text = "";
                    driverPhone.Text = "";
                    applyingDriverLookup = false;
                    autoFilledDriverPlate = "";
                    autoFilledDriverName = "";
                    autoFilledDriverPhone = "";
                }
                if (normalized.Length == 0 || driverWasEdited ||
                    !string.IsNullOrWhiteSpace(driverName.Text) || !string.IsNullOrWhiteSpace(driverPhone.Text)) return;
                VehicleDriverRecord savedDriver = VehicleDriverService.Find(normalized);
                if (savedDriver == null) return;
                applyingDriverLookup = true;
                driverName.Text = savedDriver.DriverName ?? "";
                driverPhone.Text = savedDriver.DriverPhone ?? "";
                applyingDriverLookup = false;
                autoFilledDriverPlate = normalized;
                autoFilledDriverName = driverName.Text;
                autoFilledDriverPhone = driverPhone.Text;
            };
            vehiclePlate.PlateChanged += (sender, args) => lookupDriverForPlate();
            driverName.TextChanged += (sender, args) => { if (!applyingDriverLookup) driverWasEdited = true; };
            driverPhone.TextChanged += (sender, args) => { if (!applyingDriverLookup) driverWasEdited = true; };
            TextBox destinationCity = Edit(defaults.DestinationCity ?? "", 34);
            destinationCity.MaxLength = 100;
            TextBox group = Edit("");
            TextBox subgroup = Edit("");
            TextBox transportCost = Edit("");
            NumericSpinner.Configure(transportCost, 1m, 0m);
            TextBox description = Edit("", 65);
            body.Children.Add(Label("محصول *")); body.Children.Add(product);
            body.Children.Add(Label("تعداد سبد")); body.Children.Add(basketCount);
            body.Children.Add(Label("وزن باسکول · کیلوگرم *")); body.Children.Add(grossWeight);
            body.Children.Add(Label("پلاک ایرانی (اختیاری) · چهار بخش گرافیکی")); body.Children.Add(vehiclePlate);
            body.Children.Add(Label("نام راننده (اختیاری)")); body.Children.Add(driverName);
            body.Children.Add(Label("موبایل راننده (اختیاری)")); body.Children.Add(driverPhone);
            body.Children.Add(Label("شهر مقصد (پیش‌فرض از فاکتور)")); body.Children.Add(destinationCity);
            body.Children.Add(Label("گروه / زیرگروه محصول (اختیاری)")); body.Children.Add(group); body.Children.Add(subgroup);
            body.Children.Add(Label("هزینه حمل · فقط در باسکول، ریال (اختیاری)")); body.Children.Add(transportCost);
            body.Children.Add(Label("شرح (اختیاری)")); body.Children.Add(description);
            var error = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 8, 4, 4) };
            body.Children.Add(error);

            var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
            var save = new Button { Content = "ثبت و پیوند", MinWidth = 115, IsDefault = true, Margin = new Thickness(3) };
            var cancel = new Button { Content = "بازگشت", MinWidth = 90, Margin = new Thickness(3) };
            buttons.Children.Add(save);
            buttons.Children.Add(cancel);
            body.Children.Add(buttons);
            var root = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

            save.Click += (sender, args) =>
            {
                decimal count;
                decimal gross;
                decimal transportAmount;
                if (string.IsNullOrWhiteSpace(product.Text)) { error.Text = "نام محصول را وارد کنید."; product.Focus(); return; }
                if (!LocalizedNumberParser.TryParseDecimal(basketCount.Text, out count) || count < 0m || count != decimal.Truncate(count))
                { error.Text = "تعداد سبد باید عدد صحیح صفر یا مثبت باشد."; basketCount.Focus(); return; }
                if (!LocalizedNumberParser.TryParseDecimal(grossWeight.Text, out gross) || gross <= 0m)
                { error.Text = "وزن باسکول باید عددی بیشتر از صفر باشد."; grossWeight.Focus(); return; }
                string normalizedPlate;
                try { normalizedPlate = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(vehiclePlate.Plate); }
                catch (Exception ex) { error.Text = ex.Message; vehiclePlate.Focus(); return; }
                if (string.IsNullOrWhiteSpace(transportCost.Text)) transportAmount = 0m;
                else if (!LocalizedNumberParser.TryParseDecimal(transportCost.Text, out transportAmount) || transportAmount < 0m)
                { error.Text = "هزینهٔ حمل باید صفر یا عدد مثبت باشد."; transportCost.Focus(); return; }

                var result = new WeighbridgeLedgerEntry
                {
                    EventDateFA = defaults.EventDateFA,
                    EventTime = defaults.EventTime,
                    OperationDisplay = defaults.OperationDisplay,
                    AccountCode = defaults.AccountCode,
                    AccountDisplay = defaults.AccountDisplay,
                    ProductDisplay = product.Text.Trim(),
                    BasketCount = count.ToString("0.############################", CultureInfo.InvariantCulture),
                    GrossWeight = gross.ToString("0.############################", CultureInfo.InvariantCulture),
                    VehiclePlate = normalizedPlate,
                    DriverName = driverName.Text.Trim(),
                    DriverPhone = driverPhone.Text.Trim(),
                    DestinationCity = destinationCity.Text.Trim(),
                    ProductGroupDisplay = group.Text.Trim(),
                    ProductSubgroupDisplay = subgroup.Text.Trim(),
                    TransportCost = string.IsNullOrWhiteSpace(transportCost.Text) ? "" : transportAmount.ToString("0.############################", CultureInfo.InvariantCulture),
                    Description = description.Text.Trim()
                };
                completed?.Invoke(result);
                CloseInlineSubpage();
            };
            cancel.Click += (sender, args) => CloseInlineSubpage();
            root.Loaded += (sender, args) => product.Focus();
            ShowInlineSubpage(root, "ثبت سریع ردیف باسکول");
        }

        private void RunInvoicePickerBankNavigationSmoke(string allocatableTransactionId, string unknownTransactionId)
        {
            Action<string, bool> openPickerAndChooseBankRow = (transactionId, expectLedgerReview) =>
            {
                Exception failure = null;
                bool pickerReturned = false;
                try
                {
                    OpenInvoiceDataPicker_Click(OpenInvoiceDataPickerButton, new RoutedEventArgs(Button.ClickEvent));
                    Pump();
                    if (InlinePanel.Visibility != Visibility.Visible || InlineTitle.Text != "انتخاب از دفتر باسکول و پرداخت‌های در انتظار")
                        throw new InvalidOperationException("Invoice source picker did not open in the main workspace.");
                    DependencyObject picker = InlineContent.Content as DependencyObject;
                    if (picker == null) throw new InvalidOperationException("Invoice source picker content was empty.");
                    var sourceTabs = FindChild<TabControl>(picker);
                    if (sourceTabs == null || sourceTabs.Items.Count != 2)
                        throw new InvalidOperationException("Invoice picker did not show the weighbridge and payment sources separately.");
                    var weighbridgePanel = ((TabItem)sourceTabs.Items[0]).Content as DockPanel;
                    var weighbridgeGrid = FindChild<DataGrid>(weighbridgePanel);
                    if (weighbridgeGrid == null || weighbridgeGrid.Items.Count == 0)
                        throw new InvalidOperationException("Invoice picker did not show its linked/available weighbridge rows.");

                    sourceTabs.SelectedIndex = 1;
                    var paymentSourceTabs = ((TabItem)sourceTabs.Items[1]).Content as TabControl;
                    if (paymentSourceTabs == null || paymentSourceTabs.Items.Count != 2)
                        throw new InvalidOperationException("Invoice picker did not separate invoice payments from the bank ledger.");
                    paymentSourceTabs.SelectedIndex = 0;
                    Pump();
                    var paymentPanel = ((TabItem)paymentSourceTabs.Items[0]).Content as DockPanel;
                    var paymentGrid = FindChild<DataGrid>(paymentPanel);
                    var paymentCandidates = paymentGrid?.ItemsSource as IEnumerable<PendingPaymentCandidate>;
                    var currentPayments = paymentCandidates == null ? null : paymentCandidates
                        .Where(candidate => candidate.IsCurrentInvoice && candidate.SourceInvoiceUid == invoice.Uid).ToList();
                    if (currentPayments == null ||
                        !currentPayments.Any(candidate => candidate.Payment.ConfirmationState == "pending") ||
                        !currentPayments.Any(candidate => candidate.Payment.ConfirmationState == "legacy"))
                        throw new InvalidOperationException("The invoice-payment source omitted pending or legacy/unknown records from the current invoice.");

                    paymentSourceTabs.SelectedIndex = 1;
                    Pump();
                    var bankPanel = ((TabItem)paymentSourceTabs.Items[1]).Content as DockPanel;
                    var bankGrid = FindChild<DataGrid>(bankPanel);
                    var bankRows = bankGrid?.ItemsSource as IEnumerable<BankTransaction>;
                    BankTransaction selectedBankRow = bankRows?.FirstOrDefault(row => row.TransactionId == transactionId);
                    if (selectedBankRow == null)
                        throw new InvalidOperationException("The invoice picker omitted the selected pending/unknown bank-ledger row.");
                    if (expectLedgerReview ? selectedBankRow.ConfirmationState.Length != 0 || !selectedBankRow.IsIncomplete
                        : selectedBankRow.ConfirmationState != "pending" || !selectedBankRow.CanAllocate)
                        throw new InvalidOperationException("The bank row was not classified as allocatable or unknown as expected.");
                    bankGrid.SelectedItem = selectedBankRow;
                    Pump();
                    var bankActions = bankPanel.Children.OfType<WrapPanel>().FirstOrDefault();
                    string expectedAction = expectLedgerReview ? "بازکردن دفتر برای بازبینی" : "رفتن به تخصیص این تراکنش";
                    Button action = bankActions?.Children.OfType<Button>()
                        .FirstOrDefault(button => Convert.ToString(button.Content) == expectedAction);
                    if (action == null || !action.IsEnabled)
                        throw new InvalidOperationException("The selected bank row did not offer the expected allocation/ledger navigation action.");
                    action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Pump();
                    pickerReturned = expectLedgerReview
                        ? InlinePanel.Visibility == Visibility.Visible && InlineTitle.Text != "انتخاب از دفتر باسکول و پرداخت‌های در انتظار"
                        : InlinePanel.Visibility != Visibility.Visible;
                }
                catch (Exception ex)
                {
                    failure = ex;
                    try { if (InlinePanel.Visibility == Visibility.Visible) InlineClose_Click(this, new RoutedEventArgs()); }
                    catch { }
                }
                if (failure != null) throw new InvalidOperationException("Invoice source picker smoke failed.", failure);
                if (!pickerReturned) throw new InvalidOperationException("Invoice source picker did not return to the main workspace after selection.");

                if (!expectLedgerReview)
                {
                    var selectedTransaction = BankTransactionsGrid.SelectedItem as BankTransaction;
                    if (BankTransactionsExpander.IsExpanded != true || selectedTransaction == null || selectedTransaction.TransactionId != transactionId ||
                        Read(BankAllocationAmountBox) != 123.45m)
                        throw new InvalidOperationException("A compatible bank transaction did not navigate to its invoice allocation panel and free amount.");
                    if (BankTransactionLedgerService.LoadAllocations(invoice.Uid).Any(allocation => allocation.TransactionId == transactionId && allocation.IsLinked))
                        throw new InvalidOperationException("Opening a compatible transaction automatically allocated it without user confirmation.");
                }
                else
                {
                    if (InlinePanel.Visibility != Visibility.Visible || !InlineTitle.Text.Contains("دفتر تراکنش‌های بانکی"))
                        throw new InvalidOperationException("An unknown bank transaction did not navigate to the embedded bank ledger.");
                    var ledgerGrid = FindChild<DataGrid>(InlineContent.Content as DependencyObject);
                    var ledgerRows = ledgerGrid?.ItemsSource as IEnumerable<BankTransaction>;
                    BankTransaction ledgerRow = ledgerRows?.FirstOrDefault(row => row.TransactionId == transactionId);
                    if (ledgerGrid?.Name != "BankTransactionManagerGrid" || ledgerRow == null || !ledgerRow.IsIncomplete)
                        throw new InvalidOperationException("The unknown transaction was not available for review in the embedded bank ledger.");
                    InlineClose_Click(this, new RoutedEventArgs());
                    Pump();
                }
            };

            openPickerAndChooseBankRow(allocatableTransactionId, false);
            openPickerAndChooseBankRow(unknownTransactionId, true);
        }

        internal void RunWeighbridgeInvoiceSmoke()
        {
            ShowInvoiceEditor();
            DataGridColumn eventDateColumn = LinesGrid.Columns.SingleOrDefault(column =>
                string.Equals(Convert.ToString(column.Header, CultureInfo.InvariantCulture), "تاریخ باسکول", StringComparison.Ordinal));
            if (eventDateColumn == null || eventDateColumn.Visibility != Visibility.Visible || !eventDateColumn.IsReadOnly)
                throw new InvalidOperationException("The invoice grid did not expose the saved weighbridge event date as a read-only column.");
            DateTime now = DateTime.Now.AddMinutes(20);
            var entry = WeighbridgeInvoiceLinkService.CreateQuickEntry("WB-UI-SMOKE", "حساب آزمایشی پیوند باسکول", "purchase", now);
            Basket transportBasket = Catalog.Baskets().FirstOrDefault();
            if (transportBasket == null) throw new InvalidOperationException("The weighbridge invoice smoke needs a defined transport basket type.");
            entry.ProductDisplay = "محصول پیوند باسکول UI";
            entry.BasketTypeDisplay = transportBasket.Name;
            entry.BasketCount = "3";
            entry.GrossWeight = "100.125";
            entry.VehiclePlate = "12 ب 345 67";
            WeighbridgeLedgerService.SaveManual(entry, out string createdWeighbridgeRecordId);
            if (string.IsNullOrWhiteSpace(createdWeighbridgeRecordId) ||
                !WeighbridgeLedgerService.LoadRows().Any(row => row.RecordId == createdWeighbridgeRecordId))
                throw new InvalidOperationException("The saved weighbridge smoke row did not return a persisted RecordId.");

            Customer account = customers.FirstOrDefault(customer => customer.Code == entry.AccountCode);
            if (account == null)
            {
                account = new Customer { Id = 0, Code = entry.AccountCode, Name = entry.AccountDisplay, Phone = "" };
                customers.Add(account);
            }
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT OR IGNORE INTO Customers(Code,Name,Phone,PartyRole) VALUES(@code,@name,'','هر دو')";
                command.Parameters.AddWithValue("@code", account.Code);
                command.Parameters.AddWithValue("@name", account.Name);
                command.ExecuteNonQuery();
            }
            NewInvoice("purchase");
            CustomerCombo.SelectedItem = account;
            Pump();
            LoadInvoiceWeighbridgeRows();
            var availableRows = InvoiceWeighbridgeRowsCombo.Items.OfType<WeighbridgeLedgerRecord>().ToList();
            var available = availableRows.SingleOrDefault(row => row.RecordId == createdWeighbridgeRecordId);
            if (available == null || !QuickInvoiceWeighbridgeRowButton.IsEnabled)
            {
                Customer selectedAccount = CustomerCombo.SelectedItem as Customer;
                string selectedCode = selectedAccount == null ? "<none>" : selectedAccount.Code ?? "<null>";
                throw new InvalidOperationException("Selecting an invoice party did not load its available weighbridge row or enable the quick-entry action. " +
                    "selectedAccount=" + selectedCode + "; invoiceAccount=" + (invoice.CustomerCode ?? "<null>") +
                    "; expectedRecord=" + (createdWeighbridgeRecordId ?? "<null>") + "; loadedRows=" + availableRows.Count.ToString(CultureInfo.InvariantCulture) +
                    "; quickEntryEnabled=" + QuickInvoiceWeighbridgeRowButton.IsEnabled.ToString(CultureInfo.InvariantCulture) +
                    "; loadingCustomers=" + loadingCustomers.ToString(CultureInfo.InvariantCulture) +
                    "; status=" + (InvoiceWeighbridgeStatus.Text ?? "<null>"));
            }

            InvoiceWeighbridgeRowsCombo.SelectedItem = available;
            AddInvoiceWeighbridgeRowButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!invoice.Lines.Any(line => line.WeighbridgeRecordId == available.RecordId && line.BasketCount == 3 &&
                line.GrossWeight == 100.125m && line.BasketName == transportBasket.Name && line.TarePerBasket == transportBasket.TareKg &&
                line.WeighbridgeEventDateFA == available.EventDateFA))
                throw new InvalidOperationException("The invoice UI did not attach the selected weighbridge basket count, event-date snapshot, basket type and catalog tare.");
            PullForm();
            Database.SaveInvoice(invoice);
            Invoice saved = Database.LoadInvoiceByUid(invoice.Uid);
            if (saved == null || saved.Lines.Count != 1 || saved.Lines[0].WeighbridgeRecordId != available.RecordId ||
                saved.Lines[0].BasketCount != 3 || saved.Lines[0].WeighbridgeEventDateFA != available.EventDateFA)
                throw new InvalidOperationException("The invoice UI lost the selected weighbridge link, basket count or date snapshot during persistence.");

            LoadDraft(saved);
            invoice.Payments.Add(new Payment
            {
                Method = "چک", Amount = 50m, ConfirmationState = "pending", DueDate = DateTime.Today.AddDays(5),
                ChequeNumber = "WB-UI-PENDING", Notes = "آزمون ردیف پرداخت در انتظار"
            });
            invoice.Payments.Add(new Payment
            {
                Method = "نقدی", Amount = 0m, ConfirmationState = "legacy", Notes = "آزمون ردیف پرداخت نامشخص"
            });
            Database.SaveInvoice(invoice);
            var allocatableBankRow = new BankTransaction
            {
                CustomerCode = account.Code, TransactionDate = DateTime.Today, Direction = BankTransactionLedgerService.DirectionForKind(invoice.Options.Kind),
                Amount = 123.45m, Currency = invoice.Options.Currency, Bank = "بانک آزمون", Reference = "WB-UI-ALLOCATABLE",
                Description = "آزمون هدایت به تخصیص", ConfirmationState = "pending"
            };
            BankTransactionLedgerService.Save(allocatableBankRow);
            var unknownBankRow = new BankTransaction
            {
                CustomerCode = account.Code, TransactionDate = DateTime.Today, Direction = BankTransactionLedgerService.DirectionForKind(invoice.Options.Kind),
                Amount = 67.89m, Currency = invoice.Options.Currency, Bank = "بانک آزمون", Reference = "WB-UI-UNKNOWN",
                Description = "آزمون هدایت به دفتر بازبینی", ConfirmationState = "pending"
            };
            BankTransactionLedgerService.Save(unknownBankRow);
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "UPDATE BankTransactions SET ConfirmationState='' WHERE TransactionId=@id";
                command.Parameters.AddWithValue("@id", unknownBankRow.TransactionId);
                if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("Unknown bank-ledger fixture could not be prepared.");
            }
            RunInvoicePickerBankNavigationSmoke(allocatableBankRow.TransactionId, unknownBankRow.TransactionId);
            invoice.Lines[0].GrossWeight = 100.625m;
            invoice.Lines[0].BasketCount = 4;
            Database.SaveInvoice(invoice);
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT AccountCode,BasketCountExact,GrossWeightExact,WorkflowStatus,InvoiceUid FROM WeighbridgeRows WHERE RecordID=@id";
                command.Parameters.AddWithValue("@id", available.RecordId);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read())
                        throw new InvalidOperationException("Editing the linked invoice line removed its original weighbridge DB row.");
                    string storedAccountCode=reader.GetString(0),storedBasketCount=reader.GetString(1),storedGrossWeight=reader.GetString(2),
                        storedWorkflowStatus=reader.GetString(3),storedInvoiceUid=reader.IsDBNull(4)?"<null>":reader.GetString(4);
                    if (storedAccountCode != entry.AccountCode || storedBasketCount != "4" || storedGrossWeight != "100.625" ||
                        storedWorkflowStatus != WeighbridgeInvoiceLinkService.DraftLinkedWorkflowStatus || storedInvoiceUid != invoice.Uid)
                        throw new InvalidOperationException("Editing the linked invoice line did not preserve the draft-linked weighbridge row. Account="+
                            storedAccountCode+"; baskets="+storedBasketCount+"; gross="+storedGrossWeight+"; status="+storedWorkflowStatus+
                            "; invoice="+storedInvoiceUid+"; expected-invoice="+invoice.Uid);
                }
            }

            invoice.Status = "صادرشده";
            Database.SaveInvoice(invoice);
            if (WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == available.RecordId).WorkflowStatus !=
                WeighbridgeInvoiceLinkService.InvoicedWorkflowStatus)
                throw new InvalidOperationException("The weighbridge workflow became invoiced at the wrong point in the issue lifecycle.");
            StatusText.Text = invoice.Status;
            SetEditorState();
        }
    }
}

using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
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
            if (invoice == null || restoringWeighbridgeParty) return;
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
                if (CustomerCombo.IsKeyboardFocusWithin) invoice.Options.PartyDetails = selected.Details;
            }
            else if (CustomerCombo.IsKeyboardFocusWithin && !hasLinkedRow && !hasBankAllocations)
            {
                invoice.CustomerId = 0;
                invoice.CustomerCode = "";
                invoice.CustomerPhone = "";
                invoice.CustomerName = CustomerCombo.Text.Trim();
            }

            LoadInvoiceWeighbridgeRows();
        }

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
            InvoiceLine linkedLine = invoice.Lines.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId));
            if (linkedLine == null) return true;
            WeighbridgeLedgerRecord source = WeighbridgeLedgerService.LoadRows()
                .FirstOrDefault(row => string.Equals(row.RecordId, linkedLine.WeighbridgeRecordId, StringComparison.Ordinal));
            string expectedOperation = string.Equals(nextKind, "purchase", StringComparison.Ordinal) ? "خرید" : "فروش";
            if (source != null && string.Equals(source.OperationDisplay, expectedOperation, StringComparison.Ordinal)) return true;

            loadingPolicy = true;
            KindCombo.SelectedIndex = string.Equals(invoice.Options.Kind, "purchase", StringComparison.Ordinal) ? 1 : 0;
            InvoiceKindTabs.SelectedIndex = KindCombo.SelectedIndex;
            loadingPolicy = false;
            UiNotice.Show("نوع خرید/فروش با عملیات ردیف باسکول پیوندخورده سازگار نیست. ابتدا پیوند را لغو کنید.", "تغییر نوع فاکتور");
            return false;
        }

        private void LoadInvoiceWeighbridgeRows()
        {
            if (invoice == null || refreshingInvoiceWeighbridgeRows || InvoiceWeighbridgeRowsCombo == null) return;
            refreshingInvoiceWeighbridgeRows = true;
            try
            {
                InvoiceLine linked = invoice.Lines.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId));
                string accountCode = (CustomerCombo.SelectedItem as Customer)?.Code;
                if (string.IsNullOrWhiteSpace(accountCode) && linked != null) accountCode = invoice.CustomerCode;
                var rows = WeighbridgeInvoiceLinkService.LoadRowsForAccount(accountCode, invoice.Uid, invoice.Options?.Kind);
                InvoiceWeighbridgeRowsCombo.ItemsSource = rows;

                InvoiceWeighbridgeRowsCombo.SelectedItem = linked == null
                    ? null
                    : rows.FirstOrDefault(row => string.Equals(row.RecordId, linked.WeighbridgeRecordId, StringComparison.Ordinal));

                if (linked != null)
                {
                    InvoiceWeighbridgeStatus.Text = "ردیف پیوندخورده: " + linked.WeighbridgeRecordId +
                        " · تغییر وزن/تعداد/نام محصول با ذخیرهٔ پیش‌نویس به همان ردیف دفتر منتقل می‌شود.";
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
            bool editable = invoice.Status == "پیش‌نویس";
            bool hasLink = invoice.Lines.Any(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId));
            Customer account = CustomerCombo.SelectedItem as Customer;
            bool registeredAccountMatchesInvoice = account != null &&
                !string.IsNullOrWhiteSpace(account.Code) &&
                string.Equals(account.Code, invoice.CustomerCode, StringComparison.Ordinal);
            AddInvoiceWeighbridgeRowButton.IsEnabled = editable && !hasLink && registeredAccountMatchesInvoice &&
                InvoiceWeighbridgeRowsCombo.SelectedItem is WeighbridgeLedgerRecord;
            QuickInvoiceWeighbridgeRowButton.IsEnabled = editable && !hasLink && registeredAccountMatchesInvoice;
            UnlinkInvoiceWeighbridgeRowButton.IsEnabled = editable && hasLink;
            RefreshInvoiceWeighbridgeRowsButton.IsEnabled = true;
        }

        private void InvoiceWeighbridgeRows_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!refreshingInvoiceWeighbridgeRows) UpdateInvoiceWeighbridgeButtons();
        }

        private void InvoiceWeighbridgeRefresh_Click(object sender, RoutedEventArgs e)
        {
            LoadInvoiceWeighbridgeRows();
        }

        private void InvoiceWeighbridgeAdd_Click(object sender, RoutedEventArgs e)
        {
            if (!CanEditInvoice()) return;
            if (invoice.Lines.Any(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId)))
            {
                ArchiveStatus.Text = "در هر فاکتور فقط یک ردیف باسکول پیوند می‌خورد؛ ابتدا پیوند فعلی را لغو کنید.";
                return;
            }

            var record = InvoiceWeighbridgeRowsCombo.SelectedItem as WeighbridgeLedgerRecord;
            if (record == null)
            {
                ArchiveStatus.Text = "ابتدا یک ردیف آزاد باسکول را از فهرست انتخاب کنید.";
                return;
            }
            Customer account = CustomerCombo.SelectedItem as Customer;
            if (account == null || !string.Equals(account.Code, record.AccountCode, StringComparison.Ordinal))
            {
                ArchiveStatus.Text = "برای پیوند، طرف حساب ثبت‌شده و کد حساب یکسان را انتخاب کنید.";
                return;
            }
            if (!CommitGrid(LinesGrid)) return;

            try
            {
                InvoiceLine line = AttachWeighbridgeRecord(record);
                LinesGrid.Items.Refresh();
                LinesGrid.SelectedItem = line;
                LinesGrid.ScrollIntoView(line);
                RefreshTotals();
                LoadInvoiceWeighbridgeRows();
                ArchiveStatus.Text = "ردیف باسکول به قلم فاکتور پیوند خورد؛ برای ثبت پایدار، پیش‌نویس را ذخیره کنید.";
            }
            catch (Exception ex)
            {
                UiNotice.Show(ex.Message, "پیوند باسکول");
            }
        }

        private InvoiceLine AttachWeighbridgeRecord(WeighbridgeLedgerRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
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

            decimal count;
            decimal gross;
            if (!LocalizedNumberParser.TryParseDecimal(record.BasketCount, out count) || count < 0m || count != decimal.Truncate(count) || count > int.MaxValue)
                throw new InvalidOperationException("تعداد سبد این ردیف عدد صحیح معتبر نیست؛ پیوند انجام نشد.");
            if (!LocalizedNumberParser.TryParseDecimal(record.GrossWeight, out gross) || gross <= 0m)
                throw new InvalidOperationException("وزن دقیق این ردیف معتبر نیست؛ پیوند انجام نشد.");

            CatalogProduct product = Catalog.Products().FirstOrDefault(item =>
                string.Equals(item.Name, record.ProductDisplay, StringComparison.Ordinal));
            InvoiceLine line = invoice.Lines.FirstOrDefault(item => string.IsNullOrWhiteSpace(item.ProductName));
            if (line == null)
            {
                line = new InvoiceLine();
                invoice.Lines.Add(line);
            }

            line.WeighbridgeRecordId = record.RecordId;
            line.WeighbridgePayloadHashSnapshot = record.PayloadHash;
            line.WeighbridgeInvoiceUidSnapshot = record.InvoiceUid ?? "";
            line.ProductName = record.ProductDisplay;
            line.BasketCount = (int)count;
            line.GrossWeight = gross;
            line.CargoId = product == null ? (int?)null : product.CargoId;
            line.BasketId = product == null ? (int?)null : product.BasketId;
            line.BasketName = product == null ? "" : product.BasketName;
            line.TarePerBasket = product == null ? 0m : product.TareKg;
            line.LossPercent = product == null ? 0m : product.LossPercent;
            line.Price = product == null ? 0m : product.Price;
            line.SetRounding(invoice.RoundingUnit, invoice.RoundingDirection, invoice.Options.CalculateDecimals);
            return line;
        }

        private void InvoiceWeighbridgeUnlink_Click(object sender, RoutedEventArgs e)
        {
            if (!CanEditInvoice()) return;
            InvoiceLine linked = invoice.Lines.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId));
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
            if (invoice.Lines.Any(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId)))
            {
                ArchiveStatus.Text = "این فاکتور یک ردیف باسکول دارد؛ ابتدا پیوند فعلی را لغو کنید.";
                return;
            }
            Customer account = CustomerCombo.SelectedItem as Customer;
            if (account == null || string.IsNullOrWhiteSpace(account.Code))
            {
                UiNotice.Show("برای ثبت سریع باسکول، طرف حساب را از فهرست حساب‌های ثبت‌شده انتخاب کنید.", "طرف حساب لازم است");
                CustomerCombo.Focus();
                return;
            }

            WeighbridgeLedgerEntry entry = WeighbridgeInvoiceLinkService.CreateQuickEntry(
                account.Code, account.Name, invoice.Options.Kind, DateTime.Now);
            entry = PromptQuickWeighbridgeEntry(entry);
            if (entry == null) return;
            if (!CommitGrid(LinesGrid)) return;

            InvoiceLine attachedLine = null;
            bool invoiceSaved = false;
            try
            {
                string backup = WeighbridgeLedgerService.SaveManual(entry);
                WeighbridgeLedgerRecord record = WeighbridgeLedgerService.LoadRows().FirstOrDefault(row =>
                    string.Equals(row.EventDateFA, entry.EventDateFA, StringComparison.Ordinal) &&
                    string.Equals(row.EventTime, entry.EventTime, StringComparison.Ordinal) &&
                    string.Equals(row.AccountCode, account.Code, StringComparison.Ordinal));
                if (record == null) throw new InvalidOperationException("ردیف باسکول ثبت شد اما برای پیوند دوباره خوانده نشد؛ آن را از فهرست دفتر انتخاب کنید.");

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

        private WeighbridgeLedgerEntry PromptQuickWeighbridgeEntry(WeighbridgeLedgerEntry defaults)
        {
            var window = new Window
            {
                Title = "ثبت سریع ردیف باسکول",
                Owner = this,
                Width = 470,
                Height = 690,
                MinWidth = 420,
                MinHeight = 540,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.CanResize,
                FlowDirection = FlowDirection.RightToLeft,
                Background = Brushes.White
            };
            var body = new StackPanel { Margin = new Thickness(14) };
            body.Children.Add(Label("طرف حساب به‌صورت خودکار از فاکتور گرفته می‌شود؛ تاریخ و ساعت جاری آماده شده‌اند. ثبت باسکول به‌تنهایی سند مالی یا پرداخت نمی‌سازد."));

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
            TextBox grossWeight = Edit("");
            TextBox vehiclePlate = Edit("");
            TextBox group = Edit("");
            TextBox subgroup = Edit("");
            TextBox transportCost = Edit("");
            TextBox description = Edit("", 65);
            body.Children.Add(Label("محصول *")); body.Children.Add(product);
            body.Children.Add(Label("تعداد سبد")); body.Children.Add(basketCount);
            body.Children.Add(Label("وزن باسکول · کیلوگرم *")); body.Children.Add(grossWeight);
            body.Children.Add(Label("پلاک ایرانی * · نمونه ۱۲ ب ۳۴۵ ۶۷")); body.Children.Add(vehiclePlate);
            body.Children.Add(Label("گروه / زیرگروه محصول (اختیاری)")); body.Children.Add(group); body.Children.Add(subgroup);
            body.Children.Add(Label("هزینه حمل · فقط در باسکول، ریال (اختیاری)")); body.Children.Add(transportCost);
            body.Children.Add(Label("شرح (اختیاری)")); body.Children.Add(description);
            var error = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 8, 4, 4) };
            body.Children.Add(error);

            var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
            var save = new Button { Content = "ثبت و پیوند", MinWidth = 115, IsDefault = true, Margin = new Thickness(3) };
            var cancel = new Button { Content = "انصراف", MinWidth = 90, IsCancel = true, Margin = new Thickness(3) };
            buttons.Children.Add(save);
            buttons.Children.Add(cancel);
            body.Children.Add(buttons);
            window.Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

            WeighbridgeLedgerEntry result = null;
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
                try { normalizedPlate = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(vehiclePlate.Text); }
                catch (Exception ex) { error.Text = ex.Message; vehiclePlate.Focus(); return; }
                if (string.IsNullOrWhiteSpace(transportCost.Text)) transportAmount = 0m;
                else if (!LocalizedNumberParser.TryParseDecimal(transportCost.Text, out transportAmount) || transportAmount < 0m)
                { error.Text = "هزینهٔ حمل باید صفر یا عدد مثبت باشد."; transportCost.Focus(); return; }

                result = new WeighbridgeLedgerEntry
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
                    ProductGroupDisplay = group.Text.Trim(),
                    ProductSubgroupDisplay = subgroup.Text.Trim(),
                    TransportCost = string.IsNullOrWhiteSpace(transportCost.Text) ? "" : transportAmount.ToString("0.############################", CultureInfo.InvariantCulture),
                    Description = description.Text.Trim()
                };
                window.DialogResult = true;
            };
            window.Loaded += (sender, args) => product.Focus();
            return window.ShowDialog() == true ? result : null;
        }

        internal void RunWeighbridgeInvoiceSmoke()
        {
            ShowInvoiceEditor();
            DateTime now = DateTime.Now.AddMinutes(20);
            var entry = WeighbridgeInvoiceLinkService.CreateQuickEntry("WB-UI-SMOKE", "حساب آزمایشی پیوند باسکول", "purchase", now);
            entry.ProductDisplay = "محصول پیوند باسکول UI";
            entry.BasketCount = "3";
            entry.GrossWeight = "100.125";
            entry.VehiclePlate = "12 ب 345 67";
            WeighbridgeLedgerService.SaveManual(entry);

            Customer account = customers.FirstOrDefault(customer => customer.Code == entry.AccountCode);
            if (account == null)
            {
                account = new Customer { Id = 0, Code = entry.AccountCode, Name = entry.AccountDisplay, Phone = "" };
                customers.Add(account);
            }
            NewInvoice("purchase");
            CustomerCombo.SelectedItem = account;
            Pump();
            LoadInvoiceWeighbridgeRows();
            var available = InvoiceWeighbridgeRowsCombo.Items.OfType<WeighbridgeLedgerRecord>()
                .SingleOrDefault(row => row.EventDateFA == entry.EventDateFA && row.EventTime == entry.EventTime);
            if (available == null || !QuickInvoiceWeighbridgeRowButton.IsEnabled)
                throw new InvalidOperationException("Selecting an invoice party did not load its available weighbridge row or enable the quick-entry action.");

            InvoiceWeighbridgeRowsCombo.SelectedItem = available;
            AddInvoiceWeighbridgeRowButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!invoice.Lines.Any(line => line.WeighbridgeRecordId == available.RecordId && line.BasketCount == 3 && line.GrossWeight == 100.125m))
                throw new InvalidOperationException("The invoice UI did not attach the selected weighbridge row to a line.");
            PullForm();
            Database.SaveInvoice(invoice);
            Invoice saved = Database.LoadInvoiceByUid(invoice.Uid);
            if (saved == null || saved.Lines.Count != 1 || saved.Lines[0].WeighbridgeRecordId != available.RecordId)
                throw new InvalidOperationException("The invoice UI lost the selected weighbridge link during persistence.");

            LoadDraft(saved);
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
                    if (!reader.Read() || reader.GetString(0) != entry.AccountCode || reader.GetString(1) != "4" ||
                        reader.GetString(2) != "100.625" || reader.GetString(3) != "محاسبه نشده" || reader.GetString(4) != invoice.Uid)
                        throw new InvalidOperationException("Editing the linked invoice line did not update its original weighbridge DB row while keeping draft status.");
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

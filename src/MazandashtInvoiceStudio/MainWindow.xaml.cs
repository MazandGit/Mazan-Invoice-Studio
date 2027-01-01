using System;
using System.Collections.ObjectModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow : Window
    {
        private readonly ObservableCollection<Customer> customers = new ObservableCollection<Customer>();
        private readonly ObservableCollection<object> customerChoices = new ObservableCollection<object>();
        private readonly ObservableCollection<Product> products = new ObservableCollection<Product>();
        private Invoice invoice;
        private bool loadingCustomers;
        private bool handlingQuickAccountSelection;
        private bool loadingInvoice;
        private string lastCustomerComboText = "";

        public MainWindow()
        {
            InitializeComponent();
            ConfigureMenuPermissions();
            EmployeeBookNavButton.Visibility = UserSecurityService.HasPermission(AppPermission.ViewEmployees) ||
                UserSecurityService.HasPermission(AppPermission.ViewEmployeeLedger)
                ? Visibility.Visible : Visibility.Collapsed;
            QuickCustomerButton.Visibility = QuickAddItems.CanAdd(QuickAddEntity.Account) ? Visibility.Visible : Visibility.Collapsed;
            CustomerCombo.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,new TextChangedEventHandler(CustomerCombo_TextChanged));
            customers.CollectionChanged += Customers_CollectionChanged;
            LoadCustomers();
            ReloadCatalog();
            NewInvoice();
            ShowDashboardCore();
            Loaded+=(sender,args)=>{InitializeReminderClock();if(dashboardActive){dashboardLoading=RefreshDashboard();dashboardFeedsLoading=RefreshDashboardFeedsAsync();}};
            Closed+=(sender,args)=>{reminderClockTimer?.Stop();dashboardClosed=true;++dashboardGeneration;dashboardSlideTimer?.Stop();CancelDashboardFeedRefresh();remoteDashboardHost?.Dispose();};
        }

        private void LoadCustomers()
        {
            int selectedId=invoice?.CustomerId??0;
            loadingCustomers=true;
            try
            {
                customers.Clear();
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT Id,Code,Name,Phone,Details,PartyRole,Email,Address,NationalId FROM Customers ORDER BY Name";
                    using (var reader = command.ExecuteReader())
                        while (reader.Read())
                            customers.Add(new Customer
                            {
                                Id = reader.GetInt32(0),
                                Code = reader.GetString(1),
                                Name = reader.GetString(2),
                                Details=reader.IsDBNull(4)?"":reader.GetString(4),PartyRole=reader.IsDBNull(5)?"نامشخص":reader.GetString(5),
                                Phone = reader.IsDBNull(3) ? "" : reader.GetString(3),
                                Email = reader.IsDBNull(6) ? "" : reader.GetString(6),
                                Address = reader.IsDBNull(7) ? "" : reader.GetString(7),
                                NationalId = reader.IsDBNull(8) ? "" : reader.GetString(8)
                            });
                }
                RefreshCustomerChoices(selectedId);
            }
            finally{loadingCustomers=false;}
        }

        private void Customers_CollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (loadingCustomers) return;
            int selectedId = (CustomerCombo?.SelectedItem as Customer)?.Id ?? invoice?.CustomerId ?? 0;
            RefreshCustomerChoices(selectedId);
        }

        private void RefreshCustomerChoices(int selectedId)
        {
            bool wasLoading = loadingCustomers;
            loadingCustomers = true;
            try
            {
                object selected = CustomerCombo?.SelectedItem;
                string text = CustomerCombo?.Text;
                customerChoices.Clear();
                foreach (Customer customer in customers) customerChoices.Add(customer);
                if (QuickAddItems.CanAdd(QuickAddEntity.Account)) customerChoices.Add(QuickAddChoice.Instance);
                if (CustomerCombo != null)
                {
                    CustomerCombo.ItemsSource = customerChoices;
                    CustomerCombo.SelectedItem = selectedId > 0
                        ? (object)customers.FirstOrDefault(customer => customer.Id == selectedId)
                        : selected is Customer existing ? existing : null;
                    if (CustomerCombo.SelectedItem == null && !string.IsNullOrWhiteSpace(text)) CustomerCombo.Text = text;
                }
            }
            finally { loadingCustomers = wasLoading; }
        }

        private void LoadProducts()
        {
            products.Clear();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Id,Name,BasketName,COALESCE(BasketTareKgExact,CAST(BasketTareKg AS TEXT)),COALESCE(DefaultLossPercentExact,CAST(DefaultLossPercent AS TEXT)),COALESCE(DefaultPriceExact,CAST(DefaultPrice AS TEXT)) FROM Products ORDER BY Name";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        products.Add(new Product
                        {
                            Id = reader.GetInt32(0),
                            Name = reader.GetString(1),
                            BasketName = reader.IsDBNull(2) ? "" : reader.GetString(2),
                            BasketTareKg = Convert.ToDecimal(reader[3], CultureInfo.InvariantCulture),
                            DefaultLossPercent = Convert.ToDecimal(reader[4], CultureInfo.InvariantCulture),
                            DefaultPrice = Convert.ToDecimal(reader[5], CultureInfo.InvariantCulture)
                        });
            }
            SetProductComboItems(products);
        }

        private string NextNumber() => Database.ReserveNextInvoiceNumber(DateTime.Today);

        private void NewInvoice(string kind="purchase")
        {
            invoice = new Invoice { InvoiceNumber = NextNumber(),Options=NewPolicy(kind) };
            invoice.Lines.Add(new InvoiceLine());
            DataContext = invoice;
            LinesGrid.ItemsSource = invoice.Lines;
            PaymentsGrid.ItemsSource = invoice.Payments;
            invoice.Payments.CollectionChanged -= PaymentsChanged;
            invoice.Payments.CollectionChanged += PaymentsChanged;
            foreach(var payment in invoice.Payments){payment.PropertyChanged-=PaymentValueChanged;payment.PropertyChanged+=PaymentValueChanged;}
            LoadPaymentTemplatePreference();
            if (IsLoaded && UserSecurityService.HasPermission(AppPermission.ManagePayments) &&
                AutoApplyPaymentsCheck.IsChecked == true && PaymentTemplateService.HasTemplate(invoice.Options.Kind, invoice.Options.Currency))
            {
                AddPaymentTemplateRows();
                ArchiveStatus.Text = "الگوی پرداخت به‌صورت ردیف‌های در انتظار به پیش‌نویس جدید افزوده شد؛ مبلغ یا ماندهٔ فاکتور دیگری منتقل نشده است.";
            }
            InvoiceNumberBox.Text = invoice.InvoiceNumber;
            IssueDateBox.Text = PersianText.Digits(JalaliDate.Format(DateTime.Today));
            ClearIssueDateError();
            UpdatePolicyLabels();ApplyAppearance();
            CustomerCombo.SelectedItem = null;
            CustomerCombo.Text = "";
            DiscountBox.Text = Number(invoice.Options.DiscountValue);
            ExtraCostBox.Text = Number(invoice.Options.DefaultExtra);
            NotesBox.Text = "";
            InvoiceVehiclePlateControl.Plate = "";
            SetDriverContactFields("", "");
            autoFilledDriverPlate = "";
            driverContactEdited = false;
            InvoiceDestinationCityBox.Text = "";
            RoundingCombo.SelectedIndex = invoice.Options.WeightStep==1?1:invoice.Options.WeightStep==2?2:invoice.Options.WeightStep==5?3:0;
            RoundingDirectionCombo.SelectedIndex=invoice.Options.WeightDirection=="up"?1:invoice.Options.WeightDirection=="down"?2:0;
            StatusText.Text = "پیش‌نویس";
            RefreshTotals();SetEditorState();LoadInvoiceWeighbridgeRows();LoadInvoiceBankTransactions();
            MarkInvoiceDraftBaseline(false);
        }

        private bool TryNewInvoice(string kind)
        {
            if(HasPendingInvoiceContent() &&
                UiNotice.Show("فاکتور جدید باز شود؟ تغییرات ذخیره‌نشده کنار گذاشته می‌شود.","فاکتور جدید",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
            NewInvoice(kind);return true;
        }
        private void NewInvoice_Click(object sender,RoutedEventArgs e)
        {if(TryNewInvoice("purchase")){ShowInvoiceEditor();CustomerCombo.Focus();}}

        private decimal Parse(TextBox box)
        {
            decimal value;
            return LocalizedNumberParser.TryParseDecimal(box.Text, out value) ? value : 0m;
        }

        private bool TryParse(TextBox box, string caption, out decimal value)
        {
            if (LocalizedNumberParser.TryParseDecimal(box.Text, out value))
                return true;

            UiNotice.Show("مقدار «" + caption + "» معتبر نیست. از ارقام فارسی، عربی یا لاتین استفاده کنید.",
                "ورودی نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
            box.Focus();
            box.SelectAll();
            return false;
        }

        private decimal SelectedRound()
        {
            var item = RoundingCombo.SelectedItem as ComboBoxItem;
            decimal value;
            return decimal.TryParse(Convert.ToString(item?.Tag ?? "0", CultureInfo.InvariantCulture),
                NumberStyles.Number, CultureInfo.InvariantCulture, out value) ? value : 0m;
        }

        private string SelectedDirection() =>
            Convert.ToString((RoundingDirectionCombo.SelectedItem as ComboBoxItem)?.Tag ?? "nearest", CultureInfo.InvariantCulture);

        private decimal EffectiveDiscount(){decimal raw=Parse(DiscountBox);invoice.Options.DiscountValue=raw;return invoice.Options.DiscountMode=="percent"?checked(invoice.Subtotal*raw/100m):raw;}

        private void ApplyCalc()
        {
            if (invoice == null) return;
            invoice.RoundingUnit = SelectedRound();
            invoice.RoundingDirection = SelectedDirection();
            invoice.Options.WeightStep=invoice.RoundingUnit;invoice.Options.WeightDirection=invoice.RoundingDirection;
            invoice.ApplyRounding();
        }

        private void RefreshVisibleLineHeaders()
        {
            var presenter=FindChild<DataGridRowsPresenter>(LinesGrid);
            if(presenter==null)return;
            for(int index=0;index<presenter.Children.Count;index++)
                if(presenter.Children[index] is DataGridRow row)
                    row.Header=PersianText.Digits((row.GetIndex()+1).ToString(CultureInfo.InvariantCulture));
        }

        private void RefreshTotals()
        {
            if (invoice == null || loadingInvoice) return;
            try
            {
            ApplyCalc();
            invoice.DiscountAmount = EffectiveDiscount();
            invoice.ExtraCost = Parse(ExtraCostBox);
            UpdateSettlementCommissionFromModel();
            SyncSaleSettlementFieldsFromInvoice();
            RefreshVisibleLineHeaders();
            var finance=invoice.Financial;
            DiscountAmountText.Text="کسر: "+InvoiceDocument.Money(invoice,finance.Discount)+" "+invoice.Options.Currency;
            TaxAmountText.Text=InvoiceDocument.Money(invoice,finance.Tax)+" "+invoice.Options.Currency;
            TaxSummary.Text=(finance.RoundingDifference==0?"":PersianText.Digits("تعدیل گردکردن: "+Number(finance.RoundingDifference)))+
                (invoice.Options.Kind=="sale" && invoice.Options.SaleMode=="consignment"?"\nخالص صاحب بار: "+PersianText.Digits(Number(finance.OwnerSettlement)):
                 invoice.Options.Kind=="sale" && invoice.Options.SaleMode=="settlement"?"\nکمیسیون: "+PersianText.Digits(Number(finance.Commission))+" · هزینه‌ها در جزئیات ثبت می‌شوند و مبلغ مستقل صورت‌حساب را تغییر نمی‌دهند.":"");
            WeightSummary.Text = PersianText.Digits("وزن خالص: " + invoice.NetWeight.ToString("N2", CultureInfo.InvariantCulture));
            SubtotalSummary.Text = PersianText.Digits("جمع اقلام: " + invoice.Subtotal.ToString("#,0.############################", CultureInfo.InvariantCulture));
            bool saleInvoice = !invoice.Options.KindUnconfirmed && invoice.Options.Kind == "sale";
            bool saleAmountAvailable = saleInvoice && (invoice.Status == "پیش‌نویس"
                ? invoice.ManualNetAmount.HasValue : invoice.InvoiceAmountSnapshot.HasValue);
            bool legacySaleWithoutSnapshot = saleInvoice && invoice.Status != "پیش‌نویس" && !invoice.InvoiceAmountSnapshot.HasValue;
            if (saleInvoice && !saleAmountAvailable && !legacySaleWithoutSnapshot)
            {
                TotalSummary.Text = "مبلغ صورت‌حساب: مبلغ خالص مستقل ثبت نشده است";
                AmountWordsSummary.Text = "به حروف: پس از ثبت مبلغ خالص مستقل نمایش داده می‌شود";
                BalanceSummary.Text = "برای صدور، مبلغ مستقل فاکتور فروش را ثبت کنید.";
            }
            else
            {
                string totalLabel = legacySaleWithoutSnapshot ? "مبلغ قدیمی محاسباتی · فاقد Snapshot: " : "مبلغ نهایی: ";
                TotalSummary.Text = PersianText.Digits(totalLabel + invoice.Total.ToString("#,0.############################", CultureInfo.InvariantCulture));
                AmountWordsSummary.Text = (legacySaleWithoutSnapshot ? "به حروف (Legacy): " : "به حروف: ") +
                    PersianMoneyWords.Format(invoice.Total,invoice.Options.Currency,invoice.Options.ShowDecimals);
                BalanceSummary.Text = legacySaleWithoutSnapshot
                    ? "ماندهٔ قدیمی محاسباتی (فاقد Snapshot مبلغ خالص مستقل): " + InvoiceDocument.BalanceSummaryText(invoice)
                    : InvoiceDocument.BalanceSummaryText(invoice);
            }
            var pendingPayments = invoice.Payments.Where(payment => payment.ConfirmationState == "pending").ToList();
            var legacyPayments = invoice.Payments.Where(payment => payment.ConfirmationState == "legacy").ToList();
            bool consolidatedSale = invoice.Options != null && !invoice.Options.KindUnconfirmed && invoice.Options.Kind == "sale";
            decimal displayedPaid = consolidatedSale
                ? SalesReceiptPolicy.ConfirmedDatedAmount(invoice)
                : invoice.Paid;
            string paidSummary = consolidatedSale
                ? "دریافت‌های فاکتوریِ تأییدشده و تاریخ‌دار تا امروز برای حساب · بدون تخصیص بانکی به این فاکتور (در گزارش تجمیعی): "
                : "مبلغ منظورشده در مانده: ";
            paidSummary += InvoiceDocument.Money(invoice, displayedPaid) + " " + invoice.Options.Currency;
            if (pendingPayments.Count > 0)
                paidSummary += "\nدر انتظار تعیین‌تکلیف (" + pendingPayments.Count.ToString(CultureInfo.InvariantCulture) + " ردیف): " +
                    InvoiceDocument.Money(invoice, pendingPayments.Sum(payment => payment.Amount)) + " " + invoice.Options.Currency + "؛ تا تأیید پرداخت یا وصول در مانده منظور نمی‌شود.";
            if (legacyPayments.Count > 0)
                paidSummary += "\nثبت قدیمیِ نیازمند تطبیق: " + InvoiceDocument.Money(invoice, legacyPayments.Sum(payment => payment.Amount)) + " " + invoice.Options.Currency + " (" + legacyPayments.Count.ToString(CultureInfo.InvariantCulture) + " ردیف).";
            if (invoice.BankAllocatedAmount > 0m)
                paidSummary += "\nتخصیص بانکی: " + InvoiceDocument.Money(invoice, invoice.BankAllocatedAmount) + " (تأییدشده: " +
                    InvoiceDocument.Money(invoice, invoice.ConfirmedBankAllocatedAmount) + ")" +
                    (invoice.Status == "پیش‌نویس" ? " — فقط پس از صدور در مانده اثر دارد" : "");
            bool paymentNeedsReview = pendingPayments.Count > 0 || legacyPayments.Count > 0;
            PaidSummary.Text = PersianTypography.Digits(paidSummary);
            PaidSummary.Foreground = (System.Windows.Media.Brush)FindResource(paymentNeedsReview ? "PendingPaymentForeground" : "SummaryForeground");
            PaidSummaryFrame.Background = (System.Windows.Media.Brush)FindResource(paymentNeedsReview ? "PendingPaymentBackground" : "SummarySurface");
            PaidSummaryFrame.BorderBrush = (System.Windows.Media.Brush)FindResource(paymentNeedsReview ? "PendingPaymentBorder" : "SummarySurface");
            CurrentLine_Changed(this,EventArgs.Empty);
            } catch(Exception ex) { ArchiveStatus.Text="خطای محاسبه: "+ex.Message;TotalSummary.Text="مبلغ نامعتبر";BalanceSummary.Text="پس از اصلاح ورودی محاسبه می‌شود"; }
        }

        private void ShowIssueDateError(string message)
        {
            IssueDateBox.BorderBrush=System.Windows.Media.Brushes.Firebrick;
            IssueDateBox.BorderThickness=new Thickness(1.5);
            IssueDateBox.ToolTip=message;
            IssueDateError.Text=message;
            IssueDateError.Visibility=Visibility.Visible;
        }

        private void ClearIssueDateError()
        {
            IssueDateBox.ClearValue(Control.BorderBrushProperty);
            IssueDateBox.ClearValue(Control.BorderThicknessProperty);
            IssueDateBox.ToolTip="شمسی؛ 0508، 14050508، 1405/05/08 یا 5/8";
            IssueDateError.Text="";
            IssueDateError.Visibility=Visibility.Collapsed;
        }

        private bool TryReadIssueDate(out DateTime value)
        {
            if(JalaliDate.TryParse(IssueDateBox.Text,invoice.IssueDate,out value))
            {
                ClearIssueDateError();
                return true;
            }
            const string message="تاریخ شمسی معتبر وارد کنید؛ نمونه: ۱۴۰۵/۰۵/۰۸ یا ۰۵۰۸. ثبت یا صدور تا اصلاح تاریخ انجام نمی‌شود.";
            ShowIssueDateError(message);
            IssueDateBox.Focus();
            IssueDateBox.SelectAll();
            return false;
        }

        private void PullForm()
        {
            LinesGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            LinesGrid.CommitEdit(DataGridEditingUnit.Row, true);
            PaymentsGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            PaymentsGrid.CommitEdit(DataGridEditingUnit.Row, true);
            invoice.InvoiceNumber = InvoiceNumberBox.Text.Trim();
            if(!TryReadIssueDate(out DateTime date))throw new InvalidOperationException("تاریخ شمسی فاکتور نامعتبر است؛ مقدار را اصلاح کنید.");
            invoice.IssueDate=date;
            if (CustomerCombo.SelectedItem is Customer customer)
            {
                invoice.CustomerId = customer.Id;
                invoice.CustomerCode = customer.Code;
                invoice.CustomerName = customer.Name;
                invoice.CustomerPhone = customer.Phone;
                invoice.Options.PartyDetails = PartyDetailsFor(customer);
            }
            else
            {
                invoice.CustomerId = 0;
                invoice.CustomerCode = "";
                invoice.CustomerPhone = "";
                invoice.CustomerName = CustomerCombo.Text.Trim();
                invoice.Options.PartyDetails = "";
            }
            if (invoice.Options.Kind == "purchase")
                ClearInvoiceVehicleDriverFields();
            else
            {
                invoice.Options.DriverName = DriverNameBox?.Text?.Trim() ?? invoice.Options.DriverName ?? "";
                invoice.Options.DriverPhone = DriverPhoneBox?.Text?.Trim() ?? invoice.Options.DriverPhone ?? "";
                invoice.Options.VehiclePlate = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(InvoiceVehiclePlateControl?.Plate);
            }
            invoice.Options.DestinationCity = InvoiceDestinationCityBox?.Text?.Trim() ?? invoice.Options.DestinationCity ?? "";
            invoice.DiscountAmount = EffectiveDiscount();
            invoice.ExtraCost = Parse(ExtraCostBox);
            if (invoice.Options.Kind == "sale" && invoice.Options.SaleMode == "settlement")
            {
                invoice.Options.Freight = Parse(SaleSettlementFreightBox);
                invoice.ExtraCost = Parse(SaleSettlementOtherCostBox);
            }
            invoice.Notes = NotesBox.Text;
            ApplyCalc();
            UpdateSettlementCommissionFromModel();
        }

        private bool ValidateInvoice()
        {
            if(invoice.Options.KindUnconfirmed){ArchiveStatus.Text="برای سند قدیمی، نوع خرید یا فروش را صریحاً انتخاب کنید.";KindCombo.Focus();return false;}
            if(!TryReadIssueDate(out _))return false;
            decimal stagedTax;
            if(!TryParse(TaxRateBox,"ارزش افزوده",out stagedTax))return false;
            if(stagedTax<0 || stagedTax>100){TotalsAdjustmentError.Text="نرخ ارزش افزوده باید بین صفر تا صد باشد.";TaxRateBox.Focus();return false;}
            if(stagedTax!=(invoice.Options.TaxEnabled?invoice.Options.TaxPercent:0)){TotalsAdjustmentError.Text="نرخ ارزش افزوده را با دکمه اعمال ثبت کنید.";TaxRateBox.Focus();return false;}
            decimal discount;
            decimal extra;
            if (!TryParse(DiscountBox, "تخفیف", out discount)) return false;
            if (!TryParse(ExtraCostBox, "هزینه اضافی", out extra)) return false;
            if(invoice.Options.DiscountMode=="percent" && discount>100){UiNotice.Show("درصد تخفیف باید بین صفر تا صد باشد.");return false;}
            if (discount < 0m || extra < 0m)
            {
                UiNotice.Show("تخفیف و هزینه اضافی نمی‌توانند منفی باشند.");
                return false;
            }

            if (!CommitGrid(LinesGrid) || !CommitGrid(PaymentsGrid)) { ArchiveStatus.Text="مقدار مشخص‌شده را اصلاح کنید؛ ثبت یا صدور انجام نشد."; return false; }
            if (!TryApplySaleSettlementFields()) return false;
            PullForm();
            discount=invoice.DiscountAmount;
            try{var checkedTotal=invoice.Financial;}catch(Exception ex){UiNotice.Show(ex.Message);return false;}
            if (!string.Equals(invoice.Status,"پیش‌نویس",StringComparison.Ordinal)) { UiNotice.Show("فاکتور صادرشده قابل ویرایش یا صدور مجدد از این فرم نیست؛ فاکتور جدید ایجاد کنید.");return false; }
            foreach(var line in invoice.Lines.Where(x=>!string.IsNullOrWhiteSpace(x.ProductName)))
            {
                if(line.GrossWeight<=0 || line.BasketTareTotal>line.GrossWeight) { UiNotice.Show("وزن باسکول باید مثبت و حداقل برابر وزن سبدها باشد.");return false; }
                if(line.CargoId.HasValue && (!line.BasketId.HasValue || !Catalog.IsAllowed(line.CargoId.Value,line.BasketId.Value))) { UiNotice.Show("سبد مجاز برای نوع بار انتخاب کنید.");return false; }
            }

            if(invoice.Lines.Any(x=>string.IsNullOrWhiteSpace(x.ProductName) && (x.GrossWeight!=0 || x.BasketCount!=0 || x.Price!=0))) { UiNotice.Show("نوع بار ردیف ناقص را انتخاب کنید.");return false; }
            foreach(var empty in invoice.Lines.Where(x=>string.IsNullOrWhiteSpace(x.ProductName)).ToList())invoice.Lines.Remove(empty);

            if (string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
            {
                UiNotice.Show("شماره فاکتور الزامی است.");
                return false;
            }
            if (string.IsNullOrWhiteSpace(invoice.CustomerName))
            {
                UiNotice.Show("طرف حساب را انتخاب یا وارد کنید.");
                CustomerCombo.Focus();
                return false;
            }
            if (!invoice.Lines.Any())
            {
                UiNotice.Show("حداقل یک قلم محصول ثبت کنید.");
                ProductCombo.Focus();
                return false;
            }
            var invalidLine = invoice.Lines.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.CalculationError));
            if (invalidLine != null)
            {
                UiNotice.Show(invalidLine.CalculationError, "مقادیر ردیف نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
                LinesGrid.SelectedItem = invalidLine;
                LinesGrid.Focus();
                return false;
            }
            if (invoice.Options.Kind != "sale" && discount > invoice.Subtotal + invoice.Financial.Extra + invoice.Financial.FreightCharged)
            {
                UiNotice.Show("تخفیف از مبلغ قابل پرداخت بیشتر است.");
                DiscountBox.Focus();
                return false;
            }
            try { foreach(var payment in invoice.Payments)payment.Validate(); }
            catch(Exception ex) { UiNotice.Show(ex.Message,"پرداخت نامعتبر"); PaymentsExpander.IsExpanded=true; return false; }
            return true;
        }

        private void SaveDraft_Click(object sender, RoutedEventArgs e) => TrySaveDraft(showSuccessNotice: true);

        private bool TrySaveDraft(bool showSuccessNotice)
        {
            try
            {
                if(invoice==null || !CanEditInvoice()) return false;
                bool savingIssuedInvoice = !string.Equals(invoice.Status,"پیش‌نویس",StringComparison.Ordinal);
                // Drafts can be incomplete; issued documents retain their status and immutable amount snapshots.
                if(!CommitGrid(LinesGrid) || !CommitGrid(PaymentsGrid)) return false;
                if(!TryReadDraftNumber(DiscountBox,"تخفیف",out _) ||
                   !TryReadDraftNumber(ExtraCostBox,"هزینه اضافی",out _) ||
                   !TryReadDraftNumber(TaxRateBox,"ارزش افزوده",out decimal taxRate)) return false;
                if(!TryApplySaleSettlementFields()) return false;
                if(string.IsNullOrWhiteSpace(InvoiceNumberBox.Text))
                {
                    UiNotice.Show("شمارهٔ فاکتور برای ذخیره الزامی است.","ذخیره فاکتور");
                    InvoiceNumberBox.Focus();
                    return false;
                }

                PullForm();
                invoice.Options.TaxPercent=taxRate;
                invoice.Options.TaxEnabled=taxRate>0m;
                if(!savingIssuedInvoice) invoice.Status = "پیش‌نویس";
                Database.SaveInvoice(invoice);
                StatusText.Text = invoice.Status;
                SetEditorState();
                LoadInvoiceWeighbridgeRows();
                MarkInvoiceDraftBaseline(true);
                if (showSuccessNotice)
                    UiNotice.Show(savingIssuedInvoice
                        ? "تغییرات مجاز ذخیره شد؛ وضعیت و Snapshot مبلغ فاکتور صادرشده حفظ شد.\nشناسه یکتا: " + invoice.Uid
                        : "پیش‌نویس در پایگاه داده محلی ذخیره شد.\nشناسه یکتا: " + invoice.Uid);
                return true;
            }
            catch (Exception ex)
            {
                UiNotice.Show("ذخیره فاکتور ناموفق بود: " + ex.Message, "خطای ذخیره‌سازی");
                return false;
            }
        }

        private bool TryReadDraftNumber(TextBox box,string caption,out decimal value)
        {
            if(string.IsNullOrWhiteSpace(box?.Text))
            {
                value=0m;
                return true;
            }
            return TryParse(box,caption,out value);
        }

        private void AddLine_Click(object sender, RoutedEventArgs e)
        {
            if(!CanEditInvoice())return;
            if (!CommitGrid(LinesGrid)) return;
            var previous = invoice.Lines.LastOrDefault(x => !string.IsNullOrWhiteSpace(x.ProductName));
            var empty = invoice.Lines.FirstOrDefault(x => string.IsNullOrWhiteSpace(x.ProductName));
            var line = empty ?? new InvoiceLine();
            if (empty == null) invoice.Lines.Add(line);
            if (previous != null)
            {
                line.CargoId = previous.CargoId;
                line.CargoNameSnapshot = previous.CargoNameSnapshot;
                line.GradeSnapshot = previous.GradeSnapshot;
                line.BasketId = previous.BasketId;
                line.ProductName = previous.ProductName;
                line.BasketName = previous.BasketName;
                line.TarePerBasket = previous.TarePerBasket;
                line.LossPercent = previous.LossPercent;
                line.Price = previous.Price;
            }
            line.SetRounding(invoice.RoundingUnit, invoice.RoundingDirection);
            LinesGrid.SelectedItem = line;
            LinesGrid.ScrollIntoView(line);
            RefreshTotals();
        }

        private void AddSelectedProduct_Click(object sender, RoutedEventArgs e)
        {
            if(!CanEditInvoice())return;
            if (!(ProductCombo.SelectedItem is CatalogProduct selected)) { ArchiveStatus.Text="ابتدا محصول ثبت‌شده را انتخاب کنید."; ProductCombo.Focus(); return; }
            // Re-read the selected pair in case another view changed its name, tare or active state.
            var product=Catalog.Products().FirstOrDefault(p=>p.CargoId==selected.CargoId && p.BasketId==selected.BasketId);
            if(product==null) { ArchiveStatus.Text="این محصول دیگر فعال نیست؛ فهرست را دوباره انتخاب کنید."; ReloadCatalog(); return; }
            var line=invoice.Lines.FirstOrDefault(x=>string.IsNullOrWhiteSpace(x.ProductName));
            if(line==null) { line=new InvoiceLine();invoice.Lines.Add(line); }
            if(line.CargoId.HasValue && line.CargoId.Value!=product.CargoId)line.GradeSnapshot="";
            line.CargoId=product.CargoId;line.CargoNameSnapshot=product.CargoName;line.ProductName=product.Name;line.LossPercent=product.LossPercent;line.Price=product.Price;
            line.BasketId=product.BasketId;line.BasketName=product.BasketName;line.TarePerBasket=product.TareKg;
            line.SetRounding(invoice.RoundingUnit,invoice.RoundingDirection);line.NotifyCatalogChanged();
            FocusLine(invoice.Lines.IndexOf(line),2);RefreshTotals();
        }

        private void RemoveLine_Click(object sender, RoutedEventArgs e)
        {
            if(!CanEditInvoice())return;
            if ((LinesGrid.CurrentItem ?? LinesGrid.SelectedItem) is InvoiceLine line)
            {
                if (!string.IsNullOrWhiteSpace(line.WeighbridgeRecordId))
                {
                    UiNotice.Show("این قلم به دفتر باسکول پیوند دارد؛ برای حفظ تغییرات ابتدا از پنل باسکول «لغو پیوند» را بزنید.", "قلم پیوندخورده");
                    return;
                }
                if (UiNotice.Show("ردیف انتخاب‌شده حذف شود؟", "حذف ردیف", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                if (!CommitGrid(LinesGrid)) return;
                if (invoice.Lines.Count == 1)
                {
                    line.WeighbridgeRecordId = "";
                    line.WeighbridgePayloadHashSnapshot = null;
                    line.WeighbridgeInvoiceUidSnapshot = null;
                    line.CargoId = null; line.BasketId = null;
                    line.CargoNameSnapshot = ""; line.GradeSnapshot = "";
                    line.ProductName = "";
                    line.BasketName = "";
                    line.BasketCount = 0;
                    line.GrossWeight = 0m;
                    line.TarePerBasket = 0m;
                    line.LossPercent = 0m;
                    line.Price = 0m;
                }
                else invoice.Lines.Remove(line);
            }
            RefreshTotals();
        }

        private void LinesGrid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var row = Ancestor<DataGridRow>(e.OriginalSource as DependencyObject);
            if (row == null || !(row.Item is InvoiceLine line)) { e.Handled = true; return; }
            if (!CanEditInvoice()) { e.Handled = true; return; }
            LinesGrid.SelectedItem = line;
            if (LinesGrid.Columns.Count > 0) LinesGrid.CurrentCell = new DataGridCellInfo(line, LinesGrid.Columns[0]);
        }

        private void DuplicateLine_Click(object sender, RoutedEventArgs e)
        {
            if (!CanEditInvoice()) return;
            if (!((LinesGrid.CurrentItem ?? LinesGrid.SelectedItem) is InvoiceLine source)) return;
            if (!CommitGrid(LinesGrid)) return;
            var copy = new InvoiceLine
            {
                CargoId = source.CargoId,
                CargoNameSnapshot = source.CargoNameSnapshot,
                GradeSnapshot = source.GradeSnapshot,
                BasketId = source.BasketId,
                ProductName = source.ProductName,
                BasketName = source.BasketName,
                BasketCount = source.BasketCount,
                GrossWeight = source.GrossWeight,
                TarePerBasket = source.TarePerBasket,
                LossPercent = source.LossPercent,
                Price = source.Price
            };
            if (source.AbsoluteLossKg.HasValue) copy.LossWeight = source.AbsoluteLossKg.Value;
            int index = invoice.Lines.IndexOf(source);
            invoice.Lines.Insert(index + 1, copy);
            copy.SetRounding(invoice.RoundingUnit, invoice.RoundingDirection, invoice.Options.CalculateDecimals);
            LinesGrid.SelectedItem = copy;
            if (LinesGrid.Columns.Count > 0) LinesGrid.CurrentCell = new DataGridCellInfo(copy, LinesGrid.Columns[0]);
            LinesGrid.ScrollIntoView(copy);
            RefreshTotals();
        }

        private void ClearLine_Click(object sender, RoutedEventArgs e)
        {
            if (!CanEditInvoice()) return;
            if (!((LinesGrid.CurrentItem ?? LinesGrid.SelectedItem) is InvoiceLine line)) return;
            if (!string.IsNullOrWhiteSpace(line.WeighbridgeRecordId))
            {
                UiNotice.Show("این قلم به دفتر باسکول پیوند دارد؛ برای حفظ تغییرات ابتدا از پنل باسکول «لغو پیوند» را بزنید.", "قلم پیوندخورده");
                return;
            }
            if (!CommitGrid(LinesGrid)) return;
            line.WeighbridgeRecordId = "";
            line.WeighbridgePayloadHashSnapshot = null;
            line.WeighbridgeInvoiceUidSnapshot = null;
            line.CargoId = null;
            line.BasketId = null;
            line.CargoNameSnapshot = "";
            line.GradeSnapshot = "";
            line.ProductName = "";
            line.BasketName = "";
            line.BasketCount = 0;
            line.GrossWeight = 0m;
            line.TarePerBasket = 0m;
            line.LossPercent = 0m;
            line.Price = 0m;
            line.SetRounding(invoice.RoundingUnit, invoice.RoundingDirection, invoice.Options.CalculateDecimals);
            RefreshTotals();
        }

        private void PaymentsChanged(object sender,System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if(e.OldItems!=null)foreach(Payment payment in e.OldItems)payment.PropertyChanged-=PaymentValueChanged;
            if(e.NewItems!=null)foreach(Payment payment in e.NewItems)payment.PropertyChanged+=PaymentValueChanged;
            RefreshTotals();
            UpdatePaymentTemplateControls();
        }
        private void PaymentValueChanged(object sender,System.ComponentModel.PropertyChangedEventArgs e)=>RefreshTotals();

        private void AddPayment_Click(object sender, RoutedEventArgs e)
        {
            if(!CanEditInvoice())return;
            if(!UserSecurityService.HasPermission(AppPermission.ManagePayments))
            {
                UiNotice.Show("مجوز مدیریت پرداخت‌ها برای افزودن ردیف پرداخت لازم است.","عدم دسترسی");
                return;
            }
            PaymentsExpander.IsExpanded=true;
            invoice.Payments.Add(new Payment { Method = "نقدی", PaymentDate = null, IsConfirmed=false });

            RefreshTotals();
        }

        private void CustomerCombo_TextChanged(object sender,TextChangedEventArgs e)
        {
            if(!QuickAddItems.IsChoice(CustomerCombo.SelectedItem) &&
                !string.Equals(CustomerCombo.Text,QuickAddChoice.Instance.Name,StringComparison.Ordinal))
                lastCustomerComboText=CustomerCombo.Text??"";
        }

        private void CustomerCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loadingCustomers || handlingQuickAccountSelection) return;
            if (QuickAddItems.IsChoice(CustomerCombo.SelectedItem))
            {
                QuickAddAccountFromInvoice(e);
                return;
            }
            InvoicePartySelectionChanged();
            LoadInvoiceBankTransactions();
        }

        private void QuickAddAccountFromInvoice(SelectionChangedEventArgs e)
        {
            Customer previous = e.RemovedItems.OfType<Customer>().FirstOrDefault();
            string previousCode = previous?.Code ?? invoice?.CustomerCode ?? "";
            string previousName = previous?.Name ?? (!string.IsNullOrEmpty(lastCustomerComboText) ? lastCustomerComboText : invoice?.CustomerName ?? "");
            handlingQuickAccountSelection = true;
            try
            {
                QuickAddResult result = QuickAddItems.Show(this, QuickAddEntity.Account);
                if (result != null && !string.IsNullOrWhiteSpace(result.Code))
                {
                    LoadCustomers();
                    CustomerCombo.SelectedItem = customers.FirstOrDefault(customer => customer.Code == result.Code);
                }
                else
                {
                    CustomerCombo.SelectedItem = customers.FirstOrDefault(customer => customer.Code == previousCode);
                    if (CustomerCombo.SelectedItem == null) CustomerCombo.Text = previousName;
                }
            }
            catch (Exception ex)
            {
                CustomerCombo.SelectedItem = customers.FirstOrDefault(customer => customer.Code == previousCode);
                if (CustomerCombo.SelectedItem == null) CustomerCombo.Text = previousName;
                UiNotice.Show("افزودن طرف حساب انجام نشد: " + ex.Message, "افزودن سریع");
            }
            finally { handlingQuickAccountSelection = false; }
            InvoicePartySelectionChanged();
            LoadInvoiceBankTransactions();
        }

        private void TotalsInput_Changed(object sender, TextChangedEventArgs e)
        {
            if (invoice == null) return;
            if (!syncingSaleSettlementInputs && ReferenceEquals(sender, ExtraCostBox) && SaleSettlementOtherCostBox != null)
            {
                syncingSaleSettlementInputs = true;
                try { SaleSettlementOtherCostBox.Text = ExtraCostBox.Text; }
                finally { syncingSaleSettlementInputs = false; }
            }
            RefreshTotals();
        }

        private void Rounding_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (invoice != null)
            {
                RefreshTotals();
                LinesGrid.Items.Refresh();
            }
        }

        private void LinesGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(RefreshTotals), System.Windows.Threading.DispatcherPriority.Background);
        }

        private FlowDocument Document()
        {
            PullForm();
            return InvoiceDocument.Printable(invoice);
        }

        private void Preview_Click(object sender, RoutedEventArgs e)
        {
            if (invoice == null) return;
            if (invoice.Status=="پیش‌نویس" && !ValidateInvoice()) return;
            try
            {
                Invoice previewInvoice;
                FlowDocument document;
                if (invoice.Status == "پیش‌نویس")
                {
                    document = Document();
                    previewInvoice = invoice;
                }
                else
                {
                    previewInvoice = Database.LoadInvoiceByUid(invoice.Uid);
                    if (previewInvoice == null) throw new InvalidOperationException("فاکتور ذخیره‌شده پیدا نشد.");
                    document = InvoiceDocument.Printable(previewInvoice);
                }
                ShowInvoicePreview(previewInvoice, document,
                    !string.Equals(previewInvoice.Status, "پیش‌نویس", StringComparison.Ordinal));
            }
            catch(Exception ex) { UiNotice.Show(ex.Message,"پیش‌نمایش چاپ"); }
        }

        private void IssuePrint_Click(object sender, RoutedEventArgs e)
        {
            if (invoice == null || invoice.Status != "پیش‌نویس")
            {
                ArchiveStatus.Text = "فقط پیش‌نویس فعال را می‌توان صادر و چاپ کرد؛ فاکتور صادرشده دوباره صادر نمی‌شود.";
                return;
            }
            if (!UserSecurityService.HasPermission(AppPermission.EditInvoices) ||
                !UserSecurityService.HasPermission(AppPermission.IssueInvoices))
            {
                UiNotice.Show("این حساب مجوز ویرایش و صدور فاکتور را ندارد.", "دسترسی محدود");
                return;
            }
            if (!ValidateInvoice()) return;
            FlowDocument printDocument;
            try { printDocument=Document(); } catch(Exception ex) { UiNotice.Show(ex.Message,"کنترل چاپ تک‌صفحه‌ای");return; }
            try
            {
            var dialog = new PrintDialog();PrintLayout.Configure(dialog);
            if (dialog.ShowDialog() != true) return;
            printDocument=Document();

                PrintLayout.Validate(dialog,printDocument);
                if(dialog.PrintableAreaWidth < printDocument.PageWidth-printDocument.PagePadding.Left-printDocument.PagePadding.Right ||
                   dialog.PrintableAreaHeight < printDocument.PageHeight-printDocument.PagePadding.Top-printDocument.PagePadding.Bottom)
                    throw new InvalidOperationException("فضای قابل چاپ چاپگر با قالب انتخابی سازگار نیست. کاغذ و حاشیه چاپگر را تنظیم کنید.");
                invoice.Status = "صادرشده";
                Database.SaveInvoice(invoice);
                LoadInvoiceBankTransactions();
                RefreshTotals();
                printDocument = Document();

                string archiveWarning = "";
                try
                {
                    ExcelArchive.Upsert(invoice);
                    ArchiveStatus.Text = "آرشیو به‌روزرسانی شد: " + ExcelArchive.EffectivePath;
                }
                catch (Exception archiveError)
                {
                    archiveWarning = "\nهشدار: آرشیو Excel به‌روزرسانی نشد؛ اطلاعات اصلی در SQLite محفوظ است. " + archiveError.Message;
                }

                RecordInvoicePrintAttempt(invoice);
                dialog.PrintDocument(((IDocumentPaginatorSource)printDocument).DocumentPaginator, "Invoice " + invoice.InvoiceNumber);
                Database.RecordInvoicePrintSubmission(invoice.Uid);
                Invoice printedInvoice = Database.LoadInvoiceByUid(invoice.Uid);
                if (printedInvoice == null) throw new InvalidOperationException("فاکتور پس از ارسال به صف چاپ پیدا نشد.");
                invoice = printedInvoice;
                LoadInvoiceWeighbridgeRows();
                LoadInvoiceBankTransactions();
                RefreshTotals();
                SetEditorState();
                try { ExcelArchive.Upsert(invoice); }
                catch (Exception archiveError) { archiveWarning += "\nهمگام‌سازی نهایی Excel ناموفق بود: " + archiveError.Message; }

                StatusText.Text = invoice.Status;
                UiNotice.Show("فاکتور در پایگاه داده ذخیره و سند به صف چاپ ویندوز ارسال شد.\nشناسه یکتا: " +
                    invoice.Uid + archiveWarning, "صدور فاکتور");
            }
            catch (Exception ex)
            {
                ArchiveStatus.Text = "خطا در چاپ؛ اصل اطلاعات در SQLite حفظ شده است.";
                UiNotice.Show("عملیات صدور/چاپ ناموفق بود: " + ex.Message +
                    "\nاگر فاکتور ذخیره شده باشد، با همان شناسه قابل بازیابی خواهد بود.", "خطای چاپ");
            }
        }

        private void LoadDraft(Invoice loaded)
        {
            bool previousLoadingInvoice = loadingInvoice;
            loadingInvoice = true;
            try
            {
                ShowInvoiceEditor();
                invoice = loaded;
                invoice.Payments.CollectionChanged -= PaymentsChanged;
                invoice.Payments.CollectionChanged += PaymentsChanged;
                foreach(var payment in invoice.Payments){payment.PropertyChanged-=PaymentValueChanged;payment.PropertyChanged+=PaymentValueChanged;}
                DataContext = invoice;
                LinesGrid.ItemsSource = invoice.Lines;
                PaymentsGrid.ItemsSource = invoice.Payments;
                PaymentsGrid.SelectedItem = null;
                LoadPaymentTemplatePreference();
                InvoiceNumberBox.Text = invoice.InvoiceNumber;
                IssueDateBox.Text=PersianText.Digits(JalaliDate.Format(invoice.IssueDate));
                ClearIssueDateError();
                UpdatePolicyLabels();ApplyAppearance();
                StatusText.Text = invoice.Status;SetEditorState();
                CustomerCombo.SelectedItem = customers.FirstOrDefault(x => x.Id == invoice.CustomerId);
                if (CustomerCombo.SelectedItem == null) CustomerCombo.Text = invoice.CustomerName;
                DiscountBox.Text = Number(invoice.Options.DiscountMode=="percent"?invoice.Options.DiscountValue:invoice.DiscountAmount);
                ExtraCostBox.Text = invoice.ExtraCost.ToString(CultureInfo.InvariantCulture);
                NotesBox.Text = invoice.Notes ?? "";
                if (invoice.Options?.Kind == "purchase")
                    ClearInvoiceVehicleDriverFields();
                else
                {
                    InvoiceVehiclePlateControl.Plate = invoice.Options?.VehiclePlate ?? "";
                    SetDriverContactFields(invoice.Options?.DriverName, invoice.Options?.DriverPhone);
                    RestoreDriverContactForInvoice();
                }
                InvoiceDestinationCityBox.Text = invoice.Options?.DestinationCity ?? "";
                RoundingCombo.SelectedItem = RoundingCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(x =>
                    Convert.ToString(x.Tag, CultureInfo.InvariantCulture) == invoice.RoundingUnit.ToString(CultureInfo.InvariantCulture));
                RoundingDirectionCombo.SelectedItem = RoundingDirectionCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(x =>
                    Convert.ToString(x.Tag, CultureInfo.InvariantCulture) == (invoice.RoundingDirection ?? "nearest"));
            }
            finally { loadingInvoice = previousLoadingInvoice; }
            if (!previousLoadingInvoice)
            {
                ApplyCalc();
                RefreshTotals();
                LoadInvoiceWeighbridgeRows();
                LoadInvoiceBankTransactions();
            }
            MarkInvoiceDraftBaseline(true);
        }

        private void Archive_Click(object sender, RoutedEventArgs e) => InvoiceBook_Click(sender, e);

        private void Customers_Click(object sender, RoutedEventArgs e)
        {
            ShowSettingsHub(0,0);
            LoadCustomers();
        }

        private void Products_Click(object sender, RoutedEventArgs e)
        {
            ShowSettingsHub(0,3);
        }

        private void PaymentsSetup_Click(object sender, RoutedEventArgs e)
        {
            ShowSettingsHub(0,5);
            PaymentMethods.Reload();
            BankMethods.Reload();
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            ShowSettingsHub(0);
        }
    }
}


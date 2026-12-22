using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
using MazandashtInvoiceStudio.Views;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private sealed class MonthlyBookSummary
        {
            internal int Year, Month;
            internal string Currency;
            internal int PurchaseInvoiceCount, MiscPurchaseCount, SaleCount, DraftCount, UnknownCount;
            internal decimal PurchaseInvoices, MiscPurchases, Sales, Paid, Received, Receivables, Payables;
            internal decimal GrossWeight, WeightBeforeLoss, LossWeight, NetWeight;
            internal long Baskets;
            internal DateTime SortDate;
        }

        private void RegistrationHub_Click(object sender, RoutedEventArgs e) => OpenRegistrationHubAt(0);

        private void OpenRegistrationHubAt(int selectedTab)
        {
            var tabs = new TabControl { Name = "RegistrationWorkflowTabs" };
            tabs.Items.Add(Tab("ثبت روزانه", BuildRegistrationEntries()));
            tabs.Items.Add(Tab("ورود از فایل", BuildRegistrationImports()));
            tabs.Items.Add(Tab("اطلاعات مرجع", BuildRegistrationReference()));
            tabs.SelectedIndex = Math.Max(0, Math.Min(selectedTab, tabs.Items.Count - 1));
            ShowInline(tabs, "مرکز ثبت و ورود داده");
        }

        private FrameworkElement BuildRegistrationEntries()
        {
            var root = new DockPanel { Margin = new Thickness(16) };
            var heading = new StackPanel { Margin = new Thickness(4, 2, 4, 14) };
            heading.Children.Add(BookHeading("ثبت روزانه و ورود داده", "همهٔ مسیرهای ثبت عملیاتی از این بخش در دسترس‌اند؛ هر سند در دفتر مستقل و قابل بازبینی نگهداری می‌شود."));
            DockPanel.SetDock(heading, Dock.Top);
            root.Children.Add(heading);

            var actions = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 8) };
            actions.Children.Add(RegistrationCard("فاکتور فروش", "ثبت وزن، اقلام، دریافت و صدور فاکتور فروش.", "IconInvoice", () => StartInvoiceEntry("sale")));
            actions.Children.Add(RegistrationCard("فاکتور خرید", "ثبت خرید از فروشنده، پرداخت‌ها و پیوندهای باسکول.", "IconAdd", () => StartInvoiceEntry("purchase")));
            if (UserSecurityService.HasPermission(AppPermission.ViewMiscPurchases))
                actions.Children.Add(RegistrationCard("خرید متفرقه", "ثبت و صدور سند تک‌شرح برای هزینه‌های خارج از فاکتور کالا.", "IconBasket", () => OpenMiscPurchaseWindow(null)));
            if (UserSecurityService.HasPermission(AppPermission.ViewWeighbridgeLedger))
                actions.Children.Add(RegistrationCard("دفتر عملیاتی باسکول",
                    UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger)
                        ? "مشاهده و ثبت دستی ردیف‌های دفتر مستقل باسکول."
                        : "مشاهدهٔ فقط‌خواندنی دفتر مستقل باسکول.",
                    "IconJournal", () => ShowInline(WeighbridgeTemplateEditor(), "دفتر باسکول و ثبت وزن")));
            actions.Children.Add(RegistrationCard("یادآوری و پیگیری", "ثبت موعد شمسی و ساعت محلی برای پیگیری عملیات.", "IconInfo", () => OpenReminders_Click(this, new RoutedEventArgs())));
            if (UserSecurityService.HasPermission(AppPermission.ManageBankLedger))
                actions.Children.Add(RegistrationCard("تراکنش مالی و بانکی", "ثبت دستی تراکنش یا ورود گردش بانک؛ پرداخت فاکتور خودکار ساخته نمی‌شود.", "IconBank", () => OpenFinancialBankBook(1)));
            if (UserSecurityService.HasPermission(AppPermission.ViewBasketLedger))
                actions.Children.Add(RegistrationCard("خرید و جابه‌جایی سبد", "ثبت تعداد و فیِ خرید واقعی سبد یا تحویل/دریافت آن؛ سبد حمل میوه جداست.", "IconBasket", () => BasketLedger_Click(this, new RoutedEventArgs())));
            if (UserSecurityService.HasPermission(AppPermission.ViewEmployees))
                actions.Children.Add(RegistrationCard("اطلاعات کارکنان", "ثبت و به‌روزرسانی مشخصات، سمت، استخدام و حقوق پایه.", "IconPeople", () => EmployeeBook_Click(this, new RoutedEventArgs())));
            if (UserSecurityService.HasPermission(AppPermission.ViewEmployeeLedger))
                actions.Children.Add(RegistrationCard("دفتر کارکرد کارکنان", "مدیریت گروه و نرخ، ثبت نفرروز و اضافه‌کاری، پرداخت‌ها و خلاصهٔ ماهانه.", "IconPeople", () => EmployeeWorkLedger_Click(this, new RoutedEventArgs())));
            actions.Children.Add(RegistrationCard("طرف‌حساب‌ها و کاتالوگ", "تعریف حساب، نوع بار، سبد، محصول و زیرمجموعه‌ها در تنظیمات.", "IconSettings", () => ShowSettingsHub(0)));
            root.Children.Add(actions);
            var note = new Border
            {
                Background = BookBrush("#EEF5F0"), BorderBrush = BookBrush("#D3E3D9"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12), Padding = new Thickness(14), Margin = new Thickness(2, 8, 2, 2),
                Child = new TextBlock
                {
                    Text = "راهنما: ثبت روزانه برای سندهای تکی است؛ برای فایل‌های چندردیفی از زبانهٔ «ورود از فایل» استفاده کنید. تعریف محصول و زیرمجموعه‌ها در دفتر تنظیمات باقی می‌ماند.",
                    TextWrapping = TextWrapping.Wrap, Foreground = BookBrush("#40594D")
                }
            };
            root.Children.Add(note);
            return root;
        }

        private FrameworkElement BuildRegistrationImports()
        {
            var root = new DockPanel { Margin = new Thickness(16) };
            var heading = new StackPanel { Margin = new Thickness(4, 2, 4, 14) };
            heading.Children.Add(BookHeading("ورود گروهی و واردسازی", "پیش‌نمایش، نگاشت ستون‌ها و تأیید نهایی پیش از ثبت را از مسیرهای زیر انجام دهید."));
            DockPanel.SetDock(heading, Dock.Top);
            root.Children.Add(heading);
            var actions = new UniformGrid { Columns = 2 };
            if (UserSecurityService.HasPermission(AppPermission.ImportData))
            {
                actions.Children.Add(RegistrationCard("فاکتور و پرداخت", "ورود دسته‌ای اسناد و پرداخت‌ها با نگاشت صریح.", "IconInvoice", OpenFinancialImportFromSettings));
                actions.Children.Add(RegistrationCard("دفتر باسکول و دفتر بانک", "ورود چندشیتی و بازبینی کامل هر ردیف پیش از ثبت.", "IconBank", () => OpenLedgerFileImport(0)));
                actions.Children.Add(RegistrationCard("اطلاعات پایه، محصول و زیرمجموعه", "ورود فایل کاتالوگ، طرف‌حساب، بانک و روش پرداخت.", "IconSettings", () => ShowSettingsHub(4)));
            }
            if (UserSecurityService.HasPermission(AppPermission.ImportBasketLedger))
                actions.Children.Add(RegistrationCard("گردش سبد", "ورود CSV/XLSX به دفتر گردش سبد و بررسی تکراری‌ها.", "IconBasket", () => BasketLedger_Click(this, new RoutedEventArgs())));
            if (actions.Children.Count == 0)
                actions.Children.Add(RegistrationCard("دسترسی واردسازی", "برای این حساب مجوز واردسازی فعال نیست؛ با مدیر سامانه تماس بگیرید.", "IconInfo", () => { }));
            root.Children.Add(actions);
            return root;
        }

        private FrameworkElement BuildRegistrationReference()
        {
            var root = new StackPanel { Margin = new Thickness(20) };
            root.Children.Add(BookHeading("تعریف‌های مرجع در تنظیمات", "برای جلوگیری از تکثیر نام‌ها، محصولات و زیرمجموعه‌ها در یک کاتالوگ واحد نگهداری می‌شوند."));
            root.Children.Add(RegistrationCard("بازکردن دفتر تنظیمات", "حساب اشخاص، نوع بار، سبد، محصول، بانک، روش پرداخت، محاسبات و پشتیبان.", "IconSettings", () => ShowSettingsHub(0)));
            root.Children.Add(new TextBlock
            {
                Text = "محصول کامل از ترکیب نوع بار و سبد ساخته می‌شود. اطلاعات پایهٔ موجود هنگام ثبت فاکتور قابل انتخاب است؛ تغییر کاتالوگ، ردیف‌های ثبت‌شدهٔ قبلی را بازنویسی نمی‌کند.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 12, 8, 4), Foreground = BookBrush("#506B5D")
            });
            return root;
        }

        private Brush IconPlateBackground(string iconKey)
        {
            string resourceKey;
            switch (iconKey)
            {
                case "IconInvoice": resourceKey = "IconInvoiceBackground"; break;
                case "IconAdd":
                case "IconImport":
                case "IconJournal": resourceKey = "IconEntryBackground"; break;
                case "IconBank":
                case "IconMoney":
                case "IconCurrency": resourceKey = "IconFinanceBackground"; break;
                case "IconBasket":
                case "IconProduct":
                case "IconCitrus": resourceKey = "IconPurchaseBackground"; break;
                case "IconPeople": resourceKey = "IconPeopleBackground"; break;
                case "IconSettings": resourceKey = "IconSettingsBackground"; break;
                case "IconInfo": resourceKey = "IconHelpBackground"; break;
                default: resourceKey = "IconDashboardBackground"; break;
            }
            return (Brush)FindResource(resourceKey);
        }

        private Button RegistrationCard(string title, string description, string iconKey, Action action)
        {
            var icon = new Border
            {
                Width = 48, Height = 48, CornerRadius = new CornerRadius(14), Background = IconPlateBackground(iconKey),
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 12, 0),
                Child = new Image { Source = FindResource(iconKey) as ImageSource, Width = 25, Height = 25, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            copy.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = BookBrush("#174B3D"), TextWrapping = TextWrapping.Wrap });
            copy.Children.Add(new TextBlock { Text = description, FontSize = 12, Foreground = BookBrush("#5C7166"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            var content = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, Margin = new Thickness(12) };
            content.Children.Add(icon);
            content.Children.Add(copy);
            var button = new Button
            {
                Content = new Border { Child = content, Background = Brushes.White, BorderBrush = BookBrush("#D8E6DD"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14) },
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), Margin = new Thickness(5),
                MinHeight = 88, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            AutomationProperties.SetName(button, title + "؛ " + description);
            button.Click += (sender, args) => action?.Invoke();
            return button;
        }

        private void StartInvoiceEntry(string kind)
        {
            if (!UserSecurityService.HasPermission(AppPermission.EditInvoices))
            {
                UiNotice.Show("این حساب اجازهٔ ثبت فاکتور را ندارد.", "دسترسی محدود");
                return;
            }
            if (TryNewInvoice(kind))
            {
                ShowInvoiceEditor();
                CustomerCombo.Focus();
            }
        }

        private void EmployeeBook_Click(object sender, RoutedEventArgs e)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ViewEmployees))
            {
                if (UserSecurityService.HasPermission(AppPermission.ViewEmployeeLedger))
                {
                    EmployeeWorkLedger_Click(sender, e);
                    return;
                }
                UiNotice.Show("این حساب اجازهٔ مشاهدهٔ دفتر کارکنان را ندارد.", "دسترسی محدود");
                return;
            }
            try { ShowInlineWindow(new EmployeeDirectoryView()); }
            catch (Exception ex) { UiNotice.Show("دفتر کارکنان باز نشد: " + ex.Message, "خطای دفتر"); }
        }

        private void EmployeeWorkLedger_Click(object sender, RoutedEventArgs e)
        {
            App.SetSmokeProgress("UI smoke: employee ledger menu handler: checking access");
            if (!UserSecurityService.HasPermission(AppPermission.ViewEmployeeLedger))
            {
                UiNotice.Show("این حساب اجازهٔ مشاهدهٔ دفتر کارکرد کارکنان را ندارد.", "دسترسی محدود");
                return;
            }
            try
            {
                App.SetSmokeProgress("UI smoke: employee ledger menu handler: constructing view");
                var view = new EmployeeWorkLedgerView();
                App.SetSmokeProgress("UI smoke: employee ledger menu handler: showing view");
                ShowInlineWindow(view);
                App.SetSmokeProgress("UI smoke: employee ledger menu handler: show returned");
            }
            catch (Exception ex) { UiNotice.Show("دفتر کارکرد کارکنان باز نشد: " + ex.Message, "خطای دفتر"); }
        }

        private void OpenLedgerFileImport(int destination)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ImportData))
            {
                UiNotice.Show("این حساب اجازهٔ واردسازی اطلاعات را ندارد.", "دسترسی محدود");
                return;
            }
            ShowSettingsHub(4);
            if (!(InlineContent.Content is TabControl settings) || settings.Items.Count <= 4 || !(((TabItem)settings.Items[4]).Content is TabControl transfer) || transfer.Items.Count <= 2) return;
            transfer.SelectedIndex = 2;
            if (((TabItem)transfer.Items[2]).Content is FrameworkElement importRoot)
            {
                ComboBox destinationChoice = FindNamedCombo(importRoot, "LedgerImportDestinationChoice");
                if (destinationChoice != null) destinationChoice.SelectedIndex = destination;
            }
        }

        private static ComboBox FindNamedCombo(DependencyObject root, string name)
        {
            if (root == null) return null;
            if (root is ComboBox combo && combo.Name == name) return combo;
            foreach (DependencyObject child in System.Windows.LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                ComboBox found = FindNamedCombo(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private void InvoiceBook_Click(object sender, RoutedEventArgs e) => OpenInvoiceBookAt(0);

        private void OpenInvoiceBookAt(int selectedTab)
        {
            App.SetSmokeProgress("UI smoke: invoice book: checking access");
            if (!UserSecurityService.HasPermission(AppPermission.ViewInvoices))
            {
                UiNotice.Show("این حساب اجازهٔ مشاهدهٔ دفتر فاکتور را ندارد.", "دسترسی محدود");
                return;
            }
            App.SetSmokeProgress("UI smoke: invoice book: loading shared ledger snapshot");
            OperationalSnapshot snapshot = OperationalLedger.Read(true, true);
            App.SetSmokeProgress("UI smoke: invoice book: shared snapshot ready; building invoice register");
            var invoiceRegister = BuildInvoiceRegister(false, snapshot);
            App.SetSmokeProgress("UI smoke: invoice book: register ready; building analysis");
            var invoiceAnalysis = BuildOperationsAnalysis(false, false, snapshot);
            App.SetSmokeProgress("UI smoke: invoice book: analysis ready; assembling tabs");
            var tabs = new TabControl { Name = "InvoiceBookTabs" };
            tabs.Items.Add(Tab("فهرست فاکتورها", invoiceRegister));
            tabs.Items.Add(Tab("گزارش و تحلیل", invoiceAnalysis));
            tabs.SelectedIndex = Math.Max(0, Math.Min(selectedTab, tabs.Items.Count - 1));
            App.SetSmokeProgress("UI smoke: invoice book: displaying tabs");
            ShowInline(tabs, "دفتر فاکتور · فهرست، گزارش و تحلیل اسناد");
            App.SetSmokeProgress("UI smoke: invoice book: display complete");
        }

        private void PurchaseBook_Click(object sender, RoutedEventArgs e) => OpenPurchaseBookAt(0);

        private void OpenPurchaseBookAt(int selectedSection)
        {
            var tabs = new TabControl { Name = "PurchaseBookTabs" };
            int analysisIndex = -1;
            if (UserSecurityService.HasPermission(AppPermission.ViewInvoices))
                tabs.Items.Add(Tab("فاکتورهای خرید", BuildInvoiceRegister(true)));
            if (UserSecurityService.HasPermission(AppPermission.ViewMiscPurchases))
                tabs.Items.Add(Tab("خرید متفرقه", new MiscellaneousPurchaseView()));
            if (UserSecurityService.HasPermission(AppPermission.ViewBasketLedger))
            {
                var basketBook = new BasketLedgerWindow();
                basketBook.Closed += (closeSender, closeArgs) => InlineClose_Click(closeSender, new RoutedEventArgs());
                tabs.Items.Add(Tab("گردش سبد و فروشندگان", basketBook));
            }
            if (UserSecurityService.HasPermission(AppPermission.ViewReports))
            {
                analysisIndex = tabs.Items.Count;
                tabs.Items.Add(Tab("تحلیل خرید", BuildOperationsAnalysis(true, true)));
            }
            if (tabs.Items.Count == 0)
            {
                UiNotice.Show("این حساب به دفاتر خرید دسترسی ندارد.", "دسترسی محدود");
                return;
            }
            tabs.SelectedIndex = selectedSection == 1 && analysisIndex >= 0 ? analysisIndex : 0;
            ShowInline(tabs, "دفتر خرید · فاکتور، خرید متفرقه، سبد و تحلیل");
        }

        private void FinancialBankBook_Click(object sender, RoutedEventArgs e)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ViewReports) && !UserSecurityService.HasPermission(AppPermission.ManageBankLedger))
            {
                UiNotice.Show("این حساب اجازهٔ مشاهدهٔ دفتر مالی و بانک را ندارد.", "دسترسی محدود");
                return;
            }
            OpenFinancialBankBook(0);
        }

        private void OpenFinancialBankBook(int selectedTab)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ViewReports) &&
                !UserSecurityService.HasPermission(AppPermission.ManageBankLedger))
            {
                UiNotice.Show("این حساب اجازهٔ مشاهدهٔ دفتر مالی و بانک را ندارد.", "دسترسی محدود");
                return;
            }
            var tabs = new TabControl { Name = "FinancialBankBookTabs" };
            tabs.Items.Add(Tab("دفتر روزنامه", BuildJournalPage()));
            if (UserSecurityService.HasPermission(AppPermission.ManageBankLedger))
                tabs.Items.Add(Tab("تراکنش‌های بانکی", BankLedgerManager()));
            if (UserSecurityService.HasPermission(AppPermission.ViewReports))
                tabs.Items.Add(Tab("تحلیل مالی و مانده‌ها", BuildFinancialAnalysis()));
            if (UserSecurityService.HasPermission(AppPermission.ManageBankLedger))
                tabs.Items.Add(Tab("تحلیل گردش بانک", BuildBankAnalysis()));
            tabs.SelectedIndex = Math.Max(0, Math.Min(selectedTab, tabs.Items.Count - 1));
            ShowInline(tabs, "دفتر مالی و بانک · روزنامه، گردش بانکی و تحلیل مانده");
        }

        private FrameworkElement BuildInvoiceRegister(bool purchaseOnly, OperationalSnapshot snapshot = null)
        {
            var root = new DockPanel { Margin = new Thickness(12) };
            var top = new StackPanel { Margin = new Thickness(2, 0, 2, 8) };
            top.Children.Add(BookHeading(purchaseOnly ? "فاکتورهای خرید" : "دفتر فاکتورها",
                "فهرست یکپارچهٔ پیش‌نویس و سند صادرشده؛ پرداخت‌های قدیمی در ماندهٔ فعلی اثر دارند اما بدون مدرک مبدأ، تأییدشده تلقی نمی‌شوند."));
            var filters = new WrapPanel { Margin = new Thickness(0, 7, 0, 4), VerticalAlignment = VerticalAlignment.Center };
            var search = new TextBox { Name = purchaseOnly ? "PurchaseInvoiceSearchBox" : "InvoiceBookSearchBox", Width = 220, Margin = new Thickness(3), ToolTip = "جست‌وجوی شماره، طرف حساب یا نوع سند" };
            var kind = Choice(purchaseOnly ? new[] { "فقط خرید" } : new[] { "همهٔ انواع", "فروش", "خرید", "نامشخص" });
            kind.SelectedIndex = 0;
            kind.Visibility = purchaseOnly ? Visibility.Collapsed : Visibility.Visible;
            var currency = Choice(new[] { "همهٔ واحدها", "تومان", "ریال" });
            var status = Choice(new[] { "همهٔ وضعیت‌ها", "پیش‌نویس", "صادرشده" });
            var from = new TextBox { Width = 112, Margin = new Thickness(3), ToolTip = "از تاریخ شمسی یا میلادی" };
            var to = new TextBox { Width = 112, Margin = new Thickness(3), ToolTip = "تا تاریخ شمسی یا میلادی" };
            var refresh = new Button { Content = "بازخوانی", Margin = new Thickness(3) };
            var open = new Button { Content = "بازکردن سند منتخب", Margin = new Thickness(3) };
            var newSale = new Button { Content = "＋ فاکتور فروش", Margin = new Thickness(3) };
            var newPurchase = new Button { Content = "＋ فاکتور خرید", Margin = new Thickness(3) };
            var sync = new Button { Content = "همگام‌سازی Excel", Margin = new Thickness(3), ToolTip = "بازسازی آرشیو کمکی از منبع اصلی SQLite" };
            foreach (FrameworkElement element in new FrameworkElement[] { search, kind, currency,
                new TextBlock { Text = "از", VerticalAlignment = VerticalAlignment.Center }, from,
                new TextBlock { Text = "تا", VerticalAlignment = VerticalAlignment.Center }, to, status, refresh, open, newSale, newPurchase, sync }) filters.Children.Add(element);
            if (purchaseOnly) { newSale.Visibility = Visibility.Collapsed; }
            top.Children.Add(filters);
            var summary = Label("در حال آماده‌سازی گزارش…");
            top.Children.Add(summary);
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);

            DataTable source = BuildInvoiceRegisterTable(purchaseOnly, snapshot);
            var grid = CreateBookGrid(purchaseOnly ? "PurchaseInvoiceBookGrid" : "InvoiceBookGrid");
            grid.ItemsSource = source.DefaultView;
            root.Children.Add(grid);

            Action load = () =>
            {
                try
                {
                    DateTime? start = string.IsNullOrWhiteSpace(from.Text) ? (DateTime?)null : FinancialImport.ParseDate(from.Text);
                    DateTime? end = string.IsNullOrWhiteSpace(to.Text) ? (DateTime?)null : FinancialImport.ParseDate(to.Text);
                    if (start.HasValue && end.HasValue && start.Value.Date > end.Value.Date) throw new FormatException("تاریخ آغاز بعد از پایان است.");
                    string needle = search.Text.Trim();
                    string selectedKind = purchaseOnly ? "خرید" : Convert.ToString(kind.SelectedItem);
                    string selectedCurrency = Convert.ToString(currency.SelectedItem);
                    string selectedStatus = Convert.ToString(status.SelectedItem);
                    var filtered = source.Clone();
                    foreach (DataRow row in source.Rows)
                    {
                        DateTime date = (DateTime)row["تاریخ مرتب‌سازی"];
                        bool matches = (selectedKind == "همهٔ انواع" || selectedKind == "فقط خرید" || Convert.ToString(row["نوع"]) == selectedKind) &&
                            (selectedCurrency == "همهٔ واحدها" || Convert.ToString(row["واحد پول"]) == selectedCurrency) &&
                            (selectedStatus == "همهٔ وضعیت‌ها" || Convert.ToString(row["وضعیت"]) == selectedStatus) &&
                            (!start.HasValue || date.Date >= start.Value.Date) && (!end.HasValue || date.Date <= end.Value.Date) &&
                            (needle.Length == 0 || new[] { "شماره فاکتور", "طرف حساب", "نوع", "وضعیت" }.Any(column => Convert.ToString(row[column]).IndexOf(needle, StringComparison.CurrentCultureIgnoreCase) >= 0));
                        if (matches) filtered.ImportRow(row);
                    }
                    filtered.DefaultView.Sort = "[تاریخ مرتب‌سازی] DESC, [شماره فاکتور] DESC";
                    grid.ItemsSource = filtered.DefaultView;
                    var currencySummary = filtered.Rows.Cast<DataRow>().GroupBy(row => Convert.ToString(row["واحد پول"]))
                        .OrderBy(group => group.Key, StringComparer.CurrentCulture)
                        .Select(group => group.Key + " · مبلغ " + JournalMoney(group.Sum(row => (decimal)row["مبلغ نهایی"])) +
                            " · پرداخت منظورشده در مانده " + JournalMoney(group.Sum(row => (decimal)row["پرداخت منظورشده در مانده"])) +
                            " · مانده " + JournalMoney(group.Sum(row => (decimal)row["مانده"]))).ToArray();
                    summary.Text = PersianText.Digits(filtered.Rows.Count.ToString(CultureInfo.InvariantCulture)) + " سند در فیلتر فعلی" +
                        (currencySummary.Length == 0 ? " · هنوز سندی ثبت نشده است." : " · " + string.Join("   |   ", currencySummary)) +
                        " · جمع واحدهای پول با یکدیگر ترکیب نمی‌شود.";
                }
                catch (Exception ex) { summary.Text = "فیلتر نامعتبر است: " + ex.Message; }
            };
            search.TextChanged += (sender, args) => load();
            kind.SelectionChanged += (sender, args) => load();
            currency.SelectionChanged += (sender, args) => load();
            status.SelectionChanged += (sender, args) => load();
            from.LostFocus += (sender, args) => load();
            to.LostFocus += (sender, args) => load();
            refresh.Click += (sender, args) =>
            {
                try { source = BuildInvoiceRegisterTable(purchaseOnly); load(); }
                catch (Exception ex) { summary.Text = "بازخوانی انجام نشد: " + ex.Message; }
            };
            Action openSelected = () =>
            {
                if (!(grid.SelectedItem is DataRowView selected)) { summary.Text = "ابتدا یک فاکتور را انتخاب کنید."; return; }
                try { OpenStoredInvoice(Convert.ToString(selected["شناسه یکتا"])); }
                catch (Exception ex) { summary.Text = "سند باز نشد: " + ex.Message; }
            };
            open.Click += (sender, args) => openSelected();
            grid.MouseDoubleClick += (sender, args) => openSelected();
            newSale.Click += (sender, args) => StartInvoiceEntry("sale");
            newPurchase.Click += (sender, args) => StartInvoiceEntry("purchase");
            sync.Click += (sender, args) =>
            {
                try { int count = ExcelArchive.RebuildAll(); UiNotice.Show(count + " فاکتور در آرشیو کمکی Excel همگام‌سازی شد.", "همگام‌سازی آرشیو"); }
                catch (Exception ex) { UiNotice.Show("همگام‌سازی آرشیو انجام نشد: " + ex.Message, "خطای آرشیو"); }
            };
            load();
            return root;
        }

        private DataTable BuildInvoiceRegisterTable(bool purchaseOnly, OperationalSnapshot snapshot = null)
        {
            var table = new DataTable();
            table.Columns.Add("شماره فاکتور"); table.Columns.Add("تاریخ شمسی"); table.Columns.Add("نوع"); table.Columns.Add("طرف حساب");
            table.Columns.Add("واحد پول"); table.Columns.Add("وزن خالص (کیلوگرم)", typeof(decimal)); table.Columns.Add("مبلغ نهایی", typeof(decimal));
            table.Columns.Add("پرداخت منظورشده در مانده", typeof(decimal)); table.Columns.Add("مانده", typeof(decimal)); table.Columns.Add("وضعیت");
            table.Columns.Add("شناسه یکتا"); table.Columns.Add("تاریخ مرتب‌سازی", typeof(DateTime));
            if (snapshot == null)
            {
                App.SetSmokeProgress("UI smoke: invoice register: loading operational ledger");
                snapshot = OperationalLedger.Read(true, false);
            }
            App.SetSmokeProgress("UI smoke: invoice register: ledger loaded (" + snapshot.Invoices.Count + " invoices); building rows");
            foreach (Invoice invoice in snapshot.Invoices.OrderByDescending(item => item.IssueDate).ThenByDescending(item => item.InvoiceNumber, StringComparer.Ordinal))
            {
                string kind = !IsKnownBookKind(invoice.Options) ? "نامشخص" : invoice.Options.Kind == "purchase" ? "خرید" : "فروش";
                if (purchaseOnly && kind != "خرید") continue;
                table.Rows.Add(invoice.InvoiceNumber, PersianText.Digits(JalaliDate.Format(invoice.IssueDate)), kind, invoice.CustomerName ?? "",
                    invoice.Options.Currency, invoice.NetWeight, invoice.Total, invoice.Paid, invoice.Balance, invoice.Status, invoice.Uid, invoice.IssueDate.Date);
            }
            App.SetSmokeProgress("UI smoke: invoice register: rows ready (" + table.Rows.Count + ")");
            return table;
        }

        private FrameworkElement BuildOperationsAnalysis(bool purchaseOnly, bool includeMiscellaneous, OperationalSnapshot snapshot = null)
        {
            if (snapshot == null)
            {
                App.SetSmokeProgress("UI smoke: operations analysis: loading operational ledger");
                snapshot = OperationalLedger.Read(true, true);
            }
            App.SetSmokeProgress("UI smoke: operations analysis: ledger ready; building monthly summary");
            DataTable monthly = BuildMonthlyOperationsTable(snapshot, purchaseOnly, includeMiscellaneous);
            App.SetSmokeProgress("UI smoke: operations analysis: monthly summary ready; building product volume table");
            DataTable products = BuildProductVolumeTable(snapshot);
            App.SetSmokeProgress("UI smoke: operations analysis: summary tables ready; building report pages");
            var tabs = new TabControl { Name = purchaseOnly ? "PurchaseAnalysisTabs" : "InvoiceAnalysisTabs" };
            var monthlyPage = new DockPanel { Margin = new Thickness(12) };
            var monthlyHeading = new StackPanel { Margin = new Thickness(2, 0, 2, 8) };
            monthlyHeading.Children.Add(BookHeading(purchaseOnly ? "تحلیل ماهانهٔ خرید" : "تحلیل ماهانهٔ فاکتورها",
                "دوره بر اساس تاریخ صدور سند است؛ مبالغ هر واحد پول جدا می‌مانند و پیش‌نویس‌ها وارد جمع قطعی نمی‌شوند. پرداخت/دریافت همان مبلغ منظورشده در ماندهٔ سند است؛ وضعیت‌های قدیمی باید با مدرک مبدأ تطبیق شوند."));
            DockPanel.SetDock(monthlyHeading, Dock.Top); monthlyPage.Children.Add(monthlyHeading);
            monthlyPage.Children.Add(CreateBookGrid(purchaseOnly ? "PurchaseMonthlyAnalysisGrid" : "InvoiceMonthlyAnalysisGrid", monthly.DefaultView));
            tabs.Items.Add(Tab("جمع ماهانه و مانده‌ها", monthlyPage));
            if (!purchaseOnly || includeMiscellaneous)
            {
                var productPage = new DockPanel { Margin = new Thickness(12) };
                var productHeading = new StackPanel { Margin = new Thickness(2, 0, 2, 8) };
                productHeading.Children.Add(BookHeading("تحلیل حجم خرید به تفکیک محصول و سبد",
                    "فقط فاکتورهای خرید صادرشده محاسبه می‌شوند؛ وزن ناخالص ثبت‌شده (لزوماً پیوند باسکول ندارد)، وزن پیش از افت، افت محاسبه‌شده از ردیف، وزن خالص و تعداد سبد جدا هستند."));
                DockPanel.SetDock(productHeading, Dock.Top); productPage.Children.Add(productHeading);
                productPage.Children.Add(CreateBookGrid(purchaseOnly ? "PurchaseProductAnalysisGrid" : "InvoiceProductAnalysisGrid", products.DefaultView));
                tabs.Items.Add(Tab("محصول و سبد", productPage));
            }
            if (!purchaseOnly)
            {
                App.SetSmokeProgress("UI smoke: operations analysis: building sales product report");
                tabs.Items.Add(Tab("گزارش فروش کالا", BuildSalesProductAnalysis(snapshot)));
                App.SetSmokeProgress("UI smoke: operations analysis: sales product report ready");
            }
            App.SetSmokeProgress("UI smoke: operations analysis: all report pages ready");
            return tabs;
        }

        private FrameworkElement BuildSalesProductAnalysis(OperationalSnapshot initialSnapshot)
        {
            OperationalSnapshot snapshot = initialSnapshot ?? throw new ArgumentNullException(nameof(initialSnapshot));
            DataTable available = SalesProductReportBuilder.BuildTable(snapshot);
            var root = new DockPanel { Margin = new Thickness(12) };
            var top = new StackPanel { Margin = new Thickness(2, 0, 2, 8) };
            top.Children.Add(BookHeading("فروش قطعی بر پایهٔ نوع محصول، گرید و بسته‌بندی",
                "فقط فاکتورهای فروش صادرشده یا ارسال‌شده برای چاپ وارد می‌شوند. گرید از فیلد مستقل ردیف فاکتور خوانده می‌شود؛ مقدار خالی «ثبت‌نشده» است. جدول وزن ناخالص ثبت‌شده، وزن پیش از افت، افت و وزن خالص قابل فروش را جدا می‌کند؛ وزن ناخالص الزاماً پیوند باسکول ندارد. مبلغ، جمع مبلغ ردیف‌های کالا است و تخفیف یا هزینهٔ سطح فاکتور به ردیف‌ها سرشکن نمی‌شود."));
            var filters = new WrapPanel { Margin = new Thickness(0, 7, 0, 4), VerticalAlignment = VerticalAlignment.Center };
            var from = new TextBox { Name = "SalesProductFromDate", Width = 112, Margin = new Thickness(3), ToolTip = "از تاریخ شمسی یا میلادی" };
            var to = new TextBox { Name = "SalesProductToDate", Width = 112, Margin = new Thickness(3), ToolTip = "تا تاریخ شمسی یا میلادی" };
            var currency = Choice(SalesProductReportChoices(available, "واحد پول", "همهٔ واحدها"));
            var productType = Choice(SalesProductReportChoices(available, "نوع محصول / بار", "همهٔ انواع محصول"));
            var grade = Choice(SalesProductReportChoices(available, "گرید / درجه", "همهٔ گریدها"));
            var packaging = Choice(SalesProductReportChoices(available, "بسته‌بندی", "همهٔ بسته‌بندی‌ها"));
            var apply = new Button { Content = "اعمال فیلتر", Margin = new Thickness(3) };
            var refresh = new Button { Content = "بازخوانی فروش", Margin = new Thickness(3) };
            var printConsumption = new Button { Content = "چاپ مصرف سبد به تفکیک نوع", Margin = new Thickness(3) };
            foreach (FrameworkElement element in new FrameworkElement[]
            {
                new TextBlock { Text = "از", VerticalAlignment = VerticalAlignment.Center }, from,
                new TextBlock { Text = "تا", VerticalAlignment = VerticalAlignment.Center }, to,
                currency, productType, grade, packaging, apply, refresh, printConsumption
            }) filters.Children.Add(element);
            top.Children.Add(filters);
            var summary = Label("فقط فروش‌های قطعی در گزارش هستند؛ پیش‌نویس‌ها و خریدها جدا می‌مانند.");
            top.Children.Add(summary);
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);

            var grid = CreateBookGrid("SalesProductGradePackagingGrid", available.DefaultView);
            var basketGrid = CreateBookGrid("SalesBasketConsumptionByTypeGrid", SalesProductReportBuilder.BuildBasketConsumptionTable(snapshot).DefaultView);
            var reportTabs = new TabControl { Name = "SalesProductReportTabs" };
            reportTabs.Items.Add(Tab("جزئیات فروش · نوع محصول / گرید / بسته‌بندی", grid));
            reportTabs.Items.Add(Tab("مصرف سبد به تفکیک نوع", basketGrid));
            root.Children.Add(reportTabs);
            DataTable currentBasketConsumption = SalesProductReportBuilder.BuildBasketConsumptionTable(snapshot);
            DateTime? currentFromDate = null, currentToDate = null;
            string currentCurrency = "همهٔ واحدها", currentProductType = "همهٔ انواع محصول";
            string currentGrade = "همهٔ گریدها", currentPackaging = "همهٔ بسته‌بندی‌ها";
            bool currentFilterValid = true;

            Action load = () =>
            {
                currentFilterValid = false;
                try
                {
                    DateTime? startDate = string.IsNullOrWhiteSpace(from.Text) ? (DateTime?)null : FinancialImport.ParseDate(from.Text);
                    DateTime? endDate = string.IsNullOrWhiteSpace(to.Text) ? (DateTime?)null : FinancialImport.ParseDate(to.Text);
                    if (startDate.HasValue && endDate.HasValue && startDate.Value.Date > endDate.Value.Date)
                        throw new FormatException("تاریخ آغاز بعد از پایان است.");
                    DataTable dated = SalesProductReportBuilder.BuildTable(snapshot, startDate, endDate, Convert.ToString(currency.SelectedItem));
                    var filtered = dated.Clone();
                    string selectedCurrency = Convert.ToString(currency.SelectedItem);
                    string selectedType = Convert.ToString(productType.SelectedItem);
                    string selectedGrade = Convert.ToString(grade.SelectedItem);
                    string selectedPackaging = Convert.ToString(packaging.SelectedItem);
                    currentFromDate = startDate; currentToDate = endDate;
                    currentCurrency = selectedCurrency; currentProductType = selectedType;
                    currentGrade = selectedGrade; currentPackaging = selectedPackaging;
                    foreach (DataRow row in dated.Rows)
                    {
                        if (selectedType != "همهٔ انواع محصول" && Convert.ToString(row["نوع محصول / بار"]) != selectedType) continue;
                        if (selectedGrade != "همهٔ گریدها" && Convert.ToString(row["گرید / درجه"]) != selectedGrade) continue;
                        if (selectedPackaging != "همهٔ بسته‌بندی‌ها" && Convert.ToString(row["بسته‌بندی"]) != selectedPackaging) continue;
                        filtered.ImportRow(row);
                    }
                    filtered.DefaultView.Sort = "[مبلغ فروش اقلام (بدون تخصیص تخفیف/هزینهٔ فاکتور)] DESC, [نوع محصول / بار] ASC, [گرید / درجه] ASC, [بسته‌بندی] ASC";
                    grid.ItemsSource = filtered.DefaultView;
                    currentBasketConsumption = SalesProductReportBuilder.BuildBasketConsumptionTable(snapshot, startDate, endDate,
                        selectedCurrency, selectedType, selectedGrade, selectedPackaging);
                    basketGrid.ItemsSource = currentBasketConsumption.DefaultView;
                    var totals = filtered.Rows.Cast<DataRow>().GroupBy(row => Convert.ToString(row["واحد پول"]))
                        .OrderBy(group => group.Key, StringComparer.CurrentCulture)
                        .Select(group => group.Key + " · ردیف فروش " + PersianText.Digits(group.Sum(row => (int)row["ردیف‌های فروش"]).ToString(CultureInfo.InvariantCulture)) +
                            " · سبد " + PersianText.Digits(group.Sum(row => (long)row["تعداد سبد"]).ToString(CultureInfo.InvariantCulture)) +
                            " · وزن خالص " + JournalMoney(group.Sum(row => (decimal)row["وزن خالص قابل فروش (کیلوگرم)"])) + " کیلوگرم" +
                            " · مبلغ اقلام " + JournalMoney(group.Sum(row => (decimal)row["مبلغ فروش اقلام (بدون تخصیص تخفیف/هزینهٔ فاکتور)"])) ).ToArray();
                    summary.Text = PersianText.Digits(filtered.Rows.Count.ToString(CultureInfo.InvariantCulture)) + " ترکیب نوع محصول / گرید / بسته‌بندی" +
                        (totals.Length == 0 ? "؛ در این فیلتر فروش قطعی ثبت نشده است." : " · " + string.Join("   |   ", totals)) +
                        " · مبالغ واحدهای پول با هم جمع نمی‌شوند؛ خلاصهٔ تعداد سبد به تفکیک نوع در زبانهٔ دوم است.";
                    currentFilterValid = true;
                }
                catch (Exception ex) { summary.Text = "فیلتر گزارش فروش معتبر نیست: " + ex.Message; }
            };
            Action refreshData = () =>
            {
                try
                {
                    snapshot = OperationalLedger.Read(true, true);
                    available = SalesProductReportBuilder.BuildTable(snapshot);
                    currency.ItemsSource = SalesProductReportChoices(available, "واحد پول", "همهٔ واحدها");
                    productType.ItemsSource = SalesProductReportChoices(available, "نوع محصول / بار", "همهٔ انواع محصول");
                    grade.ItemsSource = SalesProductReportChoices(available, "گرید / درجه", "همهٔ گریدها");
                    packaging.ItemsSource = SalesProductReportChoices(available, "بسته‌بندی", "همهٔ بسته‌بندی‌ها");
                    currency.SelectedIndex = productType.SelectedIndex = grade.SelectedIndex = packaging.SelectedIndex = 0;
                    load();
                }
                catch (Exception ex) { currentFilterValid = false; summary.Text = "بازخوانی گزارش فروش انجام نشد: " + ex.Message; }
            };
            apply.Click += (sender, args) => load();
            printConsumption.Click += (sender, args) =>
            {
                try
                {
                    load();
                    if (!currentFilterValid) throw new InvalidOperationException("ابتدا تاریخ و فیلترهای معتبر گزارش را اعمال یا بازخوانی کنید.");
                    FlowDocument document = SalesBasketConsumptionPrintDocument.Printable(currentBasketConsumption,
                        currentFromDate, currentToDate, currentCurrency, currentProductType, currentGrade, currentPackaging);
                    PrintFlowDocument(document, "Sales basket consumption by type");
                }
                catch (Exception ex) { UiNotice.Show(ex.Message, "چاپ گزارش مصرف سبد انجام نشد"); }
            };
            refresh.Click += (sender, args) => refreshData();
            currency.SelectionChanged += (sender, args) => load();
            productType.SelectionChanged += (sender, args) => load();
            grade.SelectionChanged += (sender, args) => load();
            packaging.SelectionChanged += (sender, args) => load();
            from.LostFocus += (sender, args) => load();
            to.LostFocus += (sender, args) => load();
            load();
            return root;
        }

        private static string[] SalesProductReportChoices(DataTable table, string column, string allLabel)
        {
            return new[] { allLabel }.Concat(table.Rows.Cast<DataRow>().Select(row => Convert.ToString(row[column]))
                .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.CurrentCulture)
                .OrderBy(value => value, StringComparer.CurrentCulture)).ToArray();
        }

        private static bool IsIssuedBookDocument(string status) =>
            string.Equals(status, "صادرشده", StringComparison.Ordinal) ||
            string.Equals(status, "ارسال‌شده برای چاپ", StringComparison.Ordinal);

        private static bool IsKnownBookKind(InvoiceOptions options) => options != null && !options.KindUnconfirmed &&
            (string.Equals(options.Kind, "purchase", StringComparison.Ordinal) || string.Equals(options.Kind, "sale", StringComparison.Ordinal));

        private DataTable BuildMonthlyOperationsTable(OperationalSnapshot snapshot, bool purchaseOnly, bool includeMiscellaneous)
        {
            var calendar = new PersianCalendar();
            var summaries = new Dictionary<string, MonthlyBookSummary>(StringComparer.Ordinal);
            Func<DateTime, string, MonthlyBookSummary> get = (date, currency) =>
            {
                int year = calendar.GetYear(date), month = calendar.GetMonth(date);
                string key = year.ToString("0000", CultureInfo.InvariantCulture) + "/" + month.ToString("00", CultureInfo.InvariantCulture) + "|" + currency;
                if (!summaries.TryGetValue(key, out MonthlyBookSummary summary))
                {
                    summary = new MonthlyBookSummary { Year = year, Month = month, Currency = currency,
                        SortDate = calendar.ToDateTime(year, month, 1, 0, 0, 0, 0) };
                    summaries.Add(key, summary);
                }
                return summary;
            };
            var invoiceByUid = new Dictionary<string, Invoice>(StringComparer.Ordinal);
            foreach (Invoice invoice in snapshot.Invoices)
            {
                invoiceByUid[invoice.Uid] = invoice;
                if (purchaseOnly && invoice.Options.Kind != "purchase") continue;
                MonthlyBookSummary summary = get(invoice.IssueDate, invoice.Options.Currency ?? "نامشخص");
                if (invoice.Status == "پیش‌نویس") { summary.DraftCount++; continue; }
                if (!IsIssuedBookDocument(invoice.Status)) continue;
                if (!IsKnownBookKind(invoice.Options)) { summary.UnknownCount++; continue; }
                if (invoice.Options.Kind == "purchase")
                {
                    summary.PurchaseInvoiceCount++;
                    summary.PurchaseInvoices += invoice.Total;
                    summary.Paid += invoice.Paid;
                    if (invoice.Balance < 0m) summary.Receivables += Math.Abs(invoice.Balance); else summary.Payables += invoice.Balance;
                }
                else
                {
                    summary.SaleCount++;
                    summary.Sales += invoice.Total;
                    summary.Received += invoice.Paid;
                    if (invoice.Balance > 0m) summary.Receivables += invoice.Balance; else summary.Payables += Math.Abs(invoice.Balance);
                }
            }
            if (includeMiscellaneous)
            {
                foreach (MiscellaneousPurchaseDocument document in snapshot.MiscellaneousPurchases)
                {
                    MonthlyBookSummary summary = get(document.IssueDate, document.Currency ?? "نامشخص");
                    if (!document.IsIssued) { summary.DraftCount++; continue; }
                    summary.MiscPurchaseCount++;
                    summary.MiscPurchases += document.Total;
                    summary.Paid += document.Paid;
                    if (document.Balance > 0m) summary.Payables += document.Balance;
                    else if (document.Balance < 0m) summary.Receivables += Math.Abs(document.Balance);
                }
            }
            foreach (ProductVolume volume in snapshot.Volumes.Values)
            {
                if (!invoiceByUid.TryGetValue(volume.InvoiceUid, out Invoice invoice) || !IsIssuedBookDocument(invoice.Status) ||
                    !IsKnownBookKind(invoice.Options) || invoice.Options.Kind != "purchase") continue;
                MonthlyBookSummary summary = get(invoice.IssueDate, invoice.Options.Currency ?? "نامشخص");
                summary.GrossWeight += volume.Gross;
                summary.WeightBeforeLoss += volume.WeightBeforeLoss;
                summary.LossWeight += volume.Loss;
                summary.NetWeight += volume.Net;
                summary.Baskets = checked(summary.Baskets + volume.Baskets);
            }

            var table = new DataTable();
            table.Columns.Add("ماه شمسی"); table.Columns.Add("واحد پول");
            table.Columns.Add("فاکتور خرید صادرشده", typeof(int)); table.Columns.Add("خرید متفرقه صادرشده", typeof(int));
            table.Columns.Add("فروش صادرشده", typeof(int)); table.Columns.Add("پیش‌نویس", typeof(int)); table.Columns.Add("نوع نامشخص", typeof(int));
            table.Columns.Add("مبلغ خرید فاکتوری", typeof(decimal)); table.Columns.Add("مبلغ خرید متفرقه", typeof(decimal)); table.Columns.Add("مبلغ فروش", typeof(decimal));
            table.Columns.Add("پرداخت منظورشده در مانده", typeof(decimal)); table.Columns.Add("دریافت منظورشده در مانده", typeof(decimal));
            table.Columns.Add("مطالبات", typeof(decimal)); table.Columns.Add("بدهی", typeof(decimal));
            table.Columns.Add("وزن ناخالص ثبت‌شدهٔ خرید (کیلوگرم)", typeof(decimal));
            table.Columns.Add("وزن پیش از افت خرید (کیلوگرم)", typeof(decimal));
            table.Columns.Add("افت محاسبه‌شدهٔ خرید (کیلوگرم)", typeof(decimal));
            table.Columns.Add("وزن خالص خرید (کیلوگرم)", typeof(decimal)); table.Columns.Add("تعداد سبد", typeof(long));
            table.Columns.Add("تاریخ مرتب‌سازی", typeof(DateTime));
            foreach (MonthlyBookSummary summary in summaries.Values.OrderByDescending(item => item.SortDate).ThenBy(item => item.Currency, StringComparer.CurrentCulture))
            {
                string month = PersianText.Digits(summary.Year.ToString("0000", CultureInfo.InvariantCulture) + "/" + summary.Month.ToString("00", CultureInfo.InvariantCulture));
                table.Rows.Add(month, summary.Currency, summary.PurchaseInvoiceCount, summary.MiscPurchaseCount, summary.SaleCount,
                    summary.DraftCount, summary.UnknownCount, summary.PurchaseInvoices, summary.MiscPurchases, summary.Sales, summary.Paid,
                    summary.Received, summary.Receivables, summary.Payables, summary.GrossWeight, summary.WeightBeforeLoss,
                    summary.LossWeight, summary.NetWeight, summary.Baskets, summary.SortDate);
            }
            table.DefaultView.Sort = "[تاریخ مرتب‌سازی] DESC, [واحد پول] ASC";
            return table;
        }

        private DataTable BuildProductVolumeTable(OperationalSnapshot snapshot)
        {
            var table = new DataTable();
            table.Columns.Add("محصول"); table.Columns.Add("سبد"); table.Columns.Add("فاکتورهای یکتا", typeof(int));
            table.Columns.Add("تعداد سبد", typeof(long)); table.Columns.Add("وزن ناخالص ثبت‌شده (کیلوگرم)", typeof(decimal));
            table.Columns.Add("وزن پیش از افت (کیلوگرم)", typeof(decimal));
            table.Columns.Add("افت محاسبه‌شده (کیلوگرم)", typeof(decimal)); table.Columns.Add("وزن خالص (کیلوگرم)", typeof(decimal));
            table.Columns.Add("میانگین خالص هر سبد", typeof(decimal));
            var validUids = new HashSet<string>(snapshot.Invoices.Where(invoice => IsIssuedBookDocument(invoice.Status) &&
                IsKnownBookKind(invoice.Options) && invoice.Options.Kind == "purchase").Select(invoice => invoice.Uid), StringComparer.Ordinal);
            foreach (var group in snapshot.Volumes.Values.Where(volume => validUids.Contains(volume.InvoiceUid))
                .GroupBy(volume => new { volume.ProductName, volume.BasketName })
                .OrderByDescending(group => group.Sum(volume => volume.Net)))
            {
                long baskets = group.Sum(volume => volume.Baskets);
                decimal gross = group.Sum(volume => volume.Gross), loss = group.Sum(volume => volume.Loss), net = group.Sum(volume => volume.Net);
                decimal weightBeforeLoss = group.Sum(volume => volume.WeightBeforeLoss);
                table.Rows.Add(group.Key.ProductName, group.Key.BasketName, group.Select(volume => volume.InvoiceUid).Distinct(StringComparer.Ordinal).Count(),
                    baskets, gross, weightBeforeLoss, loss, net, baskets > 0 ? net / baskets : 0m);
            }
            return table;
        }

        private FrameworkElement BuildFinancialAnalysis()
        {
            DataTable journal = PaymentJournal.Load(false);
            DataTable counterparties = new DataTable();
            counterparties.Columns.Add("واحد پول"); counterparties.Columns.Add("کد حساب"); counterparties.Columns.Add("طرف حساب");
            counterparties.Columns.Add("رویدادها", typeof(int)); counterparties.Columns.Add("بدهکار", typeof(decimal));
            counterparties.Columns.Add("بستانکار", typeof(decimal)); counterparties.Columns.Add("مانده بستانکار − بدهکار", typeof(decimal));
            counterparties.Columns.Add("مبلغ در انتظار", typeof(decimal));
            foreach (var group in journal.Rows.Cast<DataRow>().GroupBy(row => new
            {
                Currency = Convert.ToString(row["واحد پول"]), Code = Convert.ToString(row["کد حساب"]), Party = Convert.ToString(row["طرف حساب"])
            }).OrderBy(group => group.Key.Currency, StringComparer.CurrentCulture).ThenBy(group => group.Key.Party, StringComparer.CurrentCulture))
            {
                decimal debit = group.Sum(row => (decimal)row["بدهکار"]), credit = group.Sum(row => (decimal)row["بستانکار"]);
                counterparties.Rows.Add(group.Key.Currency, group.Key.Code, group.Key.Party, group.Count(), debit, credit, credit - debit,
                    group.Sum(row => (decimal)row["مبلغ در انتظار"]));
            }
            var calendar = new PersianCalendar();
            DataTable monthly = new DataTable();
            monthly.Columns.Add("ماه شمسی"); monthly.Columns.Add("واحد پول"); monthly.Columns.Add("رویدادها", typeof(int));
            monthly.Columns.Add("بدهکار", typeof(decimal)); monthly.Columns.Add("بستانکار", typeof(decimal));
            monthly.Columns.Add("مانده بستانکار − بدهکار", typeof(decimal)); monthly.Columns.Add("مبلغ در انتظار", typeof(decimal));
            monthly.Columns.Add("تاریخ مرتب‌سازی", typeof(DateTime));
            foreach (var group in journal.Rows.Cast<DataRow>().GroupBy(row =>
            {
                DateTime date = (DateTime)row["تاریخ مرتب‌سازی"];
                return new { Year = calendar.GetYear(date), Month = calendar.GetMonth(date), Currency = Convert.ToString(row["واحد پول"]) };
            }).OrderByDescending(group => group.Key.Year).ThenByDescending(group => group.Key.Month).ThenBy(group => group.Key.Currency, StringComparer.CurrentCulture))
            {
                decimal debit = group.Sum(row => (decimal)row["بدهکار"]), credit = group.Sum(row => (decimal)row["بستانکار"]);
                DateTime sortDate = calendar.ToDateTime(group.Key.Year, group.Key.Month, 1, 0, 0, 0, 0);
                string month = PersianText.Digits(group.Key.Year.ToString("0000", CultureInfo.InvariantCulture) + "/" + group.Key.Month.ToString("00", CultureInfo.InvariantCulture));
                monthly.Rows.Add(month, group.Key.Currency, group.Count(), debit, credit, credit - debit,
                    group.Sum(row => (decimal)row["مبلغ در انتظار"]), sortDate);
            }
            var tabs = new TabControl { Name = "FinancialAnalysisTabs" };
            tabs.Items.Add(Tab("مانده طرف حساب", AnalysisGridPage("تحلیل طرف حساب و واحد پول",
                "مانده‌ها از دید دفتر روزنامه و به تفکیک واحد پول نمایش داده می‌شوند؛ اسناد و پرداخت‌های در انتظار جدا از بدهکار/بستانکار قطعی‌اند.",
                CreateBookGrid("FinancialCounterpartyAnalysisGrid", counterparties.DefaultView))));
            tabs.Items.Add(Tab("روند ماهانه", AnalysisGridPage("روند ماهانهٔ مالی",
                "ماه بر پایهٔ تاریخ رویداد شمسی است؛ جمع ریال و تومان با هم ادغام نشده و ستون خالص برابر بستانکار منهای بدهکار است.",
                CreateBookGrid("FinancialMonthlyAnalysisGrid", monthly.DefaultView))));
            return tabs;
        }

        private FrameworkElement BuildBankAnalysis()
        {
            var table = new DataTable();
            table.Columns.Add("واحد پول"); table.Columns.Add("بانک / حساب"); table.Columns.Add("کد طرف حساب"); table.Columns.Add("طرف حساب");
            table.Columns.Add("تعداد ردیف", typeof(int)); table.Columns.Add("واریز قطعی", typeof(decimal)); table.Columns.Add("برداشت قطعی", typeof(decimal));
            table.Columns.Add("خالص واریز − برداشت", typeof(decimal)); table.Columns.Add("مبلغ در انتظار تأیید", typeof(decimal));
            table.Columns.Add("تخصیص فعال", typeof(decimal)); table.Columns.Add("مبلغ آزاد", typeof(decimal)); table.Columns.Add("ردیف ناقص", typeof(int));
            foreach (var group in BankTransactionLedgerService.LoadAll().GroupBy(transaction => new
            {
                Currency = string.IsNullOrWhiteSpace(transaction.Currency) ? "نامشخص" : transaction.Currency,
                Bank = string.IsNullOrWhiteSpace(transaction.Bank) ? "بانک نامشخص" : transaction.Bank,
                Code = transaction.CustomerCode ?? "", Party = transaction.CustomerName ?? ""
            }).OrderBy(group => group.Key.Currency, StringComparer.CurrentCulture).ThenBy(group => group.Key.Bank, StringComparer.CurrentCulture)
              .ThenBy(group => group.Key.Party, StringComparer.CurrentCulture))
            {
                decimal deposits = group.Where(transaction => transaction.Direction == "credit").Sum(transaction => transaction.Amount);
                decimal withdrawals = group.Where(transaction => transaction.Direction == "debit").Sum(transaction => transaction.Amount);
                table.Rows.Add(group.Key.Currency, group.Key.Bank, group.Key.Code, group.Key.Party, group.Count(), deposits, withdrawals,
                    deposits - withdrawals, group.Where(transaction => !transaction.IsConfirmed).Sum(transaction => transaction.Amount),
                    group.Sum(transaction => transaction.AllocatedAmount), group.Sum(transaction => transaction.AvailableAmount),
                    group.Count(transaction => transaction.IsIncomplete));
            }
            return AnalysisGridPage("تحلیل مستقل گردش بانک",
                "واریز و برداشت فقط با جهت صریح جمع می‌شوند. تأیید، تخصیص، مبلغ آزاد و ردیف ناقص جدا گزارش شده‌اند؛ ماندهٔ اعلامی فایل بانکی با ماندهٔ محاسباتی مخلوط نمی‌شود.",
                CreateBookGrid("BankAccountAnalysisGrid", table.DefaultView));
        }

        private FrameworkElement AnalysisGridPage(string title, string subtitle, DataGrid grid)
        {
            var root = new DockPanel { Margin = new Thickness(12) };
            var heading = new StackPanel { Margin = new Thickness(2, 0, 2, 8) };
            heading.Children.Add(BookHeading(title, subtitle));
            DockPanel.SetDock(heading, Dock.Top);
            root.Children.Add(heading);
            root.Children.Add(grid);
            return root;
        }

        private DataGrid CreateBookGrid(string name, DataView view = null)
        {
            var grid = new DataGrid
            {
                Name = name, IsReadOnly = true, AutoGenerateColumns = true, CanUserAddRows = false,
                CanUserDeleteRows = false, CanUserResizeRows = false, SelectionMode = DataGridSelectionMode.Single,
                HeadersVisibility = DataGridHeadersVisibility.Column, RowHeight = 34, MinHeight = 180,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                EnableRowVirtualization = true, EnableColumnVirtualization = true, Margin = new Thickness(2)
            };
            grid.AutoGeneratingColumn += ReadableTableColumn;
            grid.AutoGeneratingColumn += (sender, args) =>
            {
                if (args.PropertyName == "شناسه یکتا" || args.PropertyName == "شناسه سند" || args.PropertyName == "تاریخ مرتب‌سازی") args.Cancel = true;
                if (args.Column is DataGridTextColumn textColumn)
                {
                    textColumn.MinWidth = 92;
                    textColumn.Width = new DataGridLength(1, DataGridLengthUnitType.SizeToCells);
                    textColumn.MaxWidth = args.PropertyName.Contains("شرح") ? 360 : 260;
                }
            };
            if (view != null) grid.ItemsSource = view;
            return grid;
        }

        private static FrameworkElement BookHeading(string title, string subtitle)
        {
            var panel = new StackPanel();
            panel.Children.Add(new TextBlock { Text = title, FontSize = 21, FontWeight = FontWeights.Bold, Foreground = BookBrush("#174B3D"), TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(new TextBlock { Text = subtitle, FontSize = 12, Foreground = BookBrush("#61756A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1, 4, 1, 0) });
            return panel;
        }

        private static Brush BookBrush(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }
}

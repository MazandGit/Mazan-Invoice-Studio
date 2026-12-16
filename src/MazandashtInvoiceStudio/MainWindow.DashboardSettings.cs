using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private static bool DashboardBoolSetting(string key, bool fallback)
        {
            return bool.TryParse(Database.GetSetting(key, fallback.ToString()), out bool value) ? value : fallback;
        }

        private static int DashboardIntSetting(string key, int fallback, int minimum, int maximum)
        {
            string raw = AsciiDigits(Database.GetSetting(key, fallback.ToString(CultureInfo.InvariantCulture)));
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                ? Math.Max(minimum, Math.Min(maximum, value)) : fallback;
        }

        private static decimal DashboardDecimalSetting(string key, decimal fallback)
        {
            string raw = Database.GetSetting(key, fallback.ToString(CultureInfo.InvariantCulture));
            return LocalizedNumberParser.TryParseDecimal(raw, out decimal value) && value >= 0m ? value : fallback;
        }

        private static string AsciiDigits(string value)
        {
            var result = new StringBuilder(value?.Length ?? 0);
            foreach (char character in value ?? "")
                result.Append(character >= '۰' && character <= '۹' ? (char)('0' + character - '۰') :
                    character >= '٠' && character <= '٩' ? (char)('0' + character - '٠') : character);
            return result.ToString();
        }

        private void ApplyDashboardLayoutPreferences()
        {
            if (dashboardCards == null) return;
            dashboardCards.Visibility = DashboardBoolSetting("Dashboard.Layout.Metrics", true) ? Visibility.Visible : Visibility.Collapsed;
            if (dashboardAnalyticsPanel != null)
                dashboardAnalyticsPanel.Visibility = DashboardBoolSetting("Dashboard.Layout.Analytics", true) ? Visibility.Visible : Visibility.Collapsed;
            if (dashboardFeedsPanel != null)
                dashboardFeedsPanel.Visibility = DashboardBoolSetting("Dashboard.Layout.Feeds", true) ? Visibility.Visible : Visibility.Collapsed;
            if (dashboardAlertBanner != null)
                dashboardAlertBanner.Visibility = DashboardBoolSetting("Dashboard.Layout.Alerts", true) ? Visibility.Visible : Visibility.Collapsed;
            if (dashboardDraftsSection != null)
                dashboardDraftsSection.Visibility = DashboardBoolSetting("Dashboard.Layout.Drafts", true) ? Visibility.Visible : Visibility.Collapsed;
            if (dashboardRecentSection != null)
                dashboardRecentSection.Visibility = DashboardBoolSetting("Dashboard.Layout.Recent", true) ? Visibility.Visible : Visibility.Collapsed;
            if (dashboardProductsSection != null)
                dashboardProductsSection.Visibility = DashboardBoolSetting("Dashboard.Layout.Products", true) ? Visibility.Visible : Visibility.Collapsed;
            if (dashboardPendingSection != null)
                dashboardPendingSection.Visibility = DashboardBoolSetting("Dashboard.Layout.Pending", true) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateDashboardAlertDisplay(DashboardData data, int dueDays, decimal highValueThreshold)
        {
            if (dashboardAlertText == null || data == null) return;
            var alerts = new List<string>();
            if (data.OverduePendingCount > 0)
                alerts.Add(PersianText.Digits(data.OverduePendingCount.ToString(CultureInfo.InvariantCulture)) + " مورد دارای سررسید گذشته");
            if (data.UpcomingDueCount > 0)
                alerts.Add(PersianText.Digits(data.UpcomingDueCount.ToString(CultureInfo.InvariantCulture)) + " مورد با سررسید تا " +
                    PersianText.Digits(dueDays.ToString(CultureInfo.InvariantCulture)) + " روز آینده");
            if (data.HighValuePendingCount > 0 && highValueThreshold > 0m)
                alerts.Add(PersianText.Digits(data.HighValuePendingCount.ToString(CultureInfo.InvariantCulture)) + " مورد با مبلغ منفرد حداقل " +
                    JournalMoney(highValueThreshold) + " " + Convert.ToString(dashboardCurrency?.SelectedItem));
            if (alerts.Count == 0)
            {
                dashboardAlertText.Text = "هشدار سررسید یا مبلغ بالا در بازه و واحد پول انتخابی دیده نشد. جمع مبالغ در انتظار: " +
                    JournalMoney(data.PendingAmount) + " " + Convert.ToString(dashboardCurrency?.SelectedItem) + ".";
                dashboardAlertText.Foreground = Brush("#486354");
                dashboardAlertBanner.Background = Brush("#E8F2EC");
                dashboardAlertBanner.BorderBrush = Brush("#C7DCCF");
            }
            else
            {
                dashboardAlertText.Text = "هشدارهای قابل پیگیری: " + string.Join(" · ", alerts) + "؛ جمع مبالغ در انتظار: " +
                    JournalMoney(data.PendingAmount) + " " + Convert.ToString(dashboardCurrency?.SelectedItem) + ".";
                dashboardAlertText.Foreground = Brush("#8A3F2E");
                dashboardAlertBanner.Background = Brush("#FFF1E9");
                dashboardAlertBanner.BorderBrush = Brush("#E8C5B4");
            }
        }

        private void OpenDashboardSettings()
        {
            var root = new StackPanel { Margin = new Thickness(14), MaxWidth = 1000 };
            root.Children.Add(new TextBlock { Text = "تنظیمات میزکار", FontSize = 22, FontWeight = FontWeights.Bold, Foreground = Brush("#173F33") });
            root.Children.Add(new TextBlock
            {
                Text = "سه گروه تنظیم را یکجا ذخیره کنید. تغییر چیدمان فقط نمایش را عوض می‌کند؛ داده‌ها حذف یا از محاسبات اصلی کنار گذاشته نمی‌شوند.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("#62766D"),
                Margin = new Thickness(0, 4, 0, 10)
            });

            CheckBox Option(string label, string key, bool fallback) => new CheckBox
            {
                Content = label,
                IsChecked = DashboardBoolSetting(key, fallback),
                Margin = new Thickness(4, 5, 4, 5),
                MinHeight = 26
            };

            var metrics = Option("نمایش کارت‌های شاخص مالی و وزنی", "Dashboard.Layout.Metrics", true);
            var analytics = Option("نمایش نمودارها و اسلاید تحلیلی", "Dashboard.Layout.Analytics", true);
            var feeds = Option("نمایش کارت‌های خبر و آب‌وهوا", "Dashboard.Layout.Feeds", true);
            var alerts = Option("نمایش نوار هشدارهای سررسید و مبلغ", "Dashboard.Layout.Alerts", true);
            var drafts = Option("نمایش پیش‌نویس‌های قابل ادامه", "Dashboard.Layout.Drafts", true);
            var recent = Option("نمایش فاکتورهای اخیر", "Dashboard.Layout.Recent", true);
            var products = Option("نمایش حجم فاکتورشده به تفکیک محصول", "Dashboard.Layout.Products", true);
            var pending = Option("نمایش اسناد در انتظار پرداخت / وصول", "Dashboard.Layout.Pending", true);
            var layoutPanel = new StackPanel();
            foreach (CheckBox check in new[] { metrics, analytics, feeds, alerts, drafts, recent, products, pending }) layoutPanel.Children.Add(check);
            root.Children.Add(SettingsGroup("۱ · چیدمان و بخش‌های قابل نمایش", layoutPanel));

            var defaultCurrency = Choice(new[] { "تومان", "ریال" });
            string currencySetting = Database.GetSetting("Dashboard.DefaultCurrency", Database.GetSetting("CurrencyUnit", "تومان"));
            defaultCurrency.SelectedItem = currencySetting == "ریال" ? "ریال" : "تومان";
            var defaultPeriod = Choice(new[] { "امروز", "ماه جاری", "همهٔ تاریخ‌ها" });
            string periodSetting = Database.GetSetting("Dashboard.DefaultPeriod", "month");
            defaultPeriod.SelectedIndex = periodSetting == "today" ? 0 : periodSetting == "all" ? 2 : 1;
            var defaultsPanel = new WrapPanel();
            defaultsPanel.Children.Add(SettingsField("واحد پول پیش‌فرض میزکار", defaultCurrency));
            defaultsPanel.Children.Add(SettingsField("بازهٔ زمانی پیش‌فرض", defaultPeriod));
            root.Children.Add(SettingsGroup("۲ · پیش‌فرض‌های بازشدن میزکار", defaultsPanel));

            int dueDaysValue = DashboardIntSetting("Dashboard.Alerts.DueDays", 7, 0, 90);
            decimal thresholdValue = DashboardDecimalSetting("Dashboard.Alerts.HighValueThreshold", 0m);
            var dueDays = new TextBox { Text = PersianText.Digits(dueDaysValue.ToString(CultureInfo.InvariantCulture)), Width = 110, Height = 34, FlowDirection = FlowDirection.LeftToRight, VerticalContentAlignment = VerticalAlignment.Center };
            var threshold = new TextBox { Text = thresholdValue.ToString("0.############################", CultureInfo.InvariantCulture), Width = 210, Height = 34, FlowDirection = FlowDirection.LeftToRight, VerticalContentAlignment = VerticalAlignment.Center };
            var alertPanel = new WrapPanel();
            alertPanel.Children.Add(SettingsField("هشدار سررسید در بازهٔ چند روز آینده · ۰ تا ۹۰", dueDays));
            alertPanel.Children.Add(SettingsField("حداقل مبلغ منفرد برای هشدار · صفر = خاموش", threshold));
            alertPanel.Children.Add(new TextBlock
            {
                Text = "سررسیدهای گذشته همیشه هشدار می‌گیرند. آستانهٔ مبلغ با واحد پول انتخاب‌شده در میزکار سنجیده می‌شود.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("#62766D"),
                Margin = new Thickness(5, 7, 5, 4),
                MaxWidth = 700
            });
            root.Children.Add(SettingsGroup("۳ · هشدارها", alertPanel));

            var actions = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            var save = new Button { Content = "ذخیرهٔ همهٔ گروه‌ها", MinWidth = 170, MinHeight = 40, Margin = new Thickness(3), Padding = new Thickness(12, 6, 12, 6), Background = Brush("#176B55"), Foreground = Brushes.White };
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 5, 8, 5), Foreground = Brush("#405C50") };
            actions.Children.Add(save);
            actions.Children.Add(status);
            root.Children.Add(actions);

            save.Click += (sender, args) =>
            {
                string daysText = AsciiDigits(dueDays.Text);
                if (!int.TryParse(daysText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int days) || days < 0 || days > 90)
                { status.Text = "بازهٔ هشدار باید عدد صحیحی از صفر تا ۹۰ روز باشد."; dueDays.Focus(); return; }
                if (!LocalizedNumberParser.TryParseDecimal(threshold.Text, out decimal amount) || amount < 0m)
                { status.Text = "آستانهٔ مبلغ باید عدد نامنفی باشد؛ صفر هشدار مبلغ را خاموش می‌کند."; threshold.Focus(); return; }
                string currency = Convert.ToString(defaultCurrency.SelectedItem);
                if (currency != "تومان" && currency != "ریال")
                { status.Text = "واحد پول پیش‌فرض را انتخاب کنید."; return; }
                if (defaultPeriod.SelectedIndex < 0)
                { status.Text = "بازهٔ زمانی پیش‌فرض را انتخاب کنید."; return; }
                string period = defaultPeriod.SelectedIndex == 0 ? "today" : defaultPeriod.SelectedIndex == 2 ? "all" : "month";
                var values = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["Dashboard.Layout.Metrics"] = (metrics.IsChecked == true).ToString(),
                    ["Dashboard.Layout.Analytics"] = (analytics.IsChecked == true).ToString(),
                    ["Dashboard.Layout.Feeds"] = (feeds.IsChecked == true).ToString(),
                    ["Dashboard.Layout.Alerts"] = (alerts.IsChecked == true).ToString(),
                    ["Dashboard.Layout.Drafts"] = (drafts.IsChecked == true).ToString(),
                    ["Dashboard.Layout.Recent"] = (recent.IsChecked == true).ToString(),
                    ["Dashboard.Layout.Products"] = (products.IsChecked == true).ToString(),
                    ["Dashboard.Layout.Pending"] = (pending.IsChecked == true).ToString(),
                    ["Dashboard.DefaultCurrency"] = currency,
                    ["Dashboard.DefaultPeriod"] = period,
                    ["Dashboard.Alerts.DueDays"] = days.ToString(CultureInfo.InvariantCulture),
                    ["Dashboard.Alerts.HighValueThreshold"] = amount.ToString("0.############################", CultureInfo.InvariantCulture)
                };
                try
                {
                    Database.SetSettings(values);
                    dashboardCurrency.SelectedItem = currency;
                    dashboardPeriod.SelectedIndex = defaultPeriod.SelectedIndex;
                    ApplyDashboardLayoutPreferences();
                    status.Text = "تنظیمات چیدمان، پیش‌فرض‌ها و هشدارها یکجا ذخیره شد؛ میزکار با همین انتخاب‌ها بازخوانی می‌شود.";
                }
                catch (Exception ex) { status.Text = "ذخیرهٔ گروهی تنظیمات انجام نشد: " + ex.Message; }
            };

            var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            ShowInline(scroll, "تنظیمات میزکار");
        }

        private static Border SettingsGroup(string title, UIElement content)
        {
            var panel = new StackPanel();
            panel.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brush("#24483A"), Margin = new Thickness(2, 0, 2, 8) });
            panel.Children.Add(content);
            return new Border { Child = panel, Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 9), Background = Brushes.White, BorderBrush = Brush("#DCE7DF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(11) };
        }

        private static StackPanel SettingsField(string title, Control control)
        {
            var panel = new StackPanel { Margin = new Thickness(5), MinWidth = 210 };
            panel.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, Foreground = Brush("#52675B"), Margin = new Thickness(2, 1, 2, 4) });
            panel.Children.Add(control);
            return panel;
        }
    }
}

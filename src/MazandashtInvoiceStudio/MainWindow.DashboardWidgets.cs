using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading;
using System.Threading.Tasks;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private Border DashboardSlideCard()
        {
            var panel = new StackPanel();
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var next = new Button { Content = "اسلاید بعدی", MinWidth = 82, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(2) };
            next.Click += (sender, args) => AdvanceDashboardSlide();
            DockPanel.SetDock(next, Dock.Left);
            header.Children.Add(next);
            dashboardSlideCountdown = new TextBlock { Text = "اسلاید بعدی: ۰۰:۱۲", Foreground = Brush("#62766D"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) };
            DockPanel.SetDock(dashboardSlideCountdown, Dock.Right);
            header.Children.Add(dashboardSlideCountdown);
            header.Children.Add(new TextBlock { Text = "نمایش تحلیلی زنده", FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Brush("#174B38"), VerticalAlignment = VerticalAlignment.Center });
            panel.Children.Add(header);
            dashboardSlideTitle = new TextBlock { Text = "در حال آماده‌سازی…", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Brush("#174B38"), Margin = new Thickness(3, 7, 3, 4) };
            dashboardSlideBody = new TextBlock { Text = "پس از بازخوانی اطلاعات، خلاصه‌ها به‌صورت خودکار جابه‌جا می‌شوند.", FontSize = 13, Foreground = Brush("#405C50"), TextWrapping = TextWrapping.Wrap, MinHeight = 54, Margin = new Thickness(3, 3, 3, 8) };
            panel.Children.Add(dashboardSlideTitle);
            panel.Children.Add(dashboardSlideBody);
            dashboardSlideTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            dashboardSlideTimer.Tick += DashboardSlideTimer_Tick;
            return new Border { Child = panel, Padding = new Thickness(15), Margin = new Thickness(6, 0, 0, 8), Background = Brush("#F2F8F4"), BorderBrush = Brush("#C8DCD0"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), MinHeight = 150 };
        }

        private Border DashboardFeedCard(string icon, string title, string summary, string detail, out TextBlock summaryText, out TextBlock status)
        {
            var panel = new Grid();
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var badge = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = Brush("#E4F0E8"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
            badge.Child = new TextBlock { Text = icon, FontSize = 21, Foreground = Brush("#176B55"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            panel.Children.Add(badge);
            var content = new StackPanel();
            Grid.SetColumn(content, 1);
            content.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brush("#24483A") });
            summaryText = new TextBlock { Text = summary, Margin = new Thickness(0, 4, 0, 2), Foreground = Brush("#415B50"), TextWrapping = TextWrapping.Wrap };
            content.Children.Add(summaryText);
            status = new TextBlock { Text = detail, FontSize = 11, Foreground = Brush("#7A6A42"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            content.Children.Add(status);
            var configure = new Button { Content = "تنظیم منبع", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 7, 0, 0), Tag = title };
            configure.Click += (sender, args) => OpenDashboardFeedSettings(title);
            content.Children.Add(configure);
            panel.Children.Add(content);
            return new Border { Child = panel, Padding = new Thickness(14), Margin = new Thickness(0, 0, 8, 8), Background = Brushes.White, BorderBrush = Brush("#DCE7DF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), MinHeight = 128 };
        }

        private void OpenDashboardFeedSettings(string title)
        {
            const string cityKey = "DashboardFeedCity.v1";
            const string weatherKey = "DashboardWeatherSource.v1";
            const string newsKey = "DashboardNewsSource.v1";
            string city = Database.GetSetting(cityKey, "");
            string weather = Database.GetSetting(weatherKey, "");
            string news = Database.GetSetting(newsKey, "");
            var panel = new StackPanel { Margin = new Thickness(14) };
            panel.Children.Add(new TextBlock { Text = "شهر و نشانی کامل HTTPS دو منبع عمومی JSON را وارد کنید. پاسخ آب‌وهوا باید دما/وضعیت و فید خبر باید articles یا items با title داشته باشد. درخواست‌ها فقط خواندنی‌اند؛ نشانی‌های شبکهٔ محلی، گذرواژه و کلید دسترسی پذیرفته نمی‌شوند. اگر سرویس به نام شهر نیاز دارد، شهر را در پارامترهای نشانی نیز مشخص کنید.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 9) });
            var cityBox = new TextBox { Text = city, MinWidth = 320, Margin = new Thickness(0, 3, 0, 8) };
            var weatherBox = new TextBox { Text = weather, MinWidth = 320, Margin = new Thickness(0, 3, 0, 8) };
            var newsBox = new TextBox { Text = news, MinWidth = 320, Margin = new Thickness(0, 3, 0, 8) };
            panel.Children.Add(new TextBlock { Text = "شهر (لازم برای آب‌وهوا)" }); panel.Children.Add(cityBox);
            panel.Children.Add(new TextBlock { Text = "نشانی HTTPS منبع آب‌وهوا (JSON؛ اختیاری)" }); panel.Children.Add(weatherBox);
            panel.Children.Add(new TextBlock { Text = "نشانی HTTPS منبع خبر (JSON؛ اختیاری)" }); panel.Children.Add(newsBox);
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 8), Foreground = Brush("#7A6A42") }; panel.Children.Add(status);
            var actions = new WrapPanel();
            var save = new Button { Content = "ذخیره و بازخوانی", Margin = new Thickness(3), Padding = new Thickness(10, 5, 10, 5) };
            var reset = new Button { Content = "پاک‌کردن منابع", Margin = new Thickness(3), Padding = new Thickness(10, 5, 10, 5) };
            actions.Children.Add(save); actions.Children.Add(reset); panel.Children.Add(actions);
            save.Click += (sender, args) =>
            {
                string cityValue = cityBox.Text.Trim(); string weatherValue = weatherBox.Text.Trim(); string newsValue = newsBox.Text.Trim();
                if (weatherValue.Length > 0 && (string.IsNullOrWhiteSpace(cityValue) || cityValue.Length > 80))
                { status.Text = "برای آب‌وهوا، نام شهر را وارد کنید (حداکثر ۸۰ نویسه)."; return; }
                if (weatherValue.Length > 0 && !DashboardFeedService.IsValidEndpoint(weatherValue) ||
                    newsValue.Length > 0 && !DashboardFeedService.IsValidEndpoint(newsValue))
                { status.Text = "هر منبع باید یک نشانی HTTPS عمومی معتبر و بدون کلید دسترسی داشته باشد."; return; }
                try
                {
                    Database.SetSetting(cityKey, cityValue);
                    Database.SetSetting(weatherKey, weatherValue);
                    Database.SetSetting(newsKey, newsValue);
                    status.Text = "تنظیمات ذخیره شد؛ فیدها هنگام بازگشت به میزکار خوانده می‌شوند.";
                    InlineClose_Click(this, new RoutedEventArgs());
                }
                catch (Exception ex) { status.Text = "تنظیم منابع ذخیره نشد: " + ex.Message; }
            };
            reset.Click += (sender, args) =>
            {
                try
                {
                    Database.SetSetting(cityKey, ""); Database.SetSetting(weatherKey, ""); Database.SetSetting(newsKey, "");
                    InlineClose_Click(this, new RoutedEventArgs());
                }
                catch (Exception ex) { status.Text = "پاک‌کردن منابع انجام نشد: " + ex.Message; }
            };
            ShowInline(panel, "منابع خبر و آب‌وهوا — " + title);
        }

        private sealed class DashboardFeedDisplay
        {
            internal string Summary;
            internal string Status;
        }

        private async Task RefreshDashboardFeedsAsync()
        {
            if (dashboardWeatherSummary == null || dashboardNewsSummary == null || dashboardWeatherStatus == null || dashboardNewsStatus == null) return;
            int generation = ++dashboardFeedGeneration;
            var previous = dashboardFeedCancellation;
            var current = new CancellationTokenSource();
            dashboardFeedCancellation = current;
            if (previous != null) { try { previous.Cancel(); } catch (ObjectDisposedException) { } }
            try
            {
                string city = Database.GetSetting("DashboardFeedCity.v1", "");
                string weatherSource = Database.GetSetting("DashboardWeatherSource.v1", "");
                string newsSource = Database.GetSetting("DashboardNewsSource.v1", "");
                dashboardWeatherStatus.Text = string.IsNullOrWhiteSpace(weatherSource) ? "شهر یا منبع عمومی هنوز تنظیم نشده است." : "در حال دریافت دادهٔ آب‌وهوا…";
                dashboardNewsStatus.Text = string.IsNullOrWhiteSpace(newsSource) ? "منبع خبر هنوز تنظیم نشده است." : "در حال دریافت خبرها…";
                var weatherTask = LoadWeatherFeedAsync(city, weatherSource, current.Token);
                var newsTask = LoadNewsFeedAsync(newsSource, current.Token);
                DashboardFeedDisplay[] results = await Task.WhenAll(weatherTask, newsTask);
                if (dashboardClosed || !dashboardActive || generation != dashboardFeedGeneration) return;
                dashboardWeatherSummary.Text = results[0].Summary;
                dashboardWeatherStatus.Text = results[0].Status;
                dashboardNewsSummary.Text = results[1].Summary;
                dashboardNewsStatus.Text = results[1].Status;
            }
            catch (Exception ex)
            {
                if (!dashboardClosed && dashboardActive && generation == dashboardFeedGeneration)
                {
                    dashboardWeatherSummary.Text = "دریافت فیدها انجام نشد.";
                    dashboardWeatherStatus.Text = "تنظیمات منبع خوانده نشد: " + ex.Message;
                    dashboardNewsSummary.Text = "دریافت فیدها انجام نشد.";
                    dashboardNewsStatus.Text = "تنظیمات منبع خوانده نشد: " + ex.Message;
                }
            }
            finally
            {
                if (ReferenceEquals(dashboardFeedCancellation, current)) dashboardFeedCancellation = null;
                current.Dispose();
            }
        }

        private async Task<DashboardFeedDisplay> LoadWeatherFeedAsync(string city, string source, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(source))
                return new DashboardFeedDisplay { Summary = "دادهٔ زنده در این نسخه وصل نیست.", Status = "برای نمایش واقعی، شهر و منبع عمومی انتخاب شود." };
            if (string.IsNullOrWhiteSpace(city))
                return new DashboardFeedDisplay { Summary = "دادهٔ آب‌وهوا در دسترس نیست.", Status = "برای نمایش آب‌وهوا ابتدا شهر را در تنظیمات وارد کنید." };
            if (!DashboardFeedService.IsValidEndpoint(source))
                return new DashboardFeedDisplay { Summary = "دادهٔ آب‌وهوا در دسترس نیست.", Status = "نشانی منبع نامعتبر است؛ تنظیمات را بررسی کنید." };
            try
            {
                string summary = await DashboardFeedService.ReadWeatherAsync(source, city, cancellationToken);
                return new DashboardFeedDisplay { Summary = summary, Status = "دادهٔ تازه از منبع انتخابی دریافت شد." };
            }
            catch (OperationCanceledException)
            { return new DashboardFeedDisplay { Summary = "دادهٔ تازه در دسترس نیست.", Status = "دریافت آب‌وهوا لغو شد یا از مهلت مجاز گذشت." }; }
            catch (Exception ex)
            { return new DashboardFeedDisplay { Summary = "دادهٔ تازه در دسترس نیست.", Status = "دریافت آب‌وهوا ناموفق بود: " + ex.Message }; }
        }

        private async Task<DashboardFeedDisplay> LoadNewsFeedAsync(string source, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(source))
                return new DashboardFeedDisplay { Summary = "فید زنده تنظیم نشده است.", Status = "منبع خبر هنوز انتخاب نشده؛ خبری بدون منبع نمایش داده نمی‌شود." };
            if (!DashboardFeedService.IsValidEndpoint(source))
                return new DashboardFeedDisplay { Summary = "خبر تازه در دسترس نیست.", Status = "نشانی منبع نامعتبر است؛ تنظیمات را بررسی کنید." };
            try
            {
                string summary = await DashboardFeedService.ReadNewsAsync(source, cancellationToken);
                return new DashboardFeedDisplay { Summary = summary, Status = "خبرهای تازه از منبع انتخابی دریافت شد." };
            }
            catch (OperationCanceledException)
            { return new DashboardFeedDisplay { Summary = "خبر تازه در دسترس نیست.", Status = "دریافت خبر لغو شد یا از مهلت مجاز گذشت." }; }
            catch (Exception ex)
            { return new DashboardFeedDisplay { Summary = "خبر تازه در دسترس نیست.", Status = "دریافت خبر ناموفق بود: " + ex.Message }; }
        }

        private void CancelDashboardFeedRefresh()
        {
            ++dashboardFeedGeneration;
            var active = dashboardFeedCancellation;
            dashboardFeedCancellation = null;
            if (active != null) { try { active.Cancel(); } catch (ObjectDisposedException) { } }
        }

        private Border DashboardChart(string title, params Tuple<string, string, decimal, string>[] values)
        {
            var panel = new StackPanel();
            panel.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brush("#24483A"), Margin = new Thickness(0, 0, 0, 9) });
            decimal maximum = values.Length == 0 ? 1m : Math.Max(1m, values.Max(item => Math.Abs(item.Item3)));
            foreach (var item in values)
            {
                var line = new DockPanel { Margin = new Thickness(0, 1, 0, 0) };
                var amount = new TextBlock { Text = item.Item2, FontSize = 11, Foreground = Brush("#465E53"), VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Left };
                DockPanel.SetDock(amount, Dock.Left);
                line.Children.Add(amount);
                line.Children.Add(new TextBlock { Text = item.Item1, FontSize = 11, Foreground = Brush("#465E53"), VerticalAlignment = VerticalAlignment.Center });
                panel.Children.Add(line);
                double ratio = (double)(Math.Abs(item.Item3) / maximum) * 100d;
                panel.Children.Add(new ProgressBar { Minimum = 0, Maximum = 100, Value = Math.Max(0, Math.Min(100, ratio)), Height = 9, Foreground = Brush(item.Item4), Background = Brush("#E7EFEA"), BorderThickness = new Thickness(0), Margin = new Thickness(0, 3, 0, 7) });
            }
            return new Border { Child = panel, Padding = new Thickness(13), Margin = new Thickness(0, 0, 8, 8), Background = Brushes.White, BorderBrush = Brush("#DCE7DF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), MinHeight = 118 };
        }

        private void RenderDashboardAnalytics(DashboardData data, string currency)
        {
            dashboardCharts.Children.Clear();
            dashboardCharts.Children.Add(DashboardChart("خرید و فروش ثبت‌شده",
                Tuple.Create("خرید", JournalMoney(data.Purchases) + " " + currency, data.Purchases, "#24775B"),
                Tuple.Create("فروش", JournalMoney(data.Sales) + " " + currency, data.Sales, "#4B83B4")));
            dashboardCharts.Children.Add(DashboardChart("مانده‌های حساب",
                Tuple.Create("مطالبات", JournalMoney(data.Receivables) + " " + currency, data.Receivables, "#C18423"),
                Tuple.Create("بدهی", JournalMoney(data.Payables) + " " + currency, data.Payables, "#A9535C")));
            dashboardCharts.Children.Add(DashboardChart("وزن فاکتورشده · ورودی و خروجی",
                Tuple.Create("ورودی · خالص", JournalMoney(data.NetPurchased) + " کیلوگرم", data.NetPurchased, "#24775B"),
                Tuple.Create("ورودی · ناخالص", JournalMoney(data.GrossPurchased) + " کیلوگرم", data.GrossPurchased, "#8BBDA5"),
                Tuple.Create("خروجی · خالص", JournalMoney(data.NetSold) + " کیلوگرم", data.NetSold, "#3D82A0"),
                Tuple.Create("خروجی · ناخالص", JournalMoney(data.GrossSold) + " کیلوگرم", data.GrossSold, "#8DB9D1")));
            dashboardCharts.Children.Add(DashboardChart("پرداخت و دریافت ثبت‌شده",
                Tuple.Create("پرداخت خرید", JournalMoney(data.Paid) + " " + currency, data.Paid, "#387C66"),
                Tuple.Create("دریافت فروش", JournalMoney(data.Received) + " " + currency, data.Received, "#3D82A0")));

            dashboardSlides = new System.Collections.Generic.List<Tuple<string, string>>
            {
                Tuple.Create("گردش مالی این بازه", "خرید: " + JournalMoney(data.Purchases) + " " + currency + "  |  فروش: " + JournalMoney(data.Sales) + " " + currency + "؛ پیش‌نویس‌ها در آمار قطعی وارد نشده‌اند."),
                Tuple.Create("پیگیری مانده‌ها", "مطالبات: " + JournalMoney(data.Receivables) + " " + currency + "  |  بدهی: " + JournalMoney(data.Payables) + " " + currency + (data.Pending.Rows.Count > 0 ? "؛ " + PersianText.Digits(data.Pending.Rows.Count.ToString(CultureInfo.InvariantCulture)) + " مورد پرداخت/وصول در انتظار بررسی است." : "؛ مورد پرداخت/وصول در انتظار ثبت نشده است.")),
                Tuple.Create("وزن فاکتورشدهٔ ورودی و خروجی", "ورودی: " + JournalMoney(data.NetPurchased) + " کیلوگرم خالص / " + JournalMoney(data.GrossPurchased) + " ناخالص · خروجی: " + JournalMoney(data.NetSold) + " کیلوگرم خالص / " + JournalMoney(data.GrossSold) + " ناخالص · سبد ورودی/خروجی: " + JournalMoney(data.Baskets) + " / " + JournalMoney(data.BasketsSold) + ".")
            };
            dashboardSlideIndex = 0;
            dashboardSecondsToNextSlide = 12;
            RenderDashboardSlide();
        }

        private void RenderDashboardSlide()
        {
            if (dashboardSlides.Count == 0 || dashboardSlideBody == null) return;
            var slide = dashboardSlides[dashboardSlideIndex];
            dashboardSlideTitle.Text = PersianTypography.Digits(slide.Item1);
            dashboardSlideBody.Text = PersianTypography.Digits(slide.Item2);
            dashboardSlideCountdown.Text = "اسلاید بعدی: " + PersianText.Digits("00:" + dashboardSecondsToNextSlide.ToString("00", System.Globalization.CultureInfo.InvariantCulture));
            int level = AnimationLevel;
            if (level > 0) StartVisualAnimation(dashboardSlideBody, UIElement.OpacityProperty, 0, 1, level);
        }

        private void DashboardSlideTimer_Tick(object sender, EventArgs e)
        {
            if (!dashboardActive || dashboardSlides.Count == 0) return;
            if (dashboardSecondsToNextSlide <= 1) { AdvanceDashboardSlide(); return; }
            dashboardSecondsToNextSlide--;
            dashboardSlideCountdown.Text = "اسلاید بعدی: " + PersianText.Digits("00:" + dashboardSecondsToNextSlide.ToString("00", System.Globalization.CultureInfo.InvariantCulture));
        }

        private void AdvanceDashboardSlide()
        {
            if (dashboardSlides.Count == 0) return;
            dashboardSlideIndex = (dashboardSlideIndex + 1) % dashboardSlides.Count;
            dashboardSecondsToNextSlide = 12;
            RenderDashboardSlide();
        }
    }
}

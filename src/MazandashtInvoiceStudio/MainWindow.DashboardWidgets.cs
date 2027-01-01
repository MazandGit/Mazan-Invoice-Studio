using System;
using System.Globalization;
using System.Data;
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
            panel.Children.Add(new TextBlock { Text = "خلاصهٔ تحلیلی زنده", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Brush("#CDEAD7"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 6) });
            var controls = new WrapPanel { Margin = new Thickness(0, 0, 0, 5), FlowDirection = FlowDirection.RightToLeft };
            var next = new Button { Content = "اسلاید بعدی", MinWidth = 96, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(2), Background = Brush("#2C674F"), BorderBrush = Brush("#77AA8D"), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold };
            next.Click += (sender, args) => AdvanceDashboardSlide();
            dashboardSlideCountdown = new TextBlock { Text = "بعدی: ۰۰:۱۲", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brush("#E5F4E9"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 5, 9, 5) };
            var countdownPill = new Border { Child = dashboardSlideCountdown, Background = Brush("#21553F"), BorderBrush = Brush("#5A8A6D"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Margin = new Thickness(2) };
            controls.Children.Add(countdownPill);
            controls.Children.Add(next);
            panel.Children.Add(controls);
            dashboardSlideTitle = new TextBlock { Text = "در حال آماده‌سازی…", FontSize = 23, FontWeight = FontWeights.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3, 9, 3, 5) };
            dashboardSlideBody = new TextBlock { Text = "پس از بازخوانی اطلاعات، خلاصه‌ها به‌صورت خودکار جابه‌جا می‌شوند.", FontSize = 15, Foreground = Brush("#E4F1E8"), TextWrapping = TextWrapping.Wrap, MinHeight = 72, Margin = new Thickness(3, 4, 3, 8) };
            panel.Children.Add(dashboardSlideTitle);
            panel.Children.Add(dashboardSlideBody);
            dashboardSlideTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            dashboardSlideTimer.Tick += DashboardSlideTimer_Tick;
            var gradient = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#173F32"), (Color)ColorConverter.ConvertFromString("#286347"), 28);
            return new Border { Child = panel, Padding = new Thickness(19), Margin = new Thickness(6, 0, 0, 8), Background = gradient, BorderBrush = Brush("#477E5F"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), MinHeight = 190, Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 16, ShadowDepth = 3, Opacity = 0.13 } };
        }

        private Border DashboardFeedCard(string iconKey, string title, string summary, string detail, out TextBlock summaryText, out TextBlock status)
        {
            var panel = new Grid { FlowDirection = FlowDirection.RightToLeft };
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(54) });
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            string accent = title == "آب‌وهوا" ? "#2F8164" : "#4A7090";
            var badge = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(15), Background = Brush(accent), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, BorderBrush = Brush("#D6EFE0"), BorderThickness = new Thickness(1) };
            badge.Child = new Image { Source = Application.Current.TryFindResource(iconKey) as ImageSource, Width = 25, Height = 25, Stretch = Stretch.Uniform };
            panel.Children.Add(badge);
            var content = new StackPanel();
            Grid.SetColumn(content, 1);
            var titleRow = new DockPanel { FlowDirection = FlowDirection.RightToLeft };
            titleRow.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Brush("#214638"), VerticalAlignment = VerticalAlignment.Center });
            var feedLabel = new Border { Child = new TextBlock { Text = "فید", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brush(accent) }, Background = Brush("#EDF5F0"), BorderBrush = Brush("#D8E6DC"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 3, 9, 3), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(feedLabel, Dock.Left); titleRow.Children.Add(feedLabel);
            content.Children.Add(titleRow);
            summaryText = new TextBlock { Text = summary, FontSize = 14, Margin = new Thickness(0, 6, 0, 4), Foreground = Brush("#354F43"), TextWrapping = TextWrapping.Wrap };
            content.Children.Add(summaryText);
            status = new TextBlock { Text = detail, FontSize = 11, Foreground = Brush("#68552E"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1, 2, 1, 0) };
            content.Children.Add(new Border { Child = status, Background = Brush("#FAF5E9"), BorderBrush = Brush("#EDE2C9"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 4, 0, 0) });
            var configure = new Button { Content = "تنظیم منبع", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(0, 9, 0, 0), Tag = title, Background = Brush("#F0F6F2"), Foreground = Brush("#315A46"), BorderBrush = Brush("#CADFD1"), MinHeight = 34 };
            configure.Click += (sender, args) => OpenDashboardFeedSettings(title);
            content.Children.Add(configure);
            panel.Children.Add(content);
            return new Border { Child = panel, Padding = new Thickness(17), Margin = new Thickness(0, 0, 8, 8), Background = Brushes.White, BorderBrush = Brush("#D3E2D8"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(17), MinHeight = 162, Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 12, ShadowDepth = 2, Opacity = 0.07 } };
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
            panel.Children.Add(new TextBlock { Text = title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = Brush("#24483A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            decimal maximum = values.Length == 0 ? 1m : Math.Max(1m, values.Max(item => Math.Abs(item.Item3)));
            foreach (var item in values)
            {
                var line = new DockPanel { Margin = new Thickness(0, 1, 0, 0) };
                var amount = new TextBlock { Text = item.Item2, FontSize = 11, Foreground = Brush("#344E42"), VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Left, TextWrapping = TextWrapping.Wrap };
                DockPanel.SetDock(amount, Dock.Left);line.Children.Add(amount);
                line.Children.Add(new TextBlock { Text = item.Item1, FontSize = 11, Foreground = Brush("#344E42"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
                panel.Children.Add(line);
                double ratio = (double)(Math.Abs(item.Item3) / maximum) * 100d;
                panel.Children.Add(new ProgressBar { Minimum = 0, Maximum = 100, Value = Math.Max(0, Math.Min(100, ratio)), Height = 8, Foreground = Brush(item.Item4), Background = Brush("#E7EFEA"), BorderThickness = new Thickness(0), Margin = new Thickness(0, 2, 0, 5) });
            }
            return new Border { Child = panel, Padding = new Thickness(12), Margin = new Thickness(0, 0, 6, 6), Background = Brushes.White, BorderBrush = Brush("#D6E4DB"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), MinHeight = 110 };
        }

        private void RenderDashboardAnalytics(DashboardData data, string currency, decimal rialPerDisplayUnit)
        {
            Func<decimal, decimal> display = amount => CurrencyDisplayService.FromRial(amount, rialPerDisplayUnit);
            dashboardCharts.Children.Clear();
            decimal invoicePurchases = Math.Max(0m, data.Purchases - data.MiscPurchases);
            int trendStart = Math.Max(0, data.Trend.Rows.Count - 8);
            string trendTitle = dashboardPeriod?.SelectedIndex == 0 ? "روند روزانهٔ ۷ روز اخیر" :
                dashboardPeriod?.SelectedIndex == 1 ? "روند هفتگی ماه شمسی جاری" : "روند ماهانهٔ ۱۲ ماه اخیر";
            dashboardCharts.Children.Add(DashboardChart(trendTitle,
                data.Trend.Rows.Cast<DataRow>().Skip(trendStart).Take(8).SelectMany(row => new[] {
                    Tuple.Create(Convert.ToString(row["بازه"])+" · خرید",JournalMoney(display((decimal)row["خرید"]))+" "+currency,Math.Abs(display((decimal)row["خرید"])),"#24775B"),
                    Tuple.Create(Convert.ToString(row["بازه"])+" · فروش",JournalMoney(display((decimal)row["فروش"]))+" "+currency,Math.Abs(display((decimal)row["فروش"])),"#4B83B4")}).ToArray()));
            dashboardCharts.Children.Add(DashboardChart("گردش مالی این دوره",
                Tuple.Create("خرید فاکتوری", JournalMoney(display(invoicePurchases)) + " " + currency, display(invoicePurchases), "#24775B"),
                Tuple.Create("خرید متفرقه", JournalMoney(display(data.MiscPurchases)) + " " + currency, display(data.MiscPurchases), "#6C9F79"),
                Tuple.Create("فروش", JournalMoney(display(data.Sales)) + " " + currency, display(data.Sales), "#4B83B4")));
            dashboardCharts.Children.Add(DashboardChart("پرداخت، دریافت و ماندهٔ اسناد همین دوره",
                Tuple.Create("پرداخت خرید منظورشده در مانده", JournalMoney(display(data.Paid)) + " " + currency, display(data.Paid), "#387C66"),
                Tuple.Create("دریافت فروش منظورشده در مانده", JournalMoney(display(data.Received)) + " " + currency, display(data.Received), "#3D82A0"),
                Tuple.Create("مطالبات", JournalMoney(display(data.Receivables)) + " " + currency, display(data.Receivables), "#C18423"),
                Tuple.Create("بدهی", JournalMoney(display(data.Payables)) + " " + currency, display(data.Payables), "#A9535C")));

            dashboardSlides = new System.Collections.Generic.List<Tuple<string, string>>
            {
                Tuple.Create("گردش مالی این بازه", "خرید کل: " + JournalMoney(display(data.Purchases)) + " " + currency + " (فاکتوری: " + JournalMoney(display(invoicePurchases)) + "؛ متفرقه: " + JournalMoney(display(data.MiscPurchases)) + ")  |  فروش: " + JournalMoney(display(data.Sales)) + " " + currency + "; پیش‌نویس‌ها جدا هستند."),
                Tuple.Create("پیگیری مانده‌ها", "مطالبات: " + JournalMoney(display(data.Receivables)) + " " + currency + "  |  بدهی: " + JournalMoney(display(data.Payables)) + " " + currency + (data.Pending.Rows.Count > 0 ? "؛ " + PersianText.Digits(data.Pending.Rows.Count.ToString(CultureInfo.InvariantCulture)) + " پرداخت/دریافت یا تخصیص بانکی در انتظار بررسی است." : "؛ مورد پرداخت/وصول در انتظار ثبت نشده است.")),
                Tuple.Create("عملیات بار و وجوه", "وزن خالص خرید: " + JournalMoney(data.NetPurchased) + " کیلوگرم  |  وزن خالص فروش: " + JournalMoney(data.NetSold) + " کیلوگرم  |  پرداخت خرید منظورشده در مانده: " + JournalMoney(display(data.Paid)) + " " + currency + "  |  دریافت فروش منظورشده در مانده: " + JournalMoney(display(data.Received)) + " " + currency + ".")
            };
            dashboardSlideIndex = 0;dashboardSecondsToNextSlide = 12;RenderDashboardSlide();
        }

        private void RenderDashboardSlide()
        {
            if (dashboardSlides.Count == 0 || dashboardSlideBody == null) return;
            var slide = dashboardSlides[dashboardSlideIndex];
            dashboardSlideTitle.Text = PersianTypography.Digits(slide.Item1);
            dashboardSlideBody.Text = PersianTypography.Digits(slide.Item2);
            dashboardSlideCountdown.Text = "بعدی: " + PersianText.Digits("00:" + dashboardSecondsToNextSlide.ToString("00", System.Globalization.CultureInfo.InvariantCulture));
            int level = AnimationLevel;
            if (level > 0) StartVisualAnimation(dashboardSlideBody, UIElement.OpacityProperty, 0, 1, level);
        }

        private void DashboardSlideTimer_Tick(object sender, EventArgs e)
        {
            if (!dashboardActive || dashboardSlides.Count == 0) return;
            if (dashboardSecondsToNextSlide <= 1) { AdvanceDashboardSlide(); return; }
            dashboardSecondsToNextSlide--;
            dashboardSlideCountdown.Text = "بعدی: " + PersianText.Digits("00:" + dashboardSecondsToNextSlide.ToString("00", System.Globalization.CultureInfo.InvariantCulture));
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

using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private StatisticsDashboardView statisticsDashboardView;
        private Window statisticsDashboardWindow;

        private void ShowStatisticsDashboard_Click(object sender, RoutedEventArgs e)
        {
            if (statisticsDashboardView != null)
            {
                if (statisticsDashboardWindow != null) statisticsDashboardWindow.Close();
                else InlineClose_Click(sender, e);
                return;
            }

            System.Windows.Forms.Screen screen = FindSecondaryDisplay();
            bool developmentFallback = screen == null;
            var dashboard = new StatisticsDashboardView(LoadStatisticsDashboardAsync, developmentFallback);
            dashboard.Closed += (closedSender, closedArgs) =>
            {
                if (ReferenceEquals(statisticsDashboardView, dashboard)) statisticsDashboardView = null;
                statisticsDashboardWindow = null;
            };

            if (developmentFallback)
            {
                dashboard.CloseRequested += (closeSender, closeArgs) => InlineClose_Click(closeSender, new RoutedEventArgs());
                statisticsDashboardView = dashboard;
                if (!ShowInlineWindow(dashboard)) statisticsDashboardView = null;
                return;
            }

            var bounds = screen.Bounds;
            var window = new Window
            {
                Title = "MindMazan — داشبورد نمایشگر دوم",
                Width = bounds.Width,
                Height = bounds.Height,
                Left = bounds.Left,
                Top = bounds.Top,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.Manual,
                ShowInTaskbar = false,
                Owner = this,
                Background = Brush("#F1F6F3"),
                FlowDirection = FlowDirection.RightToLeft,
                Content = dashboard
            };
            dashboard.CloseRequested += (closeSender, closeArgs) => window.Close();
            window.Closed += (closedSender, closedArgs) => dashboard.Close();
            statisticsDashboardView = dashboard;
            statisticsDashboardWindow = window;
            window.Show();
            window.Activate();
        }

        private static System.Windows.Forms.Screen FindSecondaryDisplay()
        {
            return System.Windows.Forms.Screen.AllScreens
                .Where(candidate => !candidate.Primary)
                .OrderBy(candidate => candidate.Bounds.Left)
                .FirstOrDefault();
        }

        private async Task<DashboardData> LoadStatisticsDashboardAsync(string currency, int period)
        {
            DateTime today = DateTime.Today;
            DateTime? start = null;
            DateTime? end = null;
            var calendar = new PersianCalendar();
            if (period == 0)
            {
                start = today;
                end = today;
            }
            else if (period == 1)
            {
                start = calendar.ToDateTime(calendar.GetYear(today), calendar.GetMonth(today), 1, 0, 0, 0, 0);
                end = today;
            }

            await dashboardReadGate.WaitAsync();
            try
            {
                return await Task.Run(() => DashboardData.Build(OperationalLedger.Read(true, true), currency, start, end));
            }
            finally
            {
                dashboardReadGate.Release();
            }
        }
    }

    internal sealed class StatisticsDashboardView : WorkspaceView
    {
        private readonly Func<string, int, Task<DashboardData>> load;
        private readonly ComboBox currencyChoice;
        private readonly ComboBox periodChoice;
        private readonly TextBlock statusText;
        private readonly TextBlock dashboardTitle;
        private readonly Image brandMark;
        private readonly UniformGrid metricsGrid;
        private readonly TextBlock[] metricValues;
        private readonly DataGrid recentGrid;
        private readonly DataGrid pendingGrid;
        private readonly Button refreshButton;
        private readonly DispatcherTimer refreshTimer;
        private readonly bool developmentFallback;
        private readonly string displayNoticeText;
        private int generation;
        private bool bindingCurrencyChoice;
        internal event EventHandler CloseRequested;
        internal bool IsDevelopmentFallback => developmentFallback;
        internal string DisplayNoticeText => displayNoticeText;
        internal bool HasReadableTypography => dashboardTitle != null && dashboardTitle.FontSize >= 28 &&
            brandMark != null && brandMark.Width >= 56 && metricsGrid != null && metricValues != null && metricValues.All(value => value.FontSize >= 26) &&
            recentGrid != null && pendingGrid != null && recentGrid.FontSize >= 14 && pendingGrid.FontSize >= 14 &&
            recentGrid.RowHeight >= 50 && pendingGrid.RowHeight >= 50;

        internal StatisticsDashboardView(Func<string, int, Task<DashboardData>> loadDashboard, bool isDevelopmentFallback)
        {
            if (loadDashboard == null) throw new ArgumentNullException(nameof(loadDashboard));
            load = loadDashboard;
            developmentFallback = isDevelopmentFallback;
            displayNoticeText = developmentFallback
                ? "نمایشگر دوم متصل نیست؛ داشبورد فعلاً داخل پنجرهٔ اصلی به‌صورت پیش‌نمایش توسعه باز شد."
                : "داشبورد روی نمایشگر دوم باز شد؛ داده‌ها فقط‌خوانی هستند و هر دقیقه تازه می‌شوند.";
            Caption = "میزکار آماری";
            MinWidth = 760;
            MinHeight = 480;
            FontSize = 14;
            Background = Brush("#F1F6F3");
            FlowDirection = FlowDirection.RightToLeft;
            FontFamily = Application.Current.TryFindResource("AppFont") as FontFamily;
            SnapsToDevicePixels = true;

            var root = new Grid { Margin = new Thickness(24, 18, 24, 18), FlowDirection = FlowDirection.RightToLeft };
            System.Windows.Documents.TextElement.SetFontSize(root, 14);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var header = new StackPanel { FlowDirection = FlowDirection.RightToLeft, Margin = new Thickness(0, 0, 0, 12) };
            var identity = new Grid { MinHeight = 102, FlowDirection = FlowDirection.RightToLeft };
            identity.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            identity.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            brandMark = new Image
            {
                Source = new BitmapImage(new Uri("pack://application:,,,/MazandashtInvoiceStudio;component/Assets/MindMazanIcon.png", UriKind.Absolute)),
                Width = 64,
                Height = 64,
                Stretch = Stretch.Uniform
            };
            var logoFrame = new Border
            {
                Child = brandMark,
                Width = 82,
                Height = 82,
                Background = Brush("#FFFFFF"),
                BorderBrush = Brush("#D2E5D8"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(21),
                Margin = new Thickness(0, 0, 16, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 11, ShadowDepth = 2, Opacity = 0.09 }
            };
            identity.Children.Add(logoFrame);
            var titleBlock = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0) };
            titleBlock.Children.Add(new TextBlock { Text = "گزارش‌های زندهٔ کسب‌وکار", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Brush("#2F6B4B"), Margin = new Thickness(0, 0, 0, 2) });
            dashboardTitle = new TextBlock { Text = "میزکار مازندشت", FontSize = 32, FontWeight = FontWeights.Bold, Foreground = Brush("#173F33"), TextWrapping = TextWrapping.Wrap };
            titleBlock.Children.Add(dashboardTitle);
            titleBlock.Children.Add(new TextBlock { Text = "نمای خواندنی و فقط‌مشاهدهٔ آمار روی نمایشگر دوم", FontSize = 14, Foreground = Brush("#526C5D"), Margin = new Thickness(1, 3, 1, 0), TextWrapping = TextWrapping.Wrap });
            var noticeSurface = new Border
            {
                Background = Brush(developmentFallback ? "#FFF3D8" : "#EAF5EE"),
                BorderBrush = Brush(developmentFallback ? "#E4C67B" : "#C7DFCE"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 7, 0, 0),
                Child = new TextBlock { Text = displayNoticeText, TextWrapping = TextWrapping.Wrap, FontSize = 12, FontWeight = FontWeights.Medium, Foreground = Brush("#344E42") }
            };
            titleBlock.Children.Add(noticeSurface);
            Grid.SetColumn(titleBlock, 1);
            identity.Children.Add(titleBlock);
            header.Children.Add(new Border
            {
                Child = identity,
                Padding = new Thickness(17, 10, 17, 10),
                Margin = new Thickness(0, 0, 0, 9),
                Background = Brush("#FFFFFF"),
                BorderBrush = Brush("#D6E5DB"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(19),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 16, ShadowDepth = 2, Opacity = 0.07 }
            });

            var controls = new WrapPanel { FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Documents.TextElement.SetFontSize(controls, 14);
            List<CurrencyDisplayRate> configuredRates = CurrencyDisplayService.LoadRates();
            string selectedDisplayUnit = CurrencyDisplayService.ResolveDisplayUnit(configuredRates, Database.GetSetting("CurrencyUnit", "تومان"));
            currencyChoice = new ComboBox { ItemsSource = configuredRates.Select(rate => rate.Name).ToArray(), SelectedItem = selectedDisplayUnit, MinWidth = 126, FontSize = 14, ToolTip = "واحد نمایشی؛ مبنای همهٔ مبالغ ریال است" };
            periodChoice = new ComboBox { ItemsSource = new[] { "امروز", "ماه جاری", "همهٔ تاریخ‌ها" }, SelectedIndex = 1, MinWidth = 150, FontSize = 14, ToolTip = "بازهٔ زمانی گزارش" };
            refreshButton = new Button { Content = "بازخوانی آمار", MinWidth = 126, FontSize = 14, Margin = new Thickness(4), Padding = new Thickness(12, 7, 12, 7), Background = Brush("#176B50"), BorderBrush = Brush("#176B50"), Foreground = Brushes.White, FontWeight = FontWeights.Bold };
            var closeButton = new Button { Content = "بستن میزکار آماری  ×", MinWidth = 178, FontSize = 14, Margin = new Thickness(4), Padding = new Thickness(12, 7, 12, 7), ToolTip = "بستن این نمای آماری و بازگشت به بخش قبلی", Background = Brush("#FFF5F4"), BorderBrush = Brush("#E7C8C5"), Foreground = Brush("#8F3640") };
            controls.Children.Add(new TextBlock { Text = "واحد نمایش", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brush("#526C5D"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 4, 0) });
            controls.Children.Add(currencyChoice);
            controls.Children.Add(new TextBlock { Text = "بازه", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brush("#526C5D"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 4, 0) });
            controls.Children.Add(periodChoice);
            controls.Children.Add(refreshButton);
            controls.Children.Add(closeButton);
            header.Children.Add(new Border
            {
                Child = controls,
                Padding = new Thickness(10, 5, 10, 5),
                Background = Brush("#F6F9F7"),
                BorderBrush = Brush("#DCE8E0"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14)
            });
            root.Children.Add(header);

            var metrics = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 10), FlowDirection = FlowDirection.RightToLeft };
            metricsGrid = metrics;
            string[] metricTitles = { "خرید کل ثبت‌شده", "خرید متفرقه", "فروش ثبت‌شده", "مطالبات", "بدهی", "پرداخت ثبت‌شده", "دریافت ثبت‌شده", "وزن خالص خرید", "سبد خرید" };
            string[] metricColors = { "#24775B", "#B17A28", "#4B83B4", "#C18423", "#A9535C", "#387C66", "#3D82A0", "#327B70", "#6674A2" };
            string[] metricIcons = { "IconBasket", "IconArchive", "IconInvoice", "IconReport", "IconBank", "IconMoney", "IconMoney", "IconProduct", "IconBasket" };
            metricValues = new TextBlock[metricTitles.Length];
            metrics.SizeChanged += (sender, args) =>
            {
                int columns = metrics.ActualWidth >= 1680 ? 5 : metrics.ActualWidth >= 1230 ? 4 : metrics.ActualWidth >= 820 ? 3 : 2;
                if (metrics.Columns != columns) metrics.Columns = columns;
            };
            for (int index = 0; index < metricTitles.Length; index++)
            {
                var cardContent = new Grid { FlowDirection = FlowDirection.RightToLeft };
                cardContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                cardContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var badge = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(14), Background = Brush(metricColors[index]), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Top };
                badge.Child = new Image { Source = Application.Current.TryFindResource(metricIcons[index]) as ImageSource, Width = 24, Height = 24, Stretch = Stretch.Uniform };
                cardContent.Children.Add(badge);
                var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                panel.Children.Add(new TextBlock { Text = metricTitles[index], FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brush("#566D60"), TextWrapping = TextWrapping.Wrap });
                metricValues[index] = new TextBlock { Text = "—", FontSize = 26, FontWeight = FontWeights.Bold, Foreground = Brush("#174B38"), Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap };
                panel.Children.Add(metricValues[index]);
                Grid.SetColumn(panel, 1);
                cardContent.Children.Add(panel);
                metrics.Children.Add(new Border
                {
                    Child = cardContent,
                    MinHeight = 92,
                    Padding = new Thickness(13, 11, 13, 11),
                    Margin = new Thickness(5),
                    Background = Brushes.White,
                    BorderBrush = Brush("#D5E3DA"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(16),
                    Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 12, ShadowDepth = 2, Opacity = 0.07 }
                });
            }
            Grid.SetRow(metrics, 1);
            root.Children.Add(metrics);

            var lists = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            lists.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            lists.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            lists.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            lists.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            lists.Children.Add(SectionTitle("اسناد اخیر"));
            var pendingTitle = SectionTitle("پرداخت‌ها و وصول‌های در انتظار بررسی");
            Grid.SetColumn(pendingTitle, 1);
            lists.Children.Add(pendingTitle);
            recentGrid = CreateGrid();
            pendingGrid = CreateGrid();
            Grid.SetRow(recentGrid, 1);
            Grid.SetRow(pendingGrid, 1);
            Grid.SetColumn(pendingGrid, 1);
            lists.Children.Add(recentGrid);
            lists.Children.Add(pendingGrid);
            Grid.SetRow(lists, 2);
            root.Children.Add(lists);

            statusText = new TextBlock { Text = "در حال خواندن آمار…", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brush("#315A46"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0), TextWrapping = TextWrapping.Wrap };
            var statusSurface = new Border { Child = statusText, Padding = new Thickness(12, 8, 12, 8), Background = Brush("#EAF3ED"), BorderBrush = Brush("#D1E2D7"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12) };
            Grid.SetRow(statusSurface, 3);
            root.Children.Add(statusSurface);
            Content = root;

            refreshButton.Click += async (sender, args) => await RefreshAsync();
            closeButton.Click += (sender, args) => CloseRequested?.Invoke(this, EventArgs.Empty);
            currencyChoice.SelectionChanged += async (sender, args) =>
            {
                if (!root.IsLoaded || bindingCurrencyChoice || string.IsNullOrWhiteSpace(Convert.ToString(currencyChoice.SelectedItem))) return;
                Database.SetSetting("CurrencyUnit", Convert.ToString(currencyChoice.SelectedItem));
                await RefreshAsync();
            };
            periodChoice.SelectionChanged += async (sender, args) => { if (root.IsLoaded) await RefreshAsync(); };
            root.PreviewKeyDown += (sender, args) => { if (args.Key == Key.Escape) { CloseRequested?.Invoke(this, EventArgs.Empty); args.Handled = true; } };
            root.Loaded += async (sender, args) => { await RefreshAsync(); if (root.IsLoaded) refreshTimer.Start(); };
            Closed += (sender, args) => refreshTimer?.Stop();
            refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            refreshTimer.Tick += async (sender, args) => await RefreshAsync();
        }

        private async Task RefreshAsync()
        {
            int current = ++generation;
            refreshButton.IsEnabled = false;
            statusText.Text = "در حال بازخوانی اطلاعات محلی…";
            try
            {
                List<CurrencyDisplayRate> configuredRates = CurrencyDisplayService.LoadRates();
                string currency = CurrencyDisplayService.ResolveDisplayUnit(configuredRates,
                    Database.GetSetting("CurrencyUnit", Convert.ToString(currencyChoice.SelectedItem)));
                bindingCurrencyChoice = true;
                try
                {
                    currencyChoice.ItemsSource = configuredRates.Select(rate => rate.Name).ToArray();
                    currencyChoice.SelectedItem = currency;
                }
                finally { bindingCurrencyChoice = false; }
                decimal rialPerDisplayUnit = CurrencyDisplayService.RialPerUnit(configuredRates, currency);
                var data = await load(currency, periodChoice.SelectedIndex);
                if (!statusText.IsVisible || current != generation) return;
                decimal[] values = { data.Purchases, data.MiscPurchases, data.Sales, data.Receivables, data.Payables, data.Paid, data.Received, data.NetPurchased, data.Baskets };
                for (int index = 0; index < values.Length; index++)
                {
                    decimal displayed = index < 7 ? CurrencyDisplayService.FromRial(values[index], rialPerDisplayUnit) : values[index];
                    string unit = index == 7 ? " کیلوگرم" : index == 8 ? " عدد" : " " + currency;
                    metricValues[index].Text = PersianText.Digits(displayed.ToString("#,0.############################", CultureInfo.InvariantCulture)) + unit;
                }
                recentGrid.ItemsSource = DisplayMoneyColumns(data.Recent, rialPerDisplayUnit, "مبلغ", "مانده");
                pendingGrid.ItemsSource = DisplayMoneyColumns(data.Pending, rialPerDisplayUnit, "مبلغ");
                statusText.Text = "آخرین بازخوانی: " + PersianText.Digits(DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture)) +
                    " · مبنای ذخیرهٔ مبلغ‌ها ریال است؛ در این نمای فقط‌خواندنی با نرخ تنظیم‌شده و واحد «" + currency + "» نمایش داده می‌شوند." +
                    (data.LegacyCount > 0 ? " · پرداخت قدیمی نیازمند تطبیق: " + PersianText.Digits(data.LegacyCount.ToString(CultureInfo.InvariantCulture)) : "");
            }
            catch (Exception ex)
            {
                if (current == generation) statusText.Text = "بازخوانی انجام نشد: " + ex.Message;
            }
            finally
            {
                if (current == generation && statusText.IsVisible) refreshButton.IsEnabled = true;
            }
        }

        private static DataView DisplayMoneyColumns(DataTable source, decimal rialPerDisplayUnit, params string[] columns)
        {
            DataTable display = source.Copy();
            foreach (string column in columns)
            {
                if (!display.Columns.Contains(column)) continue;
                foreach (DataRow row in display.Rows)
                    if (row[column] != DBNull.Value)
                        row[column] = CurrencyDisplayService.FromRial(Convert.ToDecimal(row[column], CultureInfo.InvariantCulture), rialPerDisplayUnit);
            }
            return display.DefaultView;
        }

        private static DataGrid CreateGrid()
        {
            var grid = new DataGrid
            {
                AutoGenerateColumns = true,
                IsReadOnly = true,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                CanUserReorderColumns = false,
                SelectionMode = DataGridSelectionMode.Single,
                RowHeight = 54,
                FontSize = 14,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                Background = Brushes.White,
                BorderBrush = Brush("#D8E5DC"),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(5),
                AlternatingRowBackground = Brush("#F5F8F6"),
                FlowDirection = FlowDirection.RightToLeft
            };
            grid.AutoGeneratingColumn += (sender, args) =>
            {
                if (args.PropertyName == "شناسه" || args.PropertyName == "تاریخ مرتب‌سازی")
                {
                    args.Cancel = true;
                    return;
                }
                args.Column.MinWidth = 105;
                if (args.Column is DataGridTextColumn textColumn)
                {
                    var cellText = new Style(typeof(TextBlock));
                    cellText.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
                    cellText.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
                    cellText.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(3, 2, 3, 2)));
                    textColumn.ElementStyle = cellText;
                }
            };
            return grid;
        }

        private static TextBlock SectionTitle(string text) => new TextBlock
        {
            Text = text,
            FontSize = 19,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("#24483A"),
            Margin = new Thickness(9, 4, 9, 9),
            VerticalAlignment = VerticalAlignment.Center
        };

        private static Brush Brush(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }
}

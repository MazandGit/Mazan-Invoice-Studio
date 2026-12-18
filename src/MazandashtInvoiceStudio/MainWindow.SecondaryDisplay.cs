using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;
using WinFormsScreen = System.Windows.Forms.Screen;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private SecondaryDashboardWindow secondaryDashboardWindow;

        private void SecondMonitorDashboard_Click(object sender, RoutedEventArgs e)
        {
            if (secondaryDashboardWindow != null)
            {
                secondaryDashboardWindow.Close();
                secondaryDashboardWindow = null;
                return;
            }

            WinFormsScreen screen = WinFormsScreen.AllScreens
                .Where(candidate => !candidate.Primary)
                .OrderBy(candidate => candidate.Bounds.Left)
                .FirstOrDefault();
            if (screen == null)
            {
                UiNotice.Show("نمایشگر دومی پیدا نشد. یک نمایشگر دیگر را به ویندوز وصل و فعال کنید؛ میزکار اصلی تغییری نمی‌کند.",
                    "نمایشگر دوم در دسترس نیست", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            System.Drawing.Rectangle bounds = screen.Bounds;
            var dashboard = new SecondaryDashboardWindow(
                new Rect(bounds.Left, bounds.Top, bounds.Width, bounds.Height), LoadSecondaryDashboardAsync)
            {
                Owner = this
            };
            secondaryDashboardWindow = dashboard;
            dashboard.Closed += (closedSender, closedArgs) =>
            {
                if (ReferenceEquals(secondaryDashboardWindow, dashboard)) secondaryDashboardWindow = null;
            };
            dashboard.Show();
        }

        private async Task<DashboardData> LoadSecondaryDashboardAsync(string currency, int period)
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

    internal sealed class SecondaryDashboardWindow : Window
    {
        private readonly Func<string, int, Task<DashboardData>> load;
        private readonly ComboBox currencyChoice;
        private readonly ComboBox periodChoice;
        private readonly TextBlock statusText;
        private readonly TextBlock[] metricValues;
        private readonly DataGrid recentGrid;
        private readonly DataGrid pendingGrid;
        private readonly Button refreshButton;
        private readonly DispatcherTimer refreshTimer;
        private int generation;

        internal SecondaryDashboardWindow(Rect bounds, Func<string, int, Task<DashboardData>> loadDashboard)
        {
            if (loadDashboard == null) throw new ArgumentNullException(nameof(loadDashboard));
            load = loadDashboard;
            Title = "MindMazan — نمایشگر دوم";
            Width = bounds.Width;
            Height = bounds.Height;
            Left = bounds.Left;
            Top = bounds.Top;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ShowInTaskbar = false;
            Background = Brush("#F1F6F3");
            FlowDirection = FlowDirection.RightToLeft;
            FontFamily = Application.Current.TryFindResource("AppFont") as FontFamily;
            SnapsToDevicePixels = true;

            var root = new Grid { Margin = new Thickness(24), FlowDirection = FlowDirection.RightToLeft };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(76) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(174) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });

            var header = new Grid { Margin = new Thickness(2, 0, 2, 12) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var titleBlock = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleBlock.Children.Add(new TextBlock { Text = "میزکار مازندشت", FontSize = 27, FontWeight = FontWeights.Bold, Foreground = Brush("#174B38") });
            titleBlock.Children.Add(new TextBlock { Text = "نمای زندهٔ گزارش‌ها · فقط خواندنی", FontSize = 13, Foreground = Brush("#62766D"), Margin = new Thickness(1, 3, 1, 0) });
            header.Children.Add(titleBlock);

            var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
            currencyChoice = new ComboBox { ItemsSource = new[] { "تومان", "ریال" }, SelectedIndex = 0, MinWidth = 100, ToolTip = "واحد پول آمار" };
            periodChoice = new ComboBox { ItemsSource = new[] { "امروز", "ماه جاری", "همهٔ تاریخ‌ها" }, SelectedIndex = 1, MinWidth = 130, ToolTip = "بازهٔ زمانی گزارش" };
            refreshButton = new Button { Content = "بازخوانی", MinWidth = 86, Margin = new Thickness(4), Padding = new Thickness(10, 5, 10, 5) };
            var closeButton = new Button { Content = "بستن نمایش دوم  ×", MinWidth = 142, Margin = new Thickness(4), Padding = new Thickness(10, 5, 10, 5), ToolTip = "بستن میزکار نمایشگر دوم · کلید Escape" };
            controls.Children.Add(currencyChoice);
            controls.Children.Add(periodChoice);
            controls.Children.Add(refreshButton);
            controls.Children.Add(closeButton);
            Grid.SetColumn(controls, 1);
            header.Children.Add(controls);
            root.Children.Add(header);

            var metrics = new UniformGrid { Columns = 5, Rows = 2, Margin = new Thickness(0, 0, 0, 14) };
            string[] metricTitles = { "خرید کل ثبت‌شده", "خرید متفرقه", "فروش ثبت‌شده", "مطالبات", "بدهی", "پرداخت ثبت‌شده", "دریافت ثبت‌شده", "وزن خالص خرید", "سبد خرید" };
            metricValues = new TextBlock[metricTitles.Length];
            for (int index = 0; index < metricTitles.Length; index++)
            {
                var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                panel.Children.Add(new TextBlock { Text = metricTitles[index], FontSize = 12, Foreground = Brush("#617568") });
                metricValues[index] = new TextBlock { Text = "—", FontSize = 21, FontWeight = FontWeights.Bold, Foreground = Brush("#174B38"), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
                panel.Children.Add(metricValues[index]);
                metrics.Children.Add(new Border
                {
                    Child = panel,
                    Padding = new Thickness(18, 12, 18, 12),
                    Margin = new Thickness(5),
                    Background = Brushes.White,
                    BorderBrush = Brush("#D8E5DC"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(14)
                });
            }
            Grid.SetRow(metrics, 1);
            root.Children.Add(metrics);

            var lists = new Grid { Margin = new Thickness(0, 0, 0, 10) };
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

            statusText = new TextBlock { Text = "در حال خواندن آمار…", FontSize = 11, Foreground = Brush("#62766D"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
            Grid.SetRow(statusText, 3);
            root.Children.Add(statusText);
            Content = root;

            refreshButton.Click += async (sender, args) => await RefreshAsync();
            closeButton.Click += (sender, args) => Close();
            currencyChoice.SelectionChanged += async (sender, args) => { if (IsLoaded) await RefreshAsync(); };
            periodChoice.SelectionChanged += async (sender, args) => { if (IsLoaded) await RefreshAsync(); };
            PreviewKeyDown += (sender, args) => { if (args.Key == Key.Escape) { Close(); args.Handled = true; } };
            Loaded += async (sender, args) => await RefreshAsync();
            Closed += (sender, args) => refreshTimer?.Stop();
            refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            refreshTimer.Tick += async (sender, args) => await RefreshAsync();
            refreshTimer.Start();
        }

        private async Task RefreshAsync()
        {
            int current = ++generation;
            refreshButton.IsEnabled = false;
            statusText.Text = "در حال بازخوانی اطلاعات محلی…";
            try
            {
                var data = await load(Convert.ToString(currencyChoice.SelectedItem), periodChoice.SelectedIndex);
                if (!IsVisible || current != generation) return;
                string currency = Convert.ToString(currencyChoice.SelectedItem);
                decimal[] values = { data.Purchases, data.MiscPurchases, data.Sales, data.Receivables, data.Payables, data.Paid, data.Received, data.NetPurchased, data.Baskets };
                for (int index = 0; index < values.Length; index++)
                {
                    string unit = index == 7 ? " کیلوگرم" : index == 8 ? " عدد" : " " + currency;
                    metricValues[index].Text = PersianText.Digits(values[index].ToString("#,0.##", CultureInfo.InvariantCulture)) + unit;
                }
                recentGrid.ItemsSource = data.Recent.DefaultView;
                pendingGrid.ItemsSource = data.Pending.DefaultView;
                statusText.Text = "آخرین بازخوانی: " + PersianText.Digits(DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture)) +
                    " · فقط داده‌های محلی نمایش داده می‌شوند" + (data.LegacyCount > 0 ? " · پرداخت قدیمی نیازمند تطبیق: " + PersianText.Digits(data.LegacyCount.ToString(CultureInfo.InvariantCulture)) : "");
            }
            catch (Exception ex)
            {
                if (current == generation) statusText.Text = "بازخوانی انجام نشد: " + ex.Message;
            }
            finally
            {
                if (current == generation && IsVisible) refreshButton.IsEnabled = true;
            }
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
                RowHeight = 38,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                Background = Brushes.White,
                BorderBrush = Brush("#D8E5DC"),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(5),
                FlowDirection = FlowDirection.RightToLeft
            };
            grid.AutoGeneratingColumn += (sender, args) =>
            {
                if (args.PropertyName == "شناسه" || args.PropertyName == "تاریخ مرتب‌سازی") args.Cancel = true;
                else args.Column.MinWidth = 90;
            };
            return grid;
        }

        private static TextBlock SectionTitle(string text) => new TextBlock
        {
            Text = text,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("#24483A"),
            Margin = new Thickness(8, 3, 8, 7),
            VerticalAlignment = VerticalAlignment.Center
        };

        private static Brush Brush(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }
}

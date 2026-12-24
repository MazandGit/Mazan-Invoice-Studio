using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private RemoteDashboardHost remoteDashboardHost;
        private Window remoteDashboardSettingsWindow;

        private void OpenRemoteDashboardSettings()
        {
            AuthenticatedUserSession session = UserSecurityService.CurrentSession;
            if (session == null || session.IsTestSession || !UserSecurityService.HasPermission(AppPermission.ManageSettings))
            {
                MessageBox.Show("راه‌اندازی نمایش راه‌دور فقط برای مدیر محلی مجاز است.", "دسترسی راه‌دور", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (remoteDashboardSettingsWindow != null)
            {
                remoteDashboardSettingsWindow.Activate();
                return;
            }

            var window = new Window
            {
                Title = "MindMazan · دسترسی امن به داشبورد",
                Width = 780,
                Height = 710,
                MinWidth = 560,
                MinHeight = 520,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                Background = RemoteBrush("#F1F5F2"),
                FlowDirection = FlowDirection.RightToLeft,
                ResizeMode = ResizeMode.CanResize
            };
            remoteDashboardSettingsWindow = window;
            window.Closed += (sender, args) =>
            {
                if (ReferenceEquals(remoteDashboardSettingsWindow, window)) remoteDashboardSettingsWindow = null;
            };

            var root = new StackPanel { Margin = new Thickness(22) };
            root.Children.Add(new TextBlock { Text = "داشبورد راه‌دورِ امن", FontSize = 25, FontWeight = FontWeights.Bold, Foreground = RemoteBrush("#164B3D"), Margin = new Thickness(2, 2, 2, 5) });
            root.Children.Add(new TextBlock
            {
                Text = "دستگاه‌های دیگر می‌توانند از شبکهٔ خصوصی یا VPN، با حساب محلی و ارتباط HTTPS، فقط اطلاعات داشبورد را بخوانند.",
                TextWrapping = TextWrapping.Wrap, Foreground = RemoteBrush("#596F63"), FontSize = 13, Margin = new Thickness(2, 0, 2, 15)
            });

            var notice = new Border
            {
                Background = RemoteBrush("#FFF7E7"), BorderBrush = RemoteBrush("#EAD9AE"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(13),
                Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 14),
                Child = new TextBlock
                {
                    Text = "اطلاعات قابل مشاهده شامل نام طرف‌حساب، شماره و وضعیت سند، مبالغ، پیش‌نویس‌ها و پرداخت‌های در انتظار است. سرویس به‌صورت پیش‌فرض خاموش است، فقط IPv4 خصوصی را می‌پذیرد و هیچ قاعدهٔ فایروال یا port-forward ایجاد نمی‌کند. رایانهٔ میزبان و برنامه باید روشن بمانند. برای اتصال از راه دور، گواهی اعتماد را با اثرانگشت کنترل و روی هر دستگاه نصب کنید؛ هشدار گواهی را نادیده نگیرید.",
                    TextWrapping = TextWrapping.Wrap, Foreground = RemoteBrush("#69562C"), LineHeight = 21
                }
            };
            root.Children.Add(notice);

            var portRow = new Grid { Margin = new Thickness(0, 1, 0, 10) };
            portRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            portRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            portRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var portLabel = new TextBlock { Text = "درگاه خصوصی", FontWeight = FontWeights.SemiBold, Foreground = RemoteBrush("#354F43"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            portRow.Children.Add(portLabel);
            var portInput = new TextBox
            {
                Name = "RemoteDashboardPort", Text = Database.GetSetting(RemoteDashboardHost.PortSettingKey, RemoteDashboardHost.DefaultPort.ToString(CultureInfo.InvariantCulture)),
                Height = 38, Padding = new Thickness(9, 5, 9, 5), FlowDirection = FlowDirection.LeftToRight,
                VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 5, Margin = new Thickness(0, 0, 12, 0)
            };
            NumericSpinner.Configure(portInput, 1m, RemoteDashboardHost.MinimumPort, RemoteDashboardHost.MaximumPort);
            Grid.SetColumn(portInput, 1); portRow.Children.Add(portInput);
            var portHint = new TextBlock { Text = "49152–65535", FontSize = 11, Foreground = RemoteBrush("#52665A"), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(portHint, 2); portRow.Children.Add(portHint);
            root.Children.Add(portRow);

            var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            var startButton = RemoteButton("شروع نمایش راه‌دور", "#176B53", true);
            var stopButton = RemoteButton("توقف سرویس", "#E8EFEB", false);
            var exportButton = RemoteButton("دریافت گواهی اعتماد (.cer)", "#E8EFEB", false);
            var copyButton = RemoteButton("رونوشت نشانی", "#E8EFEB", false);
            actions.Children.Add(startButton); actions.Children.Add(stopButton); actions.Children.Add(exportButton); actions.Children.Add(copyButton);
            root.Children.Add(actions);

            var statusPanel = new Border
            {
                Background = Brushes.White, BorderBrush = RemoteBrush("#D7E3DB"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 12)
            };
            var statusStack = new StackPanel();
            var stateText = new TextBlock { FontSize = 14, FontWeight = FontWeights.Bold, Foreground = RemoteBrush("#315A46"), TextWrapping = TextWrapping.Wrap };
            var addressesText = new TextBlock { FontFamily = new FontFamily("Consolas"), FontSize = 12, Foreground = RemoteBrush("#234638"), TextWrapping = TextWrapping.Wrap, FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(0, 8, 0, 8), Name = "RemoteDashboardAddresses" };
            var fingerprintText = new TextBlock { FontSize = 11, Foreground = RemoteBrush("#52665A"), TextWrapping = TextWrapping.Wrap, FlowDirection = FlowDirection.LeftToRight, Name = "RemoteDashboardFingerprint" };
            statusStack.Children.Add(stateText); statusStack.Children.Add(addressesText); statusStack.Children.Add(fingerprintText);
            statusPanel.Child = statusStack; root.Children.Add(statusPanel);

            root.Children.Add(new TextBlock
            {
                Text = "راه‌اندازی: ۱) سرویس را فقط هنگام نیاز شروع کنید. ۲) گواهی .cer را به دستگاه راه‌دور منتقل کنید و اثرانگشت SHA-256 را با این صفحه تطبیق دهید؛ سپس آن را فقط در مخزن Trusted Root همان کاربر نصب کنید. ۳) یکی از نشانی‌های HTTPS را باز کنید و با نام کاربری و گذرواژهٔ محلی وارد شوید. نشست پس از ۳۰ دقیقه بی‌کاری پایان می‌یابد. در فایروال Windows، اگر لازم شد، فقط همین درگاه را برای شبکهٔ Private مجاز کنید؛ پروفایل Public و port-forward روتر را فعال نکنید.",
                TextWrapping = TextWrapping.Wrap, Foreground = RemoteBrush("#53675B"), FontSize = 12, LineHeight = 20, Margin = new Thickness(2, 1, 2, 8)
            });
            root.Children.Add(new TextBlock
            {
                Text = "گذرواژه فقط هنگام ورود و روی HTTPS ارسال می‌شود؛ برنامه آن را در فضای مرورگر ذخیره نمی‌کند. اگر مرورگر پیشنهاد ذخیره داد، آن را رد کنید. API فقط GET داشبورد و POST ورود/خروج می‌پذیرد؛ هیچ عملیات ویرایش، صدور یا دانلود پایگاه‌داده ارائه نمی‌شود.",
                TextWrapping = TextWrapping.Wrap, Foreground = RemoteBrush("#52665A"), FontSize = 11, LineHeight = 18, Margin = new Thickness(2, 4, 2, 1)
            });

            var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            window.Content = scroll;

            void RefreshStatus()
            {
                bool running = remoteDashboardHost != null;
                stateText.Text = running ? "سرویس HTTPS فعال است · فقط شبکهٔ خصوصی/VPN" : "سرویس خاموش است · هیچ دستگاه راه‌دوری متصل نیست";
                stateText.Foreground = RemoteBrush(running ? "#176B53" : "#65776D");
                addressesText.Text = running ? string.Join(Environment.NewLine, remoteDashboardHost.EndpointUrls) : "پس از شروع، نشانی‌های IPv4 خصوصی این رایانه نمایش داده می‌شوند.";
                fingerprintText.Text = running
                    ? "اثر انگشت SHA-256 گواهی ریشه: " + remoteDashboardHost.TrustCertificateThumbprint
                    : "گواهی خصوصی در صورت شروع، برای همین حساب Windows ساخته و با DPAPI محافظت می‌شود.";
                startButton.IsEnabled = !running;
                stopButton.IsEnabled = running;
                exportButton.IsEnabled = running;
                copyButton.IsEnabled = running && remoteDashboardHost.EndpointUrls.Count > 0;
                portInput.IsEnabled = !running;
            }

            startButton.Click += (sender, args) =>
            {
                if (!int.TryParse(portInput.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int port))
                {
                    MessageBox.Show("درگاه را به‌صورت عدد صحیح وارد کنید.", "درگاه نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                try
                {
                    remoteDashboardHost = new RemoteDashboardHost(port);
                    Database.SetSetting(RemoteDashboardHost.PortSettingKey, port.ToString(CultureInfo.InvariantCulture));
                    RefreshStatus();
                }
                catch (Exception ex)
                {
                    remoteDashboardHost?.Dispose();
                    remoteDashboardHost = null;
                    MessageBox.Show("سرویس شروع نشد:\n" + ex.Message, "دسترسی راه‌دور", MessageBoxButton.OK, MessageBoxImage.Error);
                    RefreshStatus();
                }
            };
            stopButton.Click += (sender, args) =>
            {
                remoteDashboardHost?.Dispose();
                remoteDashboardHost = null;
                RefreshStatus();
            };
            exportButton.Click += (sender, args) =>
            {
                if (remoteDashboardHost == null) return;
                var save = new SaveFileDialog
                {
                    Title = "ذخیرهٔ گواهی عمومی داشبورد",
                    FileName = "MindMazan-Dashboard-Trust.cer",
                    DefaultExt = ".cer",
                    AddExtension = true,
                    Filter = "گواهی عمومی X.509 (*.cer)|*.cer",
                    OverwritePrompt = true
                };
                if (save.ShowDialog(window) != true) return;
                try
                {
                    System.IO.File.WriteAllBytes(save.FileName, remoteDashboardHost.ExportTrustCertificate());
                    MessageBox.Show("گواهی عمومی ذخیره شد. این فایل کلید خصوصی ندارد. آن را فقط به دستگاه‌های مورداعتماد بدهید و اثرانگشت SHA-256 را تطبیق دهید.",
                        "گواهی اعتماد", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex) { MessageBox.Show("ذخیرهٔ گواهی انجام نشد:\n" + ex.Message, "گواهی اعتماد", MessageBoxButton.OK, MessageBoxImage.Error); }
            };
            copyButton.Click += (sender, args) =>
            {
                if (remoteDashboardHost == null || remoteDashboardHost.EndpointUrls.Count == 0) return;
                try { Clipboard.SetText(remoteDashboardHost.EndpointUrls[0]); }
                catch (Exception ex) { MessageBox.Show("رونوشت نشانی انجام نشد:\n" + ex.Message, "نشانی داشبورد", MessageBoxButton.OK, MessageBoxImage.Warning); }
            };
            RefreshStatus();
            window.ShowDialog();
        }

        private static Button RemoteButton(string content, string color, bool primary)
        {
            return new Button
            {
                Content = content, MinWidth = primary ? 150 : 150, Height = 40, Margin = new Thickness(0, 0, 8, 7), Padding = new Thickness(12, 5, 12, 5),
                Background = RemoteBrush(color), Foreground = primary ? Brushes.White : RemoteBrush("#315A46"),
                BorderBrush = primary ? RemoteBrush("#176B53") : RemoteBrush("#D2DFD6"), FontWeight = FontWeights.SemiBold
            };
        }

        private static Brush RemoteBrush(string color) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }
}

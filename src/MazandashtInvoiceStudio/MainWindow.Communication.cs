using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Mail;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private sealed class CommunicationModeChoice
        {
            public string Value { get; set; }
            public string Title { get; set; }
        }

        private void InvoiceMessage_Click(object sender, RoutedEventArgs e)
        {
            if (invoice == null)
            {
                UiNotice.Show("ابتدا یک فاکتور باز کنید.", "ارسال پیام صورتحساب");
                return;
            }
            if (string.Equals(invoice.Status, "پیش‌نویس", StringComparison.Ordinal))
            {
                UiNotice.Show("برای ارسال پیام صورتحساب، ابتدا فاکتور را ثبت و صادر کنید.", "ارسال پیام صورتحساب");
                return;
            }

            Invoice saved;
            try
            {
                saved = Database.LoadInvoiceByUid(invoice.Uid);
                if (saved == null) throw new InvalidOperationException("فاکتور ذخیره‌شده پیدا نشد.");
            }
            catch (Exception ex)
            {
                UiNotice.Show(ex.Message, "ارسال پیام صورتحساب");
                return;
            }

            ShowInline(BuildInvoiceCommunicationPanel(saved), "ارسال پیام صورتحساب · " + saved.InvoiceNumber);
        }

        private FrameworkElement BuildInvoiceCommunicationPanel(Invoice saved)
        {
            string defaultChannel = Database.GetSetting("InvoiceCommunication.LastChannel", "sms");
            if (InvoiceCommunicationService.FindChannel(defaultChannel) == null) defaultChannel = "sms";

            var root = new DockPanel { Margin = new Thickness(14), FlowDirection = FlowDirection.RightToLeft };
            var heading = new StackPanel { Margin = new Thickness(4, 0, 4, 10) };
            heading.Children.Add(new TextBlock
            {
                Text = "ارسال خلاصهٔ صورتحساب",
                FontSize = 21,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(23, 72, 56))
            });
            heading.Children.Add(new TextBlock
            {
                Text = "متن خلاصه پیش‌فرض است؛ تصویر یا PDF به‌صورت خودکار پیوست نمی‌شود. برای هر کانال، ارسال مستقیم API یا بازکردن برنامهٔ مقصد را جداگانه تنظیم کنید.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(83, 103, 93)),
                Margin = new Thickness(0, 4, 0, 0)
            });
            DockPanel.SetDock(heading, Dock.Top);
            root.Children.Add(heading);

            var footer = new WrapPanel { Margin = new Thickness(0, 10, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var sendButton = new Button { MinWidth = 190, MinHeight = 42, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(3), Background = new SolidColorBrush(Color.FromRgb(23, 107, 91)), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold };
            var settingsButton = new Button { Content = "تنظیمات کانال‌ها", MinWidth = 132, MinHeight = 40, Margin = new Thickness(3), Padding = new Thickness(12, 6, 12, 6) };
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 5, 8, 5), Foreground = new SolidColorBrush(Color.FromRgb(61, 83, 70)) };
            footer.Children.Add(sendButton);
            footer.Children.Add(settingsButton);
            footer.Children.Add(status);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var content = new StackPanel { Margin = new Thickness(3, 0, 8, 2), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Stretch };
            scroll.Content = content;
            root.Children.Add(scroll);

            var channelBox = new ComboBox
            {
                ItemsSource = InvoiceCommunicationService.Channels,
                DisplayMemberPath = "Title",
                SelectedValuePath = "Key",
                MinWidth = 230,
                Height = 36,
                SelectedValue = defaultChannel
            };
            var recipientBox = new TextBox { MinHeight = 36, FlowDirection = FlowDirection.LeftToRight, TextAlignment = TextAlignment.Left, VerticalContentAlignment = VerticalAlignment.Center };
            var messageBox = new TextBox { MinHeight = 230, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 14, Padding = new Thickness(10), FlowDirection = FlowDirection.RightToLeft };
            messageBox.Text = InvoiceCommunicationService.BuildSummary(saved);
            var channelInfo = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 5, 4, 10), Foreground = new SolidColorBrush(Color.FromRgb(72, 98, 82)) };

            content.Children.Add(CommunicationField("کانال ارسال", channelBox));
            content.Children.Add(CommunicationField("گیرنده · شماره، شناسهٔ کاربری یا نشانی ایمیل", recipientBox));
            content.Children.Add(new TextBlock { Text = "متن پیام (قابل ویرایش)", Margin = new Thickness(4, 10, 4, 3), FontWeight = FontWeights.SemiBold });
            content.Children.Add(messageBox);
            content.Children.Add(channelInfo);

            string previousSuggested = InvoiceCommunicationService.DefaultRecipient(defaultChannel, saved);
            recipientBox.Text = previousSuggested;

            Action updateChannel = () =>
            {
                string key = Convert.ToString(channelBox.SelectedValue);
                if (string.IsNullOrWhiteSpace(key)) return;
                string current = recipientBox.Text ?? "";
                if (string.IsNullOrWhiteSpace(current) || string.Equals(current, previousSuggested, StringComparison.Ordinal))
                    recipientBox.Text = InvoiceCommunicationService.DefaultRecipient(key, saved);
                previousSuggested = InvoiceCommunicationService.DefaultRecipient(key, saved);
                Database.SetSetting("InvoiceCommunication.LastChannel", key);
                InvoiceCommunicationSettings config = InvoiceCommunicationService.Load(key);
                channelInfo.Text = InvoiceCommunicationService.ModeLabel(config);
                if (key == "whatsapp") channelInfo.Text += " شمارهٔ واتساپ را با کد کشور وارد کنید؛ علامت + و فاصله‌ها هنگام بازکردن پیوند حذف می‌شوند.";
                if (key == "telegram" && config.Mode == "app") channelInfo.Text += " در حالت اشتراک‌گذاری تلگرام، انتخاب گیرنده را می‌توانید در خود برنامه انجام دهید.";
                sendButton.Content = config.Mode == "http" ? "ارسال مستقیم از API" : config.Mode == "smtp" ? "ارسال ایمیل مستقیم" : "بازکردن برنامه با متن آماده";
            };
            channelBox.SelectionChanged += (s, args) => updateChannel();
            updateChannel();

            settingsButton.Click += (s, args) => ShowSettingsHub(5);
            sendButton.Click += async (s, args) =>
            {
                string channelKey = Convert.ToString(channelBox.SelectedValue);
                string recipient = (recipientBox.Text ?? "").Trim();
                string message = messageBox.Text ?? "";
                if (string.IsNullOrWhiteSpace(channelKey)) { status.Text = "یک کانال ارسال انتخاب کنید."; return; }
                InvoiceCommunicationSettings config = InvoiceCommunicationService.Load(channelKey);
                bool recipientOptional = channelKey == "telegram" && config.Mode == "app";
                if (string.IsNullOrWhiteSpace(recipient) && !recipientOptional) { status.Text = "گیرنده را وارد کنید."; recipientBox.Focus(); return; }
                if (string.IsNullOrWhiteSpace(message)) { status.Text = "متن خلاصهٔ پیام خالی است."; messageBox.Focus(); return; }

                sendButton.IsEnabled = false;
                try
                {
                    if (config.Mode == "http")
                    {
                        await InvoiceCommunicationService.SendHttpAsync(config, recipient, message, saved);
                        status.Text = "درگاه HTTP پاسخ موفق داد؛ متن خلاصه ارسال شد و هیچ فایلی پیوست نشد.";
                    }
                    else if (config.Mode == "smtp" && channelKey == "email")
                    {
                        await InvoiceCommunicationService.SendSmtpAsync(config, recipient, InvoiceCommunicationService.Subject(saved), message);
                        status.Text = "ایمیل از طریق SMTP ارسال شد؛ هیچ فایلی پیوست نشد.";
                    }
                    else
                    {
                        if (channelKey == "email")
                        {
                            try { new MailAddress(recipient); }
                            catch (FormatException) { throw new InvalidOperationException("نشانی گیرندهٔ ایمیل معتبر نیست."); }
                        }
                        try { Clipboard.SetText(message); }
                        catch { status.Text = "متن آماده شد، اما کپی در کلیپ‌بورد ممکن نشد؛ متن را از کادر بالا کپی کنید."; }

                        string address = InvoiceCommunicationService.BuildLaunchUri(config, recipient, message, saved);
                        if (string.IsNullOrWhiteSpace(address))
                        {
                            status.Text = "متن در کلیپ‌بورد آماده شد؛ برای این کانال پیوند برنامه را در تنظیمات وارد کنید.";
                        }
                        else if (!InvoiceCommunicationService.IsAllowedLaunchUri(address))
                        {
                            status.Text = "پیوند برنامه معتبر یا مجاز نیست؛ پیوند HTTP/HTTPS یا برنامهٔ پشتیبانی‌شده را در تنظیمات وارد کنید.";
                        }
                        else
                        {
                            try
                            {
                                Process.Start(new ProcessStartInfo { FileName = address, UseShellExecute = true });
                                status.Text = "متن خلاصه در کلیپ‌بورد کپی شد و پیوند برنامه باز شد؛ در صورت نیاز متن را در کادر پیام جای‌گذاری کنید.";
                            }
                            catch
                            {
                                status.Text = "متن خلاصه در کلیپ‌بورد کپی شد، اما برنامه باز نشد؛ متن را در برنامهٔ مقصد جای‌گذاری کنید.";
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    status.Text = ex.Message;
                }
                finally { sendButton.IsEnabled = true; }
            };

            return root;
        }

        private FrameworkElement CommunicationSettingsPanel()
        {
            var root = new DockPanel { Margin = new Thickness(12), FlowDirection = FlowDirection.RightToLeft };
            var intro = new StackPanel { Margin = new Thickness(4, 2, 4, 12) };
            intro.Children.Add(new TextBlock { Text = "تنظیمات کانال‌های ارتباطی", FontSize = 21, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(23, 72, 56)) });
            intro.Children.Add(new TextBlock
            {
                Text = "برای هر کانال تنظیم جداگانه دارید: SMS با درگاه HTTP عمومی، پیام‌رسان‌ها با API دلخواه یا بازکردن برنامه، و ایمیل با API، SMTP یا برنامهٔ ایمیل. کلیدها و گذرواژه‌ها با DPAPI برای کاربر جاری ویندوز رمزگذاری می‌شوند؛ آن‌ها را در گفتگو یا فایل تنظیمات وارد نکنید.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(80, 100, 90)),
                Margin = new Thickness(0, 5, 0, 0)
            });
            DockPanel.SetDock(intro, Dock.Top);
            root.Children.Add(intro);

            var bottom = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            var saveButton = new Button { Content = "ذخیرهٔ این کانال", MinWidth = 150, MinHeight = 40, Margin = new Thickness(3), Padding = new Thickness(12, 7, 12, 7), Background = new SolidColorBrush(Color.FromRgb(23, 107, 91)), Foreground = Brushes.White };
            var saveStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 4, 9, 4) };
            bottom.Children.Add(saveButton);
            bottom.Children.Add(saveStatus);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var fields = new StackPanel { Margin = new Thickness(4, 0, 8, 0), MaxWidth = 950 };
            scroll.Content = fields;
            root.Children.Add(scroll);

            var channelBox = new ComboBox { ItemsSource = InvoiceCommunicationService.Channels, DisplayMemberPath = "Title", SelectedValuePath = "Key", MinWidth = 260, Height = 36 };
            var modeBox = new ComboBox { MinWidth = 260, Height = 36, DisplayMemberPath = "Title", SelectedValuePath = "Value" };
            var launchBox = new TextBox { MinHeight = 56, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FlowDirection = FlowDirection.LeftToRight };
            var endpointBox = new TextBox { MinHeight = 36, FlowDirection = FlowDirection.LeftToRight };
            var methodBox = new ComboBox { ItemsSource = new[] { "GET", "POST", "PUT", "PATCH" }, MinWidth = 120, Height = 34 };
            var contentTypeBox = new TextBox { MinHeight = 34, FlowDirection = FlowDirection.LeftToRight };
            var authHeaderNameBox = new TextBox { MinHeight = 34, FlowDirection = FlowDirection.LeftToRight };
            var authHeaderPrefixBox = new TextBox { MinHeight = 34, FlowDirection = FlowDirection.LeftToRight };
            var apiSecretBox = new PasswordBox { MinHeight = 34 };
            var clearApiSecretCheck = new CheckBox { Content = "کلید API ذخیره‌شده حذف شود", Margin = new Thickness(4, 5, 4, 5) };
            var apiSecretStatus = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(82, 105, 91)), Margin = new Thickness(4, 2, 4, 6), TextWrapping = TextWrapping.Wrap };
            var requestBox = new TextBox { MinHeight = 145, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, FlowDirection = FlowDirection.LeftToRight, FontFamily = new FontFamily("Consolas") };

            var smtpHostBox = new TextBox { MinHeight = 34, FlowDirection = FlowDirection.LeftToRight };
            var smtpPortBox = new TextBox { MinHeight = 34, FlowDirection = FlowDirection.LeftToRight, Text = "587" };
            var smtpFromBox = new TextBox { MinHeight = 34, FlowDirection = FlowDirection.LeftToRight };
            var smtpUserBox = new TextBox { MinHeight = 34, FlowDirection = FlowDirection.LeftToRight };
            var smtpPasswordBox = new PasswordBox { MinHeight = 34 };
            var smtpSslCheck = new CheckBox { Content = "اتصال رمزگذاری‌شدهٔ TLS/SSL", IsChecked = true, Margin = new Thickness(4, 7, 4, 7) };
            var clearSmtpPasswordCheck = new CheckBox { Content = "گذرواژهٔ SMTP ذخیره‌شده حذف شود", Margin = new Thickness(4, 5, 4, 5) };
            var smtpSecretStatus = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(82, 105, 91)), Margin = new Thickness(4, 2, 4, 6), TextWrapping = TextWrapping.Wrap };

            fields.Children.Add(CommunicationField("کانال", channelBox));
            fields.Children.Add(CommunicationField("روش ارسال این کانال", modeBox));

            var appPanel = new StackPanel();
            appPanel.Children.Add(CommunicationField("پیوند بازکردن برنامه / صفحهٔ کانال", launchBox));
            appPanel.Children.Add(new TextBlock
            {
                Text = "متغیرهای پیوند: {{recipient_url}}، {{message_url}}، {{subject_url}} و {{invoice_number}}. پیش از بازکردن برنامه، متن در کلیپ‌بورد کپی می‌شود.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(87, 104, 95)),
                Margin = new Thickness(4, 3, 4, 10)
            });
            fields.Children.Add(appPanel);

            var apiPanel = new StackPanel();
            apiPanel.Children.Add(CommunicationField("نشانی API · HTTP/HTTPS؛ می‌توانید از {{token}} در مسیر استفاده کنید", endpointBox));
            apiPanel.Children.Add(CommunicationField("روش HTTP", methodBox));
            apiPanel.Children.Add(CommunicationField("نوع محتوا", contentTypeBox));
            apiPanel.Children.Add(CommunicationField("نام هدر احراز هویت (برای نمونه Authorization یا X-API-Key)", authHeaderNameBox));
            apiPanel.Children.Add(CommunicationField("پیشوند مقدار هدر (برای نمونه Bearer با فاصله؛ برای API Key خالی)", authHeaderPrefixBox));
            apiPanel.Children.Add(CommunicationField("کلید / توکن API · خالی بگذارید تا مقدار ذخیره‌شده حفظ شود", apiSecretBox));
            apiPanel.Children.Add(clearApiSecretCheck);
            apiPanel.Children.Add(apiSecretStatus);
            apiPanel.Children.Add(CommunicationField("قالب بدنهٔ درخواست · متغیرها داخل رشتهٔ JSON قرار می‌گیرند", requestBox));
            apiPanel.Children.Add(new TextBlock
            {
                Text = "متغیرهای قابل استفاده: {{recipient}}، {{phone}}، {{message}}، {{invoice_number}}، {{customer}}، {{amount}}، {{currency}}، {{subject}} و {{token}}. کلید واقعی را داخل URL یا قالب بدنه ننویسید؛ آن را در فیلد رمزگذاری‌شده وارد و با {{token}} جایگزین کنید. برای GET، پارامترهای لازم را در URL قرار دهید؛ اگر نوع محتوا application/x-www-form-urlencoded باشد، مقدار متغیرها به‌صورت URL-encoded جایگزین می‌شود. نشانی HTTPS توصیه می‌شود.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(87, 104, 95)),
                Margin = new Thickness(4, 3, 4, 10)
            });
            fields.Children.Add(apiPanel);

            var smtpPanel = new StackPanel();
            smtpPanel.Children.Add(CommunicationField("سرور SMTP", smtpHostBox));
            smtpPanel.Children.Add(CommunicationField("درگاه SMTP", smtpPortBox));
            smtpPanel.Children.Add(CommunicationField("نشانی فرستنده", smtpFromBox));
            smtpPanel.Children.Add(CommunicationField("نام کاربری SMTP (در صورت نیاز)", smtpUserBox));
            smtpPanel.Children.Add(CommunicationField("گذرواژهٔ SMTP · خالی بگذارید تا مقدار ذخیره‌شده حفظ شود", smtpPasswordBox));
            smtpPanel.Children.Add(clearSmtpPasswordCheck);
            smtpPanel.Children.Add(smtpSecretStatus);
            smtpPanel.Children.Add(smtpSslCheck);
            fields.Children.Add(smtpPanel);

            bool loading = false;
            string currentChannelKey = "";
            Action updateVisibility = () =>
            {
                string mode = Convert.ToString(modeBox.SelectedValue);
                appPanel.Visibility = mode == "app" ? Visibility.Visible : Visibility.Collapsed;
                apiPanel.Visibility = mode == "http" ? Visibility.Visible : Visibility.Collapsed;
                bool isEmail = string.Equals(Convert.ToString(channelBox.SelectedValue), "email", StringComparison.Ordinal);
                smtpPanel.Visibility = isEmail && mode == "smtp" ? Visibility.Visible : Visibility.Collapsed;
            };

            Action<bool> saveCurrent = showSuccess =>
            {
                if (string.IsNullOrWhiteSpace(currentChannelKey)) return;
                try
                {
                    InvoiceCommunicationSettings config = InvoiceCommunicationService.Load(currentChannelKey);
                    config.Mode = Convert.ToString(modeBox.SelectedValue);
                    config.Endpoint = endpointBox.Text;
                    config.HttpMethod = Convert.ToString(methodBox.SelectedItem);
                    config.ContentType = contentTypeBox.Text;
                    config.AuthHeaderName = authHeaderNameBox.Text;
                    config.AuthHeaderPrefix = authHeaderPrefixBox.Text;
                    config.RequestTemplate = requestBox.Text;
                    config.LaunchUri = launchBox.Text;
                    config.ApiSecretInput = apiSecretBox.Password;
                    config.ClearApiSecret = clearApiSecretCheck.IsChecked == true;
                    config.SmtpHost = smtpHostBox.Text;
                    config.SmtpPort = smtpPortBox.Text;
                    config.SmtpFrom = smtpFromBox.Text;
                    config.SmtpUser = smtpUserBox.Text;
                    config.SmtpPasswordInput = smtpPasswordBox.Password;
                    config.ClearSmtpPassword = clearSmtpPasswordCheck.IsChecked == true;
                    config.SmtpSsl = smtpSslCheck.IsChecked == true;
                    InvoiceCommunicationService.Save(config);
                    apiSecretBox.Password = string.Empty;
                    smtpPasswordBox.Password = string.Empty;
                    clearApiSecretCheck.IsChecked = false;
                    clearSmtpPasswordCheck.IsChecked = false;
                    InvoiceCommunicationSettings stored = InvoiceCommunicationService.Load(currentChannelKey);
                    apiSecretStatus.Text = stored.HasApiSecret ? "کلید ذخیره شده است؛ برای تغییر، مقدار تازه وارد کنید." : "کلیدی ذخیره نشده است.";
                    smtpSecretStatus.Text = stored.HasSmtpPassword ? "گذرواژه ذخیره شده است؛ برای تغییر، مقدار تازه وارد کنید." : "گذرواژه‌ای ذخیره نشده است.";
                    saveStatus.Text = showSuccess ? "تنظیمات کانال ذخیره شد." : "تغییرات کانال قبلی ذخیره شد.";
                }
                catch (Exception ex)
                {
                    saveStatus.Text = "ذخیرهٔ تنظیمات انجام نشد: " + ex.Message;
                    if (showSuccess) UiNotice.Show(ex.Message, "ذخیرهٔ تنظیمات ارتباطات");
                }
            };

            Action<string> loadChannel = key =>
            {
                if (string.IsNullOrWhiteSpace(key)) return;
                loading = true;
                try
                {
                    InvoiceCommunicationChannel channel = InvoiceCommunicationService.FindChannel(key);
                    InvoiceCommunicationSettings config = InvoiceCommunicationService.Load(key);
                    currentChannelKey = key;
                    var choices = new List<CommunicationModeChoice>
                    {
                        new CommunicationModeChoice { Value = "app", Title = "بازکردن برنامه با متن آماده" },
                        new CommunicationModeChoice { Value = "http", Title = "ارسال مستقیم از API عمومی" }
                    };
                    if (channel != null && channel.SupportsSmtp)
                        choices.Add(new CommunicationModeChoice { Value = "smtp", Title = "ارسال مستقیم از طریق SMTP" });
                    modeBox.ItemsSource = choices;
                    modeBox.SelectedValue = choices.Any(x => x.Value == config.Mode) ? config.Mode : "app";
                    endpointBox.Text = config.Endpoint;
                    methodBox.SelectedItem = config.HttpMethod;
                    contentTypeBox.Text = config.ContentType;
                    authHeaderNameBox.Text = config.AuthHeaderName;
                    authHeaderPrefixBox.Text = config.AuthHeaderPrefix;
                    requestBox.Text = config.RequestTemplate;
                    launchBox.Text = config.LaunchUri;
                    apiSecretBox.Password = string.Empty;
                    smtpHostBox.Text = config.SmtpHost;
                    smtpPortBox.Text = config.SmtpPort;
                    smtpFromBox.Text = config.SmtpFrom;
                    smtpUserBox.Text = config.SmtpUser;
                    smtpPasswordBox.Password = string.Empty;
                    smtpSslCheck.IsChecked = config.SmtpSsl;
                    clearApiSecretCheck.IsChecked = false;
                    clearSmtpPasswordCheck.IsChecked = false;
                    apiSecretStatus.Text = config.HasApiSecret ? "کلید ذخیره شده است؛ برای تغییر، مقدار تازه وارد کنید." : "کلیدی ذخیره نشده است.";
                    smtpSecretStatus.Text = config.HasSmtpPassword ? "گذرواژه ذخیره شده است؛ برای تغییر، مقدار تازه وارد کنید." : "گذرواژه‌ای ذخیره نشده است.";
                    saveStatus.Text = "تنظیمات «" + (channel?.Title ?? key) + "» را بررسی کنید.";
                }
                finally { loading = false; }
                updateVisibility();
            };

            channelBox.SelectedValue = "sms";
            channelBox.SelectionChanged += (s, args) =>
            {
                if (loading) return;
                string next = Convert.ToString(channelBox.SelectedValue);
                if (string.IsNullOrWhiteSpace(next) || next == currentChannelKey) return;
                saveCurrent(false);
                loadChannel(next);
            };
            modeBox.SelectionChanged += (s, args) => { if (!loading) updateVisibility(); };
            saveButton.Click += (s, args) => saveCurrent(true);
            loadChannel("sms");

            return root;
        }

        private static FrameworkElement CommunicationField(string title, Control control)
        {
            var panel = new StackPanel { Margin = new Thickness(4, 5, 4, 7) };
            panel.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3), FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(49, 70, 59)) });
            panel.Children.Add(control);
            return panel;
        }
    }
}

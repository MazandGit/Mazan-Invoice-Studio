using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Mail;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private string BuildDashboardManagementSummary(DashboardData data, string currency, int periodIndex)
        {
            string period = periodIndex == 0 ? "امروز" : periodIndex == 2 ? "همهٔ تاریخ‌ها" : "ماه جاری";
            var lines = new List<string>
            {
                "خلاصهٔ مدیریتی مازندشت",
                "بازه: " + period + " · واحد پول: " + currency,
                "خرید ثبت‌شده: " + JournalMoney(data.Purchases) + " " + currency,
                "فروش ثبت‌شده: " + JournalMoney(data.Sales) + " " + currency,
                "پرداخت خرید: " + JournalMoney(data.Paid) + " " + currency + " · دریافت فروش: " + JournalMoney(data.Received) + " " + currency,
                "مطالبات: " + JournalMoney(data.Receivables) + " " + currency + " · بدهی: " + JournalMoney(data.Payables) + " " + currency,
                "وزن ورودی خالص / ناخالص: " + JournalMoney(data.NetPurchased) + " / " + JournalMoney(data.GrossPurchased) + " کیلوگرم",
                "وزن خروجی خالص / ناخالص: " + JournalMoney(data.NetSold) + " / " + JournalMoney(data.GrossSold) + " کیلوگرم",
                "سبد ورودی / خروجی: " + JournalMoney(data.Baskets) + " / " + JournalMoney(data.BasketsSold),
                "مبلغ در انتظار پرداخت / وصول: " + JournalMoney(data.PendingAmount) + " " + currency +
                    " · ردیف‌های پیگیری: " + PersianText.Digits(data.Pending.Rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                "پیش‌نویس‌های جدا از جمع قطعی: " + PersianText.Digits(data.DraftCount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                "اسناد با نوع نامشخص که از جمع قطعی کنار گذاشته شده‌اند: " + PersianText.Digits(data.UnknownCount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                "گزارش فقط برای مرور داخلی است؛ پیش‌نویس‌ها در خرید، فروش و ماندهٔ قطعی محاسبه نشده‌اند."
            };
            if (data.LegacyCount > 0)
                lines.Insert(lines.Count - 1, "پرداخت‌های ثبت قدیمی نیازمند تطبیق: " + PersianText.Digits(data.LegacyCount.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            return PersianText.Digits(string.Join(Environment.NewLine, lines));
        }

        private void OpenDashboardManagementSummary()
        {
            if (dashboardData == null)
            {
                if (dashboardMessage != null) dashboardMessage.Text = "ابتدا میزکار را بازخوانی کنید تا خلاصه بر اساس داده‌های تازه ساخته شود.";
                return;
            }

            DashboardData snapshot = dashboardData;
            string currency = Convert.ToString(dashboardCurrency?.SelectedItem);
            int periodIndex = dashboardPeriod?.SelectedIndex ?? 1;
            string summary = BuildDashboardManagementSummary(snapshot, currency, periodIndex);
            string subject = "خلاصهٔ مدیریت · " + (periodIndex == 0 ? "امروز" : periodIndex == 2 ? "همهٔ تاریخ‌ها" : "ماه جاری") + " · " + currency;

            var root = new DockPanel { Margin = new Thickness(14), FlowDirection = FlowDirection.RightToLeft };
            var heading = new StackPanel { Margin = new Thickness(4, 0, 4, 10) };
            heading.Children.Add(new TextBlock { Text = "خلاصهٔ مدیر", FontSize = 21, FontWeight = FontWeights.Bold, Foreground = Brush("#174838") });
            heading.Children.Add(new TextBlock
            {
                Text = "هیچ پیامی خودکار ارسال نمی‌شود. خلاصه را بازبینی و در صورت نیاز ویرایش کنید، یک کانال و گیرنده انتخاب کنید، سپس فقط با دکمهٔ ارسال اقدام کنید. ارسال مستقیم یا بازکردن برنامه مطابق تنظیمات همان کانال است؛ پیوست خودکار نداریم.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("#536D64"),
                Margin = new Thickness(0, 4, 0, 0)
            });
            DockPanel.SetDock(heading, Dock.Top);
            root.Children.Add(heading);

            var footer = new WrapPanel { Margin = new Thickness(0, 10, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var sendButton = new Button { Content = "ارسال پس از بازبینی", MinWidth = 190, MinHeight = 42, Margin = new Thickness(3), Padding = new Thickness(14, 7, 14, 7), Background = Brush("#176B5B"), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, IsEnabled = false };
            var settingsButton = new Button { Content = "تنظیمات کانال‌ها", MinWidth = 132, MinHeight = 40, Margin = new Thickness(3), Padding = new Thickness(12, 6, 12, 6) };
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 5, 8, 5), Foreground = Brush("#405C50") };
            footer.Children.Add(sendButton);
            footer.Children.Add(settingsButton);
            footer.Children.Add(status);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var content = new StackPanel { Margin = new Thickness(3, 0, 8, 2), MaxWidth = 950, HorizontalAlignment = HorizontalAlignment.Stretch };
            scroll.Content = content;
            root.Children.Add(scroll);

            var channelBox = new ComboBox
            {
                ItemsSource = InvoiceCommunicationService.Channels,
                DisplayMemberPath = "Title",
                SelectedValuePath = "Key",
                MinWidth = 250,
                Height = 36,
                SelectedIndex = -1
            };
            var recipientBox = new TextBox { MinHeight = 36, FlowDirection = FlowDirection.LeftToRight, TextAlignment = TextAlignment.Left, VerticalContentAlignment = VerticalAlignment.Center };
            var messageBox = new TextBox { Text = summary, MinHeight = 270, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 14, Padding = new Thickness(10), FlowDirection = FlowDirection.RightToLeft };
            var channelInfo = new TextBlock { Text = "برای فعال‌شدن ارسال، ابتدا کانال را خودتان انتخاب کنید.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 5, 4, 10), Foreground = Brush("#52675B") };
            dashboardManagementChannelBox = channelBox;
            dashboardManagementRecipientBox = recipientBox;
            dashboardManagementMessageBox = messageBox;
            dashboardManagementSendButton = sendButton;

            content.Children.Add(CommunicationField("کانال ارسال · الزامی", channelBox));
            content.Children.Add(CommunicationField("گیرنده · شماره، شناسهٔ کاربری یا نشانی ایمیل", recipientBox));
            content.Children.Add(new TextBlock { Text = "متن خلاصهٔ داخلی · قابل بازبینی و ویرایش", Margin = new Thickness(4, 10, 4, 3), FontWeight = FontWeights.SemiBold });
            content.Children.Add(messageBox);
            content.Children.Add(channelInfo);

            Action updateReadyState = () =>
            {
                string key = Convert.ToString(channelBox.SelectedValue);
                if (string.IsNullOrWhiteSpace(key))
                {
                    channelInfo.Text = "برای فعال‌شدن ارسال، ابتدا کانال را خودتان انتخاب کنید.";
                    sendButton.IsEnabled = false;
                    return;
                }
                try
                {
                    InvoiceCommunicationSettings config = InvoiceCommunicationService.Load(key);
                    channelInfo.Text = InvoiceCommunicationService.ModeLabel(config);
                    sendButton.Content = config.Mode == "http" ? "ارسال خلاصه از API" :
                        config.Mode == "smtp" ? "ارسال خلاصه با ایمیل" : "بازکردن برنامه با متن خلاصه";
                    sendButton.IsEnabled = !string.IsNullOrWhiteSpace(recipientBox.Text) &&
                        !string.IsNullOrWhiteSpace(messageBox.Text);
                }
                catch (Exception ex)
                {
                    channelInfo.Text = "خواندن تنظیمات این کانال ناموفق بود: " + ex.Message;
                    sendButton.IsEnabled = false;
                }
            };
            channelBox.SelectionChanged += (sender, args) => updateReadyState();
            recipientBox.TextChanged += (sender, args) => updateReadyState();
            messageBox.TextChanged += (sender, args) => updateReadyState();

            settingsButton.Click += (sender, args) => ShowSettingsHub(5);
            sendButton.Click += async (sender, args) =>
            {
                string key = Convert.ToString(channelBox.SelectedValue);
                string recipient = (recipientBox.Text ?? "").Trim();
                string message = messageBox.Text ?? "";
                if (string.IsNullOrWhiteSpace(key)) { status.Text = "یک کانال ارسال انتخاب کنید."; return; }
                if (string.IsNullOrWhiteSpace(message)) { status.Text = "متن خلاصه خالی است."; messageBox.Focus(); return; }
                InvoiceCommunicationSettings config;
                try { config = InvoiceCommunicationService.Load(key); }
                catch (Exception ex) { status.Text = ex.Message; return; }
                if (string.IsNullOrWhiteSpace(recipient))
                { status.Text = "گیرنده را وارد کنید."; recipientBox.Focus(); return; }

                sendButton.IsEnabled = false;
                try
                {
                    if (config.Mode == "http")
                    {
                        await InvoiceCommunicationService.SendHttpAsync(config, recipient, message, null, subject);
                        status.Text = "درگاه HTTP پاسخ موفق داد؛ خلاصهٔ مدیریت ارسال شد و هیچ فایلی پیوست نشد.";
                    }
                    else if (config.Mode == "smtp" && key == "email")
                    {
                        await InvoiceCommunicationService.SendSmtpAsync(config, recipient, subject, message);
                        status.Text = "ایمیل خلاصهٔ مدیریت از طریق SMTP ارسال شد؛ هیچ فایلی پیوست نشد.";
                    }
                    else
                    {
                        if (key == "email")
                        {
                            try { new MailAddress(recipient); }
                            catch (FormatException) { throw new InvalidOperationException("نشانی گیرندهٔ ایمیل معتبر نیست."); }
                        }
                        try { Clipboard.SetText(message); }
                        catch { status.Text = "متن آماده شد، اما کپی در کلیپ‌بورد ممکن نشد؛ متن را از کادر بالا کپی کنید."; }
                        string address = InvoiceCommunicationService.BuildLaunchUri(config, recipient, message, null, subject);
                        if (string.IsNullOrWhiteSpace(address))
                            status.Text = "متن در کلیپ‌بورد آماده شد؛ برای این کانال پیوند برنامه را در تنظیمات وارد کنید.";
                        else if (!InvoiceCommunicationService.IsAllowedLaunchUri(address))
                            status.Text = "پیوند برنامه معتبر یا مجاز نیست؛ تنظیمات کانال را بررسی کنید.";
                        else
                        {
                            try
                            {
                                Process.Start(new ProcessStartInfo { FileName = address, UseShellExecute = true });
                                status.Text = "با اقدام شما، پیوند برنامه باز شد و متن در کلیپ‌بورد آمادهٔ جای‌گذاری است.";
                            }
                            catch { status.Text = "متن در کلیپ‌بورد آماده است، اما برنامه باز نشد؛ آن را دستی در برنامهٔ مقصد جای‌گذاری کنید."; }
                        }
                    }
                }
                catch (Exception ex) { status.Text = ex.Message; }
                finally { updateReadyState(); }
            };

            ShowInline(root, "خلاصهٔ مدیر · انتخاب کانال و ارسال صریح");
        }
    }
}

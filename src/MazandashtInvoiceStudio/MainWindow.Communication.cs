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
using MazandashtInvoiceStudio.Core;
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
            if (!UserSecurityService.HasPermission(AppPermission.ViewInvoices))
            {
                UiNotice.Show("برای دیدن و ارسال خلاصهٔ فاکتور، مجوز مشاهدهٔ فاکتورها لازم است.", "دسترسی محدود");
                return;
            }

            Invoice messageInvoice;
            try
            {
                if (string.Equals(invoice.Status, "پیش‌نویس", StringComparison.Ordinal))
                {
                    if (!TryRefreshDraftForMessage()) return;
                    messageInvoice = invoice;
                }
                else
                {
                    messageInvoice = Database.LoadInvoiceByUid(invoice.Uid);
                    if (messageInvoice == null) throw new InvalidOperationException("فاکتور ذخیره‌شده پیدا نشد.");
                }
            }
            catch (Exception ex)
            {
                UiNotice.Show(ex.Message, "ارسال پیام صورتحساب");
                return;
            }

            string context = InvoiceMessageContextTitle(messageInvoice);
            try { ShowInline(BuildInvoiceCommunicationPanel(messageInvoice), context + " · " + (messageInvoice.InvoiceNumber ?? "")); }
            catch (Exception ex) { UiNotice.Show(ex.Message, "ساخت پنل پیام فاکتور"); }
        }

        private bool TryRefreshDraftForMessage()
        {
            if (!CommitGrid(LinesGrid) || !CommitGrid(PaymentsGrid)) return false;
            if (!TryReadDraftNumber(DiscountBox, "تخفیف", out decimal discount) ||
                !TryReadDraftNumber(ExtraCostBox, "هزینهٔ اضافی", out decimal extraCost) ||
                !TryReadDraftNumber(TaxRateBox, "ارزش افزوده", out decimal stagedTax)) return false;
            if (discount < 0m || extraCost < 0m ||
                (invoice.Options.DiscountMode == "percent" && discount > 100m))
            {
                UiNotice.Show("تخفیف و هزینهٔ اضافی باید نامنفی باشند و درصد تخفیف از صد بیشتر نباشد.", "بررسی پیش‌نویس");
                return false;
            }
            if (stagedTax < 0m || stagedTax > 100m)
            {
                UiNotice.Show("نرخ ارزش افزوده باید بین صفر تا صد باشد.", "بررسی پیش‌نویس");
                TaxRateBox.Focus();
                return false;
            }
            decimal appliedTax = invoice.Options.TaxEnabled ? invoice.Options.TaxPercent : 0m;
            if (stagedTax != appliedTax)
            {
                UiNotice.Show("نرخ ارزش افزودهٔ واردشده هنوز روی فاکتور اعمال نشده است؛ ابتدا «اعمال» را بزنید یا مقدار فیلد را با نرخ ثبت‌شده هماهنگ کنید.", "بررسی پیش‌نویس");
                TaxRateBox.Focus();
                return false;
            }
            if (!TryApplySaleSettlementFields()) return false;

            if (CustomerCombo.SelectedItem is Customer selected)
            {
                invoice.CustomerId = selected.Id;
                invoice.CustomerCode = selected.Code;
                invoice.CustomerName = selected.Name;
                invoice.CustomerPhone = selected.Phone;
            }
            else
            {
                invoice.CustomerId = 0;
                invoice.CustomerCode = "";
                invoice.CustomerName = (CustomerCombo.Text ?? "").Trim();
                invoice.CustomerPhone = "";
            }
            invoice.InvoiceNumber = (InvoiceNumberBox.Text ?? "").Trim();
            if (!JalaliDate.TryParse(IssueDateBox.Text, invoice.IssueDate, out DateTime issueDate))
            {
                ShowIssueDateError("تاریخ شمسی برای خلاصهٔ پیام معتبر نیست؛ نمونه: ۱۴۰۵/۰۵/۰۸ یا ۰۵۰۸.");
                IssueDateBox.Focus();
                IssueDateBox.SelectAll();
                return false;
            }
            ClearIssueDateError();
            invoice.IssueDate = issueDate;
            invoice.Options.DriverName = (DriverNameBox?.Text ?? "").Trim();
            invoice.Options.DriverPhone = (DriverPhoneBox?.Text ?? "").Trim();
            invoice.Options.VehiclePlate = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(InvoiceVehiclePlateControl?.Plate);
            invoice.Options.DestinationCity = (InvoiceDestinationCityBox?.Text ?? "").Trim();
            invoice.Notes = NotesBox?.Text ?? "";
            RefreshTotals();
            return true;
        }

        private void SendToFreightSeller_Click(object sender, RoutedEventArgs e)
        {
            if (invoice == null || invoice.Options == null || invoice.Options.Kind != "sale")
            {
                UiNotice.Show("ارسال خلاصهٔ بارفروشی فقط برای فاکتور فروش است.", "ارسال به بارفروش");
                return;
            }
            if (!UserSecurityService.HasPermission(AppPermission.ViewInvoices))
            {
                UiNotice.Show("برای دیدن و ارسال خلاصهٔ بار، مجوز مشاهدهٔ فاکتورها لازم است.", "دسترسی محدود");
                return;
            }

            Invoice messageInvoice;
            bool isDraft = string.Equals(invoice.Status, "پیش‌نویس", StringComparison.Ordinal);
            try
            {
                if (isDraft)
                {
                    if (!TryRefreshDraftForMessage()) return;
                    messageInvoice = invoice;
                }
                else
                {
                    messageInvoice = Database.LoadInvoiceByUid(invoice.Uid);
                    if (messageInvoice == null) throw new InvalidOperationException("فاکتور ذخیره‌شده پیدا نشد.");
                }
                if (string.IsNullOrWhiteSpace(messageInvoice.CustomerPhone))
                    throw new InvalidOperationException("شمارهٔ طرف حساب در فاکتور ثبت نشده است؛ یک طرف حساب دارای شماره انتخاب کنید.");
                if (!isDraft && string.IsNullOrWhiteSpace(messageInvoice.Options?.DriverPhone))
                {
                    DriverPhoneBox.Focus();
                    throw new InvalidOperationException("شمارهٔ راننده در این فاکتور ثبت نشده است و فاکتور صادرشده قابل ویرایش نیست؛ فاکتور فروش تازه را با شمارهٔ راننده ثبت کنید.");
                }
            }
            catch (Exception ex)
            {
                UiNotice.Show(ex.Message, "ارسال به بارفروش");
                return;
            }

            try { ShowInline(BuildInvoiceCommunicationPanel(messageInvoice, true), "ارسال به بارفروش · " + (messageInvoice.InvoiceNumber ?? "")); }
            catch (Exception ex) { UiNotice.Show(ex.Message, "ساخت پنل ارسال بار"); }
        }

        private static string InvoiceMessageContextTitle(Invoice messageInvoice)
        {
            if (messageInvoice?.Options == null || messageInvoice.Options.KindUnconfirmed) return "ارسال پیام به طرف حساب";
            if (messageInvoice.Options.Kind == "purchase") return "ارسال پیام خرید به فروشنده";
            return messageInvoice.Options.SaleMode == "settlement"
                ? "ارسال پیام فروش با صافی به خریدار"
                : "ارسال پیام فروش به خریدار";
        }

        private FrameworkElement BuildInvoiceCommunicationPanel(Invoice contextInvoice, bool dispatchToFreightSeller = false)
        {
            if (contextInvoice == null) throw new ArgumentNullException(nameof(contextInvoice));
            bool isDraft = string.Equals(contextInvoice.Status, "پیش‌نویس", StringComparison.Ordinal);
            bool kindConfirmed = contextInvoice.Options != null && !contextInvoice.Options.KindUnconfirmed;
            bool isPurchase = kindConfirmed && contextInvoice.Options.Kind == "purchase";
            bool isSale = kindConfirmed && contextInvoice.Options.Kind == "sale";
            bool isSettlementSale = isSale && contextInvoice.Options.SaleMode == "settlement";
            string tabTitle = !kindConfirmed ? "نوع خرید/فروش نیازمند تعیین" :
                isPurchase ? "خرید و پرداخت به فروشنده" : "فروش و دریافت از خریدار";
            string panelTitle = dispatchToFreightSeller ? "ارسال خلاصهٔ بار به بارفروش" :
                !kindConfirmed ? "پیام به طرف حساب" :
                isPurchase ? "پیام خرید به فروشنده" :
                isSettlementSale ? "پیام فروش با صافی به خریدار" : "پیام فروش به خریدار";
            string stageTitle = isDraft ? "پیش‌نویسِ در حال ثبت" : "فاکتور ثبت‌شده";
            Color accentColor = dispatchToFreightSeller ? Color.FromRgb(38, 96, 82) :
                !kindConfirmed ? Color.FromRgb(84, 99, 91) :
                isPurchase ? Color.FromRgb(45, 89, 125) :
                isSettlementSale ? Color.FromRgb(139, 101, 30) : Color.FromRgb(23, 107, 91);
            Color surfaceColor = dispatchToFreightSeller ? Color.FromRgb(238, 248, 244) :
                !kindConfirmed ? Color.FromRgb(244, 247, 245) :
                isPurchase ? Color.FromRgb(239, 246, 251) :
                isSettlementSale ? Color.FromRgb(255, 249, 235) : Color.FromRgb(237, 247, 241);
            Color borderColor = dispatchToFreightSeller ? Color.FromRgb(183, 215, 199) :
                !kindConfirmed ? Color.FromRgb(205, 218, 209) :
                isPurchase ? Color.FromRgb(190, 211, 229) :
                isSettlementSale ? Color.FromRgb(227, 205, 151) : Color.FromRgb(187, 215, 198);
            var accent = new SolidColorBrush(accentColor);
            var softSurface = new SolidColorBrush(surfaceColor);
            var softBorder = new SolidColorBrush(borderColor);

            string defaultChannel = Database.GetSetting("InvoiceCommunication.LastChannel", "sms");
            if (dispatchToFreightSeller && defaultChannel != "sms" && defaultChannel != "whatsapp") defaultChannel = "sms";
            if (InvoiceCommunicationService.FindChannel(defaultChannel) == null) defaultChannel = "sms";

            var root = new DockPanel { Name = "InvoiceCommunicationPanel", Margin = new Thickness(14), FlowDirection = FlowDirection.RightToLeft };
            var heading = new Border
            {
                Background = softSurface,
                BorderBrush = softBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(2, 0, 2, 10),
                FlowDirection = FlowDirection.RightToLeft
            };
            var headingContent = new StackPanel { FlowDirection = FlowDirection.RightToLeft };
            headingContent.Children.Add(new TextBlock
            {
                Name = "InvoiceCommunicationHeading",
                Text = panelTitle,
                FontSize = 21,
                FontWeight = FontWeights.Bold,
                Foreground = accent,
                TextAlignment = TextAlignment.Right
            });
            headingContent.Children.Add(new TextBlock
            {
                Name = "InvoiceCommunicationContextText",
                Text = "مرحلهٔ " + stageTitle + " · زبانهٔ «" + tabTitle + "»" + (isSettlementSale ? " · حالت فروش با صافی" : ""),
                Margin = new Thickness(0, 4, 0, 0),
                FontWeight = FontWeights.SemiBold,
                Foreground = accent,
                TextAlignment = TextAlignment.Right,
                TextWrapping = TextWrapping.Wrap
            });
            headingContent.Children.Add(new TextBlock
            {
                Text = isDraft
                    ? "متن بر اساس اطلاعات جاری فرم ساخته می‌شود؛ پیش‌نویس هنوز ثبت و صادر نشده است. گیرنده و جزئیات را پیش از ارسال بازبینی کنید."
                    : dispatchToFreightSeller
                        ? "گیرنده از شمارهٔ طرف حساب همین فاکتور قفل شده است؛ خلاصه شامل وزن ارسالی، پلاک و نام و موبایل راننده است. تصویر یا PDF پیوست نمی‌شود."
                        : "خلاصه بر اساس زبانهٔ فعال و طرف حساب همان فاکتور ساخته شده است؛ فایل یا PDF خودکار پیوست نمی‌شود.",
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Right,
                Foreground = new SolidColorBrush(Color.FromRgb(83, 103, 93)),
                Margin = new Thickness(0, 4, 0, 0)
            });
            heading.Child = headingContent;
            DockPanel.SetDock(heading, Dock.Top);
            root.Children.Add(heading);

            var footer = new WrapPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 10, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var sendButton = new Button
            {
                Name = "InvoiceCommunicationSendButton",
                FlowDirection = FlowDirection.RightToLeft,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                MinWidth = 190,
                MinHeight = 42,
                Padding = new Thickness(14, 7, 14, 7),
                Margin = new Thickness(3),
                Background = accent,
                BorderBrush = accent,
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold
            };
            System.Windows.Automation.AutomationProperties.SetName(sendButton, panelTitle);
            var settingsButton = new Button
            {
                Content = "تنظیمات کانال‌ها",
                FlowDirection = FlowDirection.RightToLeft,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                MinWidth = 132,
                MinHeight = 40,
                Margin = new Thickness(3),
                Padding = new Thickness(12, 6, 12, 6)
            };
            var status = new TextBlock
            {
                Name = "InvoiceCommunicationStatusText",
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 5, 8, 5),
                Foreground = new SolidColorBrush(Color.FromRgb(61, 83, 70))
            };
            footer.Children.Add(sendButton);
            footer.Children.Add(settingsButton);
            footer.Children.Add(status);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            var scroll = new ScrollViewer
            {
                FlowDirection = FlowDirection.LeftToRight,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            var content = new StackPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                Margin = new Thickness(3, 0, 8, 2),
                MaxWidth = 900,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            scroll.Content = content;
            root.Children.Add(scroll);

            var channelBox = new ComboBox
            {
                Name = "InvoiceCommunicationChannelSelector",
                FlowDirection = FlowDirection.RightToLeft,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                ItemsSource = InvoiceCommunicationService.Channels
                    .Where(channel => !dispatchToFreightSeller || channel.Key == "sms" || channel.Key == "whatsapp").ToList(),
                DisplayMemberPath = "Title",
                SelectedValuePath = "Key",
                MinWidth = 230,
                Height = 36,
                SelectedValue = defaultChannel
            };
            var recipientBox = new TextBox
            {
                Name = "InvoiceCommunicationRecipientField",
                MinHeight = 36,
                FlowDirection = FlowDirection.LeftToRight,
                TextAlignment = TextAlignment.Left,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Center,
                IsReadOnly = dispatchToFreightSeller
            };
            var messageBox = new TextBox
            {
                Name = "InvoiceCommunicationMessageField",
                MinHeight = 230,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontSize = 14,
                Padding = new Thickness(10),
                FlowDirection = FlowDirection.RightToLeft,
                TextAlignment = TextAlignment.Right,
                IsReadOnly = dispatchToFreightSeller
            };
            string message = dispatchToFreightSeller
                ? InvoiceCommunicationService.BuildSaleDispatchSummary(contextInvoice)
                : InvoiceCommunicationService.BuildSummary(contextInvoice);
            messageBox.Text = isDraft
                ? "پیش‌نویس · جهت بازبینی؛ هنوز ثبت و صادر نشده است." + Environment.NewLine + message
                : message;
            var channelInfo = new TextBlock
            {
                Name = "InvoiceCommunicationChannelInfo",
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Right,
                FlowDirection = FlowDirection.RightToLeft,
                Margin = new Thickness(4, 5, 4, 10),
                Foreground = new SolidColorBrush(Color.FromRgb(72, 98, 82))
            };

            content.Children.Add(CommunicationField("کانال ارسال", channelBox));
            content.Children.Add(CommunicationField(dispatchToFreightSeller
                ? "گیرنده · شمارهٔ طرف حساب همین فاکتور"
                : !kindConfirmed ? "گیرنده · شماره، شناسه یا نشانی ایمیل طرف حساب"
                : isPurchase ? "گیرنده · شماره، شناسه یا ایمیل فروشنده" : "گیرنده · شماره، شناسه یا ایمیل خریدار", recipientBox));
            content.Children.Add(new TextBlock
            {
                Name = "InvoiceCommunicationMessageLabel",
                Text = dispatchToFreightSeller ? "پیش‌نمایش متن ارسال بار" :
                    !kindConfirmed ? "متن پیام صورتحساب (قابل ویرایش)" :
                    isDraft ? "متن پیام پیش‌نویس (قابل ویرایش)" : isPurchase ? "متن پیام خرید (قابل ویرایش)" : "متن پیام فروش (قابل ویرایش)",
                Margin = new Thickness(4, 10, 4, 3),
                FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Right,
                FlowDirection = FlowDirection.RightToLeft
            });
            var messageCard = new Border
            {
                Background = Brushes.White,
                BorderBrush = softBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(3),
                Child = messageBox,
                FlowDirection = FlowDirection.RightToLeft
            };
            content.Children.Add(messageCard);
            content.Children.Add(channelInfo);

            string previousSuggested = dispatchToFreightSeller
                ? contextInvoice.CustomerPhone ?? ""
                : InvoiceCommunicationService.DefaultRecipient(defaultChannel, contextInvoice);
            recipientBox.Text = previousSuggested;

            Action updateChannel = () =>
            {
                string key = Convert.ToString(channelBox.SelectedValue);
                if (string.IsNullOrWhiteSpace(key)) return;
                string current = recipientBox.Text ?? "";
                if (dispatchToFreightSeller)
                {
                    recipientBox.Text = contextInvoice.CustomerPhone ?? "";
                    previousSuggested = contextInvoice.CustomerPhone ?? "";
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(current) || string.Equals(current, previousSuggested, StringComparison.Ordinal))
                        recipientBox.Text = InvoiceCommunicationService.DefaultRecipient(key, contextInvoice);
                    previousSuggested = InvoiceCommunicationService.DefaultRecipient(key, contextInvoice);
                }
                Database.SetSetting("InvoiceCommunication.LastChannel", key);
                InvoiceCommunicationSettings config = InvoiceCommunicationService.Load(key);
                channelInfo.Text = InvoiceCommunicationService.ModeLabel(config);
                if (isDraft) channelInfo.Text += " ارسال مستقیم هم بر عهدهٔ شماست؛ پیش از تأیید، متن را بازبینی کنید.";
                if (key == "whatsapp") channelInfo.Text += " شمارهٔ واتساپ را با کد کشور وارد کنید؛ علامت + و فاصله‌ها هنگام بازکردن پیوند حذف می‌شوند.";
                if (key == "telegram" && config.Mode == "app") channelInfo.Text += " در حالت اشتراک‌گذاری تلگرام، انتخاب گیرنده را می‌توانید در خود برنامه انجام دهید.";
                sendButton.Content = config.Mode == "http"
                    ? isDraft ? "ارسال پیش‌نویس با API" : "ارسال مستقیم با API"
                    : config.Mode == "smtp" ? "ارسال ایمیل مستقیم" : "بازکردن برنامه با متن آماده";
                System.Windows.Automation.AutomationProperties.SetName(sendButton,
                    panelTitle + " · " + Convert.ToString(sendButton.Content));
                sendButton.ToolTip = isDraft ? "پس از تأیید، خلاصهٔ پیش‌نویس ارسال یا در برنامهٔ مقصد آماده می‌شود." : panelTitle;
            };
            channelBox.SelectionChanged += (s, args) => updateChannel();
            updateChannel();

            settingsButton.Click += (s, args) => ShowSettingsHub(5);
            sendButton.Click += async (s, args) =>
            {
                if (!UserSecurityService.HasPermission(AppPermission.ViewInvoices))
                {
                    status.Text = "برای ارسال خلاصهٔ فاکتور، مجوز مشاهدهٔ فاکتورها لازم است.";
                    return;
                }
                string channelKey = Convert.ToString(channelBox.SelectedValue);
                string recipient = (recipientBox.Text ?? "").Trim();
                string messageText = messageBox.Text ?? "";
                if (string.IsNullOrWhiteSpace(channelKey)) { status.Text = "یک کانال ارسال انتخاب کنید."; return; }
                if (dispatchToFreightSeller && !string.Equals(recipient, (contextInvoice.CustomerPhone ?? "").Trim(), StringComparison.Ordinal))
                {
                    status.Text = "گیرندهٔ پیام باید شمارهٔ طرف حساب همین فاکتور باشد.";
                    return;
                }
                if (dispatchToFreightSeller && string.IsNullOrWhiteSpace(contextInvoice.Options?.DriverPhone))
                {
                    status.Text = "برای ارسال خلاصهٔ بار، ابتدا شمارهٔ راننده را در همین فاکتور ثبت کنید.";
                    return;
                }
                InvoiceCommunicationSettings config = InvoiceCommunicationService.Load(channelKey);
                bool recipientOptional = channelKey == "telegram" && config.Mode == "app";
                if (string.IsNullOrWhiteSpace(recipient) && !recipientOptional) { status.Text = "گیرنده را وارد کنید."; recipientBox.Focus(); return; }
                if (string.IsNullOrWhiteSpace(messageText)) { status.Text = "متن خلاصهٔ پیام خالی است."; messageBox.Focus(); return; }
                if (isDraft && UiNotice.Show(
                    "این پیام از پیش‌نویسی ساخته شده که هنوز ثبت و صادر نشده است. گیرنده، مبلغ و متن را بررسی کنید؛ ارسال ادامه یابد؟",
                    "تأیید ارسال پیام پیش‌نویس", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return;

                sendButton.IsEnabled = false;
                try
                {
                    ContactDirectoryService.RememberCommunicationRecipient(contextInvoice.CustomerName, recipient, channelKey);
                    if (config.Mode == "http")
                    {
                        await InvoiceCommunicationService.SendHttpAsync(config, recipient, messageText, contextInvoice);
                        status.Text = "درگاه HTTP پاسخ 2xx داد؛ برنامه بدنهٔ پاسخ را نمی‌خواند و پذیرش/تحویل نهایی را تأیید نمی‌کند. پاسخ API و وضعیت/هزینه را در پنل سرویس بررسی کنید؛ هیچ فایلی پیوست نشد.";
                    }
                    else if (config.Mode == "smtp" && channelKey == "email")
                    {
                        await InvoiceCommunicationService.SendSmtpAsync(config, recipient, InvoiceCommunicationService.Subject(contextInvoice), messageText);
                        status.Text = "ایمیل از طریق SMTP ارسال شد؛ هیچ فایلی پیوست نشد.";
                    }
                    else
                    {
                        if (channelKey == "email")
                        {
                            try { new MailAddress(recipient); }
                            catch (FormatException) { throw new InvalidOperationException("نشانی گیرندهٔ ایمیل معتبر نیست."); }
                        }
                        try { Clipboard.SetText(messageText); }
                        catch { status.Text = "متن آماده شد، اما کپی در کلیپ‌بورد ممکن نشد؛ متن را از کادر بالا کپی کنید."; }

                        string address = InvoiceCommunicationService.BuildLaunchUri(config, recipient, messageText, contextInvoice);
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
                                status.Text = "متن خلاصه در کلیپ‌بورد کپی شد و پیوند برنامه باز شد؛ در صورت نیاز متن را در برنامهٔ مقصد جای‌گذاری کنید.";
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
            var intro = new StackPanel { FlowDirection = FlowDirection.RightToLeft, Margin = new Thickness(4, 2, 4, 12) };
            intro.Children.Add(new TextBlock { Text = "تنظیمات کانال‌های ارتباطی", FlowDirection = FlowDirection.RightToLeft, TextAlignment = TextAlignment.Right, FontSize = 21, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(23, 72, 56)) });
            intro.Children.Add(new TextBlock
            {
                Text = "برای هر کانال تنظیم جداگانه دارید: SMS با درگاه HTTP عمومی، پیام‌رسان‌ها با API دلخواه یا بازکردن برنامه، و ایمیل با API، SMTP یا برنامهٔ ایمیل. کلیدها و گذرواژه‌ها با DPAPI برای کاربر جاری ویندوز رمزگذاری می‌شوند؛ آن‌ها را در گفتگو یا فایل تنظیمات وارد نکنید.",
                FlowDirection = FlowDirection.RightToLeft,
                TextAlignment = TextAlignment.Right,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(80, 100, 90)),
                Margin = new Thickness(0, 5, 0, 0)
            });
            DockPanel.SetDock(intro, Dock.Top);
            root.Children.Add(intro);

            var bottom = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, Margin = new Thickness(0, 10, 0, 0) };
            var saveButton = new Button { Content = "ذخیرهٔ این کانال", FlowDirection = FlowDirection.RightToLeft, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, MinWidth = 150, MinHeight = 40, Margin = new Thickness(3), Padding = new Thickness(12, 7, 12, 7), Background = new SolidColorBrush(Color.FromRgb(23, 107, 91)), Foreground = Brushes.White };
            var saveStatus = new TextBlock { FlowDirection = FlowDirection.RightToLeft, TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 4, 9, 4) };
            bottom.Children.Add(saveButton);
            bottom.Children.Add(saveStatus);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            var scroll = new ScrollViewer { FlowDirection = FlowDirection.LeftToRight, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var fields = new StackPanel { FlowDirection = FlowDirection.RightToLeft, Margin = new Thickness(4, 0, 8, 0), MaxWidth = 950 };
            scroll.Content = fields;
            root.Children.Add(scroll);

            var channelBox = new ComboBox { Name = "CommunicationChannelSelector", ItemsSource = InvoiceCommunicationService.Channels, DisplayMemberPath = "Title", SelectedValuePath = "Key", MinWidth = 260, Height = 36 };
            var modeBox = new ComboBox { Name = "CommunicationModeSelector", MinWidth = 260, Height = 36, DisplayMemberPath = "Title", SelectedValuePath = "Value" };
            var launchBox = new TextBox { Name = "CommunicationLaunchUriField", MinHeight = 56, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FlowDirection = FlowDirection.LeftToRight };
            var endpointBox = new TextBox { Name = "CommunicationEndpointField", MinHeight = 36, FlowDirection = FlowDirection.LeftToRight };
            var methodBox = new ComboBox { Name = "CommunicationHttpMethodSelector", ItemsSource = new[] { "GET", "POST", "PUT", "PATCH" }, FlowDirection = FlowDirection.LeftToRight, MinWidth = 120, Height = 34 };
            var contentTypeBox = new TextBox { Name = "CommunicationContentTypeField", MinHeight = 34, FlowDirection = FlowDirection.LeftToRight };
            var authHeaderNameBox = new TextBox { Name = "CommunicationAuthHeaderNameField", MinHeight = 34, FlowDirection = FlowDirection.LeftToRight };
            var authHeaderPrefixBox = new TextBox { Name = "CommunicationAuthHeaderPrefixField", MinHeight = 34, FlowDirection = FlowDirection.LeftToRight };
            var apiSecretBox = new PasswordBox { Name = "CommunicationApiSecretField", FlowDirection = FlowDirection.LeftToRight, MinHeight = 34 };
            var clearApiSecretCheck = new CheckBox { Content = "کلید API ذخیره‌شده حذف شود", FlowDirection = FlowDirection.RightToLeft, HorizontalContentAlignment = HorizontalAlignment.Right, Margin = new Thickness(4, 5, 4, 5) };
            var apiSecretStatus = new TextBlock { Name = "CommunicationApiSecretStatus", FlowDirection = FlowDirection.RightToLeft, TextAlignment = TextAlignment.Right, Foreground = new SolidColorBrush(Color.FromRgb(82, 105, 91)), Margin = new Thickness(4, 2, 4, 6), TextWrapping = TextWrapping.Wrap };
            var requestBox = new TextBox { Name = "CommunicationRequestTemplateField", MinHeight = 145, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, FlowDirection = FlowDirection.LeftToRight, FontFamily = new FontFamily("Consolas") };

            var smtpHostBox = new TextBox { MinHeight = 34, FlowDirection = FlowDirection.LeftToRight };
            var smtpPortBox = new TextBox { Name = "CommunicationSmtpPortField", MinHeight = 34, FlowDirection = FlowDirection.LeftToRight, Text = "587", MaxLength = 5 };
            NumericSpinner.Configure(smtpPortBox, 1m, 1m, 65535m);
            var smtpFromBox = new TextBox { MinHeight = 34, FlowDirection = FlowDirection.LeftToRight };
            var smtpUserBox = new TextBox { MinHeight = 34, FlowDirection = FlowDirection.LeftToRight };
            var smtpPasswordBox = new PasswordBox { FlowDirection = FlowDirection.LeftToRight, MinHeight = 34 };
            var smtpSslCheck = new CheckBox { Content = "استفاده از اتصال رمزگذاری‌شده", FlowDirection = FlowDirection.RightToLeft, HorizontalContentAlignment = HorizontalAlignment.Right, IsChecked = true, Margin = new Thickness(4, 7, 4, 7) };
            var clearSmtpPasswordCheck = new CheckBox { Content = "گذرواژهٔ SMTP ذخیره‌شده حذف شود", FlowDirection = FlowDirection.RightToLeft, HorizontalContentAlignment = HorizontalAlignment.Right, Margin = new Thickness(4, 5, 4, 5) };
            var smtpSecretStatus = new TextBlock { FlowDirection = FlowDirection.RightToLeft, TextAlignment = TextAlignment.Right, Foreground = new SolidColorBrush(Color.FromRgb(82, 105, 91)), Margin = new Thickness(4, 2, 4, 6), TextWrapping = TextWrapping.Wrap };

            fields.Children.Add(CommunicationField("کانال", channelBox,
                "کانال را انتخاب کنید؛ تنظیمات هر کانال مستقل ذخیره می‌شود. هنگام رفتن به کانال بعدی، تغییرات کانال قبلی ذخیره می‌شود."));
            fields.Children.Add(CommunicationField("روش ارسال این کانال", modeBox,
                "«برنامه» متن را کپی و پیوند را باز می‌کند؛ «API» متن را مستقیم می‌فرستد. برای ایمیل، SMTP هم در دسترس است."));

            var setupGuideText = new TextBlock { FlowDirection = FlowDirection.RightToLeft, TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(53, 77, 64)) };
            var setupGuide = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(235, 245, 238)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(190, 216, 199)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10),
                Margin = new Thickness(4, 5, 4, 10),
                Child = setupGuideText
            };
            fields.Children.Add(setupGuide);

            var appPanel = new StackPanel { FlowDirection = FlowDirection.RightToLeft };
            appPanel.Children.Add(CommunicationField("پیوند بازکردن برنامه / صفحهٔ کانال", launchBox,
                "پیوند رسمی برنامه یا صفحهٔ مقصد را وارد کنید. متن پیش از بازشدن در کلیپ‌بورد کپی می‌شود؛ در برنامهٔ مقصد آن را بازبینی و دستی ارسال کنید."));
            appPanel.Children.Add(new TextBlock
            {
                Text = "متغیرهای پیوند: {{recipient_url}}، {{message_url}}، {{subject_url}} و {{invoice_number}}. از واردکردن کلید API در این فیلد خودداری کنید.",
                FlowDirection = FlowDirection.RightToLeft,
                TextAlignment = TextAlignment.Right,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(87, 104, 95)),
                Margin = new Thickness(4, 3, 4, 10)
            });
            fields.Children.Add(appPanel);

            var apiPanel = new StackPanel { FlowDirection = FlowDirection.RightToLeft };
            apiPanel.Children.Add(CommunicationField("نشانی API · HTTP/HTTPS؛ می‌توانید از {{token}} در مسیر استفاده کنید", endpointBox,
                "نشانی کامل و مسیر ارسال را دقیقاً از مستندات همان ارائه‌دهنده کپی کنید. HTTPS را ترجیح دهید؛ اگر توکن در مسیر لازم است فقط {{token}} بگذارید، نه مقدار واقعی توکن."));
            apiPanel.Children.Add(CommunicationField("روش HTTP", methodBox,
                "GET، POST، PUT یا PATCH را مطابق مستندات درگاه انتخاب کنید؛ بیشتر درگاه‌های ارسال از POST استفاده می‌کنند، اما مقدار صحیح را حدس نزنید."));
            apiPanel.Children.Add(CommunicationField("نوع محتوا", contentTypeBox,
                "مقدار مستندات درگاه را وارد کنید؛ معمولاً application/json یا application/x-www-form-urlencoded است."));
            apiPanel.Children.Add(CommunicationField("نام هدر احراز هویت (برای نمونه Authorization یا X-API-Key)", authHeaderNameBox,
                "نام دقیق هدر را از مستندات ارائه‌دهنده وارد کنید. اگر توکن در URL یا بدنه است، این فیلد را فقط در صورت نیاز خالی بگذارید."));
            apiPanel.Children.Add(CommunicationField("پیشوند مقدار هدر (برای نمونه Bearer با فاصله؛ برای API Key خالی)", authHeaderPrefixBox,
                "برای Bearer دقیقاً Bearer و یک فاصله وارد کنید؛ برای X-API-Key معمولاً خالی است. دستور ارائه‌دهنده اولویت دارد."));
            apiPanel.Children.Add(CommunicationField("کلید / توکن API · خالی بگذارید تا مقدار ذخیره‌شده حفظ شود", apiSecretBox,
                "کلید را فقط در پنل محلی برنامه وارد کنید؛ با DPAPI ویندوز برای همین کاربر رمز می‌شود. خالی‌گذاشتن آن کلید ذخیره‌شده را نگه می‌دارد؛ برای حذف، گزینهٔ پایین را بزنید."));
            apiPanel.Children.Add(clearApiSecretCheck);
            apiPanel.Children.Add(apiSecretStatus);
            apiPanel.Children.Add(CommunicationField("قالب بدنهٔ درخواست · متغیرها داخل رشتهٔ JSON قرار می‌گیرند", requestBox,
                "نام فیلدها و ساختار را عین مستندات درگاه بنویسید. متغیرهای پیام/گیرنده را جای مقادیر بگذارید؛ بدنه باید JSON معتبر یا فرم URL-encoded باشد. برای GET، پارامترها را در نشانی API بگذارید."));
            apiPanel.Children.Add(new TextBlock
            {
                Text = "متغیرهای قابل استفاده: {{recipient}}، {{phone}}، {{message}}، {{invoice_number}}، {{customer}}، {{amount}}، {{currency}}، {{subject}} و {{token}}. قالب نمونهٔ عمومی: {\"to\":\"{{recipient}}\",\"message\":\"{{message}}\"}؛ نام فیلدهای این نمونه برای همهٔ سرویس‌ها درست نیست. کلید واقعی را در قالب ننویسید. در حالت application/x-www-form-urlencoded، مقدار متغیرها URL-encode می‌شود.",
                FlowDirection = FlowDirection.RightToLeft,
                TextAlignment = TextAlignment.Right,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(87, 104, 95)),
                Margin = new Thickness(4, 3, 4, 10)
            });
            fields.Children.Add(apiPanel);

            var smtpPanel = new StackPanel { FlowDirection = FlowDirection.RightToLeft };
            smtpPanel.Children.Add(CommunicationField("سرور SMTP", smtpHostBox,
                "نام میزبان SMTP را از بخش تنظیمات ارسال ایمیل ارائه‌دهنده بردارید؛ فقط نام میزبان را وارد کنید، نه نشانی وب."));
            smtpPanel.Children.Add(CommunicationField("درگاه SMTP", smtpPortBox,
                "شمارهٔ درگاه دقیق ارائه‌دهنده را وارد کنید؛ 587 مقدار آغازین است، نه تضمین تنظیم صحیح."));
            smtpPanel.Children.Add(CommunicationField("نشانی فرستنده", smtpFromBox,
                "نشانی ایمیلی را وارد کنید که در حساب سرویس ایمیل مجاز یا تأیید شده است."));
            smtpPanel.Children.Add(CommunicationField("نام کاربری SMTP (در صورت نیاز)", smtpUserBox,
                "نام کاربری SMTP ارائه‌دهنده را وارد کنید؛ گاهی این مقدار با نشانی کامل ایمیل برابر است."));
            smtpPanel.Children.Add(CommunicationField("گذرواژهٔ SMTP · خالی بگذارید تا مقدار ذخیره‌شده حفظ شود", smtpPasswordBox,
                "در صورت امکان از گذرواژهٔ برنامه (App Password) استفاده کنید. این مقدار رمز می‌شود؛ برای نگه‌داشتن مقدار قبلی خالی بگذارید."));
            smtpPanel.Children.Add(clearSmtpPasswordCheck);
            smtpPanel.Children.Add(smtpSecretStatus);
            smtpPanel.Children.Add(CommunicationField("TLS/SSL", smtpSslCheck,
                "این گزینه را مطابق تنظیم امن TLS/SSL ارائه‌دهنده انتخاب کنید؛ خاموش‌کردن آن فقط با دستور صریح ارائه‌دهنده توصیه می‌شود."));
            fields.Children.Add(smtpPanel);

            bool loading = false;
            string currentChannelKey = "";
            Action updateVisibility = () =>
            {
                string mode = Convert.ToString(modeBox.SelectedValue);
                string channelKey = Convert.ToString(channelBox.SelectedValue);
                appPanel.Visibility = mode == "app" ? Visibility.Visible : Visibility.Collapsed;
                apiPanel.Visibility = mode == "http" ? Visibility.Visible : Visibility.Collapsed;
                bool isEmail = string.Equals(channelKey, "email", StringComparison.Ordinal);
                smtpPanel.Visibility = isEmail && mode == "smtp" ? Visibility.Visible : Visibility.Collapsed;
                setupGuideText.Text = CommunicationSetupGuidance(channelKey, mode);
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

        private static string CommunicationSetupGuidance(string channelKey, string mode)
        {
            string key = (channelKey ?? "").Trim().ToLowerInvariant();
            if (mode == "app")
            {
                if (key == "sms")
                    return "حالت برنامه، پیامک را از API درگاه نمی‌فرستد؛ پیوند برنامهٔ پیامک را باز می‌کند و متن را کپی می‌کند. ارسال را در برنامهٔ مقصد بازبینی و تأیید کنید. برای ارسال خودکار، حالت «API» و اطلاعات رسمی سرویس پیامک را لازم دارید.";
                if (key == "email")
                    return "حالت برنامه، پیام را در برنامهٔ ایمیل پیش‌فرض آماده می‌کند؛ بعد از بازبینی باید خودتان Send را بزنید. برای ارسال مستقیم، SMTP یا API ایمیل را از ارائه‌دهنده تنظیم کنید.";
                return "حالت برنامه به API پیام‌رسان وصل نمی‌شود؛ متن را کپی و پیوند برنامه/صفحه را باز می‌کند. گیرنده و پیام را داخل برنامه بازبینی کنید و دستی بفرستید.";
            }
            if (mode == "smtp")
                return "برای ایمیل، میزبان، درگاه، فرستندهٔ مجاز، نام کاربری و TLS را از مستندات سرویس ایمیل بردارید؛ در صورت امکان App Password بسازید. این حالت متن را مستقیم می‌فرستد و پیوست ندارد.";
            if (key == "sms")
                return "پیامک: در پنل شرکت ارائه‌دهنده، API ارسال را فعال و URL، متد، نوع محتوا، روش احراز هویت، خط فرستنده و نمونهٔ بدنه را بگیرید. شمارهٔ گیرنده و کلیدهای بدنه باید دقیقاً مطابق مستندات همان شرکت باشند؛ قالب نمونهٔ عمومی برنامه ممکن است با درگاه شما سازگار نباشد و هر پیام می‌تواند هزینه داشته باشد.";
            if (key == "telegram")
                return "تلگرام: از BotFather ربات بسازید و توکن را در فیلد رمزگذاری‌شده وارد کنید؛ ربات باید قبلاً در گفت‌وگو شروع شده یا به گروه مجاز افزوده شده باشد. نشانی و قالب پیش‌فرض برای Bot API است؛ گیرنده باید chat_id باشد. مجوزها و chat_id را از روش رسمی ارائه‌دهندهٔ ربات بررسی کنید.";
            if (key == "whatsapp")
                return "واتساپ: از WhatsApp Business Platform یا ارائه‌دهندهٔ مجاز خود، نشانی نسخه‌دار API، شناسهٔ شمارهٔ فرستنده و access token را بگیرید. توکن را به‌صورت Bearer تنظیم کنید و قالب JSON را با مستندات هماهنگ کنید؛ قالب پیام، تأیید حساب و محدودیت‌های ارسال تابع ارائه‌دهنده است.";
            if (key == "email")
                return "ایمیل API: از سرویس ایمیل تراکنشی، endpoint، توکن، هدر و بدنهٔ دقیق را بردارید. اگر سرویس SMTP می‌دهد و API بدنهٔ پیچیده‌ای دارد، از روش SMTP در فهرست روش‌های ارسال استفاده کنید.";
            return "بله/ایتا/روبیکا/سروش‌پلاس/گپ: برای ارسال مستقیم، قابلیت رسمی ربات یا API را از همان پلتفرم فعال کنید و endpoint، توکن، شناسهٔ گفت‌وگو/گیرنده و بدنهٔ دقیق را از مستندات جاری آن بردارید. برنامه هیچ endpoint یا کلیدی را حدس نمی‌زند؛ اگر API در دسترس ندارید، حالت برنامه را انتخاب کنید.";
        }

        private static FrameworkElement CommunicationField(string title, Control control, string help = null)
        {
            var panel = new StackPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                Margin = new Thickness(4, 5, 4, 7)
            };
            if (control.ReadLocalValue(FrameworkElement.FlowDirectionProperty) == DependencyProperty.UnsetValue)
                control.FlowDirection = FlowDirection.RightToLeft;
            if (control is TextBox textBox && control.FlowDirection == FlowDirection.RightToLeft)
                textBox.TextAlignment = TextAlignment.Right;
            if (control is ComboBox comboBox)
                comboBox.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            if (control is ButtonBase button)
            {
                button.HorizontalContentAlignment = HorizontalAlignment.Center;
                button.VerticalContentAlignment = VerticalAlignment.Center;
            }
            if (control is CheckBox checkBox)
                checkBox.HorizontalContentAlignment = HorizontalAlignment.Right;

            panel.Children.Add(new TextBlock
            {
                Text = title,
                FlowDirection = FlowDirection.RightToLeft,
                TextAlignment = TextAlignment.Right,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 3),
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(49, 70, 59))
            });
            panel.Children.Add(control);
            if (!string.IsNullOrWhiteSpace(help))
            {
                control.ToolTip = help;
                panel.Children.Add(new TextBlock
                {
                    Text = help,
                    FlowDirection = FlowDirection.RightToLeft,
                    TextAlignment = TextAlignment.Right,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 11,
                    Margin = new Thickness(0, 3, 0, 0),
                    Foreground = new SolidColorBrush(Color.FromRgb(94, 107, 97))
                });
            }
            return panel;
        }
    }
}

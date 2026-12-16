using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private StackPanel userGuidePage;
        private TextBlock userGuideHeading;
        private TextBlock userGuidePolicyText;
        private Button userGuideNewInvoiceButton;
        private Button userGuideDashboardButton;
        private Button userGuideAboutButton;

        private void Help_Click(object sender, RoutedEventArgs e) => ShowUserGuide();

        private void ShowUserGuide()
        {
            userGuidePage = new StackPanel
            {
                Name = "MazanUserGuidePage",
                Margin = new Thickness(16, 12, 16, 28),
                MaxWidth = 1120,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                FlowDirection = FlowDirection.RightToLeft
            };

            var hero = new Border
            {
                CornerRadius = new CornerRadius(26),
                Padding = new Thickness(24),
                Margin = new Thickness(0, 0, 0, 15),
                Background = new LinearGradientBrush(Color.FromRgb(15, 57, 49), Color.FromRgb(34, 103, 81), 25),
                BorderBrush = Brush("#639F7F"),
                BorderThickness = new Thickness(1)
            };
            var heroGrid = new Grid { FlowDirection = FlowDirection.RightToLeft };
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(278) });

            var story = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 4, 18, 4) };
            story.Children.Add(GuideEyebrow("راهنمای استفاده · نسخهٔ " + typeof(App).Assembly.GetName().Version.ToString(3)));
            userGuideHeading = GuideText("از ثبت درست تا گزارش قابل اعتماد", 30, true, "#FFFFFF");
            userGuideHeading.Name = "UserGuideHeading";
            AutomationProperties.SetName(userGuideHeading, "راهنمای استفادهٔ مازندشت، از شروع سریع تا پشتیبان‌گیری");
            userGuideHeading.Margin = new Thickness(0, 13, 0, 4);
            story.Children.Add(userGuideHeading);
            story.Children.Add(GuideText(
                "یک مسیر کوتاه برای شروع کار، کنترل فاکتور و پرداخت، و نگهداری امن اطلاعات. راهنما داخل برنامه است و برای خواندن آن به اینترنت نیاز ندارید.",
                14, false, "#E8F4EE"));

            var badges = new WrapPanel { Margin = new Thickness(0, 12, 0, 4) };
            badges.Children.Add(GuideBadge("کار روزمره آفلاین"));
            badges.Children.Add(GuideBadge("داده روی رایانهٔ شما"));
            badges.Children.Add(GuideBadge("بدون مهلت یا سهمیهٔ فاکتور"));
            story.Children.Add(badges);

            var actions = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
            userGuideNewInvoiceButton = GuideActionButton("شروع فاکتور خرید", true);
            userGuideNewInvoiceButton.Name = "UserGuideNewInvoiceButton";
            userGuideNewInvoiceButton.Click += (sender, args) =>
            {
                if (TryNewInvoice("purchase"))
                {
                    ShowInvoiceEditor();
                    CustomerCombo.Focus();
                }
            };
            actions.Children.Add(userGuideNewInvoiceButton);
            userGuideDashboardButton = GuideActionButton("رفتن به میزکار", false);
            userGuideDashboardButton.Name = "UserGuideDashboardButton";
            userGuideDashboardButton.Click += (sender, args) => ShowDashboard();
            actions.Children.Add(userGuideDashboardButton);
            userGuideAboutButton = GuideActionButton("معرفی MindMazan", false);
            userGuideAboutButton.Name = "UserGuideAboutButton";
            userGuideAboutButton.Click += (sender, args) => ShowMindMazanAbout();
            actions.Children.Add(userGuideAboutButton);
            story.Children.Add(actions);
            Grid.SetColumn(story, 0);
            heroGrid.Children.Add(story);

            var path = new Border
            {
                CornerRadius = new CornerRadius(20),
                Padding = new Thickness(17),
                Background = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(88, 226, 245, 235)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = BuildGuidePath()
            };
            Grid.SetColumn(path, 1);
            heroGrid.Children.Add(path);
            hero.Child = heroGrid;
            userGuidePage.Children.Add(hero);

            var trustStrip = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 11) };
            trustStrip.Children.Add(GuideFact("بدون تاریخ انقضا", "در نرم‌افزار سازوکار پایان مهلت یا نسخهٔ آزمایشی وجود ندارد.", "#176B55"));
            trustStrip.Children.Add(GuideFact("بدون سهمیهٔ سند", "برای تعداد فاکتور یا مدت استفاده سهمیهٔ مجوزی تعریف نشده است.", "#986F2F"));
            trustStrip.Children.Add(GuideFact("محلی و قابل پشتیبان‌گیری", "پایگاه داده روی دستگاه شماست؛ نسخهٔ مستقل پشتیبان نگه دارید.", "#315F91"));
            userGuidePage.Children.Add(trustStrip);

            userGuidePage.Children.Add(GuideSectionHeading("شروع سریع در چهار گام", "این مسیر را ابتدا با یک سند آزمایشی طی کنید؛ ثبت واقعی را با مدرک اصلی تطبیق دهید."));
            var steps = new UniformGrid { Columns = 2, Margin = new Thickness(0, 2, 0, 11) };
            steps.Children.Add(GuideStep("۰۱", "اطلاعات پایه را کنترل کنید", "طرف حساب، نقش، نوع کالا، سبد و واحد پول را در تنظیمات مرور کنید. وزن خالی سبد از تعریف معتبر آن خوانده می‌شود."));
            steps.Children.Add(GuideStep("۰۲", "فاکتور را با مدرک تطبیق دهید", "نوع خرید یا فروش، تاریخ، وزن، تعداد، افت، فی و جمع را پیش از ذخیره یا صدور بازبینی کنید."));
            steps.Children.Add(GuideStep("۰۳", "پرداخت را از وصول جدا کنید", "پرداخت قطعی، چک در انتظار و تراکنش بانکی وضعیت‌های جدا دارند؛ چک فقط پس از وصول واقعی تأیید می‌شود."));
            steps.Children.Add(GuideStep("۰۴", "گزارش و پشتیبان را مرور کنید", "بازه و واحد پول را در میزکار انتخاب کنید، دفتر روزنامه را با سند تطبیق دهید و نسخهٔ پشتیبان مستقل بگیرید."));
            userGuidePage.Children.Add(steps);

            userGuidePage.Children.Add(GuideSectionHeading("دسترسی‌های پرکاربرد", "برای بازکردن هر بخش روی دکمهٔ آن بزنید؛ نوار کناری نیز همیشه در دسترس است."));
            var shortcuts = new UniformGrid { Columns = 3, Margin = new Thickness(0, 2, 0, 11) };
            shortcuts.Children.Add(GuideFeature("فاکتور تازه", "ثبت خرید یا فروش با پیش‌نویس قابل بازبینی.", "شروع ثبت", () =>
            {
                if (TryNewInvoice("purchase")) { ShowInvoiceEditor(); CustomerCombo.Focus(); }
            }, "#176B55"));
            shortcuts.Children.Add(GuideFeature("دفتر کارکرد", "ثبت روزانهٔ کارکرد و نرخ‌های هر طرف حساب.", "بازکردن دفتر", () => WorkLog_Click(this, new RoutedEventArgs()), "#8B6C35"));
            shortcuts.Children.Add(GuideFeature("دفتر بانکی", "تراکنش‌های بانکی مستقل و تخصیص‌های قابل پیگیری.", "بازکردن دفتر", () => BankLedger_Click(this, new RoutedEventArgs()), "#315F91"));
            shortcuts.Children.Add(GuideFeature("ورود و خروج", "پیش‌نمایش، نگاشت ستون‌ها و ثبت گروهی با پشتیبان.", "بازکردن ابزار", () => Transfer_Click(this, new RoutedEventArgs()), "#6B4E8A"));
            shortcuts.Children.Add(GuideFeature("دفتر روزنامه", "مرور رویدادها از داده‌های اصلی و فیلترهای روشن.", "مرور دفتر", () => Journal_Click(this, new RoutedEventArgs()), "#39736A"));
            shortcuts.Children.Add(GuideFeature("تنظیمات", "اطلاعات پایه، ظاهر، چاپ و مسیر پشتیبان‌گیری.", "بازکردن تنظیمات", () => ShowSettingsHub(0), "#86554A"));
            userGuidePage.Children.Add(shortcuts);

            userGuidePage.Children.Add(GuideSectionHeading("حفاظت از اطلاعات", "برنامه داده‌ها را محلی نگه می‌دارد؛ نسخهٔ پشتیبان جداگانه مسئولیت مهم شماست."));
            var safety = new UniformGrid { Columns = 3, Margin = new Thickness(0, 2, 0, 11) };
            safety.Children.Add(GuidePrinciple("۱ · پیش از ارتقا", "برنامه را ببندید و کل پوشهٔ داده را روی حافظهٔ جدا کپی کنید."));
            safety.Children.Add(GuidePrinciple("۲ · پس از ثبت", "شماره، تاریخ، واحد پول و مانده را با سند یا رسید اصلی تطبیق دهید."));
            safety.Children.Add(GuidePrinciple("۳ · در استفادهٔ بلندمدت", "پشتیبان‌های دوره‌ای را خارج از رایانهٔ اصلی نگه دارید و بازیابی را آزمایش کنید."));
            userGuidePage.Children.Add(safety);

            var policy = new Border
            {
                Name = "UserGuideUsagePolicy",
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(19),
                Margin = new Thickness(0, 3, 0, 13),
                Background = new SolidColorBrush(Color.FromRgb(247, 245, 235)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 211, 160)),
                BorderThickness = new Thickness(1, 1, 5, 1)
            };
            var policyContent = new StackPanel();
            policyContent.Children.Add(GuideText("استفادهٔ پیوسته، بدون قفل زمانی یا سقف مجوزی", 17, true, "#644D1D"));
            userGuidePolicyText = GuideText(
                "این نسخه تاریخ انقضا، اشتراک اجباری، فعال‌سازی اینترنتی یا سهمیهٔ تعداد فاکتور ندارد. شماره‌گذاری فاکتور برای تعداد بسیار بزرگ نیز ادامه پیدا می‌کند و کار ثبت/مرور اطلاعات به اتصال اینترنت وابسته نیست. عمر عملی برنامه همچنان به پشتیبانی Windows و .NET، فضای ذخیره‌سازی، سلامت پایگاه داده و نگهداری نسخهٔ پشتیبان بستگی دارد؛ هیچ نرم‌افزاری نمی‌تواند کارکرد ابدیِ سخت‌افزار یا ذخیره‌سازی را تضمین کند. محدودیت‌های ایمنی برای پردازش فایل‌های ورودی بزرگ، سهمیهٔ تعداد اسناد ذخیره‌شده نیستند.",
                12, false, "#554D38");
            userGuidePolicyText.Name = "UserGuideUsagePolicyText";
            policyContent.Children.Add(userGuidePolicyText);
            policy.Child = policyContent;
            userGuidePage.Children.Add(policy);

            var footer = new Grid { Margin = new Thickness(2, 0, 2, 4) };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var footerText = GuideText(
                "راهنمای مازندشت · داده‌های اصلی در SQLite محلی · راهنمای تصویری کامل در بستهٔ نصب",
                11, false, "#69786F");
            Grid.SetColumn(footerText, 0);
            footer.Children.Add(footerText);
            var footerAbout = new Button { Content = "درباره و معرفی", Margin = new Thickness(4), Padding = new Thickness(12, 6, 12, 6) };
            footerAbout.Click += (sender, args) => ShowMindMazanAbout();
            Grid.SetColumn(footerAbout, 1);
            footer.Children.Add(footerAbout);
            userGuidePage.Children.Add(footer);

            ShowInline(userGuidePage, "راهنمای استفاده | شروع سریع و نگهداری امن");
        }

        private static FrameworkElement BuildGuidePath()
        {
            var content = new StackPanel();
            content.Children.Add(GuideText("مسیر کار", 12, true, "#DFF2E6"));
            string[] names = { "کالا و وزن", "محاسبه و فاکتور", "پرداخت و تسویه", "گزارش و تصمیم" };
            for (int index = 0; index < names.Length; index++)
            {
                var row = new Grid { Margin = new Thickness(0, 7, 0, 7) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(39) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var badge = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(14),
                    Background = index == names.Length - 1 ? Brush("#D8B26B") : Brush("#2A755E"),
                    Child = GuideText((index + 1).ToString("00"), 10, true, index == names.Length - 1 ? "#2D3F32" : "#FFFFFF", TextAlignment.Center)
                };
                Grid.SetColumn(badge, 0);
                row.Children.Add(badge);
                var line = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(42, 245, 255, 247)),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 5, 10, 5),
                    Child = GuideText(names[index], 12, true, "#F3FAF5")
                };
                Grid.SetColumn(line, 1);
                row.Children.Add(line);
                content.Children.Add(row);
            }
            content.Children.Add(GuideText("اطلاعات شما · محلی · قابل پشتیبان‌گیری", 10, false, "#DBEDE2"));
            return content;
        }

        private static Border GuideEyebrow(string text)
        {
            return new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(42, 226, 255, 236)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(105, 220, 246, 230)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(12, 5, 12, 5),
                HorizontalAlignment = HorizontalAlignment.Right,
                Child = GuideText(text, 11, true, "#F3FFF7")
            };
        }

        private static Border GuideBadge(string text)
        {
            return new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(38, 232, 255, 242)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(95, 221, 243, 228)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(0, 0, 6, 5),
                Child = GuideText(text, 10, true, "#E6F5EB")
            };
        }

        private static Button GuideActionButton(string text, bool primary)
        {
            return new Button
            {
                Content = text,
                MinWidth = 135,
                MinHeight = 39,
                Margin = new Thickness(3),
                Padding = new Thickness(13, 6, 13, 6),
                FontWeight = FontWeights.SemiBold,
                Background = primary ? Brush("#D5AE68") : new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)),
                Foreground = primary ? Brush("#26392F") : Brush("#FFFFFF"),
                BorderBrush = primary ? Brush("#EBD39C") : new SolidColorBrush(Color.FromArgb(100, 239, 250, 242)),
                BorderThickness = new Thickness(1)
            };
        }

        private static Border GuideFact(string title, string body, string accent)
        {
            var content = new StackPanel();
            content.Children.Add(GuideText(title, 14, true, accent));
            content.Children.Add(GuideText(body, 11, false, "#5D6D64"));
            return new Border
            {
                Background = Brushes.White,
                BorderBrush = Brush("#DCE7E0"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(15),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(4),
                Child = content
            };
        }

        private static FrameworkElement GuideSectionHeading(string title, string subtitle)
        {
            var content = new StackPanel { Margin = new Thickness(2, 12, 2, 4) };
            content.Children.Add(GuideText(title, 19, true, "#174B38"));
            content.Children.Add(GuideText(subtitle, 11, false, "#67776F"));
            return content;
        }

        private static Border GuideStep(string number, string title, string body)
        {
            var layout = new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(53) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var badge = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(18),
                Background = Brush("#E5F0E8"),
                Child = GuideText(number, 11, true, "#1A5945", TextAlignment.Center),
                VerticalAlignment = VerticalAlignment.Top
            };
            Grid.SetColumn(badge, 0);
            layout.Children.Add(badge);
            var copy = new StackPanel();
            copy.Children.Add(GuideText(title, 14, true, "#214D3D"));
            copy.Children.Add(GuideText(body, 11, false, "#5B6C62"));
            Grid.SetColumn(copy, 1);
            layout.Children.Add(copy);
            return new Border
            {
                Background = Brushes.White,
                BorderBrush = Brush("#DEE8E2"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(15),
                Padding = new Thickness(14),
                Margin = new Thickness(4),
                Child = layout
            };
        }

        private Border GuideFeature(string title, string body, string actionText, Action action, string accent)
        {
            var content = new StackPanel();
            var titleRow = new DockPanel { LastChildFill = true };
            var mark = new Border
            {
                Width = 9,
                Height = 26,
                CornerRadius = new CornerRadius(5),
                Background = Brush(accent),
                Margin = new Thickness(0, 0, 9, 0)
            };
            DockPanel.SetDock(mark, Dock.Right);
            titleRow.Children.Add(mark);
            titleRow.Children.Add(GuideText(title, 13, true, "#214B3C"));
            content.Children.Add(titleRow);
            content.Children.Add(GuideText(body, 11, false, "#5E6E65"));
            var button = new Button
            {
                Content = actionText + "  ←",
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 7, 0, 0),
                Padding = new Thickness(10, 5, 10, 5),
                Foreground = Brush(accent),
                FontWeight = FontWeights.SemiBold
            };
            AutomationProperties.SetName(button, actionText + " · " + title);
            button.Click += (sender, args) => action();
            content.Children.Add(button);
            return new Border
            {
                Background = Brushes.White,
                BorderBrush = Brush("#DEE8E2"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(13),
                Margin = new Thickness(4),
                Child = content
            };
        }

        private static Border GuidePrinciple(string title, string body)
        {
            var content = new StackPanel();
            content.Children.Add(GuideText(title, 13, true, "#214B3C"));
            content.Children.Add(GuideText(body, 11, false, "#5E6E65"));
            return new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(245, 248, 245)),
                BorderBrush = Brush("#DDE7E0"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(13),
                Padding = new Thickness(13),
                Margin = new Thickness(4),
                Child = content
            };
        }

        private static TextBlock GuideText(string text, double size, bool bold, string color,
            TextAlignment alignment = TextAlignment.Right)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = AppTypography.Resolve(),
                FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = Brush(color),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = alignment,
                FlowDirection = FlowDirection.RightToLeft,
                LineHeight = Math.Max(16, size * 1.65),
                Margin = new Thickness(2, 3, 2, 3)
            };
        }

        internal void RunUserGuideSmoke()
        {
            ShowUserGuide();
            Pump();
            if (!ReferenceEquals(InlineContent.Content, userGuidePage) || userGuideHeading == null ||
                userGuideHeading.Text != "از ثبت درست تا گزارش قابل اعتماد" ||
                !HelpNavButton.IsEnabled || userGuideNewInvoiceButton == null ||
                userGuideDashboardButton == null || userGuideAboutButton == null)
                throw new InvalidOperationException("The in-app user guide or its primary navigation actions are missing.");

            string copy = string.Join(" ", userGuidePage.Children.OfType<FrameworkElement>()
                .SelectMany(CollectAboutText));
            if (!copy.Contains("چهار گام") || !copy.Contains("دفتر کارکرد") ||
                !copy.Contains("بدون مهلت یا سهمیه") || !copy.Contains("تاریخ انقضا") ||
                !copy.Contains("سهمیهٔ تعداد فاکتور") || !copy.Contains("پشتیبان") ||
                !copy.Contains("این نسخه"))
                throw new InvalidOperationException("The user guide is missing the quick-start, continuity policy, or data-safety guidance.");

            var policy = userGuidePage.Children.OfType<Border>().SingleOrDefault(item => item.Name == "UserGuideUsagePolicy");
            if (policy == null || userGuidePolicyText == null || !policy.IsVisible ||
                !userGuideNewInvoiceButton.IsEnabled || !userGuideDashboardButton.IsEnabled || !userGuideAboutButton.IsEnabled)
                throw new InvalidOperationException("The no-expiry/no-quota policy or guide actions are not visible.");

            ShowDashboard();
            Pump();
            if (!dashboardActive || DashboardScroll.Visibility != Visibility.Visible)
                throw new InvalidOperationException("The guide-to-dashboard navigation action failed.");
            ShowUserGuide();
            InlineClose_Click(this, new RoutedEventArgs());
        }
    }
}

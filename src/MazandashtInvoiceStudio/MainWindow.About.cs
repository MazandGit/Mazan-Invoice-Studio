using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private StackPanel mindMazanAboutView;
        private TextBlock mindMazanAboutHeading;
        private TextBlock mindMazanAboutMission;
        private Canvas mindMazanConcept;
        private Button mindMazanDashboardButton;
        private Button mindMazanNewInvoiceButton;

        private void About_Click(object sender, RoutedEventArgs e) => ShowHelpAndBrandingBook();

        private void ShowHelpAndBrandingBook()
        {
            var tabs = new TabControl { Name = "HelpBrandingTabs" };
            tabs.Items.Add(Tab("راهنمای استفاده", BuildMindMazanGuide()));
            tabs.Items.Add(Tab("معرفی و تبلیغات", BuildMindMazanPromotion()));
            ShowMindMazanAbout(false);
            tabs.Items.Add(Tab("اطلاعات نرم‌افزار و طراح", mindMazanAboutView));
            ShowInline(tabs, "راهنما، معرفی و برندینگ MindMazan");
        }

        private FrameworkElement BuildMindMazanGuide()
        {
            var root = new StackPanel { Margin = new Thickness(18, 12, 18, 24), MaxWidth = 1120, HorizontalAlignment = HorizontalAlignment.Stretch };
            root.Children.Add(AboutSectionHeading("راهنمای سریع MindMazan", "از یک مسیر روشن برای ثبت روزانه، مرور دفترها و نگهداری داده استفاده کنید."));
            var steps = new UniformGrid { Columns = 2, Margin = new Thickness(0, 4, 0, 12) };
            steps.Children.Add(AboutStep("۰۱", "ثبت و ورود داده", "از گزینهٔ یگانهٔ «ثبت و ورود داده» برای فاکتور فروش و خرید، باسکول، بانک، گردش سبد و واردسازی استفاده کنید."));
            steps.Children.Add(AboutStep("۰۲", "دفتر فاکتور", "فهرست را با نوع سند، وضعیت، واحد پول، طرف حساب و بازهٔ تاریخ محدود کنید؛ پیش‌نویس را از سند صادرشده تشخیص دهید."));
            steps.Children.Add(AboutStep("۰۳", "دفتر مالی و بانک", "دفتر روزنامه، تراکنش‌های بانکی، تخصیص و مانده را جداگانه بررسی کنید؛ چک در انتظار را پرداخت قطعی فرض نکنید."));
            steps.Children.Add(AboutStep("۰۴", "دفتر خرید", "فاکتور خرید، خرید متفرقه و گردش سبد در زبانه‌های جدا هستند؛ گزارش ماهانه و حجم کالا را با سند مبنا تطبیق دهید."));
            steps.Children.Add(AboutStep("۰۵", "دفتر کارکنان", "اطلاعات استخدامی و حقوق پایه را مطابق مجوز حساب ثبت کنید؛ تغییر وضعیت کارکنان در سابقهٔ سامانه ثبت می‌شود."));
            steps.Children.Add(AboutStep("۰۶", "تنظیمات و کاتالوگ", "محصول از ترکیب نوع بار و سبد ساخته می‌شود؛ محصولات و زیرمجموعه‌ها در تنظیمات و اطلاعات پایه قرار دارند."));
            root.Children.Add(steps);
            root.Children.Add(AboutCard("پشتیبان و کنترل انسانی",
                "پیش از ورود گروهی یا بازیابی پایگاه داده، نسخهٔ پشتیبان بگیرید. هر فایل واردشده را در پیش‌نمایش بررسی کنید؛ گزارش‌ها ابزار تطبیق هستند و جایگزین سند قانونی یا کنترل حسابدار نیستند.",
                "#F9F5E9", "#8A6A2D"));
            return root;
        }

        private FrameworkElement BuildMindMazanPromotion()
        {
            const string promotionText = "MindMazan | راهکار عملیاتی مازندشت برای ثبت وزن و فاکتور، پیگیری پرداخت، مدیریت دفترها و مرور گزارش‌های قابل تطبیق. اندازه‌گیری دقیق؛ ثبت روشن؛ تصمیم آگاهانه.";
            var root = new StackPanel { Margin = new Thickness(18, 12, 18, 24), MaxWidth = 1120, HorizontalAlignment = HorizontalAlignment.Stretch };
            var hero = new Border
            {
                CornerRadius = new CornerRadius(22), Padding = new Thickness(24), Margin = new Thickness(0, 0, 0, 14),
                Background = new LinearGradientBrush(Color.FromRgb(16, 63, 53), Color.FromRgb(38, 111, 82), 22),
                BorderBrush = new SolidColorBrush(Color.FromRgb(115, 180, 143)), BorderThickness = new Thickness(1)
            };
            var content = new StackPanel();
            content.Children.Add(new TextBlock { Text = "MindMazan", FlowDirection = FlowDirection.LeftToRight, FontSize = 34, FontWeight = FontWeights.Bold, Foreground = Brushes.White });
            content.Children.Add(AboutCopy("اندازه‌گیری دقیق؛ ثبت روشن؛ تصمیم آگاهانه", 18, true, "#E0F3E7"));
            content.Children.Add(AboutCopy(promotionText, 14, false, "#F3FAF5"));
            var copy = new Button { Name = "MindMazanCopyPromotionButton", Content = "کپی متن معرفی نرم‌افزار", Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(3, 10, 3, 2), HorizontalAlignment = HorizontalAlignment.Right };
            AutomationProperties.SetName(copy, "کپی متن کوتاه معرفی و تبلیغ MindMazan");
            copy.Click += (sender, args) =>
            {
                try { Clipboard.SetText(promotionText); }
                catch (Exception ex) { UiNotice.Show("کپی متن معرفی انجام نشد: " + ex.Message, "کپی معرفی نرم‌افزار"); }
            };
            content.Children.Add(copy);
            hero.Child = content;
            root.Children.Add(hero);
            root.Children.Add(AboutSectionHeading("هویت و مزیت‌های قابل معرفی", "متن معرفی بر قابلیت‌های موجود تکیه دارد و جایگزین مشاورهٔ مالی یا کنترل عملیاتی نیست."));
            var features = new UniformGrid { Columns = 3, Margin = new Thickness(0, 4, 0, 12) };
            features.Children.Add(AboutPrinciple("برند روشن", "نام MindMazan، هویت بصری سبز مازندشت و شعار ثابت در صفحه‌ها و سربرگ."));
            features.Children.Add(AboutPrinciple("گردش قابل پیگیری", "پیوند اطلاعات پایه، وزن، فاکتور، پرداخت و دفترهای گزارش در یک مسیر کاری."));
            features.Children.Add(AboutPrinciple("تحلیل با واحد جدا", "گزارش‌های ماهانه و مانده‌ها با تفکیک ریال و تومان و جداسازی وضعیت‌های در انتظار."));
            root.Children.Add(features);
            root.Children.Add(AboutCard("طراحی و توسعه",
                "مجید عیسی‌پور · مازندشت  |  09112265584  |  @majideisapour",
                "#E8F3ED", "#1A5945"));
            return root;
        }

        private void ShowMindMazanAbout(bool showInWorkspace = true)
        {
            mindMazanAboutView = new StackPanel
            {
                Name = "MindMazanAboutPage",
                Margin = new Thickness(16, 12, 16, 28),
                MaxWidth = 1120,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                FlowDirection = FlowDirection.RightToLeft
            };

            var hero = new Border
            {
                CornerRadius = new CornerRadius(24),
                Padding = new Thickness(24),
                Margin = new Thickness(0, 0, 0, 16),
                Background = new LinearGradientBrush(
                    Color.FromRgb(16, 63, 53), Color.FromRgb(32, 100, 79), 28),
                BorderBrush = new SolidColorBrush(Color.FromRgb(79, 150, 119)),
                BorderThickness = new Thickness(1)
            };
            var heroGrid = new Grid { FlowDirection = FlowDirection.LeftToRight };
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mindMazanConcept = BuildMindMazanConcept();
            Grid.SetColumn(mindMazanConcept, 0);
            heroGrid.Children.Add(mindMazanConcept);

            var introduction = new StackPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 8, 10, 8)
            };
            var eyebrow = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(40, 220, 255, 239)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(105, 206, 244, 226)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(12, 5, 12, 5),
                HorizontalAlignment = HorizontalAlignment.Right,
                Child = new TextBlock
                {
                    Text = "راهکار عملیاتی مازندشت",
                    FontFamily = AppTypography.Resolve(),
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White
                }
            };
            introduction.Children.Add(eyebrow);
            mindMazanAboutHeading = new TextBlock
            {
                Name = "MindMazanAboutHeading",
                Text = "MindMazan",
                FlowDirection = FlowDirection.LeftToRight,
                TextAlignment = TextAlignment.Right,
                FontFamily = AppTypography.Resolve(),
                FontSize = 36,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 13, 0, 2)
            };
            AutomationProperties.SetName(mindMazanAboutHeading, "MindMazan | دربارهٔ راهکار مازندشت");
            introduction.Children.Add(mindMazanAboutHeading);
            introduction.Children.Add(AboutCopy("اندازه‌گیری دقیق؛ ثبت روشن؛ تصمیم آگاهانه", 19, true, "#DDF4E9"));
            mindMazanAboutMission = AboutCopy(
                "MindMazan پیوند میان تعریف کالا، ثبت وزن، صدور فاکتور، پیگیری پرداخت و مرور مدیریتی را در یک مسیر قابل بازبینی فراهم می‌کند. هدف، روشن‌ترشدن گردش کار و حفظ پیوند هر گزارش با سندی است که آن را ساخته است؛ نه جایگزینی قضاوت حرفه‌ای حسابدار یا مدیر.",
                14, false, "#F4FAF6");
            mindMazanAboutMission.Name = "MindMazanAboutMission";
            mindMazanAboutMission.Margin = new Thickness(0, 11, 0, 12);
            introduction.Children.Add(mindMazanAboutMission);

            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            mindMazanDashboardButton = new Button
            {
                Name = "MindMazanDashboardButton",
                Content = "بازگشت به میزکار",
                MinWidth = 145,
                Margin = new Thickness(3),
                Background = Brushes.White,
                Foreground = new SolidColorBrush(Color.FromRgb(19, 76, 58))
            };
            mindMazanDashboardButton.Click += (sender, args) => ShowDashboard();
            AutomationProperties.SetName(mindMazanDashboardButton, "بازگشت از معرفی MindMazan به میزکار");
            actions.Children.Add(mindMazanDashboardButton);
            mindMazanNewInvoiceButton = new Button
            {
                Name = "MindMazanNewInvoiceButton",
                Content = "شروع ثبت فاکتور خرید",
                MinWidth = 170,
                Margin = new Thickness(3),
                Background = new SolidColorBrush(Color.FromRgb(226, 184, 100)),
                Foreground = new SolidColorBrush(Color.FromRgb(36, 48, 37))
            };
            mindMazanNewInvoiceButton.Click += (sender, args) =>
            {
                if (TryNewInvoice("purchase"))
                {
                    ShowInvoiceEditor();
                    CustomerCombo.Focus();
                }
            };
            AutomationProperties.SetName(mindMazanNewInvoiceButton, "شروع ثبت فاکتور خرید از صفحه معرفی MindMazan");
            actions.Children.Add(mindMazanNewInvoiceButton);
            introduction.Children.Add(actions);
            Grid.SetColumn(introduction, 1);
            heroGrid.Children.Add(introduction);
            hero.Child = heroGrid;
            mindMazanAboutView.Children.Add(hero);

            mindMazanAboutView.Children.Add(AboutCard(
                "پیشکش به اهل دقت و اعتماد",
                "این راهکار را به صاحبان کسب‌وکار، اپراتورها و حسابدارانی تقدیم می‌کنیم که می‌دانند ثبت دقیق امروز، پشتوانهٔ اعتماد فرداست.",
                "#E8F3ED", "#1A5945"));

            mindMazanAboutView.Children.Add(AboutSectionHeading(
                "از عملیات روزمره تا تصمیم مدیریتی",
                "هر گام، دادهٔ گام بعد را قابل پیگیری می‌کند؛ گزارش از همان سابقهٔ ثبت‌شده ساخته می‌شود."));
            var capabilities = new UniformGrid { Columns = 2, Margin = new Thickness(0, 2, 0, 10) };
            capabilities.Children.Add(AboutStep("۰۱", "اطلاعات پایهٔ منظم",
                "حساب‌ها، نوع بار، سبد و ترکیب محصول را پیش از شروع کار مرتب کنید. وزن خالی سبد از تعریف معتبر آن می‌آید؛ سابقهٔ فاکتورهای قبلی با ویرایش کاتالوگ بازنویسی نمی‌شود."));
            capabilities.Children.Add(AboutStep("۰۲", "محاسبهٔ قابل توضیح",
                "وزن باسکول، تعداد و وزن سبد، افت، وزن خالص، فی و مبلغ در ردیف‌های مستقل دیده می‌شوند. پیش از ثبت نهایی، تاریخ و ورودی‌ها را بازبینی کنید؛ مقدار نامعتبر باید اصلاح شود."));
            capabilities.Children.Add(AboutStep("۰۳", "تحویل و تسویهٔ جداگانه",
                "پذیرش کالا به‌تنهایی رسید پرداخت نیست. پرداخت قطعی، چک در انتظار و سابقهٔ قدیمی برچسب‌های جدا دارند؛ چک تا زمان تأیید وصول، پرداخت قطعی محسوب نمی‌شود."));
            capabilities.Children.Add(AboutStep("۰۴", "مرور مدیریتی و پیگیری",
                "داشبورد و دفتر روزنامه برای مرور بازه، واحد پول، اسناد و گردش پرداخت به کار می‌آیند. هر جمع را در محدودهٔ فیلتر انتخاب‌شده بخوانید و برای تصمیم مالی، سند مبنا را بازبینی کنید."));
            mindMazanAboutView.Children.Add(capabilities);

            mindMazanAboutView.Children.Add(AboutSectionHeading(
                "روال پیشنهادی روزانه",
                "یک روال کوتاه و تکرارپذیر، خطای ورود و اختلاف‌های دیرهنگام را کمتر می‌کند."));
            var routine = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            routine.Children.Add(AboutRoutine("۱", "پیش از ثبت", "طرف حساب، نقش، واحد پول، نوع کالا و وزن سبد را کنترل کنید."));
            routine.Children.Add(AboutRoutine("۲", "هنگام ثبت", "مقادیر را با سند باسکول تطبیق دهید؛ تخفیف، مالیات، هزینه و مبلغ پرداخت را جداگانه مرور کنید."));
            routine.Children.Add(AboutRoutine("۳", "پس از ثبت", "در داشبورد، بازه و واحد پول درست را انتخاب کنید؛ ردیف‌های دفتر روزنامه را با فاکتور و مدرک پرداخت تطبیق دهید."));
            routine.Children.Add(AboutRoutine("۴", "پایان روز", "چک‌های در انتظار را جدا پیگیری کنید و یک نسخهٔ پشتیبان مستقل از پوشهٔ داده نگه دارید."));
            mindMazanAboutView.Children.Add(routine);

            var principles = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 14) };
            principles.Children.Add(AboutPrinciple("مرجع اطلاعات", "SQLite منبع اصلی ثبت‌هاست؛ Excel آرشیو و خروجی کمکی است."));
            principles.Children.Add(AboutPrinciple("دقت و ردیابی", "تاریخ، واحد پول و وضعیت پرداخت را صریح نگه دارید؛ جمع ریال و تومان با هم مخلوط نمی‌شود."));
            principles.Children.Add(AboutPrinciple("کنترل انسانی", "پیش‌نمایش، تطبیق مدرک و تأیید مسئول مالی پیش از استفادهٔ عملیاتی ضروری است."));
            mindMazanAboutView.Children.Add(principles);

            var note = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(249, 245, 233)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(227, 207, 151)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16),
                Margin = new Thickness(0, 2, 0, 12),
                Child = AboutCopy(
                    "یادآوری: گزارش‌ها ابزار مرور و کنترل‌اند و جایگزین سیاست مصوب مالی، اسناد قانونی، مشورت حسابدار یا بررسی چاپگر واقعی نیستند. پیش از کار با دادهٔ عملیاتی پشتیبان بگیرید؛ فایل‌های تصویری همراه راهنما فقط دادهٔ آزمایشی دارند.",
                    12, false, "#594D2E")
            };
            mindMazanAboutView.Children.Add(note);

            var credits = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(218, 230, 222)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16, 10, 16, 10),
                Margin = new Thickness(0, 0, 0, 10)
            };
            var creditContent = new StackPanel();
            creditContent.Children.Add(AboutCopy("طراحی و توسعه", 12, true, "#5E7067"));
            creditContent.Children.Add(AboutCopy("مجید عیسی‌پور · مازندشت", 16, true, "#194E3E"));
            creditContent.Children.Add(new TextBlock
            {
                Text = "09112265584   |   @majideisapour",
                FlowDirection = FlowDirection.LeftToRight,
                HorizontalAlignment = HorizontalAlignment.Right,
                FontFamily = AppTypography.Resolve(),
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromRgb(51, 69, 61)),
                Margin = new Thickness(4, 4, 4, 7)
            });
            var copyContact = new Button
            {
                Name = "MindMazanCopyContactButton",
                Content = "کپی اطلاعات تماس",
                HorizontalAlignment = HorizontalAlignment.Right,
                Padding = new Thickness(12, 6, 12, 6)
            };
            AutomationProperties.SetName(copyContact, "کپی نام، تلفن و شناسهٔ تماس توسعه‌دهندهٔ MindMazan");
            copyContact.Click += (sender, args) => Clipboard.SetText("مجید عیسی‌پور\n09112265584\n@majideisapour");
            creditContent.Children.Add(copyContact);
            credits.Child = creditContent;
            mindMazanAboutView.Children.Add(credits);
            mindMazanAboutView.Children.Add(AboutCopy(
                "MindMazan · مازندشت  |  نسخهٔ " + typeof(App).Assembly.GetName().Version.ToString(3),
                11, true, "#5E7067", TextAlignment.Center));

            if (showInWorkspace) ShowInline(mindMazanAboutView, "دربارهٔ MindMazan | اطلاعات و برند");
        }

        private static Canvas BuildMindMazanConcept()
        {
            var canvas = new Canvas
            {
                Name = "MindMazanConceptGraphic",
                Width = 300,
                Height = 246,
                FlowDirection = FlowDirection.LeftToRight,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 4)
            };
            AutomationProperties.SetName(canvas,
                "نمودار مفهومی مسیر کار: کالا و وزن، محاسبه و فاکتور، پرداخت و تسویه، سپس گزارش و تصمیم مدیریتی.");
            var connector = new SolidColorBrush(Color.FromRgb(132, 212, 176));
            AddConceptArrow(canvas, 150, 44, 54, connector);
            AddConceptArrow(canvas, 150, 110, 120, connector);
            AddConceptArrow(canvas, 150, 176, 186, connector);
            AddConceptNode(canvas, "۰۱  ·  کالا و وزن", 0, 0, false);
            AddConceptNode(canvas, "۰۲  ·  محاسبه و فاکتور", 0, 66, false);
            AddConceptNode(canvas, "۰۳  ·  پرداخت و تسویه", 0, 132, false);
            AddConceptNode(canvas, "۰۴  ·  گزارش و تصمیم", 0, 198, true);
            return canvas;
        }

        private static void AddConceptArrow(Canvas canvas, double x, double lineStart, double arrowTop, Brush brush)
        {
            canvas.Children.Add(new Line
            {
                X1 = x, Y1 = lineStart, X2 = x, Y2 = arrowTop,
                Stroke = brush,
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                IsHitTestVisible = false
            });
            var arrow = new Polygon
            {
                Points = new PointCollection { new Point(6, 8), new Point(0, 0), new Point(12, 0) },
                Fill = brush,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(arrow, x - 6);
            Canvas.SetTop(arrow, arrowTop);
            canvas.Children.Add(arrow);
        }

        private static void AddConceptNode(Canvas canvas, string text, double left, double top, bool featured)
        {
            var node = new Border
            {
                Tag = "mindmazan-node",
                Width = 284,
                Height = 42,
                Padding = new Thickness(8, 4, 8, 4),
                CornerRadius = new CornerRadius(13),
                Background = featured
                    ? (Brush)new LinearGradientBrush(Color.FromRgb(227, 190, 112), Color.FromRgb(194, 145, 67), 35)
                    : new SolidColorBrush(Color.FromRgb(26, 80, 67)),
                BorderBrush = featured
                    ? new SolidColorBrush(Color.FromRgb(255, 229, 172))
                    : new SolidColorBrush(Color.FromRgb(121, 193, 159)),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = text,
                    FontFamily = AppTypography.Resolve(),
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = featured
                        ? new SolidColorBrush(Color.FromRgb(39, 56, 43))
                        : Brushes.White,
                    FlowDirection = FlowDirection.RightToLeft,
                    TextAlignment = TextAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            AutomationProperties.SetName(node, text);
            Canvas.SetLeft(node, left + 8);
            Canvas.SetTop(node, top);
            canvas.Children.Add(node);
        }

        private static Border AboutCard(string title, string body, string background, string accent)
        {
            var content = new StackPanel();
            content.Children.Add(AboutCopy(title, 16, true, accent));
            content.Children.Add(AboutCopy(body, 13, false, "#33453D"));
            return new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(background)),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(accent)),
                BorderThickness = new Thickness(1, 1, 5, 1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(17, 12, 18, 12),
                Margin = new Thickness(0, 0, 0, 14),
                Child = content
            };
        }

        private static FrameworkElement AboutStep(string number, string title, string body)
        {
            var content = new StackPanel();
            content.Children.Add(AboutCopy(number, 12, true, "#A47731"));
            content.Children.Add(AboutCopy(title, 16, true, "#194E3E"));
            content.Children.Add(AboutCopy(body, 12, false, "#53645B"));
            var card = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(218, 230, 222)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16),
                Margin = new Thickness(5),
                Child = content
            };
            AutomationProperties.SetName(card, title + "؛ " + body);
            return card;
        }

        private static FrameworkElement AboutSectionHeading(string title, string subtitle)
        {
            var panel = new StackPanel { Margin = new Thickness(2, 13, 2, 4) };
            panel.Children.Add(AboutCopy(title, 20, true, "#174B38"));
            panel.Children.Add(AboutCopy(subtitle, 12, false, "#65756D"));
            return panel;
        }

        private static FrameworkElement AboutRoutine(string number, string title, string body)
        {
            var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var badge = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(Color.FromRgb(225, 239, 229)),
                Child = AboutCopy(number, 12, true, "#1A5945", TextAlignment.Center)
            };
            Grid.SetColumn(badge, 0);
            grid.Children.Add(badge);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(AboutCopy(title, 14, true, "#244D3D"));
            text.Children.Add(AboutCopy(body, 12, false, "#596B61"));
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);
            return new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(221, 231, 224)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10),
                Child = grid
            };
        }

        private static FrameworkElement AboutPrinciple(string title, string body)
        {
            var content = new StackPanel();
            content.Children.Add(AboutCopy(title, 14, true, "#214B3C"));
            content.Children.Add(AboutCopy(body, 11, false, "#5B6C62"));
            return new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(242, 247, 243)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(218, 230, 222)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(13),
                Margin = new Thickness(4),
                Child = content
            };
        }

        private static TextBlock AboutCopy(string text, double size, bool bold, string color,
            TextAlignment alignment = TextAlignment.Right)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = AppTypography.Resolve(),
                FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = alignment,
                FlowDirection = FlowDirection.RightToLeft,
                LineHeight = Math.Max(17, size * 1.65),
                Margin = new Thickness(2, 3, 2, 3)
            };
        }

        internal void RunMindMazanAboutSmoke()
        {
            ShowMindMazanAbout();
            Pump();
            if (!ReferenceEquals(InlineContent.Content, mindMazanAboutView) ||
                mindMazanAboutHeading == null || mindMazanAboutHeading.Text != "MindMazan" ||
                mindMazanAboutMission == null || !mindMazanAboutMission.Text.Contains("گزارش") ||
                mindMazanConcept == null)
                throw new InvalidOperationException("MindMazan introduction, educational copy or concept graphic is incomplete.");
            var conceptLabels = mindMazanConcept.Children.OfType<Border>()
                .Where(node => Equals(node.Tag, "mindmazan-node"))
                .Select(node => ((TextBlock)node.Child).Text).ToArray();
            if (!conceptLabels.SequenceEqual(new[]
                { "۰۱  ·  کالا و وزن", "۰۲  ·  محاسبه و فاکتور", "۰۳  ·  پرداخت و تسویه", "۰۴  ·  گزارش و تصمیم" }))
                throw new InvalidOperationException("MindMazan concept graphic does not show the intended operating path.");
            if (mindMazanAboutHeading.FontFamily != AppTypography.Resolve() ||
                !mindMazanDashboardButton.IsEnabled || !mindMazanNewInvoiceButton.IsEnabled)
                throw new InvalidOperationException("MindMazan page typography or navigation actions are unavailable.");
            var descriptions = string.Join(" ", new[] { "SQLite", "تحویل و تسویهٔ جداگانه", "روال پیشنهادی روزانه", "حسابدار", "پشتیبان", "مجید عیسی‌پور", "@majideisapour" });
            string pageText = string.Join(" ", mindMazanAboutView.Children.OfType<FrameworkElement>().SelectMany(CollectAboutText));
            if (descriptions.Split(' ').Any(word => !pageText.Contains(word)))
                throw new InvalidOperationException("MindMazan page is missing management, accounting or training guidance.");

            mindMazanDashboardButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump();
            if (!dashboardActive || DashboardScroll.Visibility != Visibility.Visible)
                throw new InvalidOperationException("MindMazan return-to-dashboard action failed.");
            ShowMindMazanAbout();
            InlineClose_Click(this, new RoutedEventArgs());
        }

        private static System.Collections.Generic.IEnumerable<string> CollectAboutText(FrameworkElement element)
        {
            if (element is TextBlock text && !string.IsNullOrWhiteSpace(text.Text))
                yield return text.Text;
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(element);
            for (int index = 0; index < count; index++)
                if (System.Windows.Media.VisualTreeHelper.GetChild(element, index) is FrameworkElement child)
                    foreach (var value in CollectAboutText(child)) yield return value;
        }
    }
}

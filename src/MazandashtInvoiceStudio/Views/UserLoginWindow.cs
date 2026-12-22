using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio.Views
{
    /// <summary>Local offline sign-in and first-administrator setup for ledger permission boundaries.</summary>
    public sealed class UserLoginWindow : Window
    {
        private readonly bool firstRun;
        private readonly TextBox usernameBox;
        private readonly TextBox displayNameBox;
        private readonly PasswordBox passwordBox;
        private readonly PasswordBox confirmationBox;
        private readonly TextBlock statusText;
        private readonly Button submitButton;
        private readonly UIElement loginContent;
        private readonly ScrollViewer loginScroll;
        private readonly Border loginCard;
        private readonly CheckBox rememberCredentialsCheck;
        private readonly string rememberedUsername;
        private readonly bool rememberedPasswordWasLoaded;

        public UserLoginWindow()
        {
            UserSecurityService.Initialize();
            firstRun = UserSecurityService.UserCount() == 0;
            Title = firstRun ? "راه‌اندازی دسترسی محلی · MindMazan" : "ورود به MindMazan";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowState = WindowState.Maximized;
            FlowDirection = FlowDirection.RightToLeft;
            Background = Brush("#EAF1EC");

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var heading = new TextBlock
            {
                Text = firstRun ? "راه‌اندازی حساب مدیر" : "ورود به میزکار",
                FontSize = 28, FontWeight = FontWeights.Bold, Foreground = Brush("#164B3D"), Margin = new Thickness(2, 2, 2, 7)
            };
            Grid.SetRow(heading, 0); root.Children.Add(heading);
            var note = new TextBlock
            {
                Text = firstRun
                    ? "مدیر کل نخست با نام کاربری majideisapour ساخته می‌شود. گذرواژهٔ تازه را خودتان تعیین کنید؛ مدیران بعدی از داخل برنامه ساخته و مدیریت می‌شوند."
                    : "برای دسترسی به دفتر محلی وارد شوید. گذرواژه با هش امن نگهداری می‌شود و این صفحه به اینترنت نیاز ندارد.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#5D7166"), FontSize = 13, LineHeight = 21, Margin = new Thickness(2, 1, 2, 16)
            };
            Grid.SetRow(note, 1); root.Children.Add(note);

            var fields = new StackPanel();
            fields.Children.Add(Label(firstRun ? "نام کاربری مدیر کل" : "نام کاربری"));
            usernameBox = new TextBox { Name = "LocalLoginUsername", Height = 40, Margin = new Thickness(1, 3, 1, 9), Padding = new Thickness(9, 5, 9, 5), FlowDirection = FlowDirection.LeftToRight, MaxLength = 50 };
            rememberedUsername = firstRun ? "" : LoginPreference.LoadRememberedUsername();
            string rememberedPassword = firstRun ? "" : LoginPreference.LoadRememberedPassword();
            rememberedPasswordWasLoaded = !string.IsNullOrEmpty(rememberedPassword);
            if (firstRun)
            {
                usernameBox.Text = UserSecurityService.DeveloperAdministratorUsername;
                usernameBox.IsReadOnly = true;
            }
            else usernameBox.Text = rememberedUsername;
            fields.Children.Add(usernameBox);

            rememberCredentialsCheck = new CheckBox
            {
                Name = "RememberLoginCredentialsCheck",
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = "نام کاربری و گذرواژهٔ من به‌خاطر سپرده شود", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = "اختیاری · فقط در همین حساب Windows و با رمزگذاری دستگاه؛ ورود خودکار انجام نمی‌شود.", FontSize = 11, Foreground = Brush("#718178"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) }
                    }
                },
                IsChecked = !firstRun && rememberedPasswordWasLoaded,
                Margin = new Thickness(1, 1, 1, 9),
                Padding = new Thickness(4, 4, 4, 4),
                Foreground = Brush("#385548")
            };
            fields.Children.Add(rememberCredentialsCheck);

            displayNameBox = new TextBox { Name = "LocalLoginDisplayName", Height = 40, Margin = new Thickness(1, 3, 1, 9), Padding = new Thickness(9, 5, 9, 5), MaxLength = 120 };
            if (firstRun)
            {
                displayNameBox.Text = UserSecurityService.DeveloperAdministratorDisplayName;
                displayNameBox.IsReadOnly = true;
                fields.Children.Add(Label("نام نمایشی مدیر کل"));
                fields.Children.Add(displayNameBox);
            }
            fields.Children.Add(Label("گذرواژه"));
            passwordBox = new PasswordBox { Name = "LocalLoginPassword", Height = 40, Margin = new Thickness(1, 3, 1, 9), Padding = new Thickness(9, 5, 9, 5), FlowDirection = FlowDirection.LeftToRight,
                MaxLength = firstRun ? UserSecurityService.MaximumPasswordLength : 256, Password = rememberedPassword };
            fields.Children.Add(passwordBox);
            confirmationBox = new PasswordBox { Name = "LocalLoginPasswordConfirmation", Height = 40, Margin = new Thickness(1, 3, 1, 3), Padding = new Thickness(9, 5, 9, 5), FlowDirection = FlowDirection.LeftToRight,
                MaxLength = UserSecurityService.MaximumPasswordLength };
            if (firstRun)
            {
                fields.Children.Add(Label("تکرار گذرواژه"));
                fields.Children.Add(confirmationBox);
            }
            Grid.SetRow(fields, 2); root.Children.Add(fields);

            statusText = new TextBlock { TextWrapping = TextWrapping.Wrap, MinHeight = 24, Margin = new Thickness(2, 7, 2, 3), Foreground = Brush("#8B3B36") };
            Grid.SetRow(statusText, 3); root.Children.Add(statusText);
            var passwordNote = new TextBlock
            {
                Text = firstRun ? "گذرواژهٔ تازه ۸ تا ۱۶ نویسه است؛ برای امنیت بیشتر ۱۲ نویسه یا بیشتر انتخاب کنید. کد بازیابیِ یک‌باره را پس از ساخت در محل امن یادداشت کنید."
                    : "پس از ۵ تلاش ناموفق، ورود برای ۱۵ دقیقه موقتاً قفل می‌شود. برای نگه‌داری گذرواژه، گزینهٔ اختیاری بالا را فعال کنید.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#667A71"), FontSize = 12, LineHeight = 18, Margin = new Thickness(2, 1, 2, 11)
            };
            Grid.SetRow(passwordNote, 4); root.Children.Add(passwordNote);

            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 0) };
            submitButton = new Button
            {
                Name = "LocalLoginSubmit", Content = firstRun ? "ساخت مدیر و ورود" : "ورود امن",
                MinWidth = 156, Height = 44, Margin = new Thickness(3), Padding = new Thickness(16, 5, 16, 5),
                Background = Brush("#176B53"), Foreground = Brushes.White, FontWeight = FontWeights.Bold, BorderBrush = Brush("#176B53"), IsDefault = true
            };
            submitButton.Click += Submit_Click;
            actions.Children.Add(submitButton);
            if (!firstRun)
            {
                var recover = new Button { Content = "بازیابی با کد یک‌باره", MinWidth = 150, Height = 38, Margin = new Thickness(3), Padding = new Thickness(8, 3, 8, 3) };
                recover.Click += Recover_Click;
                actions.Children.Add(recover);
            }
            var cancel = new Button { Content = firstRun ? "خروج" : "بستن", MinWidth = 82, Height = 38, Margin = new Thickness(3), Padding = new Thickness(8, 3, 8, 3) };
            cancel.Click += (sender, args) => { DialogResult = false; };
            actions.Children.Add(cancel);
            Grid.SetRow(actions, 5); root.Children.Add(actions);
            loginContent = root;
            loginScroll = new ScrollViewer
            {
                Content = loginContent,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            double availableWidth = Math.Max(320d, Math.Min(560d, SystemParameters.WorkArea.Width * 0.56d - 72d));
            double availableHeight = Math.Max(300d, SystemParameters.WorkArea.Height - 86d);
            loginCard = new Border
            {
                Width = availableWidth,
                MaxHeight = availableHeight,
                Padding = new Thickness(28),
                Background = Brushes.White,
                BorderBrush = Brush("#DCE8E0"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(22),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = (Color)ColorConverter.ConvertFromString("#244D3A"), BlurRadius = 30, ShadowDepth = 5, Opacity = 0.15 },
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = loginScroll
            };

            var shell = new Grid { Name = "LocalLoginShell", Background = Brush("#F1F5F2"), FlowDirection = FlowDirection.LeftToRight };
            shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star), MinWidth = 360 });

            var loginRegion = new Grid { FlowDirection = FlowDirection.RightToLeft, Margin = new Thickness(28, 26, 28, 22) };
            loginRegion.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            loginRegion.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            loginRegion.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var loginBrand = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Center };
            loginBrand.Children.Add(new Border
            {
                Width = 42, Height = 42, CornerRadius = new CornerRadius(13), Background = Brush("#176B53"),
                Child = new TextBlock { Text = "م", FontSize = 24, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center }
            });
            var loginBrandText = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            loginBrandText.Children.Add(new TextBlock { Text = "MindMazan", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Brush("#183E30"), FlowDirection = FlowDirection.LeftToRight });
            loginBrandText.Children.Add(new TextBlock { Text = "DESKTOP · LOCAL WORKSPACE", FontSize = 9, FontWeight = FontWeights.SemiBold, Foreground = Brush("#75867C"), FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(0, 2, 0, 0) });
            loginBrand.Children.Add(loginBrandText);
            Grid.SetRow(loginBrand, 0); loginRegion.Children.Add(loginBrand);
            Grid.SetRow(loginCard, 1); loginRegion.Children.Add(loginCard);
            var loginFooter = new TextBlock
            {
                Text = "دسترسی آفلاین · اطلاعات دفتر روی همین دستگاه می‌ماند",
                Foreground = Brush("#718178"), FontSize = 11, TextAlignment = TextAlignment.Center, Margin = new Thickness(8, 14, 8, 0),
                TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetRow(loginFooter, 2); loginRegion.Children.Add(loginFooter);
            Grid.SetColumn(loginRegion, 0); shell.Children.Add(loginRegion);

            var brandPanel = new Grid { Name = "LocalLoginBrandPanel", FlowDirection = FlowDirection.RightToLeft, ClipToBounds = true };
            brandPanel.Children.Add(new Border
            {
                Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#123C30"), (Color)ColorConverter.ConvertFromString("#1C6047"), 38),
                CornerRadius = new CornerRadius(28, 0, 0, 28), Margin = new Thickness(0, 14, 14, 14)
            });
            brandPanel.Children.Add(new Border
            {
                Width = 300, Height = 300, CornerRadius = new CornerRadius(150), BorderBrush = Brush("#326E55"), BorderThickness = new Thickness(1),
                Background = Brush("#1C6249"), Opacity = 0.35, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -92, -86, 0), IsHitTestVisible = false
            });
            brandPanel.Children.Add(new Border
            {
                Width = 230, Height = 230, CornerRadius = new CornerRadius(115), BorderBrush = Brush("#4A8065"), BorderThickness = new Thickness(1),
                Background = Brush("#245E48"), Opacity = 0.26, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(-90, 0, 0, -82), IsHitTestVisible = false
            });
            var brandContent = new StackPanel { Margin = new Thickness(54, 48, 54, 48), VerticalAlignment = VerticalAlignment.Center };
            brandContent.Children.Add(new Border
            {
                Width = 82, Height = 82, CornerRadius = new CornerRadius(24), Background = Brush("#2B7557"), BorderBrush = Brush("#72A88B"), BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Right, Child = new TextBlock { Text = "م", FontSize = 49, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center }
            });
            brandContent.Children.Add(new TextBlock { Text = "MindMazan", FontSize = 38, FontWeight = FontWeights.Bold, Foreground = Brushes.White, FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(0, 28, 0, 4) });
            brandContent.Children.Add(new TextBlock { Text = "فاکتور و حساب مازندشت", FontSize = 23, FontWeight = FontWeights.SemiBold, Foreground = Brush("#D9EEE1"), TextWrapping = TextWrapping.Wrap });
            brandContent.Children.Add(new TextBlock { Text = "میزکار مالی یکپارچه برای ثبت، پیگیری و مدیریت روزانهٔ اسناد شما.", FontSize = 15, Foreground = Brush("#BED8C8"), TextWrapping = TextWrapping.Wrap, LineHeight = 27, Margin = new Thickness(0, 13, 0, 25) });
            brandContent.Children.Add(BrandFeature("محلی و آفلاین", "برای ورود و کار روزانه به اینترنت وابسته نیست."));
            brandContent.Children.Add(BrandFeature("دسترسی نقش‌محور", "حساب‌ها و اختیارها در محیط برنامه مدیریت می‌شوند."));
            var brandFooter = new Border
            {
                Background = Brush("#255F48"), BorderBrush = Brush("#4F8969"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
                Padding = new Thickness(15, 12, 15, 12), Margin = new Thickness(0, 26, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
                Child = new TextBlock { Text = firstRun ? "راه‌اندازی نخستین مدیر محلی" : "ورود امن به دفتر محلی", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap }
            };
            brandContent.Children.Add(brandFooter);
            Panel.SetZIndex(brandContent, 1); brandPanel.Children.Add(brandContent);
            Grid.SetColumn(brandPanel, 1); shell.Children.Add(brandPanel);
            Content = shell;

            Loaded += (sender, args) =>
            {
                if (firstRun || rememberedPasswordWasLoaded) passwordBox.Focus();
                else usernameBox.Focus();
            };
            passwordBox.KeyDown += (sender, args) =>
            {
                if (args.Key == System.Windows.Input.Key.Enter)
                {
                    if (firstRun) confirmationBox.Focus(); else Submit();
                }
            };
            confirmationBox.KeyDown += (sender, args) => { if (args.Key == System.Windows.Input.Key.Enter) Submit(); };
        }

        private void Submit_Click(object sender, RoutedEventArgs e) => Submit();

        private void Submit()
        {
            try
            {
                if (firstRun)
                {
                    if (!string.Equals(passwordBox.Password, confirmationBox.Password, StringComparison.Ordinal))
                        throw new ArgumentException("گذرواژه و تکرار آن یکسان نیست.");
                    UserCredentialResult created = UserSecurityService.CreateFirstAdministrator(usernameBox.Text, displayNameBox.Text, passwordBox.Password);
                    string firstRunPreferenceWarning = UpdateRememberedCredentials(
                        rememberCredentialsCheck?.IsChecked == true, created.Session.Username, passwordBox.Password);
                    string recoveryMessage = "این کد فقط همین‌بار نمایش داده می‌شود. آن را در محل امن خارج از این دستگاه ذخیره کنید.";
                    if (!string.IsNullOrWhiteSpace(firstRunPreferenceWarning)) recoveryMessage += "\n\n" + firstRunPreferenceWarning;
                    ShowRecoveryCode(created.RecoveryCode, recoveryMessage, () => DialogResult = true);
                    return;
                }

                string preferenceWarning = rememberCredentialsCheck?.IsChecked == true
                    ? "" : UpdateRememberedCredentials(false, "", "");
                AuthenticatedUserSession session = UserSecurityService.Authenticate(usernameBox.Text, passwordBox.Password, out string error);
                if (session == null)
                {
                    if (rememberedPasswordWasLoaded && string.Equals(usernameBox.Text.Trim(), rememberedUsername, StringComparison.OrdinalIgnoreCase))
                    {
                        string staleCredentialWarning = UpdateRememberedCredentials(false, "", "");
                        if (!string.IsNullOrWhiteSpace(staleCredentialWarning)) preferenceWarning = staleCredentialWarning;
                        rememberCredentialsCheck.IsChecked = false;
                    }
                    statusText.Text = string.IsNullOrWhiteSpace(preferenceWarning) ? error : error + " " + preferenceWarning;
                    passwordBox.Clear();
                    passwordBox.Focus();
                    return;
                }
                string saveWarning = rememberCredentialsCheck?.IsChecked == true
                    ? UpdateRememberedCredentials(true, session.Username, passwordBox.Password)
                    : preferenceWarning;
                UserSecurityService.ActivateSession(session);
                if (!string.IsNullOrWhiteSpace(saveWarning))
                    MessageBox.Show(saveWarning, "ذخیرهٔ اختیاری ورود", MessageBoxButton.OK, MessageBoxImage.Warning);
                DialogResult = true;
            }
            catch (Exception ex) { statusText.Text = ex.Message; }
        }

        private string UpdateRememberedCredentials(bool enabled, string username, string password)
        {
            try
            {
                LoginPreference.ApplyRememberedCredentials(enabled, username, password);
                return "";
            }
            catch (Exception ex)
            {
                return "ورود انجام می‌شود، اما تنظیم یادآوری گذرواژه ذخیره نشد: " + ex.Message;
            }
        }

        private void Recover_Click(object sender, RoutedEventArgs e)
        {
            var recovery = new PasswordRecoveryView();
            recovery.Completed += (succeeded, replacementCode) =>
            {
                if (!succeeded) { loginScroll.Content = loginContent; loginScroll.ScrollToTop(); usernameBox.Focus(); return; }
                string preferenceWarning = UpdateRememberedCredentials(false, "", "");
                rememberCredentialsCheck.IsChecked = false;
                string recoveryMessage = "گذرواژه بازنشانی شد و گذرواژهٔ ذخیره‌شدهٔ پیشین پاک شد. کد بازیابی تازه فقط یک‌بار نمایش داده می‌شود؛ آن را در محل امن ذخیره کنید.";
                if (!string.IsNullOrWhiteSpace(preferenceWarning)) recoveryMessage += "\n\n" + preferenceWarning;
                ShowRecoveryCode(replacementCode, recoveryMessage, () => DialogResult = true);
            };
            loginScroll.Content = recovery;
            loginScroll.ScrollToTop();
        }

        private void ShowRecoveryCode(string code, string message, Action acknowledged)
        {
            var view = new RecoveryCodeView(code, message);
            view.Acknowledged += (sender, args) => acknowledged?.Invoke();
            loginScroll.Content = view;
            loginScroll.ScrollToTop();
        }

        private static Border BrandFeature(string title, string description)
        {
            var text = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.Bold, Foreground = Brushes.White });
            text.Children.Add(new TextBlock { Text = description, FontSize = 11, Foreground = Brush("#C5DDCE"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            var row = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft };
            row.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(5), Background = Brush("#91D2AA"), Margin = new Thickness(0, 5, 0, 0), VerticalAlignment = VerticalAlignment.Top });
            row.Children.Add(text);
            return new Border { Child = row, Margin = new Thickness(0, 7, 0, 7) };
        }

        private static TextBlock Label(string value) => new TextBlock
        {
            Text = value, Foreground = Brush("#354F43"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 4, 2, 1)
        };

        private static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color);
    }

    internal sealed class PasswordRecoveryView : UserControl
    {
        private readonly TextBox username;
        private readonly TextBox code;
        private readonly PasswordBox nextPassword;
        private readonly PasswordBox confirmation;
        private readonly TextBlock status;
        internal string ReplacementRecoveryCode { get; private set; } = "";
        internal event Action<bool, string> Completed;

        internal PasswordRecoveryView()
        {
            FlowDirection = FlowDirection.RightToLeft;
            Background = Brush("#F3F7F5");
            var root = new StackPanel { Margin = new Thickness(20) };
            root.Children.Add(new TextBlock { Text = "بازیابی گذرواژه با کد یک‌باره", FontSize = 20, FontWeight = FontWeights.Bold,
                Foreground = Brush("#164B3D"), Margin = new Thickness(2, 2, 2, 8) });
            root.Children.Add(new TextBlock { Text = "کد بازیابی، یک‌بارمصرف است و پس از موفقیت تعویض می‌شود.", TextWrapping = TextWrapping.Wrap, Foreground = Brush("#506B5D"), Margin = new Thickness(2, 2, 2, 9) });
            username = AddText(root, "نام کاربری", false);
            code = AddText(root, "کد بازیابی", true);
            nextPassword = AddPassword(root, "گذرواژهٔ تازه");
            confirmation = AddPassword(root, "تکرار گذرواژهٔ تازه");
            status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brush("#8B3B36"), Margin = new Thickness(2, 5, 2, 7) };
            root.Children.Add(status);
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
            var reset = new Button { Content = "بازنشانی گذرواژه", MinWidth = 140, Height = 36, Margin = new Thickness(3) };
            reset.Click += Reset_Click; actions.Children.Add(reset);
            var back = new Button { Content = "بازگشت به ورود", MinWidth = 100, Height = 36, Margin = new Thickness(3) };
            back.Click += (sender, args) => Completed?.Invoke(false, null); actions.Children.Add(back);
            root.Children.Add(actions);
            Content = root;
        }

        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!string.Equals(nextPassword.Password, confirmation.Password, StringComparison.Ordinal))
                    throw new ArgumentException("گذرواژه و تکرار آن یکسان نیست.");
                UserCredentialResult result = UserSecurityService.ResetPasswordWithRecovery(username.Text, code.Text, nextPassword.Password);
                if (result == null) { status.Text = "نام کاربری یا کد بازیابی نادرست است."; return; }
                ReplacementRecoveryCode = result.RecoveryCode;
                Completed?.Invoke(true, ReplacementRecoveryCode);
            }
            catch (Exception ex) { status.Text = ex.Message; }
        }

        private static TextBox AddText(Panel panel, string label, bool leftToRight)
        {
            panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(2, 3, 2, 1), Foreground = Brush("#354F43") });
            var box = new TextBox { Height = 34, Margin = new Thickness(1, 2, 1, 6), MaxLength = leftToRight ? 80 : 50,
                FlowDirection = leftToRight ? FlowDirection.LeftToRight : FlowDirection.RightToLeft };
            panel.Children.Add(box); return box;
        }

        private static PasswordBox AddPassword(Panel panel, string label)
        {
            panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(2, 3, 2, 1), Foreground = Brush("#354F43") });
            var box = new PasswordBox { Height = 34, Margin = new Thickness(1, 2, 1, 6), FlowDirection = FlowDirection.LeftToRight,
                MaxLength = UserSecurityService.MaximumPasswordLength };
            panel.Children.Add(box); return box;
        }

        private static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color);
    }

    internal sealed class RecoveryCodeView : UserControl
    {
        internal event EventHandler Acknowledged;

        internal RecoveryCodeView(string code, string message)
        {
            FlowDirection = FlowDirection.RightToLeft;
            Background = Brush("#F3F7F5");
            var root = new StackPanel { Margin = new Thickness(20) };
            root.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = Brush("#354F43"), Margin = new Thickness(2, 2, 2, 10) });
            var value = new TextBox { Text = code ?? "", IsReadOnly = true, FlowDirection = FlowDirection.LeftToRight,
                FontFamily = new FontFamily("Consolas"), FontSize = 16, Padding = new Thickness(8), Margin = new Thickness(2, 2, 2, 10), IsReadOnlyCaretVisible = true };
            value.SelectAll(); root.Children.Add(value);
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
            var copy = new Button { Content = "رونوشت کد", MinWidth = 100, Height = 36, Margin = new Thickness(3) };
            copy.Click += (sender, args) => { try { Clipboard.SetText(code ?? ""); } catch { } value.SelectAll(); value.Focus(); };
            actions.Children.Add(copy);
            var acknowledge = new Button { Content = "کد را یادداشت کردم", MinWidth = 150, Height = 36, Margin = new Thickness(3), IsDefault = true };
            acknowledge.Click += (sender, args) => Acknowledged?.Invoke(this, EventArgs.Empty);
            actions.Children.Add(acknowledge); root.Children.Add(actions); Content = root;
        }

        private static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color);
    }
}

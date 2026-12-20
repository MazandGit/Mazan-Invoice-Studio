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

        public UserLoginWindow()
        {
            UserSecurityService.Initialize();
            firstRun = UserSecurityService.UserCount() == 0;
            Title = firstRun ? "راه‌اندازی دسترسی محلی · MindMazan" : "ورود به MindMazan";
            Width = 510;
            SizeToContent = SizeToContent.Height;
            MinHeight = 370;
            MaxHeight = 650;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FlowDirection = FlowDirection.RightToLeft;
            Background = Brush("#F3F7F5");

            var root = new Grid { Margin = new Thickness(22) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var heading = new TextBlock
            {
                Text = firstRun ? "ساخت مدیر محلی نخستین" : "ورود به میزکار",
                FontSize = 22, FontWeight = FontWeights.Bold, Foreground = Brush("#164B3D"), Margin = new Thickness(2, 2, 2, 5)
            };
            Grid.SetRow(heading, 0); root.Children.Add(heading);
            var note = new TextBlock
            {
                Text = firstRun
                    ? "حساب مدیر کل توسعه‌دهنده با نام کاربری majideisapour ساخته می‌شود. برای آن گذرواژه‌ای ازپیش‌تعیین‌شده وجود ندارد؛ گذرواژه را همین‌جا وارد کنید. مدیران بعدی فقط در درخت زیرمجموعهٔ مدیر ایجادکننده دسترسی خواهند داشت."
                    : "ورود محلی و آفلاین · دسترسی‌های دفتر سبد بر اساس نقش و جایگاه حساب در درخت مدیران اعمال می‌شوند.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#506B5D"), Margin = new Thickness(2, 1, 2, 13)
            };
            Grid.SetRow(note, 1); root.Children.Add(note);

            var fields = new StackPanel();
            fields.Children.Add(Label(firstRun ? "نام کاربری مدیر کل" : "نام کاربری"));
            usernameBox = new TextBox { Name = "LocalLoginUsername", Height = 34, Margin = new Thickness(1, 2, 1, 7), FlowDirection = FlowDirection.LeftToRight, MaxLength = 50 };
            if (firstRun)
            {
                usernameBox.Text = UserSecurityService.DeveloperAdministratorUsername;
                usernameBox.IsReadOnly = true;
            }
            fields.Children.Add(usernameBox);
            displayNameBox = new TextBox { Name = "LocalLoginDisplayName", Height = 34, Margin = new Thickness(1, 2, 1, 7), MaxLength = 120 };
            if (firstRun)
            {
                displayNameBox.Text = UserSecurityService.DeveloperAdministratorDisplayName;
                displayNameBox.IsReadOnly = true;
                fields.Children.Add(Label("نام نمایشی مدیر کل"));
                fields.Children.Add(displayNameBox);
            }
            fields.Children.Add(Label("گذرواژه"));
            passwordBox = new PasswordBox { Name = "LocalLoginPassword", Height = 34, Margin = new Thickness(1, 2, 1, 7), FlowDirection = FlowDirection.LeftToRight,
                MaxLength = firstRun ? UserSecurityService.MaximumPasswordLength : 256 };
            fields.Children.Add(passwordBox);
            confirmationBox = new PasswordBox { Name = "LocalLoginPasswordConfirmation", Height = 34, Margin = new Thickness(1, 2, 1, 3), FlowDirection = FlowDirection.LeftToRight,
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
                Text = firstRun ? "گذرواژهٔ تازه ۸ تا ۱۶ نویسهٔ دلخواه است؛ برای امنیت بیشتر ۱۲ نویسه یا بیشتر انتخاب کنید. کد بازیابیِ یک‌باره را پس از ساخت، خارج از برنامه یادداشت کنید."
                    : "گذرواژه‌های تازه ۸ تا ۱۶ نویسه‌اند؛ گذرواژه‌های قبلی همچنان پذیرفته می‌شوند. پس از ۵ تلاش ناموفق، ورود برای ۱۵ دقیقه موقتاً قفل می‌شود.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#667A71"), FontSize = 12, Margin = new Thickness(2, 1, 2, 9)
            };
            Grid.SetRow(passwordNote, 4); root.Children.Add(passwordNote);

            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 0) };
            submitButton = new Button
            {
                Name = "LocalLoginSubmit", Content = firstRun ? "ساخت مدیر و ورود" : "ورود",
                MinWidth = 140, Height = 38, Margin = new Thickness(3), Padding = new Thickness(10, 3, 10, 3),
                Background = Brush("#1A6B53"), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold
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
            Content = loginContent;

            Loaded += (sender, args) => { if (firstRun) passwordBox.Focus(); else usernameBox.Focus(); };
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
                    ShowRecoveryCode(created.RecoveryCode,
                        "این کد فقط همین‌بار نمایش داده می‌شود. آن را در محل امن خارج از این دستگاه ذخیره کنید.",
                        () => DialogResult = true);
                    return;
                }

                AuthenticatedUserSession session = UserSecurityService.Authenticate(usernameBox.Text, passwordBox.Password, out string error);
                if (session == null) { statusText.Text = error; passwordBox.Clear(); passwordBox.Focus(); return; }
                UserSecurityService.ActivateSession(session);
                DialogResult = true;
            }
            catch (Exception ex) { statusText.Text = ex.Message; }
        }

        private void Recover_Click(object sender, RoutedEventArgs e)
        {
            var recovery = new PasswordRecoveryView();
            recovery.Completed += (succeeded, replacementCode) =>
            {
                if (!succeeded) { Content = loginContent; usernameBox.Focus(); return; }
                ShowRecoveryCode(replacementCode,
                    "گذرواژه بازنشانی شد. کد بازیابی تازه فقط یک‌بار نمایش داده می‌شود؛ آن را در محل امن ذخیره کنید.",
                    () => DialogResult = true);
            };
            Content = recovery;
        }

        private void ShowRecoveryCode(string code, string message, Action acknowledged)
        {
            var view = new RecoveryCodeView(code, message);
            view.Acknowledged += (sender, args) => acknowledged?.Invoke();
            Content = view;
        }

        private static TextBlock Label(string value) => new TextBlock
        {
            Text = value, Foreground = Brush("#354F43"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 3, 2, 1)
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

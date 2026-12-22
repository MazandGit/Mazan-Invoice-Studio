using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio.Views
{
    /// <summary>Administrator-only local account and role management.</summary>
    public sealed class UserManagementWindow : WorkspaceView
    {
        private sealed class RoleChoice
        {
            internal string Code { get; set; }
            internal string Label { get; set; }
            public override string ToString() => Label;
        }

        private readonly DataGrid usersGrid;
        private readonly TextBox usernameBox;
        private readonly TextBox displayNameBox;
        private readonly PasswordBox passwordBox;
        private readonly ComboBox roleBox;
        private readonly CheckBox activeCheck;
        private readonly TextBlock status;
        private readonly Button saveButton;
        private TextBox recoveryCodeBox;
        private Button copyRecoveryCodeButton;
        private WrapPanel recoveryRow;
        private bool loading;

        internal DataGrid UsersGrid => usersGrid;

        public UserManagementWindow()
        {
            UserSecurityService.Demand(AppPermission.ManageUsers);
            Caption = "پنل مدیر · کاربران و درخت دسترسی";
            MinWidth = 760; MinHeight = 460;
            FlowDirection = FlowDirection.RightToLeft; Background = Brush("#F3F7F5");

            var root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var heading = new StackPanel { Margin = new Thickness(3, 2, 3, 8) };
            heading.Children.Add(new TextBlock { Text = "ایجاد و مدیریت کاربران", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Brush("#164B3D") });
            heading.Children.Add(new TextBlock
            {
                Text = "مدیر کل «majideisapour» به همهٔ کاربران دسترسی دارد؛ هر مدیر زیرمجموعه فقط حساب‌های درخت خودش را می‌بیند و مدیریت می‌کند. ساخت کاربر، او را مستقیماً زیرمجموعهٔ مدیر جاری قرار می‌دهد. حسابدار: دفاتر و واردسازی، ثبت کارکرد/پرداخت کارکنان؛ تغییر گروه/نرخ یا مشخصات کارکنان فقط با مجوز ManageEmployees (مدیر)، بدون مدیریت کاربران/تنظیمات · اپراتور: مشاهده و ویرایش دفتر سبد، بدون واردسازی یا دسترسی به کارکرد کارکنان · فقط مشاهده: خواندن دفاتر مجاز. گذرواژه را مدیر هنگام ساخت وارد می‌کند؛ گذرواژهٔ پیش‌فرضی وجود ندارد و گذرواژه‌ها به‌صورت هش salted نگهداری می‌شوند.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#506B5D"), Margin = new Thickness(0, 4, 0, 0)
            });
            Grid.SetRow(heading, 0); root.Children.Add(heading);

            usersGrid = new DataGrid
            {
                Name = "LocalUsersGrid", AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, CanUserSortColumns = false,
                SelectionMode = DataGridSelectionMode.Single, HeadersVisibility = DataGridHeadersVisibility.Column,
                RowHeight = 35, Margin = new Thickness(2), HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            AddColumn("نام کاربری", nameof(UserAccountSummary.Username), 150);
            AddColumn("کاربر در ساختار", nameof(UserAccountSummary.TreeDisplayName), 210);
            AddColumn("مدیر بالادست", nameof(UserAccountSummary.ManagerLabel), 170);
            AddColumn("نقش", nameof(UserAccountSummary.RoleLabel), 130);
            AddColumn("وضعیت", nameof(UserAccountSummary.ActiveLabel), 90);
            AddColumn("ایجاد", nameof(UserAccountSummary.CreatedAtLabel), 150);
            Grid.SetRow(usersGrid, 2); root.Children.Add(usersGrid);

            var editor = new Grid { Margin = new Thickness(3, 8, 3, 4) };
            editor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            editor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            editor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            editor.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            usernameBox = AddText(editor, "نام کاربری", 0, 0, 155, true);
            displayNameBox = AddText(editor, "نام نمایشی", 0, 1, 180, false);
            passwordBox = AddPassword(editor, "گذرواژهٔ حساب تازه (۸ تا ۱۶ نویسه)", 0, 2, 180);
            var rolePanel = FieldPanel("نقش", out FrameworkElement roleElement);
            roleBox = new ComboBox { MinWidth = 165, Height = 33, Margin = new Thickness(2) };
            foreach (string role in UserSecurityService.Roles)
                roleBox.Items.Add(new RoleChoice
                {
                    Code = role,
                    Label = role == "administrator" ? "مدیر زیرمجموعهٔ جاری" : UserSecurityService.RoleLabel(role)
                });
            roleBox.SelectedIndex = 3;
            rolePanel.Children.Add(roleBox);
            Grid.SetRow(rolePanel, 1); Grid.SetColumn(rolePanel, 0); editor.Children.Add(rolePanel);
            activeCheck = new CheckBox { Content = "حساب فعال", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 5, 5, 3) };
            Grid.SetRow(activeCheck, 1); Grid.SetColumn(activeCheck, 1); editor.Children.Add(activeCheck);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(3) };
            saveButton = new Button { Name = "SaveLocalUserButton", Content = "ایجاد حساب", MinWidth = 120, Height = 35, Margin = new Thickness(2), Padding = new Thickness(8, 2, 8, 2) };
            saveButton.Click += Save_Click; actions.Children.Add(saveButton);
            var clear = new Button { Content = "حساب تازه", MinWidth = 90, Height = 35, Margin = new Thickness(2), Padding = new Thickness(8, 2, 8, 2) };
            clear.Click += (sender, args) => BeginNewUser(); actions.Children.Add(clear);
            Grid.SetRow(actions, 1); Grid.SetColumn(actions, 2); editor.Children.Add(actions);
            var help = new TextBlock
            {
                Text = "ایجاد حساب، تهیهٔ پشتیبان می‌کند و کد بازیابی یک‌باره را نمایش می‌دهد. هر حساب با مدیر جاری به‌عنوان مدیر مستقیم در درخت ذخیره می‌شود؛ مدیر زیرمجموعه فقط افراد زیرشاخهٔ خودش را می‌بیند و ویرایش می‌کند. نقش و وضعیت در تراکنش ممیزی‌شده ذخیره می‌شود؛ حساب جاری و آخرین مدیر کل فعال محافظت می‌شوند.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#64786E"), Margin = new Thickness(3, 4, 3, 0)
            };
            Grid.SetRow(help, 2); Grid.SetColumnSpan(help, 4); editor.Children.Add(help);
            Grid.SetRow(editor, 1); root.Children.Add(editor);

            var footer = new StackPanel { Margin = new Thickness(2) };
            status = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("#3D5D4E"), Margin = new Thickness(5) };
            footer.Children.Add(status);
            recoveryRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2), Visibility = Visibility.Collapsed };
            recoveryCodeBox = new TextBox { MinWidth = 230, MaxWidth = 360, IsReadOnly = true, FlowDirection = FlowDirection.LeftToRight,
                FontFamily = new FontFamily("Consolas"), FontSize = 15, Padding = new Thickness(7), Margin = new Thickness(3), IsReadOnlyCaretVisible = true };
            copyRecoveryCodeButton = new Button { Content = "کپی کد بازیابی", MinWidth = 120, Height = 34, Margin = new Thickness(3) };
            copyRecoveryCodeButton.Click += (sender, args) =>
            {
                try { Clipboard.SetText(recoveryCodeBox.Text ?? ""); status.Text = "کد بازیابی کپی شد؛ آن را امن نگهداری کنید."; }
                catch (Exception ex) { status.Text = "کپی کد انجام نشد: " + ex.Message; }
            };
            recoveryRow.Children.Add(new TextBlock { Text = "کد بازیابی یک‌باره:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) });
            recoveryRow.Children.Add(recoveryCodeBox);
            recoveryRow.Children.Add(copyRecoveryCodeButton);
            footer.Children.Add(recoveryRow);
            Grid.SetRow(footer, 3); root.Children.Add(footer);
            Content = root;
            usersGrid.SelectionChanged += UsersGrid_SelectionChanged;
            LoadUsers();
            BeginNewUser();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (usersGrid.SelectedItem is UserAccountSummary selected)
                {
                    RoleChoice role = roleBox.SelectedItem as RoleChoice;
                    UserSecurityService.UpdateUserAccess(selected.UserId, role?.Code ?? "viewer", activeCheck.IsChecked == true);
                    LoadUsers();
                    status.Text = "نقش و وضعیت کاربر با پشتیبان و رویداد ممیزی ذخیره شد.";
                    BeginNewUser();
                    return;
                }

                RoleChoice newRole = roleBox.SelectedItem as RoleChoice;
                UserCredentialResult created = UserSecurityService.CreateUser(usernameBox.Text, displayNameBox.Text,
                    newRole?.Code ?? "viewer", passwordBox.Password);
                passwordBox.Clear();
                LoadUsers();
                BeginNewUser();
                recoveryCodeBox.Text = created.RecoveryCode;
                recoveryRow.Visibility = Visibility.Visible;
                status.Text = "حساب محلی ساخته شد. کد بازیابی فقط یک‌بار نمایش داده می‌شود؛ آن را امن ثبت کنید.";
            }
            catch (Exception ex) { status.Text = ex.Message; }
        }

        private void UsersGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || !(usersGrid.SelectedItem is UserAccountSummary user)) return;
            loading = true;
            try
            {
                HideRecoveryCode();
                usernameBox.Text = user.Username; usernameBox.IsReadOnly = true;
                displayNameBox.Text = user.DisplayName; displayNameBox.IsReadOnly = true;
                passwordBox.Clear(); passwordBox.IsEnabled = false;
                roleBox.SelectedItem = roleBox.Items.Cast<RoleChoice>().FirstOrDefault(item => item.Code == user.Role);
                activeCheck.IsChecked = user.IsActive;
                bool isCurrent = string.Equals(UserSecurityService.CurrentSession?.UserId, user.UserId, StringComparison.Ordinal);
                roleBox.IsEnabled = !isCurrent; activeCheck.IsEnabled = !isCurrent;
                saveButton.Content = "ذخیرهٔ دسترسی"; saveButton.IsEnabled = !isCurrent;
                status.Text = isCurrent ? "حساب جاری محافظت می‌شود؛ برای تغییر آن با حساب مدیر دیگری وارد شوید." : "کاربر انتخاب‌شده را ویرایش کنید.";
            }
            finally { loading = false; }
        }

        private void LoadUsers()
        {
            usersGrid.ItemsSource = UserSecurityService.LoadUsers();
        }

        private void BeginNewUser()
        {
            loading = true;
            try
            {
                HideRecoveryCode();
                usersGrid.SelectedItem = null;
                usernameBox.Text = ""; usernameBox.IsReadOnly = false;
                displayNameBox.Text = ""; displayNameBox.IsReadOnly = false;
                passwordBox.Clear(); passwordBox.IsEnabled = true;
                roleBox.IsEnabled = true; roleBox.SelectedIndex = 3;
                activeCheck.IsEnabled = false; activeCheck.IsChecked = true;
                saveButton.Content = "ایجاد حساب"; saveButton.IsEnabled = true;
            }
            finally { loading = false; }
        }

        private void HideRecoveryCode()
        {
            if (recoveryCodeBox != null) recoveryCodeBox.Clear();
            if (recoveryRow != null) recoveryRow.Visibility = Visibility.Collapsed;
        }

        private void AddColumn(string header, string property, double width)
        {
            usersGrid.Columns.Add(new DataGridTextColumn
            {
                Header = header, Binding = new Binding(property), IsReadOnly = true, Width = new DataGridLength(width), MinWidth = 80
            });
        }

        private static TextBox AddText(Grid grid, string label, int row, int column, double width, bool ltr)
        {
            var panel = new StackPanel { Margin = new Thickness(3) };
            panel.Children.Add(new TextBlock { Text = label, Foreground = Brush("#354F43"), Margin = new Thickness(2, 1, 2, 1) });
            var box = new TextBox { Height = 33, MinWidth = width, MaxLength = label == "نام کاربری" ? 50 : 120,
                FlowDirection = ltr ? FlowDirection.LeftToRight : FlowDirection.RightToLeft };
            panel.Children.Add(box); Grid.SetRow(panel, row); Grid.SetColumn(panel, column); grid.Children.Add(panel); return box;
        }

        private static PasswordBox AddPassword(Grid grid, string label, int row, int column, double width)
        {
            var panel = new StackPanel { Margin = new Thickness(3) };
            panel.Children.Add(new TextBlock { Text = label, Foreground = Brush("#354F43"), Margin = new Thickness(2, 1, 2, 1) });
            var box = new PasswordBox { Height = 33, MinWidth = width, MaxLength = UserSecurityService.MaximumPasswordLength,
                FlowDirection = FlowDirection.LeftToRight };
            panel.Children.Add(box); Grid.SetRow(panel, row); Grid.SetColumn(panel, column); grid.Children.Add(panel); return box;
        }

        private static StackPanel FieldPanel(string label, out FrameworkElement unused)
        {
            var panel = new StackPanel { Margin = new Thickness(3) };
            panel.Children.Add(new TextBlock { Text = label, Foreground = Brush("#354F43"), Margin = new Thickness(2, 1, 2, 1) });
            unused = panel;
            return panel;
        }

        private static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color);
    }
}

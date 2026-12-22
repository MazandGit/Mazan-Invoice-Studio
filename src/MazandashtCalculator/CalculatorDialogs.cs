using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MazandashtCalculator
{
    internal static class CalculatorDialogs
    {
        internal static string Prompt(Window owner, string title, string label, string initialValue = "")
        {
            var window = new Window
            {
                Title = title,
                Width = 420,
                SizeToContent = SizeToContent.Height,
                MinWidth = 360,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                Owner = owner,
                FlowDirection = FlowDirection.RightToLeft,
                FontFamily = new FontFamily("Segoe UI"),
                Background = Brush("#F3F7F4")
            };
            var panel = new StackPanel { Margin = new Thickness(18) };
            panel.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), Foreground = Brush("#284438") });
            var input = new TextBox
            {
                Text = initialValue ?? "", MinHeight = 40, FontSize = 16, Padding = new Thickness(9, 6, 9, 6),
                FlowDirection = FlowDirection.LeftToRight, TextAlignment = TextAlignment.Left
            };
            panel.Children.Add(input);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0) };
            var accept = new Button { Content = "تأیید", MinWidth = 95, Padding = new Thickness(12, 7, 12, 7), IsDefault = true, Background = Brush("#176B5B"), Foreground = Brushes.White };
            var cancel = new Button { Content = "لغو", MinWidth = 85, Padding = new Thickness(12, 7, 12, 7), IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };
            accept.Click += (sender, args) => window.DialogResult = true;
            buttons.Children.Add(accept); buttons.Children.Add(cancel); panel.Children.Add(buttons);
            window.Content = panel;
            window.Loaded += (sender, args) => { input.Focus(); input.SelectAll(); };
            return window.ShowDialog() == true ? input.Text : null;
        }

        internal static void ShowVariableManager(Window owner, CalculatorViewModel viewModel)
        {
            viewModel.LoadVariables();
            while (true)
            {
                string list = viewModel.Variables.Count == 0
                    ? "هنوز متغیری در این نشست تعریف نشده است."
                    : string.Join(Environment.NewLine, viewModel.Variables.Select(variable => "• " + variable));
                var choice = MessageBox.Show(owner,
                    "متغیرهای موقتِ همین نشست (با بستن ماشین‌حساب پاک می‌شوند):\n\n" + list + "\n\nبله: افزودن/ویرایش · خیر: حذف · لغو: بستن",
                    "مدیریت متغیرها", MessageBoxButton.YesNoCancel, MessageBoxImage.Information, MessageBoxResult.Cancel);
                if (choice == MessageBoxResult.Cancel) return;
                string name = Prompt(owner, choice == MessageBoxResult.Yes ? "افزودن یا ویرایش متغیر" : "حذف متغیر",
                    "نام متغیر (حروف فارسی/لاتین، رقم و زیرخط؛ بدون کد اجرایی):");
                if (name == null) return;
                name = name.Trim().TrimStart('@');
                if (!CalculatorExpressionEngine.IsValidVariableName(name))
                {
                    MessageBox.Show(owner, "نام متغیر معتبر نیست یا با نام تابع/ثابت تداخل دارد.", "متغیر نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
                    continue;
                }
                SessionVariable existing = viewModel.Variables.FirstOrDefault(variable => string.Equals(variable.Name, name, StringComparison.OrdinalIgnoreCase));
                if (choice == MessageBoxResult.No)
                {
                    if (existing == null) MessageBox.Show(owner, "این متغیر پیدا نشد.", "حذف متغیر", MessageBoxButton.OK, MessageBoxImage.Information);
                    else if (MessageBox.Show(owner, "متغیر «" + existing.Name + "» حذف شود؟", "تأیید حذف", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                        viewModel.DeleteVariable(existing.Name);
                    continue;
                }
                string valueText = Prompt(owner, "مقدار متغیر", "مقدار عددی را وارد کنید:", existing == null ? "" : CalculatorExpressionEngine.Format(existing.Value));
                if (valueText == null) return;
                if (!CalculatorExpressionEngine.TryParseLocalizedDecimal(valueText, out decimal value))
                {
                    MessageBox.Show(owner, "مقدار عددی معتبر نیست.", "ورودی نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
                    continue;
                }
                viewModel.SetSessionVariable(name, value);
            }
        }

        internal static void ShowUnitConversion(Window owner, Action<string, string, decimal> acceptResult)
        {
            var window = new Window
            {
                Title = "تبدیل واحد",
                Width = 520,
                SizeToContent = SizeToContent.Height,
                MinWidth = 460,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                Owner = owner,
                FlowDirection = FlowDirection.RightToLeft,
                FontFamily = new FontFamily("Segoe UI"),
                Background = Brush("#F3F7F4")
            };
            var panel = new StackPanel { Margin = new Thickness(18) };
            panel.Children.Add(new TextBlock
            {
                Text = "کاتالوگ پایهٔ نسخهٔ فعلی (SI)؛ فهرست نهایی واحدها همچنان قابل تعیین است. نرخ پولی یا متغیر در این تبدیل وجود ندارد.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#65786C"), Margin = new Thickness(0, 0, 0, 12)
            });
            var dimension = new ComboBox { MinHeight = 36, Margin = new Thickness(0, 0, 0, 8), ItemsSource = new[]
                {
                    new UnitDimension("weight", "وزن"), new UnitDimension("length", "طول"),
                    new UnitDimension("area", "مساحت"), new UnitDimension("volume", "حجم")
                }, DisplayMemberPath = "Label", SelectedIndex = 0 };
            panel.Children.Add(new TextBlock { Text = "بُعد", Foreground = Brush("#526E5C") });
            panel.Children.Add(dimension);
            var value = new TextBox { Text = "1", MinHeight = 38, FontSize = 16, Padding = new Thickness(8), FlowDirection = FlowDirection.LeftToRight, TextAlignment = TextAlignment.Left };
            panel.Children.Add(new TextBlock { Text = "مقدار", Foreground = Brush("#526E5C"), Margin = new Thickness(0, 4, 0, 2) });
            panel.Children.Add(value);
            var from = new ComboBox { MinHeight = 36, Margin = new Thickness(0, 8, 0, 5) };
            var to = new ComboBox { MinHeight = 36, Margin = new Thickness(0, 0, 0, 8) };
            panel.Children.Add(new TextBlock { Text = "از واحد", Foreground = Brush("#526E5C") }); panel.Children.Add(from);
            panel.Children.Add(new TextBlock { Text = "به واحد", Foreground = Brush("#526E5C") }); panel.Children.Add(to);
            var resultText = new TextBlock { Text = "نتیجه آماده نیست.", TextWrapping = TextWrapping.Wrap, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brush("#173D2D"), Margin = new Thickness(0, 7, 0, 10) };
            panel.Children.Add(resultText);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            var use = new Button { Content = "استفاده از نتیجه", MinWidth = 130, Padding = new Thickness(11, 7, 11, 7), IsEnabled = false, Background = Brush("#176B5B"), Foreground = Brushes.White };
            var cancel = new Button { Content = "لغو", MinWidth = 85, Padding = new Thickness(11, 7, 11, 7), IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };
            buttons.Children.Add(use); buttons.Children.Add(cancel); panel.Children.Add(buttons);
            window.Content = panel;

            decimal converted = 0m;
            string description = "";
            string expression = "";
            bool valid = false;
            Action refreshUnits = () =>
            {
                UnitDimension selected = dimension.SelectedItem as UnitDimension;
                var units = selected == null ? Array.Empty<CalculatorUnit>() : CalculatorUnitConversion.ForDimension(selected.Code).ToArray();
                from.ItemsSource = units; to.ItemsSource = units;
                from.SelectedIndex = units.Length > 1 ? 1 : 0;
                to.SelectedIndex = 0;
                Refresh();
            };
            Action refreshPreview = () => Refresh();
            void Refresh()
            {
                valid = false; use.IsEnabled = false;
                if (!(from.SelectedItem is CalculatorUnit fromUnit) || !(to.SelectedItem is CalculatorUnit toUnit) ||
                    !CalculatorExpressionEngine.TryParseLocalizedDecimal(value.Text, out decimal input))
                {
                    resultText.Text = "مقدار یا واحد را بررسی کنید.";
                    return;
                }
                try
                {
                    converted = CalculatorUnitConversion.Convert(input, fromUnit, toUnit);
                    description = "تبدیل " + CalculatorExpressionEngine.Format(input) + " " + fromUnit.Code + " به " + toUnit.Code;
                    expression = CalculatorExpressionEngine.Format(input) + "*" + CalculatorExpressionEngine.Format(fromUnit.FactorToBase) + "/" + CalculatorExpressionEngine.Format(toUnit.FactorToBase);
                    resultText.Text = description + " = " + CalculatorExpressionEngine.Format(converted);
                    valid = true; use.IsEnabled = true;
                }
                catch (Exception ex) { resultText.Text = ex.Message; }
            }
            dimension.SelectionChanged += (sender, args) => refreshUnits();
            from.SelectionChanged += (sender, args) => refreshPreview();
            to.SelectionChanged += (sender, args) => refreshPreview();
            value.TextChanged += (sender, args) => refreshPreview();
            use.Click += (sender, args) =>
            {
                if (!valid) return;
                try
                {
                    acceptResult?.Invoke(expression, description, converted);
                    window.DialogResult = true;
                }
                catch (Exception ex)
                {
                    resultText.Text = "نتیجه به ماشین‌حساب اضافه نشد: " + ex.Message;
                }
            };
            refreshUnits();
            window.ShowDialog();
        }

        private sealed class UnitDimension
        {
            internal UnitDimension(string code, string label) { Code = code; Label = label; }
            public string Code { get; private set; }
            public string Label { get; private set; }
        }

        private static SolidColorBrush Brush(string color) => (SolidColorBrush)new BrushConverter().ConvertFromInvariantString(color);
    }
}

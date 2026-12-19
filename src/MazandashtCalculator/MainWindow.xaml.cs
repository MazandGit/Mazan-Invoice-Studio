using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MazandashtCalculator
{
    public partial class MainWindow : Window
    {
        private readonly CalculatorEngine engine = new CalculatorEngine();

        public MainWindow()
        {
            InitializeComponent();
            UpdateDisplay();
        }

        private void Key_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            if (button == null) return;
            RunToken(Convert.ToString(button.Tag, CultureInfo.InvariantCulture));
        }

        private void CalculatorWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            string digit = DigitFor(key);
            if (digit != null) { RunToken("digit:" + digit); e.Handled = true; return; }

            string token = null;
            switch (key)
            {
                case Key.Add:
                case Key.OemPlus: token = "operator:+"; break;
                case Key.Subtract:
                case Key.OemMinus: token = "operator:-"; break;
                case Key.Multiply: token = "operator:×"; break;
                case Key.Divide:
                case Key.Oem2: token = "operator:÷"; break;
                case Key.Decimal:
                case Key.OemPeriod:
                case Key.OemComma: token = "decimal"; break;
                case Key.Enter: token = "equals"; break;
                case Key.Back: token = "backspace"; break;
                case Key.Delete: token = "clear-entry"; break;
                case Key.Escape: token = "clear-all"; break;
            }
            if (token == null) return;
            RunToken(token);
            e.Handled = true;
        }

        private void RunToken(string token)
        {
            try
            {
                if (token != null && token.StartsWith("digit:", StringComparison.Ordinal))
                    engine.InputDigit(token.Substring("digit:".Length));
                else if (token != null && token.StartsWith("operator:", StringComparison.Ordinal))
                    engine.InputOperator(token.Substring("operator:".Length));
                else
                {
                    switch (token)
                    {
                        case "decimal": engine.InputDecimalPoint(); break;
                        case "equals": engine.Equals(); break;
                        case "percent": engine.Percent(); break;
                        case "sqrt": engine.SquareRoot(); break;
                        case "sign": engine.ToggleSign(); break;
                        case "clear-entry": engine.ClearEntry(); break;
                        case "clear-all": engine.ClearAll(); break;
                        case "backspace": engine.Backspace(); break;
                        case "memory-clear": engine.MemoryClear(); break;
                        case "memory-recall": engine.MemoryRecall(); break;
                        case "memory-add": engine.MemoryAdd(); break;
                        case "memory-subtract": engine.MemorySubtract(); break;
                    }
                }
            }
            catch (Exception ex) { engine.SetError(ex.Message); }
            UpdateDisplay();
        }

        private void UpdateDisplay()
        {
            DisplayText.Text = ToPersian(engine.Entry.Replace('.', '٫'));
            ExpressionText.Text = ToPersian(engine.Expression);
            MemoryIndicator.Text = engine.HasMemory ? "M" : "";
            StatusText.Text = string.IsNullOrWhiteSpace(engine.Error)
                ? "میانبر: رقم‌ها، +، −، ×، ÷، Enter، Backspace و Esc"
                : engine.Error;
            StatusText.Foreground = string.IsNullOrWhiteSpace(engine.Error)
                ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(98, 118, 109))
                : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(155, 53, 46));
        }

        private static string DigitFor(Key key)
        {
            switch (key)
            {
                case Key.D0: case Key.NumPad0: return "0";
                case Key.D1: case Key.NumPad1: return "1";
                case Key.D2: case Key.NumPad2: return "2";
                case Key.D3: case Key.NumPad3: return "3";
                case Key.D4: case Key.NumPad4: return "4";
                case Key.D5: case Key.NumPad5: return "5";
                case Key.D6: case Key.NumPad6: return "6";
                case Key.D7: case Key.NumPad7: return "7";
                case Key.D8: case Key.NumPad8: return "8";
                case Key.D9: case Key.NumPad9: return "9";
                default: return null;
            }
        }

        private static string ToPersian(string value)
        {
            var result = new System.Text.StringBuilder(value == null ? 0 : value.Length);
            foreach (char c in value ?? "") result.Append(c >= '0' && c <= '9' ? (char)('۰' + c - '0') : c);
            return result.ToString();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using MazandashtInvoiceStudio.Core;

namespace MazandashtCalculator
{
    public partial class MainWindow : Window
    {
        private readonly CalculatorViewModel viewModel;
        private bool updatingFormula;

        public MainWindow()
        {
            InitializeComponent();
            if (Width < 1100 || Height < 760 || MinWidth < 960 || MinHeight < 660 ||
                FlowDirection != FlowDirection.RightToLeft || ModeTabs.SelectedIndex != 0)
                throw new InvalidOperationException("چیدمان Wide، جهت راست‌به‌چپ یا حالت آغازین Standard با قرارداد رابط سازگار نیست.");
            viewModel = new CalculatorViewModel(App.DataStore, App.UserId);
            DataContext = viewModel;
            viewModel.RestoreAnglePreference();
            viewModel.LoadHistory();
            viewModel.LoadFormulas();
            viewModel.LoadVariables();
            if (viewModel.AngleUnit.HasValue)
                AngleComboBox.SelectedItem = AngleComboBox.Items.Cast<ComboBoxItem>()
                    .FirstOrDefault(item => string.Equals(Convert.ToString(item.Tag, CultureInfo.InvariantCulture), viewModel.AngleUnit.Value.ToString(), StringComparison.OrdinalIgnoreCase));

            bool alwaysOnTop = string.Equals(viewModel.GetPreference("AlwaysOnTop", "false"), "true", StringComparison.OrdinalIgnoreCase);
            AlwaysOnTopToggle.IsChecked = alwaysOnTop;
            Topmost = alwaysOnTop;
            UpdateMemory();

            if (App.HandoffRequest != null)
            {
                TransferResultButton.Visibility = Visibility.Visible;
                Title = "MindMazan · ماشین‌حساب · " + (string.IsNullOrWhiteSpace(App.HandoffRequest.CallerLabel) ? "فرم مبدأ" : App.HandoffRequest.CallerLabel);
                SetFormulaText(App.HandoffRequest.InitialExpression);
            }
            else SetFormulaText("");
            Loaded += (sender, args) =>
            {
                FormulaBox.Focus();
                FormulaBox.CaretIndex = FormulaBox.Text.Length;
            };
        }

        private void FormulaBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (updatingFormula || viewModel == null) return;
            viewModel.SetExpression(FormulaBox.Text);
        }

        private void Key_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button)) return;
            string token = Convert.ToString(button.Tag, CultureInfo.InvariantCulture) ?? "";
            switch (token)
            {
                case "clear": viewModel.Clear(); SetFormulaText(""); return;
                case "clear-entry": ClearEntry(); return;
                case "backspace": Backspace(); return;
                case "equals": CalculateCurrent(); return;
                case "sign": ToggleSign(); return;
                case "memory-add": MemoryAdd(false); return;
                case "memory-subtract": MemoryAdd(true); return;
                case "memory-recall": viewModel.MemoryRecall(); SetFormulaText(viewModel.Expression); return;
                case "memory-clear": viewModel.MemoryClear(); UpdateMemory(); return;
            }
            if (token.StartsWith("insert:", StringComparison.Ordinal)) InsertAtCaret(token.Substring("insert:".Length));
        }

        private void CalculatorWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (FormulaBox != null && FormulaBox.IsKeyboardFocusWithin)
            {
                if (key == Key.Enter) { CalculateCurrent(); e.Handled = true; }
                else if (key == Key.Escape) { viewModel.Clear(); SetFormulaText(""); e.Handled = true; }
                return; // Preserve natural text entry, cursor movement, selection and deletion.
            }

            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            string input = null;
            if (shift && key == Key.D9) input = "(";
            else if (shift && key == Key.D0) input = ")";
            else if (shift && key == Key.D5) input = "%";
            else
            {
                string digit = DigitFor(key);
                if (digit != null) input = digit;
                else
                {
                    switch (key)
                    {
                        case Key.Add: case Key.OemPlus: input = "+"; break;
                        case Key.Subtract: case Key.OemMinus: input = "−"; break;
                        case Key.Multiply: input = "×"; break;
                        case Key.Divide: case Key.Oem2: input = "÷"; break;
                        case Key.Decimal: case Key.OemPeriod: case Key.OemComma: input = "٫"; break;
                        case Key.Enter: CalculateCurrent(); e.Handled = true; return;
                        case Key.Back: Backspace(); e.Handled = true; return;
                        case Key.Delete: ClearEntry(); e.Handled = true; return;
                        case Key.Escape: viewModel.Clear(); SetFormulaText(""); e.Handled = true; return;
                        case Key.OemOpenBrackets: input = "("; break;
                        case Key.Oem6: input = ")"; break;
                    }
                }
            }
            if (input == null) return;
            InsertAtCaret(input);
            e.Handled = true;
        }

        private void ModeTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!ReferenceEquals(sender, ModeTabs) || viewModel == null) return;
            switch (ModeTabs.SelectedIndex)
            {
                case 0: viewModel.SetMode(CalculatorMode.Standard); break;
                case 1: viewModel.SetMode(CalculatorMode.Scientific); break;
                case 2: viewModel.SetMode(CalculatorMode.Financial); break;
            }
        }

        private void AngleComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (viewModel == null || !(AngleComboBox.SelectedItem is ComboBoxItem selected)) return;
            if (Enum.TryParse(Convert.ToString(selected.Tag, CultureInfo.InvariantCulture), true, out CalculatorAngleUnit unit))
                viewModel.SetAngleUnit(unit);
        }

        private void AlwaysOnTop_Changed(object sender, RoutedEventArgs e)
        {
            if (AlwaysOnTopToggle == null) return;
            Topmost = AlwaysOnTopToggle.IsChecked == true;
            viewModel?.SetPreference("AlwaysOnTop", Topmost ? "true" : "false");
        }

        private void RefreshHistory_Click(object sender, RoutedEventArgs e) => viewModel.LoadHistory(HistorySearchBox.Text);
        private void HistorySearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (viewModel != null && HistorySearchBox != null) viewModel.LoadHistory(HistorySearchBox.Text);
        }
        private void History_SelectionChanged(object sender, SelectionChangedEventArgs e) { }

        private void LoadHistory_Click(object sender, RoutedEventArgs e)
        {
            if (!(HistoryListBox.SelectedItem is CalculatorHistoryItem item)) return;
            SetFormulaText(item.Expression);
            FormulaBox.Focus();
            FormulaBox.CaretIndex = FormulaBox.Text.Length;
        }

        private void DeleteHistory_Click(object sender, RoutedEventArgs e)
        {
            if (!(HistoryListBox.SelectedItem is CalculatorHistoryItem item)) return;
            if (MessageBox.Show(this, "رکورد انتخاب‌شده از تاریخچهٔ همین کاربر حذف شود؟", "تأیید حذف", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            viewModel.DeleteHistory(item.Id);
        }

        private void CopyHistoryExpression_Click(object sender, RoutedEventArgs e)
        {
            if (HistoryListBox.SelectedItem is CalculatorHistoryItem item) CopyToClipboard(item.Expression);
        }

        private void CopyHistoryResult_Click(object sender, RoutedEventArgs e)
        {
            if (HistoryListBox.SelectedItem is CalculatorHistoryItem item && item.Succeeded) CopyToClipboard(item.ResultText);
        }

        private void FormulaSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (viewModel != null && FormulaSearchBox != null) viewModel.LoadFormulas(FormulaSearchBox.Text);
        }
        private void Formula_SelectionChanged(object sender, SelectionChangedEventArgs e) { }

        private void LoadFormula_Click(object sender, RoutedEventArgs e)
        {
            if (!(FormulaListBox.SelectedItem is SavedFormula formula)) return;
            SetFormulaText(formula.Expression);
            ModeTabs.SelectedIndex = ModeIndexFor(formula.Expression);
            FormulaBox.Focus(); FormulaBox.CaretIndex = FormulaBox.Text.Length;
        }

        private void RunFormula_Click(object sender, RoutedEventArgs e)
        {
            if (!(FormulaListBox.SelectedItem is SavedFormula formula)) return;
            var values = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            foreach (string parameter in formula.Parameters)
            {
                SessionVariable existing = viewModel.Variables.FirstOrDefault(item => string.Equals(item.Name, parameter, StringComparison.OrdinalIgnoreCase));
                string entered = CalculatorDialogs.Prompt(this, "پارامتر فرمول", "مقدار «" + parameter + "» را وارد کنید:",
                    existing == null ? "" : CalculatorExpressionEngine.Format(existing.Value));
                if (entered == null) return;
                if (!CalculatorExpressionEngine.TryParseLocalizedDecimal(entered, out decimal value))
                {
                    MessageBox.Show(this, "مقدار پارامتر «" + parameter + "» معتبر نیست.", "پارامتر نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                values[parameter] = value;
            }
            ModeTabs.SelectedIndex = ModeIndexFor(formula.Expression);
            SetFormulaText(formula.Expression);
            viewModel.Calculate(values, formula.Expression);
        }

        private void CopyFormula_Click(object sender, RoutedEventArgs e)
        {
            if (FormulaListBox.SelectedItem is SavedFormula formula) CopyToClipboard(formula.Expression);
        }

        private void FavoriteFormula_Click(object sender, RoutedEventArgs e)
        {
            if (FormulaListBox.SelectedItem is SavedFormula formula) viewModel.ToggleFavorite(formula.Id);
        }

        private void DeleteFormula_Click(object sender, RoutedEventArgs e)
        {
            if (!(FormulaListBox.SelectedItem is SavedFormula formula)) return;
            if (MessageBox.Show(this, "فرمول «" + formula.Name + "» حذف شود؟", "تأیید حذف", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes) viewModel.DeleteFormula(formula.Id);
        }

        private void SaveFormula_Click(object sender, RoutedEventArgs e)
        {
            string expression = FormulaBox.Text.Trim();
            if (expression.Length == 0) return;
            try
            {
                string name = CalculatorDialogs.Prompt(this, "ذخیرهٔ فرمول", "نام فرمول:");
                if (name == null) return;
                string category = CalculatorDialogs.Prompt(this, "دسته‌بندی فرمول", "دسته‌بندی (اختیاری):", "عمومی");
                if (category == null) return;
                viewModel.SaveFormula(name, category, expression);
                viewModel.SetStatus("فرمول ذخیره شد؛ پارامترهای متغیر از عبارت شناسایی شدند.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "فرمول ذخیره نشد: " + ex.Message, "ذخیرهٔ فرمول", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void EditFormula_Click(object sender, RoutedEventArgs e)
        {
            if (!(FormulaListBox.SelectedItem is SavedFormula formula)) return;
            string name = CalculatorDialogs.Prompt(this, "ویرایش فرمول", "نام فرمول:", formula.Name);
            if (name == null) return;
            string category = CalculatorDialogs.Prompt(this, "ویرایش دسته‌بندی", "دسته‌بندی:", formula.Category);
            if (category == null) return;
            string expression = CalculatorDialogs.Prompt(this, "ویرایش عبارت", "عبارت امن فرمول:", formula.Expression);
            if (expression == null) return;
            try
            {
                viewModel.SaveFormula(name, category, expression, formula.Id);
                viewModel.SetStatus("فرمول و پارامترهای آن به‌روزرسانی شد.");
            }
            catch (Exception ex) { MessageBox.Show(this, "ویرایش فرمول ناموفق بود: " + ex.Message, "ویرایش فرمول", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void UnitConversion_Click(object sender, RoutedEventArgs e)
        {
            CalculatorDialogs.ShowUnitConversion(this, (expression, description, result) =>
                viewModel.RecordExternalResult(expression, description, result));
        }

        private void Variables_Click(object sender, RoutedEventArgs e) => CalculatorDialogs.ShowVariableManager(this, viewModel);

        private void Backup_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string path = App.DataStore.CreateBackup();
                MessageBox.Show(this, "نسخهٔ پشتیبان SQLite ساخته شد:\n" + path, "پشتیبان ماشین‌حساب", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) { MessageBox.Show(this, "ساخت پشتیبان ناموفق بود: " + ex.Message, "پشتیبان", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private void Restore_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "انتخاب پشتیبان ماشین‌حساب",
                Filter = "SQLite calculator backup (*.db)|*.db|همهٔ فایل‌ها (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false,
                InitialDirectory = App.DataStore.BackupDirectory
            };
            if (dialog.ShowDialog(this) != true) return;
            if (MessageBox.Show(this, "بازیابی، داده‌های فعلی ماشین‌حساب را با نسخهٔ انتخاب‌شده جایگزین می‌کند. پیش از آن یک کپی ایمنی ساخته می‌شود. ادامه می‌دهید؟",
                "تأیید بازیابی", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try
            {
                App.DataStore.RestoreBackup(dialog.FileName, true);
                viewModel.LoadHistory(); viewModel.LoadFormulas(); viewModel.LoadVariables();
                MessageBox.Show(this, "بازیابی با موفقیت انجام شد.", "بازیابی ماشین‌حساب", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) { MessageBox.Show(this, "بازیابی ناموفق بود؛ پایگاه دادهٔ فعلی حفظ شد و کپی ایمنی نیز ساخته شده است.\n" + ex.Message, "بازیابی ماشین‌حساب", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private void TransferResult_Click(object sender, RoutedEventArgs e)
        {
            if (App.HandoffRequest == null || string.IsNullOrWhiteSpace(App.HandoffRequestPath)) return;
            if (!viewModel.Calculate())
            {
                MessageBox.Show(this, "فرمول معتبر نیست؛ نتیجه‌ای به فرم مبدأ منتقل نشد.\n" + viewModel.Status,
                    "نتیجه آماده نیست", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!decimal.TryParse(viewModel.Answer, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value))
            {
                MessageBox.Show(this, "نتیجه در قالب عددی معتبر نیست؛ انتقال انجام نشد.", "نتیجه نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            string target = string.IsNullOrWhiteSpace(App.HandoffRequest.CallerLabel) ? "فرم مبدأ" : App.HandoffRequest.CallerLabel;
            if (MessageBox.Show(this, "فقط مقدار «" + CalculatorExpressionEngine.Format(value) + "» به " + target + " برگردد؟\n\nاین تأیید به‌تنهایی فاکتور، سند مالی یا تغییر موجودی ایجاد نمی‌کند.",
                "تأیید صریح انتقال", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try
            {
                CalculatorHandoffCodec.WriteResult(CalculatorHandoffCodec.ResultPathFor(App.HandoffRequestPath),
                    new CalculatorHandoffResponse
                    {
                        Id = App.HandoffRequest.Id,
                        Token = App.HandoffRequest.Token,
                        Expression = FormulaBox.Text,
                        Value = value
                    });
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "نتیجه منتقل نشد و فرم مبدأ تغییر نمی‌کند.\n" + ex.Message,
                    "خطای انتقال", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CalculateCurrent()
        {
            viewModel.SetExpression(FormulaBox.Text);
            viewModel.Calculate();
            UpdateMemory();
        }

        private void CopyCurrentResult_Click(object sender, RoutedEventArgs e)
        {
            if (!viewModel.HasValidResult || viewModel.Answer == "—")
            {
                MessageBox.Show(this, "نتیجهٔ معتبر برای کپی وجود ندارد.", "کپی نتیجه", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            CopyToClipboard(viewModel.Answer);
        }

        private void CopyToClipboard(string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            try { Clipboard.SetText(value); }
            catch (Exception ex) { MessageBox.Show(this, "کپی انجام نشد: " + ex.Message, "کلیپ‌بورد", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void InsertAtCaret(string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            FormulaBox.Focus();
            int start = Math.Max(0, Math.Min(FormulaBox.SelectionStart, FormulaBox.Text.Length));
            int selectionLength = Math.Max(0, Math.Min(FormulaBox.SelectionLength, FormulaBox.Text.Length - start));
            string updated = FormulaBox.Text.Remove(start, selectionLength).Insert(start, value);
            int caret = start + value.Length;
            int emptyCall = value.IndexOf("()", StringComparison.Ordinal);
            if (emptyCall >= 0) caret = start + emptyCall + 1;
            updatingFormula = true;
            FormulaBox.Text = updated;
            FormulaBox.CaretIndex = caret;
            updatingFormula = false;
            viewModel.SetExpression(updated);
        }

        private void SetFormulaText(string value)
        {
            updatingFormula = true;
            FormulaBox.Text = value ?? "";
            FormulaBox.CaretIndex = FormulaBox.Text.Length;
            updatingFormula = false;
            viewModel.SetExpression(FormulaBox.Text);
        }

        private void Backspace()
        {
            FormulaBox.Focus();
            int start = FormulaBox.SelectionStart;
            int length = FormulaBox.SelectionLength;
            if (length == 0 && start > 0) { start--; length = 1; }
            if (length == 0) return;
            ReplaceSelection(start, length, "");
        }

        private void ClearEntry()
        {
            FormulaBox.Focus();
            int start = FormulaBox.SelectionStart;
            int length = FormulaBox.SelectionLength;
            if (length == 0)
            {
                int end = Math.Max(0, Math.Min(start, FormulaBox.Text.Length));
                int cursor = end;
                while (cursor > 0 && (char.IsDigit(FormulaBox.Text[cursor - 1]) || ".,٫٬".IndexOf(FormulaBox.Text[cursor - 1]) >= 0)) cursor--;
                if (cursor == end && cursor > 0) cursor--;
                start = cursor; length = end - cursor;
            }
            if (length > 0) ReplaceSelection(start, length, "");
        }

        private void ReplaceSelection(int start, int length, string replacement)
        {
            string updated = FormulaBox.Text.Remove(start, length).Insert(start, replacement);
            updatingFormula = true;
            FormulaBox.Text = updated;
            FormulaBox.CaretIndex = start + replacement.Length;
            updatingFormula = false;
            viewModel.SetExpression(updated);
        }

        private void ToggleSign()
        {
            string formula = FormulaBox.Text;
            if (string.IsNullOrWhiteSpace(formula)) formula = "−";
            else if (formula.StartsWith("−(", StringComparison.Ordinal) && formula.EndsWith(")", StringComparison.Ordinal))
                formula = formula.Substring(2, formula.Length - 3);
            else formula = "−(" + formula + ")";
            SetFormulaText(formula);
        }

        private void MemoryAdd(bool subtract)
        {
            if (viewModel.Answer == "—")
            {
                MessageBox.Show(this, "ابتدا یک عبارت معتبر محاسبه کنید.", "حافظه", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try { viewModel.MemoryAdd(subtract); UpdateMemory(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "حافظه", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void UpdateMemory()
        {
            MemoryIndicator.Visibility = viewModel.HasMemory ? Visibility.Visible : Visibility.Collapsed;
            MemoryValueText.Text = viewModel.HasMemory ? PersianDigits(CalculatorExpressionEngine.Format(viewModel.MemoryValue)) : "";
        }

        private static int ModeIndexFor(string expression)
        {
            string value = expression ?? "";
            if (value.IndexOf("profit(", StringComparison.OrdinalIgnoreCase) >= 0 || value.IndexOf("profitpct(", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("margin(", StringComparison.OrdinalIgnoreCase) >= 0 || value.IndexOf("discount(", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("increase(", StringComparison.OrdinalIgnoreCase) >= 0 || value.IndexOf("weighted(", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("split(", StringComparison.OrdinalIgnoreCase) >= 0)
                return 2;
            if (value.IndexOfAny(new[] { 'π', 'τ', '^' }) >= 0 || value.IndexOf("sin(", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("cos(", StringComparison.OrdinalIgnoreCase) >= 0 || value.IndexOf("tan(", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("asin(", StringComparison.OrdinalIgnoreCase) >= 0 || value.IndexOf("acos(", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("atan(", StringComparison.OrdinalIgnoreCase) >= 0 || value.IndexOf("ln(", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("log(", StringComparison.OrdinalIgnoreCase) >= 0 || value.IndexOf("exp(", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("fact(", StringComparison.OrdinalIgnoreCase) >= 0 || value.IndexOf("root(", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("pow(", StringComparison.OrdinalIgnoreCase) >= 0)
                return 1;
            return 0;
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

        private static string PersianDigits(string value)
        {
            var result = new System.Text.StringBuilder(value == null ? 0 : value.Length);
            foreach (char character in value ?? "")
                result.Append(character >= '0' && character <= '9' ? (char)('۰' + character - '0') : character);
            return result.ToString();
        }
    }
}

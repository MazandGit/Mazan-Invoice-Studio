using System;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    /// <summary>
    /// A four-part Iranian passenger-plate editor. Its bound value uses the canonical form
    /// shared with weighbridge records (for example, "12 ب 345 67").
    /// </summary>
    public sealed class IranianPlateControl : UserControl
    {
        private static readonly string[] PlateLetters =
        {
            "ا", "ب", "پ", "ت", "ث", "ج", "چ", "ح", "خ", "د", "ذ", "ر", "ز", "ژ", "س", "ش",
            "ص", "ض", "ط", "ظ", "ع", "غ", "ف", "ق", "ک", "گ", "ل", "م", "ن", "و", "ه", "ی"
        };

        public static readonly DependencyProperty PlateProperty = DependencyProperty.Register(
            nameof(Plate), typeof(string), typeof(IranianPlateControl),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, PlateChangedCallback));

        public static readonly DependencyProperty IsReadOnlyProperty = DependencyProperty.Register(
            nameof(IsReadOnly), typeof(bool), typeof(IranianPlateControl),
            new PropertyMetadata(false, IsReadOnlyChangedCallback));

        private readonly TextBox[] sections = new TextBox[4];
        private ComboBox letterPicker;
        private bool updating;

        public event EventHandler PlateChanged;

        public string Plate
        {
            get => (string)GetValue(PlateProperty) ?? "";
            set => SetValue(PlateProperty, value ?? "");
        }

        public bool IsReadOnly
        {
            get => (bool)GetValue(IsReadOnlyProperty);
            set => SetValue(IsReadOnlyProperty, value);
        }

        internal TextBox FirstDigitsBox => sections[0];
        internal ComboBox LetterPicker => letterPicker;
        internal TextBox MiddleDigitsBox => sections[2];
        internal TextBox LastDigitsBox => sections[3];

        public IranianPlateControl()
        {
            BuildVisualTree();
            UpdateFromPlate(Plate);
            UpdateReadOnlyState();
        }

        private void BuildVisualTree()
        {
            var shell = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(246, 250, 247)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(46, 113, 78)),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(4),
                SnapsToDevicePixels = true,
                ToolTip = "پلاک سواری ایران · از چپ: دو رقم، حرف پلاک، سه رقم و بخش ایران با دو رقم"
            };
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                FlowDirection = FlowDirection.LeftToRight,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(CreateSection(0, 2, 52));
            row.Children.Add(CreateLetterPicker());
            row.Children.Add(CreateSection(2, 3, 68));
            row.Children.Add(CreateIranSection());
            shell.Child = row;
            Content = shell;
            MinHeight = 66;
            MinWidth = 279;
            HorizontalAlignment = HorizontalAlignment.Left;
            FlowDirection = FlowDirection.LeftToRight;
        }

        private Border CreateSection(int index, int maxLength, double width)
        {
            var editor = new TextBox
            {
                Width = width,
                MaxLength = maxLength,
                MinHeight = 36,
                Padding = new Thickness(1),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Foreground = new SolidColorBrush(Color.FromRgb(27, 55, 42)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                FlowDirection = FlowDirection.LeftToRight,
                MaxLines = 1,
                Tag = index,
                ToolTip = index == 0 ? "دو رقم نخست پلاک" : index == 2 ? "سه رقم میانی پلاک" : "دو رقم زیر کلمهٔ ایران"
            };
            AutomationProperties.SetName(editor, index == 0 ? "دو رقم نخست پلاک" : index == 2 ? "سه رقم میانی پلاک" : "دو رقم پایانی پلاک");
            editor.TextChanged += SectionTextChanged;
            editor.PreviewTextInput += SectionPreviewTextInput;
            editor.PreviewKeyDown += SectionPreviewKeyDown;
            sections[index] = editor;
            NumericSpinner.Configure(editor, 1m, 0m, maxLength == 3 ? 999m : 99m, maxLength);

            return new Border
            {
                Width = width + 2,
                Height = 40,
                Margin = new Thickness(2, 1, 2, 1),
                Padding = new Thickness(0),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(78, 140, 103)),
                BorderThickness = new Thickness(0.8),
                CornerRadius = new CornerRadius(2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = editor
            };
        }

        private ComboBox CreateLetterPicker()
        {
            letterPicker = new ComboBox
            {
                Width = 62,
                Height = 44,
                Margin = new Thickness(2, 1, 2, 1),
                Padding = new Thickness(1),
                ItemsSource = PlateLetters,
                SelectedIndex = -1,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                FlowDirection = FlowDirection.RightToLeft,
                ToolTip = "حرف فارسی پلاک را از فهرست انتخاب کنید"
            };
            AutomationProperties.SetName(letterPicker, "حرف فارسی پلاک");
            letterPicker.SelectionChanged += LetterSelectionChanged;
            letterPicker.PreviewKeyDown += LetterPickerPreviewKeyDown;
            return letterPicker;
        }

        private Border CreateIranSection()
        {
            var finalDigits = CreateSection(3, 2, 52);
            var content = new StackPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(new TextBlock
            {
                Text = "ایران",
                Foreground = Brushes.White,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 1)
            });
            content.Children.Add(finalDigits);
            return new Border
            {
                Width = 66,
                Height = 60,
                Margin = new Thickness(2, 1, 2, 1),
                Padding = new Thickness(2),
                Background = new SolidColorBrush(Color.FromRgb(32, 83, 131)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(24, 66, 109)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                VerticalAlignment = VerticalAlignment.Center,
                Child = content
            };
        }

        private static void PlateChangedCallback(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var control = sender as IranianPlateControl;
            if (control == null || control.updating) return;
            control.UpdateFromPlate(Convert.ToString(args.NewValue) ?? "");
        }

        private static void IsReadOnlyChangedCallback(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            (sender as IranianPlateControl)?.UpdateReadOnlyState();
        }

        private void UpdateReadOnlyState()
        {
            foreach (TextBox section in sections.Where(item => item != null))
            {
                section.IsReadOnly = IsReadOnly;
                section.IsTabStop = !IsReadOnly;
                section.Cursor = IsReadOnly ? Cursors.Arrow : Cursors.IBeam;
            }
            if (letterPicker != null)
            {
                letterPicker.IsEnabled = !IsReadOnly;
                letterPicker.IsTabStop = !IsReadOnly;
            }
            IsHitTestVisible = true;
        }

        private void UpdateFromPlate(string value)
        {
            updating = true;
            try
            {
                string first = "", letter = "", middle = "", last = "";
                string normalized = "";
                try { normalized = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(value); }
                catch (FormatException) { }

                if (!string.IsNullOrWhiteSpace(normalized))
                {
                    string[] parts = normalized.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    first = parts[0]; letter = parts[1]; middle = parts[2]; last = parts[3];
                }
                else
                {
                    string[] spaced = (value ?? "").Trim().Split(new[] { ' ', '\t', '-', '·' }, StringSplitOptions.RemoveEmptyEntries);
                    if (spaced.Length == 4)
                    {
                        first = KeepDigits(spaced[0], 2);
                        letter = KeepLetter(spaced[1]);
                        middle = KeepDigits(spaced[2], 3);
                        last = KeepDigits(spaced[3], 2);
                    }
                    else
                    {
                        string text = value ?? "";
                        letter = KeepLetter(text);
                        string digits = KeepDigits(text, 7);
                        first = digits.Substring(0, Math.Min(2, digits.Length));
                        middle = digits.Length > 2 ? digits.Substring(2, Math.Min(3, digits.Length - 2)) : "";
                        last = digits.Length > 5 ? digits.Substring(5, Math.Min(2, digits.Length - 5)) : "";
                    }
                }

                sections[0].Text = PersianText.Digits(first);
                letterPicker.SelectedItem = PlateLetters.Contains(letter, StringComparer.Ordinal) ? letter : null;
                sections[2].Text = PersianText.Digits(middle);
                sections[3].Text = PersianText.Digits(last);
            }
            finally { updating = false; }
        }

        private void SectionTextChanged(object sender, TextChangedEventArgs args)
        {
            if (updating || !(sender is TextBox editor) || !(editor.Tag is int index)) return;
            string clean = PersianText.Digits(KeepDigits(editor.Text, index == 0 || index == 3 ? 2 : 3));
            if (!string.Equals(clean, editor.Text, StringComparison.Ordinal))
            {
                int caret = Math.Min(editor.CaretIndex, clean.Length);
                editor.Text = clean;
                editor.CaretIndex = caret;
            }
            SetPlateFromParts();
        }

        private void LetterSelectionChanged(object sender, SelectionChangedEventArgs args)
        {
            if (!updating) SetPlateFromParts();
        }

        private void SectionPreviewTextInput(object sender, TextCompositionEventArgs args)
        {
            args.Handled = !args.Text.All(char.IsDigit);
        }

        private void SectionPreviewKeyDown(object sender, KeyEventArgs args)
        {
            if (args.Key != Key.Enter || !(sender is TextBox editor) || !(editor.Tag is int index)) return;
            if (index == 0) letterPicker.Focus();
            else if (index == 2) sections[3].Focus();
            args.Handled = true;
        }

        private void LetterPickerPreviewKeyDown(object sender, KeyEventArgs args)
        {
            if (args.Key == Key.Enter && !letterPicker.IsDropDownOpen)
            {
                sections[2].Focus();
                args.Handled = true;
            }
        }

        private void SetPlateFromParts()
        {
            updating = true;
            try { SetCurrentValue(PlateProperty, ComposePlate()); }
            finally { updating = false; }
            PlateChanged?.Invoke(this, EventArgs.Empty);
        }

        private string ComposePlate()
        {
            string[] parts =
            {
                ToAsciiDigits(sections[0].Text),
                KeepLetter(Convert.ToString(letterPicker.SelectedItem)),
                ToAsciiDigits(sections[2].Text),
                ToAsciiDigits(sections[3].Text)
            };
            return string.Join(" ", parts.Where(part => !string.IsNullOrWhiteSpace(part)));
        }

        private static string KeepDigits(string value, int limit)
        {
            string ascii = ToAsciiDigits(value ?? "");
            return new string(ascii.Where(ch => ch >= '0' && ch <= '9').Take(limit).ToArray());
        }

        private static string ToAsciiDigits(string value)
        {
            var result = new StringBuilder();
            foreach (char raw in value ?? "")
            {
                char ch = raw;
                if (ch >= '۰' && ch <= '۹') ch = (char)('0' + ch - '۰');
                else if (ch >= '٠' && ch <= '٩') ch = (char)('0' + ch - '٠');
                result.Append(ch);
            }
            return result.ToString();
        }

        private static string KeepLetter(string value)
        {
            char letter = (value ?? "").Select(ch => ch == 'ي' ? 'ی' : ch == 'ك' ? 'ک' : ch)
                .FirstOrDefault(char.IsLetter);
            if (letter == '\0') return "";
            return letter >= '\u0621' && letter <= '\u06cc' ? letter.ToString() : "";
        }
    }
}

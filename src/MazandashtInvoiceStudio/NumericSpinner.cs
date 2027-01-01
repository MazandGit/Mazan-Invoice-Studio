using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio
{
    /// <summary>
    /// Adds accessible up/down steppers to quantitative text inputs. Numeric bindings are
    /// discovered automatically; unbound fields can opt in with the attached IsEnabled property.
    /// </summary>
    public static class NumericSpinner
    {
        private sealed class SpinnerState
        {
            internal bool HandlersAttached;
            internal bool WatchingReadOnly;
            internal RepeatButton UpButton;
            internal RepeatButton DownButton;
            internal RoutedEventHandler UpClick;
            internal RoutedEventHandler DownClick;
        }

        private static bool installed;
        private static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached(
            "State", typeof(SpinnerState), typeof(NumericSpinner), new PropertyMetadata(null));
        private static readonly DependencyPropertyDescriptor ReadOnlyDescriptor =
            DependencyPropertyDescriptor.FromProperty(TextBoxBase.IsReadOnlyProperty, typeof(TextBox));

        public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
            "IsEnabled", typeof(bool), typeof(NumericSpinner), new FrameworkPropertyMetadata(false, IsEnabledChanged));
        public static readonly DependencyProperty StepProperty = DependencyProperty.RegisterAttached(
            "Step", typeof(decimal), typeof(NumericSpinner), new FrameworkPropertyMetadata(1m));
        public static readonly DependencyProperty MinimumProperty = DependencyProperty.RegisterAttached(
            "Minimum", typeof(decimal), typeof(NumericSpinner), new FrameworkPropertyMetadata(decimal.MinValue));
        public static readonly DependencyProperty MaximumProperty = DependencyProperty.RegisterAttached(
            "Maximum", typeof(decimal), typeof(NumericSpinner), new FrameworkPropertyMetadata(decimal.MaxValue));
        public static readonly DependencyProperty MinimumIntegerDigitsProperty = DependencyProperty.RegisterAttached(
            "MinimumIntegerDigits", typeof(int), typeof(NumericSpinner), new FrameworkPropertyMetadata(0));
        private static readonly DependencyProperty IsVectorProperty = DependencyProperty.RegisterAttached(
            "IsVector", typeof(bool), typeof(NumericSpinner), new FrameworkPropertyMetadata(false));

        public static void Install()
        {
            if (installed) return;
            installed = true;
            EventManager.RegisterClassHandler(typeof(TextBox), FrameworkElement.LoadedEvent,
                new RoutedEventHandler(AnyTextBoxLoaded), true);
        }

        public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);
        public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);
        public static decimal GetStep(DependencyObject element) => (decimal)element.GetValue(StepProperty);
        public static void SetStep(DependencyObject element, decimal value) => element.SetValue(StepProperty, value > 0m ? value : 1m);
        public static decimal GetMinimum(DependencyObject element) => (decimal)element.GetValue(MinimumProperty);
        public static void SetMinimum(DependencyObject element, decimal value) => element.SetValue(MinimumProperty, value);
        public static decimal GetMaximum(DependencyObject element) => (decimal)element.GetValue(MaximumProperty);
        public static void SetMaximum(DependencyObject element, decimal value) => element.SetValue(MaximumProperty, value);
        public static int GetMinimumIntegerDigits(DependencyObject element) => (int)element.GetValue(MinimumIntegerDigitsProperty);
        public static void SetMinimumIntegerDigits(DependencyObject element, int value) =>
            element.SetValue(MinimumIntegerDigitsProperty, Math.Max(0, Math.Min(28, value)));

        public static void Configure(TextBox box, decimal step = 1m, decimal minimum = decimal.MinValue,
            decimal maximum = decimal.MaxValue, int minimumIntegerDigits = 0)
        {
            if (box == null) throw new ArgumentNullException(nameof(box));
            SetIsVector(box, false);
            SetStep(box, step);
            SetMinimum(box, minimum);
            SetMaximum(box, maximum);
            SetMinimumIntegerDigits(box, minimumIntegerDigits);
            SetIsEnabled(box, true);
        }

        /// <summary>
        /// Configures a comma-separated numeric list. Arrow keys and buttons adjust only the
        /// number under the caret, which keeps compound numeric settings independently editable.
        /// </summary>
        public static void ConfigureVector(TextBox box, decimal step = 1m,
            decimal minimum = decimal.MinValue, decimal maximum = decimal.MaxValue)
        {
            if (box == null) throw new ArgumentNullException(nameof(box));
            Configure(box, step, minimum, maximum);
            SetIsVector(box, true);
        }

        private static bool GetIsVector(DependencyObject element) => (bool)element.GetValue(IsVectorProperty);
        private static void SetIsVector(DependencyObject element, bool value) => element.SetValue(IsVectorProperty, value);

        private static void IsEnabledChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var box = sender as TextBox;
            if (box == null) return;
            SpinnerState state = GetState(box);
            if ((bool)args.NewValue)
            {
                if (!state.HandlersAttached)
                {
                    box.Loaded += TextBoxLoaded;
                    box.Unloaded += TextBoxUnloaded;
                    box.PreviewKeyDown += TextBoxPreviewKeyDown;
                    box.IsEnabledChanged += TextBoxIsEnabledChanged;
                    state.HandlersAttached = true;
                }
                if (box.IsLoaded) AttachTemplateButtons(box);
            }
            else
            {
                if (state.HandlersAttached)
                {
                    box.Loaded -= TextBoxLoaded;
                    box.Unloaded -= TextBoxUnloaded;
                    box.PreviewKeyDown -= TextBoxPreviewKeyDown;
                    box.IsEnabledChanged -= TextBoxIsEnabledChanged;
                    if (state.WatchingReadOnly && ReadOnlyDescriptor != null)
                    {
                        ReadOnlyDescriptor.RemoveValueChanged(box, TextBoxReadOnlyChanged);
                        state.WatchingReadOnly = false;
                    }
                    state.HandlersAttached = false;
                }
                DetachTemplateButtons(state);
            }
        }

        private static void AnyTextBoxLoaded(object sender, RoutedEventArgs args)
        {
            var box = sender as TextBox;
            if (box == null) return;
            if (!GetIsEnabled(box) && !box.IsReadOnly && !string.Equals(box.Name, "PART_EditableTextBox", StringComparison.Ordinal))
            {
                string role = DescribeRole(box, out Type boundType);
                bool numericBinding = IsNumericType(boundType);
                if (!IsClockTimeInput(box, role) && !IsIdentifierRole(role) && (numericBinding || LooksLikeNumericRole(role)))
                {
                    SetStep(box, InferStep(role, boundType));
                    if (IsPercentRole(role))
                    {
                        SetMinimum(box, 0m);
                        SetMaximum(box, 100m);
                    }
                    else if (ContainsAny(role, "sortorder", "ترتیب"))
                    {
                        SetMinimum(box, 0m);
                    }
                    SetIsEnabled(box, true);
                }
            }
            if (GetIsEnabled(box)) AttachTemplateButtons(box);
        }

        private static void TextBoxLoaded(object sender, RoutedEventArgs args)
        {
            var box = sender as TextBox;
            if (box != null) AttachTemplateButtons(box);
        }

        private static void TextBoxUnloaded(object sender, RoutedEventArgs args)
        {
            var box = sender as TextBox;
            if (box == null) return;
            SpinnerState state = GetState(box);
            DetachTemplateButtons(state);
            if (state.WatchingReadOnly && ReadOnlyDescriptor != null)
            {
                ReadOnlyDescriptor.RemoveValueChanged(box, TextBoxReadOnlyChanged);
                state.WatchingReadOnly = false;
            }
        }

        private static void AttachTemplateButtons(TextBox box)
        {
            if (!GetIsEnabled(box)) return;
            box.ApplyTemplate();
            RepeatButton up = box.Template?.FindName("PART_NumericSpinnerUp", box) as RepeatButton;
            RepeatButton down = box.Template?.FindName("PART_NumericSpinnerDown", box) as RepeatButton;
            SpinnerState state = GetState(box);
            if (ReferenceEquals(up, state.UpButton) && ReferenceEquals(down, state.DownButton))
            {
                UpdateButtonState(box, state);
                WatchReadOnly(box, state);
                return;
            }

            DetachTemplateButtons(state);
            state.UpButton = up;
            state.DownButton = down;
            if (up != null)
            {
                state.UpClick = (sender, args) => StepBy(box, 1);
                up.Click += state.UpClick;
            }
            if (down != null)
            {
                state.DownClick = (sender, args) => StepBy(box, -1);
                down.Click += state.DownClick;
            }
            UpdateButtonState(box, state);
            WatchReadOnly(box, state);
        }

        private static void DetachTemplateButtons(SpinnerState state)
        {
            if (state == null) return;
            if (state.UpButton != null && state.UpClick != null) state.UpButton.Click -= state.UpClick;
            if (state.DownButton != null && state.DownClick != null) state.DownButton.Click -= state.DownClick;
            state.UpButton = null;
            state.DownButton = null;
            state.UpClick = null;
            state.DownClick = null;
        }

        private static void WatchReadOnly(TextBox box, SpinnerState state)
        {
            if (state.WatchingReadOnly || ReadOnlyDescriptor == null) return;
            ReadOnlyDescriptor.AddValueChanged(box, TextBoxReadOnlyChanged);
            state.WatchingReadOnly = true;
        }

        private static void TextBoxReadOnlyChanged(object sender, EventArgs args)
        {
            if (sender is TextBox box) UpdateButtonState(box, GetState(box));
        }

        private static void TextBoxIsEnabledChanged(object sender, DependencyPropertyChangedEventArgs args)
        {
            if (sender is TextBox box) UpdateButtonState(box, GetState(box));
        }

        private static void UpdateButtonState(TextBox box, SpinnerState state)
        {
            bool canAdjust = GetIsEnabled(box) && box.IsEnabled && !box.IsReadOnly;
            if (state.UpButton != null) state.UpButton.IsEnabled = canAdjust;
            if (state.DownButton != null) state.DownButton.IsEnabled = canAdjust;
        }

        private static void TextBoxPreviewKeyDown(object sender, KeyEventArgs args)
        {
            if (!(sender is TextBox box)) return;
            if (args.Key == Key.Up)
            {
                StepBy(box, 1);
                args.Handled = true;
            }
            else if (args.Key == Key.Down)
            {
                StepBy(box, -1);
                args.Handled = true;
            }
        }

        internal static void StepBy(TextBox box, int direction)
        {
            if (box == null || direction == 0 || !GetIsEnabled(box) || !box.IsEnabled || box.IsReadOnly) return;
            if (GetIsVector(box))
            {
                StepVectorBy(box, direction);
                return;
            }

            decimal current;
            if (!LocalizedNumberParser.TryParseDecimal(box.Text, out current)) current = 0m;
            decimal step = Math.Abs(GetStep(box));
            if (step == 0m) step = 1m;
            decimal next;
            try { next = checked(current + (direction > 0 ? step : -step)); }
            catch (OverflowException) { next = direction > 0 ? GetMaximum(box) : GetMinimum(box); }
            int places = RoundAndClamp(ref next, GetMinimum(box), GetMaximum(box),
                Math.Max(ScaleOf(step), ScaleOf(box.Text)));
            string integerFormat = new string('0', Math.Max(1, GetMinimumIntegerDigits(box)));
            string format = places <= 0 ? integerFormat : integerFormat + "." + new string('#', Math.Min(places, 28));
            string formatted = next.ToString(format, CultureInfo.InvariantCulture);
            if (ShouldUsePersianDigits(box.Text)) formatted = PersianText.Digits(formatted);
            box.Text = formatted;
            box.CaretIndex = box.Text.Length;
        }

        private static void StepVectorBy(TextBox box, int direction)
        {
            string text = box.Text ?? "";
            if (!TryGetVectorSegment(text, box.CaretIndex, out int segmentStart, out int segmentEnd)) return;

            int valueStart = segmentStart;
            while (valueStart < segmentEnd && char.IsWhiteSpace(text[valueStart])) valueStart++;
            int valueEnd = segmentEnd;
            while (valueEnd > valueStart && char.IsWhiteSpace(text[valueEnd - 1])) valueEnd--;
            if (valueStart >= valueEnd) return;

            string original = text.Substring(valueStart, valueEnd - valueStart);
            if (!LocalizedNumberParser.TryParseDecimal(original, out decimal current)) return;
            decimal step = Math.Abs(GetStep(box));
            if (step == 0m) step = 1m;
            decimal next;
            try { next = checked(current + (direction > 0 ? step : -step)); }
            catch (OverflowException) { next = direction > 0 ? GetMaximum(box) : GetMinimum(box); }
            int places = RoundAndClamp(ref next, GetMinimum(box), GetMaximum(box),
                Math.Max(ScaleOf(step), ScaleOf(original)));
            string integerFormat = new string('0', Math.Max(1, GetMinimumIntegerDigits(box)));
            string format = places <= 0 ? integerFormat : integerFormat + "." + new string('#', Math.Min(places, 28));
            string formatted = next.ToString(format, CultureInfo.InvariantCulture);
            if (ShouldUsePersianDigits(original)) formatted = PersianText.Digits(formatted);

            box.Text = text.Substring(0, valueStart) + formatted + text.Substring(valueEnd);
            box.CaretIndex = valueStart + formatted.Length;
        }

        private static int RoundAndClamp(ref decimal value, decimal minimum, decimal maximum, int places)
        {
            int formattedPlaces = Math.Max(0, Math.Min(28, places));
            value = decimal.Round(value, formattedPlaces, MidpointRounding.AwayFromZero);
            if (minimum <= maximum)
            {
                if (value < minimum)
                {
                    value = minimum;
                    formattedPlaces = Math.Max(formattedPlaces, ScaleOf(minimum));
                }
                else if (value > maximum)
                {
                    value = maximum;
                    formattedPlaces = Math.Max(formattedPlaces, ScaleOf(maximum));
                }
            }
            return Math.Max(formattedPlaces, ScaleOf(value));
        }

        private static bool TryGetVectorSegment(string text, int caretIndex, out int segmentStart, out int segmentEnd)
        {
            segmentStart = 0;
            segmentEnd = 0;
            if (text == null) return false;
            int caret = Math.Max(0, Math.Min(caretIndex, text.Length));
            int nextStart = 0;
            for (int index = 0; index <= text.Length; index++)
            {
                if (index < text.Length && text[index] != ',') continue;
                if (caret <= index || index == text.Length)
                {
                    segmentStart = nextStart;
                    segmentEnd = index;
                    return segmentEnd > segmentStart;
                }
                nextStart = index + 1;
            }
            return false;
        }

        internal static void RunSmoke()
        {
            var decimalBox = new TextBox { Text = "۰٫۲۵" };
            Configure(decimalBox, 0.1m);
            StepBy(decimalBox, 1);
            if (!LocalizedNumberParser.TryParseDecimal(decimalBox.Text, out decimal decimalValue) || decimalValue != 0.35m)
                throw new InvalidOperationException("Numeric spinner did not increment a Persian-decimal input by its configured step.");

            var boundedBox = new TextBox { Text = "۰" };
            Configure(boundedBox, 1m, 0m, 10m);
            StepBy(boundedBox, -1);
            if (!LocalizedNumberParser.TryParseDecimal(boundedBox.Text, out decimal lowerValue) || lowerValue != 0m)
                throw new InvalidOperationException("Numeric spinner crossed its configured minimum.");
            StepBy(boundedBox, 1);
            if (!LocalizedNumberParser.TryParseDecimal(boundedBox.Text, out decimal incrementedValue) || incrementedValue != 1m)
                throw new InvalidOperationException("Numeric spinner did not increment a bounded integer input.");

            var fractionalMaximumBox = new TextBox { Text = "0" };
            Configure(fractionalMaximumBox, 0.1m, 0m, 0.05m);
            StepBy(fractionalMaximumBox, 1);
            if (!LocalizedNumberParser.TryParseDecimal(fractionalMaximumBox.Text, out decimal fractionalMaximum) || fractionalMaximum != 0.05m)
                throw new InvalidOperationException("Numeric spinner rounded a non-step-aligned maximum out of range.");
            var fractionalMinimumBox = new TextBox { Text = "0.05" };
            Configure(fractionalMinimumBox, 0.1m, 0.05m, 1m);
            StepBy(fractionalMinimumBox, -1);
            if (!LocalizedNumberParser.TryParseDecimal(fractionalMinimumBox.Text, out decimal fractionalMinimum) || fractionalMinimum != 0.05m)
                throw new InvalidOperationException("Numeric spinner rounded a non-step-aligned minimum out of range.");

            var vectorBox = new TextBox { Text = "34,180,58,70,75,72,88", CaretIndex = 5 };
            ConfigureVector(vectorBox, 1m, 12m, 400m);
            StepBy(vectorBox, -1);
            if (!string.Equals(vectorBox.Text, "34,179,58,70,75,72,88", StringComparison.Ordinal))
                throw new InvalidOperationException("Numeric spinner did not adjust only the comma-separated value under the caret.");
            vectorBox.Text = "12,180,58,70,75,72,88";
            vectorBox.CaretIndex = 0;
            StepBy(vectorBox, -1);
            if (!string.Equals(vectorBox.Text, "12,180,58,70,75,72,88", StringComparison.Ordinal))
                throw new InvalidOperationException("Numeric spinner crossed the lower bound of a comma-separated numeric value.");
        }

        private static SpinnerState GetState(TextBox box)
        {
            var state = box.GetValue(StateProperty) as SpinnerState;
            if (state == null)
            {
                state = new SpinnerState();
                box.SetValue(StateProperty, state);
            }
            return state;
        }

        private static string DescribeRole(TextBox box, out Type boundType)
        {
            var values = new System.Collections.Generic.List<string>();
            AddRole(values, box.Name);
            AddRole(values, Convert.ToString(box.Tag, CultureInfo.InvariantCulture));
            AddRole(values, box.ToolTip as string);
            AddRole(values, AutomationProperties.GetName(box));

            Binding binding = BindingOperations.GetBinding(box, TextBox.TextProperty);
            if (binding?.Path != null) AddRole(values, binding.Path.Path);
            boundType = BoundNumericPropertyType(box, binding);

            DependencyObject current = box;
            for (int depth = 0; depth < 7 && current != null; depth++)
            {
                current = ParentOf(current);
                if (current is DataGridCell cell)
                {
                    AddRole(values, Convert.ToString(cell.Column?.Header, CultureInfo.InvariantCulture));
                    break;
                }
                if (current is Panel panel)
                {
                    int boxRow = panel is Grid ? Grid.GetRow(box) : -1;
                    string label = NearestLabel(panel, box, boxRow);
                    if (!string.IsNullOrWhiteSpace(label))
                    {
                        AddRole(values, label);
                        break;
                    }
                }
            }
            return string.Join(" ", values);
        }

        private static string NearestLabel(Panel panel, TextBox box, int boxRow)
        {
            if (panel is Grid grid)
            {
                int column = Grid.GetColumn(box);
                return grid.Children.OfType<TextBlock>()
                    .Where(label => Grid.GetRow(label) == boxRow)
                    .OrderBy(label => Math.Abs(Grid.GetColumn(label) - column))
                    .Select(label => label.Text)
                    .FirstOrDefault(text => !string.IsNullOrWhiteSpace(text));
            }

            int index = panel.Children.IndexOf(box);
            if (index >= 0)
            {
                for (int i = index - 1; i >= 0; i--)
                    if (panel.Children[i] is TextBlock label && !string.IsNullOrWhiteSpace(label.Text)) return label.Text;
            }
            return panel.Children.OfType<TextBlock>().LastOrDefault(label => !string.IsNullOrWhiteSpace(label.Text))?.Text;
        }

        private static Type BoundNumericPropertyType(TextBox box, Binding binding)
        {
            if (binding?.Path == null || string.IsNullOrWhiteSpace(binding.Path.Path)) return null;
            object source = box.DataContext;
            if (source == null) return null;
            string[] segments = binding.Path.Path.Split('.');
            Type resultType = null;
            foreach (string rawSegment in segments)
            {
                string segment = rawSegment.Split('[')[0].Trim();
                if (segment.Length == 0 || segment == "(0)") return null;
                PropertyDescriptor property = TypeDescriptor.GetProperties(source).Find(segment, true);
                if (property == null) return null;
                resultType = property.PropertyType;
                object value = null;
                try { value = property.GetValue(source); }
                catch { }
                if (rawSegment == segments[segments.Length - 1])
                {
                    if (resultType == typeof(object) && value != null) resultType = value.GetType();
                    return IsNumericType(resultType) ? resultType : null;
                }
                source = value;
                if (source == null) return null;
            }
            return null;
        }

        private static DependencyObject ParentOf(DependencyObject element)
        {
            if (element == null) return null;
            DependencyObject parent = null;
            if (element is Visual || element is System.Windows.Media.Media3D.Visual3D)
            {
                try { parent = VisualTreeHelper.GetParent(element); }
                catch (InvalidOperationException) { }
            }
            if (parent == null)
            {
                try { parent = LogicalTreeHelper.GetParent(element); }
                catch (InvalidOperationException) { }
            }
            return parent;
        }

        private static bool IsNumericType(Type type)
        {
            if (type == null) return false;
            type = Nullable.GetUnderlyingType(type) ?? type;
            switch (Type.GetTypeCode(type))
            {
                case TypeCode.Byte:
                case TypeCode.SByte:
                case TypeCode.Int16:
                case TypeCode.UInt16:
                case TypeCode.Int32:
                case TypeCode.UInt32:
                case TypeCode.Int64:
                case TypeCode.UInt64:
                case TypeCode.Single:
                case TypeCode.Double:
                case TypeCode.Decimal:
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsClockTimeInput(TextBox box, string role)
        {
            return box != null && !string.IsNullOrWhiteSpace(box.Text) && box.Text.Contains(":") &&
                (ContainsAny(role, "ساعت", "زمان", "timebox", "timeinput", "remindertime", "eventtime") ||
                 !IsNumericType(BoundNumericPropertyType(box, BindingOperations.GetBinding(box, TextBox.TextProperty))));
        }

        private static bool IsIdentifierRole(string role)
        {
            return ContainsAny(role,
                "phone", "mobile", "national", "accountnumber", "accountcode", "chequenumber", "trackingcode",
                "postalcode", "email", "invoicenumber", "documentnumber", "recordid", "searchbox",
                "vehicleplate", "part_editabletextbox", "customfieldfreetext", "title",
                "تلفن", "موبایل", "کد ملی", "کدپستی", "شماره چک", "کد پیگیری", "تاریخ", "زمان",
                "پلاک", "شبا", "شماره حساب", "کد حساب", "شناسه", "جست‌وجو", "جستجو", "درگاه", "عنوان", "شرح",
                "عرض ستون‌ها", "columnwidths");
        }

        private static bool LooksLikeNumericRole(string role)
        {
            return ContainsAny(role,
                "amount", "weight", "price", "percent", "percentage", "quantity", "count", "tare", "loss", "salary",
                "cost", "freight", "commission", "discount", "tax", "balance", "deposit", "withdrawal", "subtotal",
                "total", "days", "hours", "duration", "font", "padding", "margin", "gap", "width", "height",
                "scale", "roundstep", "skip", "baskets", "volume", "gross", "net", "sortorder", "smtpport", "remoteport",
                "localport", "درگاه", "ترتیب", "تعداد", "مبلغ", "وزن",
                "تاره", "سبد", "افت", "تخفیف", "مالیات", "کرایه", "کمیسیون", "هزینه", "فی", "قیمت", "نرخ",
                "درصد", "مانده", "بدهکار", "بستانکار", "خالص", "ناخالص", "پرداخت", "دریافت", "واریز", "برداشت",
                "روز", "ساعت", "عرض", "ارتفاع", "فاصله", "اندازه", "حاشیه", "گام", "مقدار", "حجم", "ردیف ابتدایی",
                "ردیف سرستون");
        }

        private static bool IsPercentRole(string role) => ContainsAny(role, "percent", "percentage", "taxrate", "commissionpercent", "درصد", "نرخ مالیات", "نرخ کمیسیون", "افت درصد");

        private static decimal InferStep(string role, Type boundType)
        {
            Type type = Nullable.GetUnderlyingType(boundType) ?? boundType;
            if (type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort) ||
                type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)) return 1m;
            if (ContainsAny(role, "weight", "tare", "loss", "percent", "percentage", "rate", "hour", "day", "وزن", "تاره", "افت", "درصد", "نرخ", "ساعت", "روز")) return 0.1m;
            return 1m;
        }

        private static int ScaleOf(decimal value)
        {
            int[] bits = decimal.GetBits(value);
            return (bits[3] >> 16) & 0x7F;
        }

        private static int ScaleOf(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0;
            string normalized = text.Trim()
                .Replace('٫', '.')
                .Replace('٬', ' ')
                .Replace(',', ' ');
            var ascii = normalized.ToCharArray();
            for (int i = 0; i < ascii.Length; i++)
            {
                if (ascii[i] >= '۰' && ascii[i] <= '۹') ascii[i] = (char)('0' + ascii[i] - '۰');
                else if (ascii[i] >= '٠' && ascii[i] <= '٩') ascii[i] = (char)('0' + ascii[i] - '٠');
            }
            string clean = new string(ascii).Replace(" ", "");
            int point = clean.LastIndexOf('.');
            if (point < 0 || point == clean.Length - 1) return 0;
            return clean.Skip(point + 1).TakeWhile(char.IsDigit).Count();
        }

        private static bool ShouldUsePersianDigits(string original)
        {
            if (string.IsNullOrWhiteSpace(original)) return true;
            bool hasPersian = original.Any(ch => ch >= '۰' && ch <= '۹');
            bool hasArabicIndic = original.Any(ch => ch >= '٠' && ch <= '٩');
            bool hasLatin = original.Any(ch => ch >= '0' && ch <= '9');
            return hasPersian || hasArabicIndic || !hasLatin;
        }

        private static void AddRole(System.Collections.Generic.ICollection<string> values, string value)
        {
            if (!string.IsNullOrWhiteSpace(value)) values.Add(value.Trim());
        }

        private static bool ContainsAny(string text, params string[] values)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            return values.Any(value => text.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
}

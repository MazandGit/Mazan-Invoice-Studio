using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace MazandashtInvoiceStudio
{
    /// <summary>Builds a visually stable destination header with its source-column selector directly below.</summary>
    internal static class ImportMappingCardUi
    {
        internal const string FixedTargetHeaderTag = "FixedImportDestinationHeader";
        internal static readonly Color FixedTargetHeaderBackgroundColor = Color.FromRgb(220, 239, 232);

        private static readonly Brush CardBackground = FrozenBrush(255, 255, 255);
        private static readonly Brush CardBorder = FrozenBrush(205, 222, 214);
        private static readonly Brush FixedTargetBackground = FrozenBrush(
            FixedTargetHeaderBackgroundColor.R,
            FixedTargetHeaderBackgroundColor.G,
            FixedTargetHeaderBackgroundColor.B);
        private static readonly Brush FixedTargetBorder = FrozenBrush(145, 190, 173);
        private static readonly Brush FixedTargetForeground = FrozenBrush(25, 82, 67);

        internal static Border Create(string targetTitle, FrameworkElement sourceSelector, double width,
            CheckBox requiredForReview = null)
        {
            if (string.IsNullOrWhiteSpace(targetTitle)) throw new ArgumentException("عنوان فیلد مقصد الزامی است.", nameof(targetTitle));
            if (sourceSelector == null) throw new ArgumentNullException(nameof(sourceSelector));
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));

            sourceSelector.HorizontalAlignment = HorizontalAlignment.Stretch;
            sourceSelector.Margin = new Thickness(0);
            if (sourceSelector is ComboBox comboBox)
                comboBox.MinHeight = Math.Max(comboBox.MinHeight, 30);
            if (sourceSelector is ListBox listBox)
            {
                listBox.MinHeight = Math.Max(listBox.MinHeight, 84);
                listBox.MaxHeight = 120;
                listBox.SelectionMode = SelectionMode.Multiple;
            }
            AutomationProperties.SetName(sourceSelector, "ستون‌های مبدأ برای فیلد ثابت «" + targetTitle + "»");
            if (sourceSelector.ToolTip == null)
                sourceSelector.ToolTip = sourceSelector is ListBox
                    ? "برای این مقصد می‌توانید چند ستون انتخاب کنید؛ کلیک دوباره، انتخاب را لغو می‌کند."
                    : "ستون مبدأ فایل برای فیلد ثابت «" + targetTitle + "»";
            if (requiredForReview != null)
            {
                requiredForReview.Margin = new Thickness(1, 4, 1, 0);
                requiredForReview.VerticalAlignment = VerticalAlignment.Center;
                AutomationProperties.SetName(requiredForReview, "اجباری برای بازبینی «" + targetTitle + "»");
                if (requiredForReview.ToolTip == null)
                    requiredForReview.ToolTip = "اگر خالی یا نامعتبر باشد، ردیف واردشده برای بازبینی علامت می‌خورد.";
            }

            var targetHeader = new Border
            {
                Tag = FixedTargetHeaderTag,
                Background = FixedTargetBackground,
                BorderBrush = FixedTargetBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(8, 6, 8, 6),
                MinHeight = 42,
                ToolTip = targetTitle,
                Child = new TextBlock
                {
                    Text = targetTitle,
                    TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = FixedTargetForeground,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };

            var fields = new StackPanel();
            fields.Children.Add(targetHeader);
            fields.Children.Add(sourceSelector);
            if (requiredForReview != null) fields.Children.Add(requiredForReview);

            return new Border
            {
                Width = width,
                Margin = new Thickness(4),
                Padding = new Thickness(6),
                Background = CardBackground,
                BorderBrush = CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Child = fields
            };
        }

        private static Brush FrozenBrush(byte red, byte green, byte blue)
        {
            var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
            brush.Freeze();
            return brush;
        }
    }
}

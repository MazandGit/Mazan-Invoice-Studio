using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace MazandashtInvoiceStudio
{
    internal static class CatalogColorColumn
    {
        internal static DataGridColumn Create(string header, string field, string[] palette)
        {
            var display = new FrameworkElementFactory(typeof(StackPanel));
            display.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            display.SetValue(FrameworkElement.FlowDirectionProperty, FlowDirection.LeftToRight);
            var swatch = new FrameworkElementFactory(typeof(Border));
            swatch.SetValue(FrameworkElement.WidthProperty, 18d);
            swatch.SetValue(FrameworkElement.HeightProperty, 18d);
            swatch.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            swatch.SetValue(Border.BorderBrushProperty, Brushes.Gray);
            swatch.SetValue(Border.BorderThicknessProperty, new Thickness(.5));
            swatch.SetValue(FrameworkElement.MarginProperty, new Thickness(5));
            swatch.SetBinding(Border.BackgroundProperty, new Binding(field) { Converter = new ColorBrushConverter() });
            display.AppendChild(swatch);
            var label = new FrameworkElementFactory(typeof(TextBlock));
            label.SetBinding(TextBlock.TextProperty, new Binding(field));
            label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            display.AppendChild(label);
            var editor = new FrameworkElementFactory(typeof(ComboBox));
            editor.SetValue(ComboBox.IsEditableProperty, true);
            editor.SetValue(ComboBox.IsTextSearchEnabledProperty, false);
            editor.SetValue(ItemsControl.ItemsSourceProperty, palette);
            editor.SetValue(FrameworkElement.FlowDirectionProperty, FlowDirection.LeftToRight);
            editor.SetValue(FrameworkElement.ToolTipProperty, "رنگ را انتخاب کنید یا کد #RRGGBB را تایپ کنید؛ مثال #176B5B");
            editor.SetBinding(ComboBox.TextProperty, new Binding(field) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            return new DataGridTemplateColumn
            {
                Header = header,
                Width = new DataGridLength(1.1, DataGridLengthUnitType.Star),
                CellTemplate = new DataTemplate { VisualTree = display },
                CellEditingTemplate = new DataTemplate { VisualTree = editor }
            };
        }

        private sealed class ColorBrushConverter : IValueConverter
        {
            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                string text = System.Convert.ToString(value);
                try { return text.Length == 7 && text[0] == '#' ? new BrushConverter().ConvertFromString(text) : Brushes.Transparent; }
                catch (FormatException) { return Brushes.Transparent; }
                catch (NotSupportedException) { return Brushes.Transparent; }
            }
            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
        }
    }
}

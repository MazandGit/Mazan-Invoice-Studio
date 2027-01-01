using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Services
{
    internal static class ReportPrintDocument
    {
        private sealed class PrintableColumn
        {
            internal DataGridColumn Column;
            internal string Header;
            internal string Path;
            internal Binding Binding;
            internal double Width;
        }

        private sealed class OrientationInfo
        {
            internal bool Landscape;
        }

        private static readonly ConditionalWeakTable<FlowDocument, OrientationInfo> DocumentOrientations =
            new ConditionalWeakTable<FlowDocument, OrientationInfo>();

        internal static FlowDocument Printable(FrameworkElement root, string title)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));
            var grids = FindActiveDataGrids(root);
            var gridColumns = grids.Select(grid => new { Grid = grid, Columns = GetPrintableColumns(grid) })
                .Where(item => item.Columns.Count > 0).ToArray();

            int widest = gridColumns.Length == 0 ? 0 : gridColumns.Max(item => item.Columns.Count);
            Size configuredPaper = PrintLayout.Paper();
            bool configuredLandscape = PrintLayout.ProfileSetting("PrintOrientation", "Portrait") == "Landscape";
            bool landscape = configuredLandscape || (widest > 6 && configuredPaper.Height > configuredPaper.Width);
            Size paper = landscape == configuredLandscape ? configuredPaper : PrintLayout.Paper(landscape);
            var document = new FlowDocument
            {
                PageWidth = paper.Width,
                PageHeight = paper.Height,
                PagePadding = new Thickness(40, 34, 40, 34),
                ColumnWidth = Math.Max(100, paper.Width - 80),
                ColumnGap = 0,
                FlowDirection = FlowDirection.RightToLeft,
                FontFamily = ReportFont(),
                FontSize = 9,
                Language = XmlLanguage.GetLanguage("fa-IR")
            };
            DocumentOrientations.Add(document, new OrientationInfo { Landscape = landscape });

            string heading = string.IsNullOrWhiteSpace(title) ? "گزارش" : title.Trim();
            document.Blocks.Add(new Paragraph(new Run(heading))
            {
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Foreground = Brush("#174B3D"),
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(0, 0, 0, 4),
                KeepWithNext = true
            });
            document.Blocks.Add(new Paragraph(new Run("تاریخ تهیه: " + PersianText.Digits(JalaliDate.Format(DateTime.Today)) +
                " · " + PrintLayout.PaperDescription(landscape)))
            {
                FontSize = 8,
                Foreground = Brush("#526B5E"),
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(0, 0, 0, 8),
                KeepWithNext = true
            });

            List<string> reportText = gridColumns.Length == 0
                ? CollectPrintablePageText(root, heading)
                : CollectReportText(root, heading);
            if (gridColumns.Length > 0)
            {
                string invalidFilter = reportText.FirstOrDefault(text =>
                    text.StartsWith("فیلتر نامعتبر است:", StringComparison.CurrentCulture) ||
                    text.StartsWith("فیلتر گزارش فروش معتبر نیست:", StringComparison.CurrentCulture) ||
                    text.StartsWith("گزارش محاسبه نشد:", StringComparison.CurrentCulture));
                if (!string.IsNullOrWhiteSpace(invalidFilter))
                    throw new InvalidOperationException("فیلتر گزارش را اصلاح کنید و دوباره پیش‌نمایش بگیرید. " + invalidFilter);
            }

            foreach (string text in reportText)
            {
                document.Blocks.Add(new Paragraph(new Run(text))
                {
                    FontSize = 8.5,
                    Foreground = Brush("#354B40"),
                    TextAlignment = TextAlignment.Right,
                    Margin = new Thickness(0, 0, 0, 5)
                });
            }

            if (gridColumns.Length == 0)
            {
                if (reportText.Count == 0)
                    document.Blocks.Add(new Paragraph(new Run("نمای دیداری صفحهٔ جاری"))
                    {
                        FontSize = 10,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Brush("#174B3D"),
                        TextAlignment = TextAlignment.Right,
                        Margin = new Thickness(0, 6, 0, 5)
                    });
                if (!AddPageSnapshot(document, root) && reportText.Count == 0)
                    throw new InvalidOperationException("در صفحهٔ جاری محتوای متنی یا دیداریِ قابل چاپ پیدا نشد.");
            }

            int tableNumber = 0;
            foreach (var item in gridColumns)
            {
                tableNumber++;
                if (gridColumns.Length > 1)
                {
                    document.Blocks.Add(new Paragraph(new Run("جدول " + PersianText.Digits(tableNumber.ToString(CultureInfo.InvariantCulture))))
                    {
                        FontSize = 10,
                        FontWeight = FontWeights.Bold,
                        Foreground = Brush("#174B3D"),
                        TextAlignment = TextAlignment.Right,
                        Margin = new Thickness(0, tableNumber == 1 ? 4 : 12, 0, 5),
                        KeepWithNext = true
                    });
                }
                AddGridTable(document, item.Grid, item.Columns);
            }

            if (((IDocumentPaginatorSource)document).DocumentPaginator is DynamicDocumentPaginator paginator)
                paginator.IsBackgroundPaginationEnabled = false;
            return document;
        }

        internal static bool TryGetLandscape(FlowDocument document, out bool landscape)
        {
            if (document != null && DocumentOrientations.TryGetValue(document, out OrientationInfo orientation))
            {
                landscape = orientation.Landscape;
                return true;
            }
            landscape = false;
            return false;
        }

        internal static FlowDocumentPageViewer FindActivePageViewer(FrameworkElement root)
        {
            if (root == null) return null;
            if (root is FlowDocumentPageViewer viewer) return viewer;
            if (root is TabControl tabs)
                return FindActivePageViewer(tabs.SelectedContent as FrameworkElement);
            foreach (DependencyObject child in Children(root))
            {
                FlowDocumentPageViewer result = FindActivePageViewer(child as FrameworkElement);
                if (result != null) return result;
            }
            return null;
        }

        private static DataGrid[] FindActiveDataGrids(DependencyObject root)
        {
            var grids = new List<DataGrid>();
            var visited = new HashSet<DependencyObject>();
            Visit(root, visited, node =>
            {
                if (node is DataGrid grid) grids.Add(grid);
            });
            return grids.ToArray();
        }

        private static void Visit(DependencyObject node, HashSet<DependencyObject> visited, Action<DependencyObject> action)
        {
            if (node == null || !visited.Add(node)) return;
            if (node is FrameworkElement frameworkElement && frameworkElement.Visibility != Visibility.Visible) return;
            if (node is TabControl tabs)
            {
                Visit(tabs.SelectedContent as DependencyObject, visited, action);
                return;
            }
            if (node is DataGrid)
            {
                action(node);
                return;
            }
            action(node);
            foreach (DependencyObject child in Children(node)) Visit(child, visited, action);
        }

        private static IEnumerable<DependencyObject> Children(DependencyObject root)
        {
            var children = new List<DependencyObject>();
            if (root == null) return children;
            var seen = new HashSet<DependencyObject>();
            if (root is TabControl tabs)
            {
                if (tabs.SelectedContent is DependencyObject selected) children.Add(selected);
                return children;
            }

            try
            {
                foreach (object child in LogicalTreeHelper.GetChildren(root))
                    if (child is DependencyObject dependencyObject && seen.Add(dependencyObject)) children.Add(dependencyObject);
            }
            catch (InvalidOperationException) { }
            catch (ArgumentException) { }

            if (root is Visual || root is System.Windows.Media.Media3D.Visual3D)
            {
                int childCount = 0;
                try { childCount = VisualTreeHelper.GetChildrenCount(root); }
                catch (InvalidOperationException) { }
                for (int index = 0; index < childCount; index++)
                {
                    try
                    {
                        DependencyObject child = VisualTreeHelper.GetChild(root, index);
                        if (child != null && seen.Add(child)) children.Add(child);
                    }
                    catch (InvalidOperationException) { }
                }
            }
            return children;
        }

        private static List<PrintableColumn> GetPrintableColumns(DataGrid grid)
        {
            if (grid.Dispatcher.CheckAccess() && grid.IsLoaded) grid.UpdateLayout();
            var columns = new List<PrintableColumn>();
            foreach (DataGridColumn column in grid.Columns.OrderBy(item => item.DisplayIndex))
            {
                if (column.Visibility != Visibility.Visible) continue;
                Binding binding = GetBinding(column);
                string path = binding?.Path?.Path;
                if (string.IsNullOrWhiteSpace(path)) path = column.SortMemberPath;
                if (string.IsNullOrWhiteSpace(path) && binding == null) continue;
                string header = HeaderText(column.Header);
                if (string.IsNullOrWhiteSpace(header)) header = "ستون " + PersianText.Digits((columns.Count + 1).ToString(CultureInfo.InvariantCulture));
                double width = column.ActualWidth;
                if (double.IsNaN(width) || double.IsInfinity(width) || width <= 0)
                    width = Math.Max(45, Math.Min(320, header.Length * 8d));
                columns.Add(new PrintableColumn { Column = column, Header = header.Trim(), Path = path, Binding = binding, Width = width });
            }
            return columns;
        }

        private static Binding GetBinding(DataGridColumn column)
        {
            BindingBase bindingBase = (column as DataGridBoundColumn)?.Binding ?? column.ClipboardContentBinding;
            if (bindingBase == null)
            {
                foreach (string propertyName in new[] { "SelectedItemBinding", "SelectedValueBinding", "TextBinding" })
                {
                    PropertyInfo property = column.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
                    if (property?.GetValue(column, null) is BindingBase candidate)
                    {
                        bindingBase = candidate;
                        break;
                    }
                }
            }
            return bindingBase as Binding;
        }

        private static string HeaderText(object header)
        {
            if (header == null) return "";
            if (header is string text) return text;
            if (header is TextBlock block) return block.Text;
            if (header is ContentControl control) return Convert.ToString(control.Content, CultureInfo.CurrentCulture);
            return Convert.ToString(header, CultureInfo.CurrentCulture) ?? "";
        }

        private static void AddGridTable(FlowDocument document, DataGrid grid, List<PrintableColumn> columns)
        {
            const int maximumColumnsPerBand = 8;
            if (columns.Count <= maximumColumnsPerBand)
            {
                AddGridTableBand(document, grid, columns);
                return;
            }

            int repeatedKeyCount = Math.Min(2, columns.Count - 1);
            int dataColumnsPerBand = maximumColumnsPerBand - repeatedKeyCount;
            var keys = columns.Take(repeatedKeyCount).ToArray();
            var remaining = columns.Skip(repeatedKeyCount).ToArray();
            int bandCount = (remaining.Length + dataColumnsPerBand - 1) / dataColumnsPerBand;
            for (int band = 0; band < bandCount; band++)
            {
                if (band > 0)
                {
                    document.Blocks.Add(new Paragraph(new Run("ادامهٔ گزارش · بخش " +
                        PersianText.Digits((band + 1).ToString(CultureInfo.InvariantCulture)) + " از " +
                        PersianText.Digits(bandCount.ToString(CultureInfo.InvariantCulture)) + " · ستون‌های کلیدی تکرار شده‌اند"))
                    {
                        FontSize = 10,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Brush("#174B3D"),
                        TextAlignment = TextAlignment.Right,
                        Margin = new Thickness(0, 6, 0, 5),
                        BreakPageBefore = true,
                        KeepWithNext = true
                    });
                }
                var bandColumns = keys.Concat(remaining.Skip(band * dataColumnsPerBand).Take(dataColumnsPerBand)).ToList();
                AddGridTableBand(document, grid, bandColumns);
            }
        }

        private static void AddGridTableBand(FlowDocument document, DataGrid grid, List<PrintableColumn> columns)
        {
            var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 10) };
            double totalWidth = columns.Sum(column => Math.Max(1, column.Width));
            foreach (PrintableColumn column in columns)
                table.Columns.Add(new TableColumn { Width = new GridLength(Math.Max(1, column.Width / totalWidth * 100), GridUnitType.Star) });

            double fontSize = columns.Count > 8 ? 7 : columns.Count > 5 ? 8 : 9;
            var headerGroup = new TableRowGroup();
            var headerRow = new TableRow { Background = Brush("#E3EEE7") };
            foreach (PrintableColumn column in columns)
                headerRow.Cells.Add(CreateCell(column.Header, fontSize, true, "#D0DFD5", "#E3EEE7"));
            headerGroup.Rows.Add(headerRow);
            table.RowGroups.Add(headerGroup);

            var body = new TableRowGroup();
            int rowIndex = 0;
            foreach (object item in grid.Items)
            {
                if (item == null || ReferenceEquals(item, CollectionView.NewItemPlaceholder)) continue;
                var row = new TableRow { Background = rowIndex % 2 == 0 ? Brushes.White : Brush("#F5F8F6") };
                foreach (PrintableColumn column in columns)
                    row.Cells.Add(CreateCell(CellText(item, column), fontSize, false, "#D7E1DB", rowIndex % 2 == 0 ? "#FFFFFF" : "#F5F8F6"));
                body.Rows.Add(row);
                rowIndex++;
            }
            table.RowGroups.Add(body);
            document.Blocks.Add(table);
            if (rowIndex == 0)
            {
                document.Blocks.Add(new Paragraph(new Run("در این فیلتر، ردیفی برای نمایش وجود ندارد."))
                {
                    FontSize = 9,
                    Foreground = Brush("#6A746D"),
                    TextAlignment = TextAlignment.Right,
                    Margin = new Thickness(0, 0, 0, 8)
                });
            }
        }

        private static TableCell CreateCell(string text, double fontSize, bool bold, string border, string background)
        {
            var paragraph = new Paragraph(new Run(text ?? ""))
            {
                Margin = new Thickness(0),
                FontSize = fontSize,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextAlignment = TextAlignment.Right,
                Foreground = Brush("#23382D")
            };
            return new TableCell(paragraph)
            {
                Padding = new Thickness(4, 3, 4, 3),
                BorderBrush = Brush(border),
                BorderThickness = new Thickness(0.5),
                Background = Brush(background),
                TextAlignment = TextAlignment.Right
            };
        }

        private static string CellText(object item, PrintableColumn column)
        {
            object value = ResolveValue(item, column.Path);
            if (value == null || value == DBNull.Value || value == DependencyProperty.UnsetValue || ReferenceEquals(value, Binding.DoNothing)) return "";
            if (column.Binding?.Converter != null)
            {
                try
                {
                    CultureInfo culture = column.Binding.ConverterCulture ?? CultureInfo.CurrentCulture;
                    object converted = column.Binding.Converter.Convert(value, typeof(string), column.Binding.ConverterParameter, culture);
                    if (converted != null && converted != DependencyProperty.UnsetValue && !ReferenceEquals(converted, Binding.DoNothing))
                        value = converted;
                }
                catch { }
            }
            if (value == null || value == DBNull.Value) return "";
            if (value is bool boolean) return boolean ? "بله" : "خیر";
            if (value is DateTime date) return PersianText.Digits(JalaliDate.Format(date));
            if (value is decimal decimalValue) return PersianText.Digits(decimalValue.ToString("#,0.############################", CultureInfo.InvariantCulture));
            if (value is double doubleValue && !double.IsNaN(doubleValue) && !double.IsInfinity(doubleValue))
                return PersianText.Digits(doubleValue.ToString("#,0.############################", CultureInfo.InvariantCulture));
            if (value is float floatValue && !float.IsNaN(floatValue) && !float.IsInfinity(floatValue))
                return PersianText.Digits(floatValue.ToString("#,0.############################", CultureInfo.InvariantCulture));
            if (value is byte || value is sbyte || value is short || value is ushort || value is int || value is uint || value is long || value is ulong)
                return PersianText.Digits(Convert.ToString(value, CultureInfo.InvariantCulture));
            return Convert.ToString(value, CultureInfo.CurrentCulture) ?? "";
        }

        private static object ResolveValue(object item, string path)
        {
            if (item == null || string.IsNullOrWhiteSpace(path)) return null;
            path = path.Trim();
            if (item is DataRowView rowView && rowView.DataView?.Table != null && rowView.DataView.Table.Columns.Contains(path))
                return rowView[path];
            if (item is DataRow row && row.Table.Columns.Contains(path)) return row[path];
            if (path == ".") return item;
            object current = item;
            foreach (string segment in path.Split('.'))
            {
                if (current == null || current == DBNull.Value) return null;
                string propertyName = segment.Trim();
                if (current is DataRowView currentView)
                {
                    if (!currentView.DataView.Table.Columns.Contains(propertyName)) return null;
                    current = currentView[propertyName];
                    continue;
                }
                if (current is DataRow currentRow)
                {
                    if (!currentRow.Table.Columns.Contains(propertyName)) return null;
                    current = currentRow[propertyName];
                    continue;
                }
                PropertyDescriptor descriptor = TypeDescriptor.GetProperties(current).Find(propertyName, true);
                if (descriptor != null)
                {
                    current = descriptor.GetValue(current);
                    continue;
                }
                PropertyInfo property = current.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
                if (property == null || property.GetIndexParameters().Length != 0) return null;
                current = property.GetValue(current, null);
            }
            return current;
        }

        private static List<string> CollectPrintablePageText(FrameworkElement root, string title)
        {
            var result = new List<string>();
            var seen = new HashSet<DependencyObject>();
            CollectPrintablePageText(root, title, seen, result);
            return result;
        }

        private static void CollectPrintablePageText(DependencyObject node, string title,
            HashSet<DependencyObject> seen, List<string> result)
        {
            if (node == null || !seen.Add(node)) return;
            if (node is FrameworkElement element && element.Visibility != Visibility.Visible) return;
            if (node is TabControl tabs)
            {
                CollectPrintablePageText(tabs.SelectedContent as DependencyObject, title, seen, result);
                return;
            }
            if (node is DataGrid || node is FlowDocumentPageViewer || node is PasswordBox)
                return;
            if (node is TextBox textBox)
            {
                AddPrintableText(result, title, textBox.Text);
                return;
            }
            if (node is RichTextBox richTextBox)
            {
                AddPrintableText(result, title, new TextRange(richTextBox.Document.ContentStart, richTextBox.Document.ContentEnd).Text);
                return;
            }
            if (node is DatePicker datePicker)
            {
                AddPrintableText(result, title, datePicker.SelectedDate.HasValue
                    ? PersianText.Digits(JalaliDate.Format(datePicker.SelectedDate.Value))
                    : datePicker.Text);
                return;
            }
            if (node is ComboBox comboBox)
            {
                AddPrintableText(result, title, comboBox.IsEditable ? comboBox.Text : HeaderText(comboBox.SelectedItem));
                return;
            }
            if (node is ToggleButton toggleButton)
            {
                string content = HeaderText(toggleButton.Content);
                if (!string.IsNullOrWhiteSpace(content))
                    AddPrintableText(result, title, (toggleButton.IsChecked == true ? "☑ " : "☐ ") + content);
                return;
            }
            if (node is ButtonBase) return;
            if (node is TextBlock textBlock)
            {
                AddPrintableText(result, title, textBlock.Text);
                return;
            }
            if (node is Label label)
            {
                AddPrintableText(result, title, HeaderText(label.Content));
                return;
            }
            if (node is GroupBox groupBox)
                AddPrintableText(result, title, HeaderText(groupBox.Header));
            if (node is ItemsControl itemsControl)
            {
                foreach (object item in itemsControl.Items)
                {
                    string itemText = item as string;
                    if (itemText == null && !string.IsNullOrWhiteSpace(itemsControl.DisplayMemberPath))
                        itemText = Convert.ToString(ResolveValue(item, itemsControl.DisplayMemberPath), CultureInfo.CurrentCulture);
                    if (itemText == null && item is ContentControl itemControl)
                        itemText = HeaderText(itemControl.Content);
                    if (itemText == null && item is TextBlock itemTextBlock)
                        itemText = itemTextBlock.Text;
                    AddPrintableText(result, title, itemText);
                }
            }
            if (node is ContentControl contentControl && contentControl.Content is string contentText)
            {
                AddPrintableText(result, title, contentText);
                return;
            }
            if (node is Image image)
                AddPrintableText(result, title, System.Windows.Automation.AutomationProperties.GetName(image));
            foreach (DependencyObject child in Children(node))
                CollectPrintablePageText(child, title, seen, result);
        }

        private static void AddPrintableText(List<string> result, string title, string value)
        {
            string text = Normalize(value);
            if (!string.IsNullOrWhiteSpace(text) && !string.Equals(text, title, StringComparison.CurrentCulture) &&
                !result.Contains(text, StringComparer.CurrentCulture))
                result.Add(text);
        }

        private static bool AddPageSnapshot(FlowDocument document, FrameworkElement root)
        {
            if (document == null || root == null || !root.Dispatcher.CheckAccess() || !root.IsLoaded ||
                root.ActualWidth < 80 || root.ActualHeight < 60) return false;
            try
            {
                double scale = Math.Min(1, 3200 / Math.Max(root.ActualWidth, root.ActualHeight));
                int pixelWidth = Math.Max(1, (int)Math.Ceiling(root.ActualWidth * scale));
                int pixelHeight = Math.Max(1, (int)Math.Ceiling(root.ActualHeight * scale));
                double dpi = 96 * scale;
                var snapshot = new RenderTargetBitmap(pixelWidth, pixelHeight, dpi, dpi, PixelFormats.Pbgra32);
                snapshot.Render(root);
                snapshot.Freeze();

                double availableWidth = document.PageWidth - document.PagePadding.Left - document.PagePadding.Right;
                double availableHeight = document.PageHeight - document.PagePadding.Top - document.PagePadding.Bottom - 120;
                double imageScale = Math.Min(availableWidth / snapshot.Width, availableHeight / snapshot.Height);
                if (double.IsNaN(imageScale) || double.IsInfinity(imageScale) || imageScale <= 0) return false;
                var pageImage = new Image
                {
                    Source = snapshot,
                    Width = snapshot.Width * imageScale,
                    Height = snapshot.Height * imageScale,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                document.Blocks.Add(new BlockUIContainer(pageImage) { Margin = new Thickness(0, 6, 0, 0) });
                return true;
            }
            catch (Exception) { return false; }
        }

        private static List<string> CollectReportText(FrameworkElement root, string title)
        {
            var result = new List<string>();
            var seen = new HashSet<DependencyObject>();
            CollectText(root, title, seen, result);
            return result;
        }

        private static void CollectText(DependencyObject node, string title, HashSet<DependencyObject> seen, List<string> result)
        {
            if (node == null || !seen.Add(node)) return;
            if (node is FrameworkElement element && element.Visibility != Visibility.Visible) return;
            if (node is TabControl tabs)
            {
                CollectText(tabs.SelectedContent as DependencyObject, title, seen, result);
                return;
            }
            if (node is DataGrid || node is FlowDocumentPageViewer || node is ButtonBase || node is TextBoxBase || node is ComboBox || node is PasswordBox)
                return;
            if (node is TextBlock textBlock)
            {
                string text = Normalize(textBlock.Text);
                if (!string.IsNullOrWhiteSpace(text) && !string.Equals(text, title, StringComparison.CurrentCulture) &&
                    (text.Length >= 24 || textBlock.FontSize >= 14) && !result.Contains(text, StringComparer.CurrentCulture))
                    result.Add(text);
                return;
            }
            foreach (DependencyObject child in Children(node)) CollectText(child, title, seen, result);
        }

        private static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            return string.Join(" ", value.Replace('\r', ' ').Replace('\n', ' ').Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
        }

        private static FontFamily ReportFont()
        {
            ResourceDictionary resources = Application.Current?.Resources;
            if (resources != null && resources.Contains("AppFont") && resources["AppFont"] is FontFamily configured)
                return configured;
            return new FontFamily("Segoe UI");
        }

        private static Brush Brush(string color)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            return brush;
        }
    }
}

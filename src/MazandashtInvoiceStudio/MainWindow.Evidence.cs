using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void PaymentReceiptEvidence_Click(object sender, RoutedEventArgs e)
        {
            OpenPaymentEvidenceEditor((sender as Button)?.Tag as Payment);
        }

        private void OpenPaymentEvidenceEditor(Payment payment)
        {
            if (payment == null) return;
            try
            {
                if (string.IsNullOrWhiteSpace(payment.EvidenceKey)) payment.EvidenceKey = Guid.NewGuid().ToString("N");
                ShowReceiptEvidenceEditor(EvidenceOwnerType.Payment, payment.EvidenceKey,
                    "رسید پرداخت / دریافت", hasImage =>
                    {
                        payment.HasReceiptEvidence = hasImage;
                        Payment current = invoice?.Payments.FirstOrDefault(item =>
                            string.Equals(item.EvidenceKey, payment.EvidenceKey, StringComparison.Ordinal));
                        if (current != null) current.HasReceiptEvidence = hasImage;
                    });
            }
            catch (Exception ex) { UiNotice.Show(ex.Message, "تصویر رسید پرداخت"); }
        }

        private void OpenBankTransactionEvidenceEditor(string transactionId, string directionLabel, Action reload)
        {
            if (string.IsNullOrWhiteSpace(transactionId))
            {
                UiNotice.Show("ابتدا تراکنش بانکی را ثبت و سپس انتخاب کنید.", "تصویر رسید بانکی");
                return;
            }
            try
            {
                ShowReceiptEvidenceEditor(EvidenceOwnerType.BankTransaction, transactionId,
                    "تصویر رسید بانکی · " + (directionLabel ?? "تراکنش"), hasImage => reload?.Invoke());
            }
            catch (Exception ex) { UiNotice.Show(ex.Message, "تصویر رسید بانکی"); }
        }

        private void ShowReceiptEvidenceEditor(EvidenceOwnerType ownerType, string ownerId, string caption, Action<bool> changed)
        {
            EvidenceAttachment current = EvidenceAttachmentService.GetAttachment(ownerType, ownerId, EvidenceAttachmentKind.Receipt);
            byte[] stagedImage = current?.ImageData;
            string stagedName = current?.OriginalFileName ?? "";
            bool imageChanged = false;
            bool removeImage = false;

            var window = new Window
            {
                Title = caption,
                Owner = this,
                Width = 850,
                Height = 600,
                MinWidth = 680,
                MinHeight = 480,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                FlowDirection = FlowDirection.RightToLeft,
                Background = new SolidColorBrush(Color.FromRgb(242, 246, 244))
            };
            var root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var title = new TextBlock
            {
                Text = "تصویر رسید اختیاری · فایل و شناسه پیوست در پایگاه‌داده محلی نگهداری می‌شوند؛ ارسال اینترنتی انجام نمی‌شود.",
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(2, 0, 2, 10),
                Foreground = new SolidColorBrush(Color.FromRgb(37, 75, 62))
            };
            Grid.SetRow(title, 0);
            root.Children.Add(title);

            var preview = new Image { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var empty = new TextBlock { Text = "تصویری ثبت نشده است", Foreground = Brushes.Gray, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var previewGrid = new Grid();
            previewGrid.Children.Add(new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(210, 220, 216)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10),
                Child = preview
            });
            previewGrid.Children.Add(empty);
            var frame = new Border
            {
                Margin = new Thickness(0, 0, 0, 8),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(210, 220, 216)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Child = new ScrollViewer { Content = previewGrid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto }
            };
            Grid.SetRow(frame, 1);
            root.Children.Add(frame);

            var footer = new StackPanel();
            var buttons = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
            var choose = new Button { Content = "بارگذاری / جایگزینی تصویر…", MinWidth = 170, Margin = new Thickness(3), Padding = new Thickness(10, 5, 10, 5) };
            var remove = new Button { Content = "حذف تصویر", MinWidth = 95, Margin = new Thickness(3), Padding = new Thickness(10, 5, 10, 5) };
            var save = new Button { Content = "ذخیره تصویر", MinWidth = 110, Margin = new Thickness(3), Padding = new Thickness(10, 5, 10, 5), Background = new SolidColorBrush(Color.FromRgb(25, 103, 72)), Foreground = Brushes.White };
            var close = new Button { Content = "بستن", MinWidth = 85, Margin = new Thickness(3), Padding = new Thickness(10, 5, 10, 5) };
            buttons.Children.Add(choose); buttons.Children.Add(remove); buttons.Children.Add(save); buttons.Children.Add(close);
            var fileLabel = new TextBlock { Margin = new Thickness(5, 3, 5, 2), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(78, 95, 88)) };
            var status = new TextBlock { Margin = new Thickness(5, 2, 5, 2), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(74, 91, 84)) };
            footer.Children.Add(buttons); footer.Children.Add(fileLabel); footer.Children.Add(status);
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);
            window.Content = root;

            Action refresh = () =>
            {
                preview.Source = stagedImage == null ? null : BitmapSourceFromBytes(stagedImage);
                empty.Visibility = stagedImage == null ? Visibility.Visible : Visibility.Collapsed;
                remove.IsEnabled = stagedImage != null;
                fileLabel.Text = stagedImage == null ? "بدون پیوست" : stagedName + " · " + (stagedImage.Length / 1024.0).ToString("0.#") + " KB";
                status.Text = imageChanged ? (removeImage ? "حذف تصویر پس از ذخیره اعمال می‌شود." : "تصویر جدید آماده است؛ برای ثبت روی «ذخیره تصویر» بزنید.") :
                    current == null ? "هنوز تصویری ثبت نشده است؛ ذخیره فاکتور یا تراکنش به تصویر وابسته نیست." : "تصویر ثبت‌شده بارگذاری شد؛ جایگزینی یا حذف اختیاری است.";
            };
            refresh();

            choose.Click += (sender, args) =>
            {
                var dialog = new OpenFileDialog
                {
                    Title = "انتخاب تصویر رسید",
                    Filter = "تصویرها|*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.tif;*.tiff|همه فایل‌ها|*.*",
                    CheckFileExists = true,
                    Multiselect = false
                };
                if (dialog.ShowDialog(window) != true) return;
                try
                {
                    byte[] bytes = File.ReadAllBytes(dialog.FileName);
                    EvidenceAttachmentService.ValidateImage(dialog.FileName, bytes);
                    stagedImage = bytes;
                    stagedName = Path.GetFileName(dialog.FileName);
                    imageChanged = true;
                    removeImage = false;
                    refresh();
                }
                catch (Exception ex) { status.Text = ex.Message; }
            };
            remove.Click += (sender, args) =>
            {
                if (stagedImage == null) return;
                if (UiNotice.Show("تصویر رسید از این ردیف حذف شود؟ تا زدن «ذخیره تصویر»، حذف انجام نمی‌شود.", "حذف پیوست", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                stagedImage = null;
                stagedName = "";
                imageChanged = true;
                removeImage = true;
                refresh();
            };
            save.Click += (sender, args) =>
            {
                if (!imageChanged)
                {
                    status.Text = "تغییری برای ذخیره وجود ندارد.";
                    return;
                }
                try
                {
                    string backup = removeImage
                        ? EvidenceAttachmentService.RemoveReceiptImage(ownerType, ownerId)
                        : EvidenceAttachmentService.SaveReceiptImage(ownerType, ownerId, stagedName, stagedImage);
                    changed?.Invoke(!removeImage);
                    status.Text = "تصویر در پایگاه‌داده محلی ذخیره شد. پشتیبان: " + Path.GetFileName(backup);
                    current = removeImage ? null : EvidenceAttachmentService.GetAttachment(ownerType, ownerId, EvidenceAttachmentKind.Receipt);
                    imageChanged = false;
                    removeImage = false;
                    stagedImage = current?.ImageData;
                    stagedName = current?.OriginalFileName ?? "";
                    refresh();
                }
                catch (Exception ex) { status.Text = ex.Message; }
            };
            close.Click += (sender, args) => window.Close();
            window.ShowDialog();
        }

        private void OpenWeighbridgeSettlementEditor(string recordId)
        {
            try
            {
                WeighbridgeSettlementSession session = EvidenceAttachmentService.LoadSettlement(recordId);
                var rows = new ObservableCollection<WeighbridgeSettlementLine>(session.Lines);
                byte[] stagedImage = session.Image?.ImageData;
                string stagedName = session.Image?.OriginalFileName ?? "";
                bool imageChanged = false;
                bool removeImage = false;

                var window = new Window
                {
                    Title = "تصویر صافی و مقایسه وزن · " + session.ProductDisplay,
                    Owner = this,
                    Width = 1360,
                    Height = 850,
                    MinWidth = 1080,
                    MinHeight = 700,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    FlowDirection = FlowDirection.RightToLeft,
                    Background = new SolidColorBrush(Color.FromRgb(242, 246, 244))
                };
                var root = new Grid { Margin = new Thickness(12) };
                root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var header = new StackPanel { Margin = new Thickness(3, 0, 3, 8) };
                header.Children.Add(new TextBlock
                {
                    Text = "صافی اختیاری · " + session.EventDateFA + "، " + session.EventTime + " · " + session.AccountDisplay + " · " + session.ProductDisplay + " · باسکول " + NumberLabel(session.GrossWeightKg) + " کیلو",
                    FontSize = 16,
                    FontWeight = FontWeights.Bold,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = new SolidColorBrush(Color.FromRgb(27, 70, 54))
                });
                header.Children.Add(new TextBlock
                {
                    Text = "تصویر، ردیف‌های گزارش‌شده و نتیجهٔ مقایسه در پایگاه‌داده محلی نگهداری می‌شوند. OCR اختیاری روی همین رایانه اجرا می‌شود؛ هیچ تصویری ارسال نمی‌شود. هر ردیف OCR پیشنهادی و قابل ویرایش است.",
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0),
                    Foreground = new SolidColorBrush(Color.FromRgb(76, 92, 84))
                });
                Grid.SetRow(header, 0);
                root.Children.Add(header);

                var main = new Grid();
                main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.08, GridUnitType.Star) });
                main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0.92, GridUnitType.Star) });
                Grid.SetRow(main, 1);
                root.Children.Add(main);

                var top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(310) });
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Grid.SetRow(top, 0);
                main.Children.Add(top);

                var imagePanel = new Grid { Margin = new Thickness(0, 0, 8, 0) };
                imagePanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                imagePanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                imagePanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(86) });
                var preview = new Image { Stretch = Stretch.Uniform, MaxWidth = 275, MaxHeight = 270, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var emptyPreview = new TextBlock { Text = "تصویر صافی ثبت نشده است", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.Gray, FontSize = 16 };
                var previewOverlay = new Grid();
                previewOverlay.Children.Add(preview);
                previewOverlay.Children.Add(emptyPreview);
                var previewFrame = new Border
                {
                    Background = Brushes.White,
                    BorderBrush = new SolidColorBrush(Color.FromRgb(207, 220, 213)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(8),
                    Child = new ScrollViewer { Content = previewOverlay, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto }
                };
                Grid.SetRow(previewFrame, 0);
                imagePanel.Children.Add(previewFrame);
                var imageButtons = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
                var chooseImage = new Button { Content = "بارگذاری / جایگزینی عکس…", Margin = new Thickness(2), Padding = new Thickness(7, 4, 7, 4) };
                var removeImageButton = new Button { Content = "حذف عکس", Margin = new Thickness(2), Padding = new Thickness(7, 4, 7, 4) };
                var ocrButton = new Button { Content = "استخراج محلی OCR", Margin = new Thickness(2), Padding = new Thickness(7, 4, 7, 4) };
                imageButtons.Children.Add(chooseImage); imageButtons.Children.Add(removeImageButton); imageButtons.Children.Add(ocrButton);
                Grid.SetRow(imageButtons, 1);
                imagePanel.Children.Add(imageButtons);
                var rawOcrPreview = new TextBox
                {
                    IsReadOnly = true,
                    AcceptsReturn = true,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    FontSize = 11,
                    Margin = new Thickness(1, 4, 1, 0),
                    ToolTip = "متن خام OCR برای تطبیق با تصویر؛ پیشنهادها را در جدول ویرایش کنید."
                };
                rawOcrPreview.Text = string.Join(Environment.NewLine, session.Lines.Select(line => line.RawOcrText).Where(text => !string.IsNullOrWhiteSpace(text)));
                Grid.SetRow(rawOcrPreview, 2);
                imagePanel.Children.Add(rawOcrPreview);
                Grid.SetColumn(imagePanel, 0);
                top.Children.Add(imagePanel);

                var entryPanel = new DockPanel { Margin = new Thickness(8, 0, 0, 0), LastChildFill = true };
                var entryToolbar = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
                var entryButtons = new WrapPanel();
                var addLine = new Button { Content = "＋ ردیف دستی", Margin = new Thickness(2), Padding = new Thickness(9, 4, 9, 4) };
                var removeLine = new Button { Content = "حذف ردیف انتخابی", Margin = new Thickness(2), Padding = new Thickness(9, 4, 9, 4) };
                entryButtons.Children.Add(addLine); entryButtons.Children.Add(removeLine);
                entryToolbar.Children.Add(entryButtons);
                entryToolbar.Children.Add(new TextBlock { Text = "درجه/بار، بسته‌بندی، تعداد، وزن (کیلو) و فی را بازبینی کنید؛ OCR ردیف‌ها را ذخیره نمی‌کند.", TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(76, 92, 84)), Margin = new Thickness(3, 2, 3, 4) });
                DockPanel.SetDock(entryToolbar, Dock.Top);
                entryPanel.Children.Add(entryToolbar);
                var linesGrid = new DataGrid
                {
                    ItemsSource = rows,
                    AutoGenerateColumns = false,
                    CanUserAddRows = false,
                    CanUserDeleteRows = false,
                    IsReadOnly = false,
                    RowHeight = 34,
                    MinHeight = 170,
                    HeadersVisibility = DataGridHeadersVisibility.Column,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                };
                linesGrid.Columns.Add(new DataGridTextColumn { Header = "درجه / نام بار", Binding = new Binding("Grade") { UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = new DataGridLength(1.25, DataGridLengthUnitType.Star), MinWidth = 110 });
                linesGrid.Columns.Add(new DataGridTextColumn { Header = "بسته‌بندی", Binding = new Binding("Packaging") { UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 90 });
                linesGrid.Columns.Add(SettlementNumberColumn("تعداد", "Quantity", 76));
                linesGrid.Columns.Add(SettlementNumberColumn("وزن kg", "WeightKg", 92));
                linesGrid.Columns.Add(SettlementNumberColumn("فی", "Price", 100));
                linesGrid.Columns.Add(new DataGridTextColumn { Header = "متن OCR", Binding = new Binding("RawOcrText"), IsReadOnly = true, Width = new DataGridLength(1.3, DataGridLengthUnitType.Star), MinWidth = 120 });
                DockPanel.SetDock(linesGrid, Dock.Bottom);
                entryPanel.Children.Add(linesGrid);
                Grid.SetColumn(entryPanel, 1);
                top.Children.Add(entryPanel);

                var bottom = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
                bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Grid.SetRow(bottom, 1);
                main.Children.Add(bottom);

                var comparisonPanel = new DockPanel { Margin = new Thickness(0, 0, 8, 0) };
                var comparisonHeader = new StackPanel { Margin = new Thickness(2, 0, 2, 4) };
                var comparisonSummary = new TextBlock { FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(31, 73, 56)) };
                var comparisonNote = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(83, 94, 88)), Margin = new Thickness(0, 3, 0, 4) };
                comparisonHeader.Children.Add(comparisonSummary); comparisonHeader.Children.Add(comparisonNote);
                DockPanel.SetDock(comparisonHeader, Dock.Top);
                comparisonPanel.Children.Add(comparisonHeader);
                var chartItems = new ItemsControl { ItemTemplate = ComparisonChartTemplate() };
                var chartScroll = new ScrollViewer { Content = chartItems, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
                comparisonPanel.Children.Add(chartScroll);
                Grid.SetColumn(comparisonPanel, 0);
                bottom.Children.Add(comparisonPanel);

                var boundaryPanel = new DockPanel { Margin = new Thickness(8, 0, 0, 0) };
                var boundaryTitle = new TextBlock { Text = "کنترل ظرفیت تجمعی بر اساس فی", FontWeight = FontWeights.Bold, Margin = new Thickness(3, 1, 3, 6), Foreground = new SolidColorBrush(Color.FromRgb(31, 73, 56)) };
                DockPanel.SetDock(boundaryTitle, Dock.Top);
                boundaryPanel.Children.Add(boundaryTitle);
                var boundaryGrid = new DataGrid
                {
                    AutoGenerateColumns = false,
                    IsReadOnly = true,
                    CanUserAddRows = false,
                    CanUserDeleteRows = false,
                    RowHeight = 34,
                    HeadersVisibility = DataGridHeadersVisibility.Column,
                    MinHeight = 130,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                };
                boundaryGrid.Columns.Add(new DataGridTextColumn { Header = "فی مرز", Binding = new Binding("PriceLabel"), Width = new DataGridLength(0.75, DataGridLengthUnitType.Star), MinWidth = 68 });
                boundaryGrid.Columns.Add(new DataGridTextColumn { Header = "وزن گزارش تا مرز", Binding = new Binding("AssignedLabel"), Width = new DataGridLength(1.1, DataGridLengthUnitType.Star), MinWidth = 86 });
                boundaryGrid.Columns.Add(new DataGridTextColumn { Header = "ظرفیت ارزان‌تر", Binding = new Binding("CapacityLabel"), Width = new DataGridLength(1.1, DataGridLengthUnitType.Star), MinWidth = 86 });
                boundaryGrid.Columns.Add(new DataGridTextColumn { Header = "مازاد", Binding = new Binding("ExcessLabel"), Width = new DataGridLength(.75, DataGridLengthUnitType.Star), MinWidth = 60 });
                var boundaryStyle = new Style(typeof(DataGridRow));
                var exceededTrigger = new DataTrigger { Binding = new Binding("IsOverCapacity"), Value = true };
                exceededTrigger.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(255, 226, 224))));
                exceededTrigger.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(Color.FromRgb(145, 38, 35))));
                boundaryStyle.Triggers.Add(exceededTrigger);
                boundaryGrid.RowStyle = boundaryStyle;
                boundaryPanel.Children.Add(boundaryGrid);
                Grid.SetColumn(boundaryPanel, 1);
                bottom.Children.Add(boundaryPanel);

                var footer = new DockPanel { Margin = new Thickness(3, 8, 3, 0) };
                var saveButton = new Button { Content = "ذخیرهٔ ردیف‌ها و تصویر اختیاری", MinWidth = 220, Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(3), Background = new SolidColorBrush(Color.FromRgb(25, 103, 72)), Foreground = Brushes.White };
                var closeButton = new Button { Content = "بستن", MinWidth = 90, Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(3) };
                var status = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 2, 8, 2), Foreground = new SolidColorBrush(Color.FromRgb(76, 92, 84)) };
                var footerButtons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
                footerButtons.Children.Add(saveButton); footerButtons.Children.Add(closeButton);
                DockPanel.SetDock(footerButtons, Dock.Left);
                footer.Children.Add(footerButtons); footer.Children.Add(status);
                Grid.SetRow(footer, 2);
                root.Children.Add(footer);
                window.Content = root;

                Action refreshImage = () =>
                {
                    preview.Source = stagedImage == null ? null : BitmapSourceFromBytes(stagedImage);
                    emptyPreview.Visibility = stagedImage == null ? Visibility.Visible : Visibility.Collapsed;
                    removeImageButton.IsEnabled = stagedImage != null;
                    ocrButton.IsEnabled = stagedImage != null;
                };

                void UpdateComparison()
                {
                    SettlementReconciliationResult result = SettlementReconciliation.Analyze(
                        session.InvoiceLines,
                        rows.Select(line => line.ToComparisonLine()),
                        session.GrossWeightKg);
                    decimal maximum = result.Lines.SelectMany(line => new[] { line.InvoiceWeightKg, line.SettlementWeightKg }).DefaultIfEmpty(0m).Max();
                    if (maximum <= 0m) maximum = 1m;
                    chartItems.ItemsSource = result.Lines.Select(line => new SettlementComparisonVisualRow
                    {
                        Caption = line.Grade + " · " + line.Packaging + " · فی " + NumberLabel(line.Price),
                        InvoiceWeightKg = line.InvoiceWeightKg,
                        SettlementWeightKg = line.SettlementWeightKg,
                        ChartMaximum = maximum,
                        InvoiceWeightLabel = NumberLabel(line.InvoiceWeightKg) + " kg",
                        SettlementWeightLabel = NumberLabel(line.SettlementWeightKg) + " kg",
                        DifferenceLabel = "اختلاف: " + SignedNumberLabel(line.WeightDifferenceKg) + " kg · تعداد: " + SignedNumberLabel(line.QuantityDifference)
                    }).ToList();
                    boundaryGrid.ItemsSource = result.PriceBoundaries.Select(boundary => new PriceBoundaryViewRow
                    {
                        PriceLabel = NumberLabel(boundary.Price),
                        AssignedLabel = NumberLabel(boundary.AssignedAtOrBelowKg),
                        CapacityLabel = NumberLabel(boundary.CheaperGradeCapacityKg),
                        ExcessLabel = NumberLabel(boundary.ExcessKg),
                        IsOverCapacity = boundary.IsOverCapacity
                    }).ToList();
                    comparisonSummary.Text = "فاکتور: " + NumberLabel(result.InvoiceWeightKg) + " kg  |  صافی: " + NumberLabel(result.SettlementWeightKg) + " kg  |  اختلاف: " + SignedNumberLabel(result.TotalWeightDifferenceKg) + " kg";
                    if (result.HasInvoicePriceCapacity)
                    {
                        comparisonNote.Text = result.HasPriceBoundaryExcess
                            ? "هشدار قرمز: وزن تخصیص‌یافته در قیمت‌های مساوی یا پایین‌تر از مرز از ظرفیت تجمعی همان‌قیمت/درجه‌های ارزان‌تر بیشتر است. ثبت کالا در قیمت بالاتر مجاز است."
                            : "هر مرز قیمت با ظرفیت تجمعی درجه‌های هم‌قیمت یا ارزان‌تر سنجیده می‌شود؛ تخصیص در ردهٔ گران‌تر به‌تنهایی خطا نیست.";
                    }
                    else
                    {
                        comparisonNote.Text = result.ExceedsFallbackCapacity
                            ? "هشدار قرمز: وزن گزارش صافی از وزن کل باسکول بیشتر است. چون فاکتور پیوندخورده در دسترس نیست، سقف باسکول فقط یک مقایسهٔ کل و تقریبی است؛ مرز قیمت/درجه قابل محاسبه نیست."
                            : "فاکتور پیوندخورده‌ای برای ظرفیت درجه/قیمت پیدا نشد؛ فعلاً فقط وزن کل صافی با وزن ناخالص باسکول مقایسه می‌شود. برای ظرفیت دقیق‌تر، فاکتور و پیوند قلم را بررسی کنید.";
                        boundaryGrid.ItemsSource = new[] { new PriceBoundaryViewRow
                        {
                            PriceLabel = "—",
                            AssignedLabel = NumberLabel(result.SettlementWeightKg),
                            CapacityLabel = NumberLabel(result.FallbackCapacityKg ?? 0m) + " (کل)",
                            ExcessLabel = NumberLabel(result.FallbackExcessKg),
                            IsOverCapacity = result.ExceedsFallbackCapacity
                        } };
                    }
                }

                linesGrid.CellEditEnding += (sender, args) => Dispatcher.BeginInvoke(new Action(UpdateComparison), System.Windows.Threading.DispatcherPriority.Background);
                linesGrid.SelectionChanged += (sender, args) => removeLine.IsEnabled = linesGrid.SelectedItem != null;
                addLine.Click += (sender, args) =>
                {
                    var line = new WeighbridgeSettlementLine { Grade = "", Packaging = "", Quantity = 0m, WeightKg = 0m, Price = 0m, RawOcrText = "" };
                    rows.Add(line);
                    linesGrid.SelectedItem = line;
                    linesGrid.ScrollIntoView(line);
                    UpdateComparison();
                };
                removeLine.Click += (sender, args) =>
                {
                    if (linesGrid.SelectedItem is WeighbridgeSettlementLine selected) rows.Remove(selected);
                    UpdateComparison();
                };
                removeLine.IsEnabled = false;
                chooseImage.Click += (sender, args) =>
                {
                    var dialog = new OpenFileDialog
                    {
                        Title = "انتخاب تصویر صافی",
                        Filter = "تصویرها|*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.tif;*.tiff|همه فایل‌ها|*.*",
                        CheckFileExists = true,
                        Multiselect = false
                    };
                    if (dialog.ShowDialog(window) != true) return;
                    try
                    {
                        byte[] bytes = File.ReadAllBytes(dialog.FileName);
                        EvidenceAttachmentService.ValidateImage(dialog.FileName, bytes);
                        stagedImage = bytes;
                        stagedName = Path.GetFileName(dialog.FileName);
                        imageChanged = true;
                        removeImage = false;
                        rawOcrPreview.Clear();
                        refreshImage();
                        status.Text = "تصویر آماده است؛ پس از بازبینی ردیف‌ها با دکمهٔ ذخیره ثبت می‌شود.";
                    }
                    catch (Exception ex) { status.Text = ex.Message; }
                };
                removeImageButton.Click += (sender, args) =>
                {
                    if (stagedImage == null) return;
                    if (UiNotice.Show("تصویر صافی حذف شود؟ حذف تا زمان ذخیره اعمال نمی‌شود.", "حذف تصویر صافی", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    stagedImage = null;
                    stagedName = "";
                    imageChanged = true;
                    removeImage = true;
                    refreshImage();
                    status.Text = "حذف تصویر آماده است؛ برای ثبت، تغییرات را ذخیره کنید.";
                };
                ocrButton.Click += async (sender, args) =>
                {
                    if (stagedImage == null) { status.Text = "ابتدا تصویر صافی را بارگذاری کنید."; return; }
                    if (rows.Count > 0 && UiNotice.Show("استخراج OCR، ردیف‌های فعلی جدول را با پیشنهادهای تازه جایگزین می‌کند؛ هنوز چیزی ذخیره نمی‌شود. ادامه؟", "بازبینی OCR محلی", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    byte[] imageCopy = stagedImage.ToArray();
                    string imageName = stagedName;
                    root.IsEnabled = false;
                    status.Text = "OCR محلی در حال اجراست؛ تصویر در همین رایانه پردازش می‌شود…";
                    try
                    {
                        LocalSettlementOcrResult result = await Task.Run(() => LocalSettlementOcrService.Recognize(imageCopy, imageName));
                        rawOcrPreview.Text = result.RecognizedText;
                        if (result.Proposals.Count == 0)
                        {
                            status.Text = "متنی برای ساخت ردیف ساخت‌یافته پیدا نشد؛ متن خام در کادر زیر نمایش داده شد و می‌توانید ردیف‌ها را دستی وارد کنید.";
                            return;
                        }
                        rows.Clear();
                        foreach (SettlementOcrProposal proposal in result.Proposals)
                            rows.Add(new WeighbridgeSettlementLine
                            {
                                Grade = proposal.Grade,
                                Packaging = proposal.Packaging,
                                Quantity = proposal.Quantity,
                                WeightKg = proposal.WeightKg,
                                Price = proposal.Price,
                                RawOcrText = proposal.RawText
                            });
                        linesGrid.Items.Refresh();
                        UpdateComparison();
                        status.Text = "" + result.Proposals.Count.ToString(CultureInfo.InvariantCulture) + " ردیف پیشنهادی از OCR محلی (" + result.Languages + ") ساخته شد. عددهای سه‌گانه به‌ترتیب تعداد/وزن/فی پیشنهاد شده‌اند؛ همه را با تصویر تطبیق دهید و اصلاح کنید.";
                    }
                    catch (Exception ex) { status.Text = ex.Message; }
                    finally { root.IsEnabled = true; }
                };
                saveButton.Click += async (sender, args) =>
                {
                    try
                    {
                        if (!CommitGrid(linesGrid)) throw new ArgumentException("مقادیر نامعتبر جدول را اصلاح کنید.");
                        List<WeighbridgeSettlementLine> copy = rows.ToList();
                        root.IsEnabled = false;
                        status.Text = "در حال ذخیره ردیف‌های صافی و پیوست محلی…";
                        string backup = await Task.Run(() => EvidenceAttachmentService.SaveSettlement(
                            session, copy, imageChanged, stagedName, stagedImage, removeImage));
                        session = EvidenceAttachmentService.LoadSettlement(recordId);
                        rows.Clear();
                        foreach (WeighbridgeSettlementLine line in session.Lines) rows.Add(line);
                        rawOcrPreview.Text = string.Join(Environment.NewLine, session.Lines.Select(line => line.RawOcrText).Where(text => !string.IsNullOrWhiteSpace(text)));
                        stagedImage = session.Image?.ImageData;
                        stagedName = session.Image?.OriginalFileName ?? "";
                        imageChanged = false;
                        removeImage = false;
                        UpdateComparison();
                        refreshImage();
                        status.Text = "ذخیره شد. پشتیبان: " + Path.GetFileName(backup) + " · تصویر همچنان اختیاری است.";
                    }
                    catch (Exception ex) { status.Text = ex.Message; }
                    finally { root.IsEnabled = true; }
                };
                closeButton.Click += (sender, args) => window.Close();

                refreshImage();
                UpdateComparison();
                window.Content = root;
                window.ShowDialog();
            }
            catch (Exception ex) { UiNotice.Show(ex.Message, "صافی باسکول"); }
        }

        private static DataGridTextColumn SettlementNumberColumn(string header, string property, double width)
        {
            var binding = new Binding(property)
            {
                Converter = new LocalizedNumberConverter(),
                UpdateSourceTrigger = UpdateSourceTrigger.LostFocus,
                ValidatesOnExceptions = true
            };
            binding.ValidationRules.Add(new LocalizedNumberValidationRule());
            return new DataGridTextColumn { Header = header, Binding = binding, Width = new DataGridLength(width), MinWidth = Math.Max(65, width - 18) };
        }

        private static DataTemplate ComparisonChartTemplate()
        {
            var template = new DataTemplate(typeof(SettlementComparisonVisualRow));
            var outer = new FrameworkElementFactory(typeof(StackPanel));
            outer.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 2, 2, 5));
            var caption = new FrameworkElementFactory(typeof(TextBlock));
            caption.SetBinding(TextBlock.TextProperty, new Binding("Caption"));
            caption.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            outer.AppendChild(caption);
            outer.AppendChild(ComparisonBarRow("فاکتور", "InvoiceWeightKg", "InvoiceWeightLabel", Color.FromRgb(51, 112, 174)));
            outer.AppendChild(ComparisonBarRow("صافی", "SettlementWeightKg", "SettlementWeightLabel", Color.FromRgb(44, 145, 103)));
            var difference = new FrameworkElementFactory(typeof(TextBlock));
            difference.SetBinding(TextBlock.TextProperty, new Binding("DifferenceLabel"));
            difference.SetValue(TextBlock.FontSizeProperty, 11d);
            difference.SetValue(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromRgb(88, 96, 91)));
            difference.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 1, 2, 0));
            outer.AppendChild(difference);
            template.VisualTree = outer;
            return template;
        }

        private static FrameworkElementFactory ComparisonBarRow(string title, string valueProperty, string labelProperty, Color color)
        {
            var row = new FrameworkElementFactory(typeof(StackPanel));
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            row.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 1, 2, 1));
            var label = new FrameworkElementFactory(typeof(TextBlock));
            label.SetValue(TextBlock.TextProperty, title);
            label.SetValue(FrameworkElement.WidthProperty, 50d);
            label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            row.AppendChild(label);
            var bar = new FrameworkElementFactory(typeof(ProgressBar));
            bar.SetValue(FrameworkElement.WidthProperty, 170d);
            bar.SetValue(FrameworkElement.HeightProperty, 12d);
            bar.SetValue(ProgressBar.MinimumProperty, 0d);
            bar.SetBinding(ProgressBar.MaximumProperty, new Binding("ChartMaximum"));
            bar.SetBinding(ProgressBar.ValueProperty, new Binding(valueProperty));
            bar.SetValue(Control.ForegroundProperty, new SolidColorBrush(color));
            bar.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            row.AppendChild(bar);
            var value = new FrameworkElementFactory(typeof(TextBlock));
            value.SetBinding(TextBlock.TextProperty, new Binding(labelProperty));
            value.SetValue(FrameworkElement.MarginProperty, new Thickness(5, 0, 2, 0));
            value.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            row.AppendChild(value);
            return row;
        }

        private static string NumberLabel(decimal value) => PersianText.Digits(value.ToString("#,0.###", CultureInfo.InvariantCulture));
        private static string SignedNumberLabel(decimal value)
        {
            string format = value > 0m ? "+#,0.###" : "#,0.###";
            return PersianText.Digits(value.ToString(format, CultureInfo.InvariantCulture));
        }

        private sealed class SettlementComparisonVisualRow
        {
            public string Caption { get; set; }
            public decimal InvoiceWeightKg { get; set; }
            public decimal SettlementWeightKg { get; set; }
            public decimal ChartMaximum { get; set; }
            public string InvoiceWeightLabel { get; set; }
            public string SettlementWeightLabel { get; set; }
            public string DifferenceLabel { get; set; }
        }

        private sealed class PriceBoundaryViewRow
        {
            public string PriceLabel { get; set; }
            public string AssignedLabel { get; set; }
            public string CapacityLabel { get; set; }
            public string ExcessLabel { get; set; }
            public bool IsOverCapacity { get; set; }
        }

        private static BitmapImage BitmapSourceFromBytes(byte[] bytes)
        {
            var image = new BitmapImage();
            using (var stream = new MemoryStream(bytes, false))
            {
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
            }
            return image;
        }
    }
}

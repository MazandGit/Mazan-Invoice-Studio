using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public sealed class BankTransactionColumnMapping
    {
        public string SourceHeader { get; set; } = "";
        public string TargetKey { get; set; } = BankTransactionImportWizard.ExtraFieldKey;
    }

    public sealed class BankTransactionMappingTarget
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
    }

    /// <summary>A two-step, review-first importer for ordinary bank statement files.</summary>
    public sealed class BankTransactionImportWindow : Window
    {
        private readonly string filePath;
        private readonly ComboBox sheetBox;
        private readonly TextBox headerRowBox;
        private readonly ComboBox currencyBox;
        private readonly ComboBox delimiterBox;
        private readonly ComboBox encodingBox;
        private readonly ComboBox numberFormatBox;
        private readonly DataGrid mappingGrid;
        private readonly DataGrid previewGrid;
        private readonly TextBlock statusText;
        private readonly Button previewButton;
        private readonly Button stageButton;
        private readonly Button batchPreviewButton;
        private readonly Button removeStageButton;
        private readonly Button clearStagesButton;
        private readonly Button importButton;
        private readonly ListBox stagedSheets;
        private readonly ObservableCollection<string> stagedSheetLabels = new ObservableCollection<string>();
        private readonly List<BankTransactionImportPlan> stagedPlans = new List<BankTransactionImportPlan>();
        private readonly TabControl tabs;
        private List<BankTransactionColumnMapping> mappingRows = new List<BankTransactionColumnMapping>();
        private string mappingSignature = "";
        private BankTransactionImportPlan plan;
        private BankTransactionImportPlan batchPlan;

        private sealed class DelimiterChoice
        {
            public char Character { get; private set; }
            public string Label { get; private set; }
            public DelimiterChoice(char character, string label) { Character = character; Label = label; }
            public override string ToString() => Label;
        }

        private sealed class EncodingChoice
        {
            public string Name { get; private set; }
            public string Label { get; private set; }
            public EncodingChoice(string name, string label) { Name = name; Label = label; }
            public override string ToString() => Label;
        }

        public BankTransactionImportResult Result { get; private set; }

        public BankTransactionImportWindow(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath)) throw new ArgumentException("فایل ورودی مشخص نشده است.", nameof(sourcePath));
            filePath = Path.GetFullPath(sourcePath);
            if (!File.Exists(filePath)) throw new FileNotFoundException("فایل انتخاب‌شده پیدا نشد.", filePath);

            Title = "واردسازی تراکنش بانکی · پیش‌نمایش و تأیید";
            Width = 1180;
            Height = 800;
            MinWidth = 900;
            MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            FlowDirection = FlowDirection.RightToLeft;
            Background = new SolidColorBrush(Color.FromRgb(247, 249, 248));

            var root = new Grid { Margin = new Thickness(12) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var settings = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            var fileLabel = new TextBlock
            {
                Text = "فایل: " + Path.GetFileName(filePath),
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(3, 0, 3, 8)
            };
            settings.Children.Add(fileLabel);

            var options = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            options.Children.Add(FieldLabel("شیت"));
            sheetBox = new ComboBox { MinWidth = 165, Margin = new Thickness(2, 2, 10, 2) };
            string[] sheets = CatalogWorkbook.Worksheets(filePath);
            if (sheets.Length == 0)
            {
                sheetBox.Items.Add("—");
                sheetBox.SelectedIndex = 0;
                sheetBox.IsEnabled = false;
            }
            else
            {
                foreach (string sheet in sheets) sheetBox.Items.Add(sheet);
                sheetBox.SelectedIndex = 0;
            }
            options.Children.Add(sheetBox);
            options.Children.Add(FieldLabel("ردیف سرستون"));
            headerRowBox = new TextBox { Width = 78, Margin = new Thickness(2, 2, 10, 2), FlowDirection = FlowDirection.LeftToRight };
            headerRowBox.Text = PersianText.Digits(BankTransactionImportWizard.DetectHeaderRow(filePath, SelectedSheet()).ToString(CultureInfo.InvariantCulture));
            options.Children.Add(headerRowBox);
            options.Children.Add(FieldLabel("واحد پول"));
            currencyBox = new ComboBox { MinWidth = 115, Margin = new Thickness(2, 2, 10, 2) };
            currencyBox.Items.Add("نامشخص");
            currencyBox.Items.Add("تومان");
            currencyBox.Items.Add("ریال");
            currencyBox.SelectedIndex = 0;
            options.Children.Add(currencyBox);
            options.Children.Add(FieldLabel("جداکنندهٔ فایل متنی"));
            delimiterBox = new ComboBox { MinWidth = 150, Margin = new Thickness(2, 2, 10, 2) };
            delimiterBox.Items.Add(new DelimiterChoice(',', "کاما (,)"));
            delimiterBox.Items.Add(new DelimiterChoice(';', "نقطه‌ویرگول (;)"));
            delimiterBox.Items.Add(new DelimiterChoice('\t', "تب (Tab)"));
            string fileExtension = Path.GetExtension(filePath);
            bool isDelimitedText = new[] { ".csv", ".tsv", ".txt" }.Contains(fileExtension, StringComparer.OrdinalIgnoreCase);
            delimiterBox.SelectedIndex = string.Equals(fileExtension, ".tsv", StringComparison.OrdinalIgnoreCase) ? 2 : 0;
            delimiterBox.IsEnabled = isDelimitedText;
            delimiterBox.ToolTip = isDelimitedText
                ? "برای CSV، TSV یا TXT؛ در فایل XLSX ستون‌ها از خود شیت خوانده می‌شوند و جداکننده کاربرد ندارد."
                : "فقط فایل‌های متنی جداشده (CSV، TSV، TXT) جداکننده دارند؛ فایل XLSX ساختار ستون واقعی دارد.";
            options.Children.Add(delimiterBox);
            options.Children.Add(FieldLabel("کدگذاری فایل متنی"));
            encodingBox = new ComboBox { MinWidth = 150, Margin = new Thickness(2, 2, 10, 2) };
            encodingBox.Items.Add(new EncodingChoice("utf-8", "UTF-8"));
            encodingBox.Items.Add(new EncodingChoice("windows-1256", "فارسی · Windows-1256"));
            encodingBox.SelectedIndex = 0;
            encodingBox.IsEnabled = isDelimitedText;
            encodingBox.ToolTip = delimiterBox.ToolTip;
            options.Children.Add(encodingBox);
            options.Children.Add(FieldLabel("قالب عدد"));
            numberFormatBox = new ComboBox { MinWidth = 190, Margin = new Thickness(2, 2, 10, 2) };
            numberFormatBox.Items.Add("فارسی/انگلیسی · ممیز نقطه");
            numberFormatBox.Items.Add("اروپایی · 1.234,56");
            numberFormatBox.SelectedIndex = 0;
            options.Children.Add(numberFormatBox);
            previewButton = new Button { Content = "خواندن و ساخت پیش‌نمایش", MinWidth = 170, Margin = new Thickness(4) };
            options.Children.Add(previewButton);
            settings.Children.Add(options);

            var info = new TextBlock
            {
                Text = "برای فایل متنی CSV/TSV/TXT جداکنندهٔ کاما، نقطه‌ویرگول یا تب و کدگذاری UTF-8 یا Windows-1256 را انتخاب کنید؛ فایل XLSX ستون‌های واقعی دارد و جداکننده برای آن کاربرد ندارد. قالب اعداد اروپایی (1.234,56) نیز قابل انتخاب است. ردیف‌های ناقص هم وارد دفتر مستقل می‌شوند؛ مقدار نامعلوم خالی می‌ماند و «ناقص» از وضعیت تأیید جداست. ستون‌های بدون مقصد در شرح نگهداری می‌شوند. هیچ پرداخت فاکتوری ساخته نمی‌شود.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(65, 87, 78)),
                Margin = new Thickness(3, 4, 3, 0)
            };
            settings.Children.Add(info);
            Grid.SetRow(settings, 0);
            root.Children.Add(settings);

            tabs = new TabControl { Margin = new Thickness(0, 2, 0, 8) };
            mappingGrid = CreateMappingGrid();
            previewGrid = new DataGrid
            {
                Name = "BankStatementPreviewGrid",
                AutoGenerateColumns = true,
                IsReadOnly = true,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Single,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                RowHeight = 36,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            tabs.Items.Add(new TabItem { Header = "نگاشت ستون‌های فایل", Content = mappingGrid });
            tabs.Items.Add(new TabItem { Header = "پیش‌نمایش ردیف‌ها", Content = previewGrid });
            Grid.SetRow(tabs, 1);
            root.Children.Add(tabs);

            var batchPanel = new DockPanel { Margin = new Thickness(3, 0, 3, 6) };
            var batchActions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            stageButton = new Button { Content = "افزودن شیتِ پیش‌نمایش‌شده به صف", MinWidth = 220, Margin = new Thickness(3), IsEnabled = false };
            batchPreviewButton = new Button { Content = "پیش‌نمایش کل صف", MinWidth = 130, Margin = new Thickness(3), IsEnabled = false };
            removeStageButton = new Button { Content = "حذف شیت منتخب", Margin = new Thickness(3), IsEnabled = false };
            clearStagesButton = new Button { Content = "پاک‌کردن صف", Margin = new Thickness(3), IsEnabled = false };
            batchActions.Children.Add(stageButton);
            batchActions.Children.Add(batchPreviewButton);
            batchActions.Children.Add(removeStageButton);
            batchActions.Children.Add(clearStagesButton);
            DockPanel.SetDock(batchActions, Dock.Top);
            batchPanel.Children.Add(batchActions);
            stagedSheets = new ListBox { ItemsSource = stagedSheetLabels, MinHeight = 34, MaxHeight = 76, Margin = new Thickness(3, 2, 3, 0), ToolTip = "هر شیت پس از نگاشت و بازبینی مستقل به این صف افزوده می‌شود؛ ثبت کل صف یکجا انجام می‌شود." };
            DockPanel.SetDock(stagedSheets, Dock.Bottom);
            batchPanel.Children.Add(stagedSheets);
            Grid.SetRow(batchPanel, 2);
            root.Children.Add(batchPanel);

            statusText = new TextBlock
            {
                Text = "ابتدا نگاشت ستون‌ها را بررسی و پیش‌نمایش بسازید؛ سپس شیت را به صف بیفزایید.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(3, 0, 3, 8),
                Foreground = new SolidColorBrush(Color.FromRgb(54, 75, 66))
            };
            Grid.SetRow(statusText, 3);
            root.Children.Add(statusText);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            importButton = new Button { Content = "ثبت امن کل صف در دفتر", MinWidth = 180, Margin = new Thickness(3), IsEnabled = false };
            var closeButton = new Button { Content = "بستن", MinWidth = 90, Margin = new Thickness(3), IsCancel = true };
            buttons.Children.Add(importButton);
            buttons.Children.Add(closeButton);
            Grid.SetRow(buttons, 4);
            root.Children.Add(buttons);
            Content = root;

            sheetBox.SelectionChanged += (sender, args) =>
            {
                if (!sheetBox.IsEnabled) return;
                try
                {
                    headerRowBox.Text = PersianText.Digits(BankTransactionImportWizard.DetectHeaderRow(filePath, SelectedSheet()).ToString(CultureInfo.InvariantCulture));
                    mappingSignature = "";
                    mappingRows.Clear();
                    mappingGrid.ItemsSource = null;
                    previewGrid.ItemsSource = null;
                    plan = null;
                    stageButton.IsEnabled = false;
                    importButton.IsEnabled = batchPlan != null && batchPlan.NewRows > 0;
                }
                catch (Exception ex) { statusText.Text = "تشخیص سرستون انجام نشد؛ ردیف را دستی وارد کنید. " + ex.Message; }
            };
            Action invalidatePreview = () =>
            {
                plan = null;
                previewGrid.ItemsSource = null;
                stageButton.IsEnabled = false;
                importButton.IsEnabled = batchPlan != null && batchPlan.NewRows > 0;
                statusText.Text = "تنظیمات یا نگاشت شیت جاری تغییر کرد؛ برای افزودن آن به صف، پیش‌نمایش تازه بسازید.";
            };
            headerRowBox.TextChanged += (sender, args) => invalidatePreview();
            currencyBox.SelectionChanged += (sender, args) => invalidatePreview();
            delimiterBox.SelectionChanged += (sender, args) => invalidatePreview();
            encodingBox.SelectionChanged += (sender, args) => invalidatePreview();
            numberFormatBox.SelectionChanged += (sender, args) => invalidatePreview();
            mappingGrid.CellEditEnding += (sender, args) => invalidatePreview();
            previewButton.Click += (sender, args) => BuildPreview();
            stageButton.Click += (sender, args) => StageCurrentSheet();
            batchPreviewButton.Click += (sender, args) => BuildBatchPreview();
            removeStageButton.Click += (sender, args) => RemoveStagedSheet();
            clearStagesButton.Click += (sender, args) => ClearStagedSheets();
            stagedSheets.SelectionChanged += (sender, args) => removeStageButton.IsEnabled = stagedSheets.SelectedIndex >= 0;
            importButton.Click += (sender, args) => ImportRows();
        }

        private static TextBlock FieldLabel(string text)
        {
            return new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 2, 2, 2) };
        }

        private DataGrid CreateMappingGrid()
        {
            var grid = new DataGrid
            {
                Name = "BankStatementMappingGrid",
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Single,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                RowHeight = 34,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Margin = new Thickness(2)
            };
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "سرستون مبدأ",
                Binding = new Binding(nameof(BankTransactionColumnMapping.SourceHeader)),
                IsReadOnly = true,
                Width = new DataGridLength(1, DataGridLengthUnitType.Star),
                MinWidth = 220
            });
            var targets = BankTransactionImportWizard.MappingTargets
                .Select(pair => new BankTransactionMappingTarget { Key = pair.Key, Label = pair.Value }).ToArray();
            grid.Columns.Add(new DataGridComboBoxColumn
            {
                Header = "مقصد / نگهداری در توضیحات",
                ItemsSource = targets,
                DisplayMemberPath = nameof(BankTransactionMappingTarget.Label),
                SelectedValuePath = nameof(BankTransactionMappingTarget.Key),
                SelectedValueBinding = new Binding(nameof(BankTransactionColumnMapping.TargetKey))
                {
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                },
                Width = new DataGridLength(340),
                MinWidth = 260
            });
            return grid;
        }

        private string SelectedSheet()
        {
            return sheetBox?.IsEnabled == true ? Convert.ToString(sheetBox.SelectedItem, CultureInfo.InvariantCulture) : null;
        }

        private void BuildPreview()
        {
            stageButton.IsEnabled = false;
            plan = null;
            try
            {
                string headerText = AsciiDigits(headerRowBox.Text.Trim());
                if (!int.TryParse(headerText, NumberStyles.None, CultureInfo.InvariantCulture, out int headerRow) || headerRow < 1 || headerRow > 20001)
                    throw new FormatException("ردیف سرستون باید عددی بین ۱ تا ۲۰۰۰۱ باشد.");
                string sheet = SelectedSheet();
                char delimiter = (delimiterBox.SelectedItem as DelimiterChoice)?.Character ?? ',';
                string encoding = (encodingBox.SelectedItem as EncodingChoice)?.Name ?? "utf-8";
                DataTable source = CatalogWorkbook.Read(filePath, sheet, delimiter: delimiter, encoding: encoding,
                    header: true, skipRows: headerRow - 1, evaluateFormulas: true);
                if (source.Rows.Count == 0) throw new FormatException("در فایل، ردیف داده‌ای پس از سرستون پیدا نشد.");

                string signature = filePath + "|" + (sheet ?? "") + "|" + headerRow.ToString(CultureInfo.InvariantCulture) + "|" +
                    string.Join("|", source.Columns.Cast<DataColumn>().Select(column => column.ColumnName));
                bool sameMappingSource = string.Equals(signature, mappingSignature, StringComparison.Ordinal) &&
                    mappingRows.Count == source.Columns.Count && mappingRows.Select((row, index) => row.SourceHeader == source.Columns[index].ColumnName).All(value => value);
                if (!sameMappingSource)
                {
                    Dictionary<string, string> suggested = BankTransactionImportWizard.SuggestMapping(source);
                    mappingRows = source.Columns.Cast<DataColumn>().Select(column => new BankTransactionColumnMapping
                    {
                        SourceHeader = column.ColumnName,
                        TargetKey = suggested.TryGetValue(column.ColumnName, out string key) ? key : BankTransactionImportWizard.ExtraFieldKey
                    }).ToList();
                    mappingGrid.ItemsSource = mappingRows;
                    mappingSignature = signature;
                    tabs.SelectedIndex = 0;
                }
                else
                {
                    mappingGrid.CommitEdit(DataGridEditingUnit.Cell, true);
                    mappingGrid.CommitEdit(DataGridEditingUnit.Row, true);
                }

                string currency = Convert.ToString(currencyBox.SelectedItem, CultureInfo.InvariantCulture);
                if (currency == "نامشخص") currency = "";
                Dictionary<string, string> mapping = mappingRows.ToDictionary(row => row.SourceHeader, row => row.TargetKey, StringComparer.Ordinal);
                string numberFormat = numberFormatBox.SelectedIndex == 1
                    ? BankTransactionImportWizard.NumberFormatEuropean
                    : BankTransactionImportWizard.NumberFormatLocalized;
                plan = BankTransactionImportWizard.BuildPreview(source, Path.GetFileName(filePath), sheet, headerRow, currency, mapping, numberFormat);
                BankTransactionImportService.Analyze(plan);
                previewGrid.ItemsSource = plan.Preview.DefaultView;
                tabs.SelectedIndex = 1;
                int incomplete = plan.IncompleteRows;
                statusText.Text = "پیش‌نمایش شیت «" + (sheet ?? "جدول") + "» آماده است: " + PersianText.Digits(plan.Rows.Count.ToString(CultureInfo.InvariantCulture)) +
                    " ردیف؛ جدید " + PersianText.Digits(plan.NewRows.ToString(CultureInfo.InvariantCulture)) +
                    "؛ ناقص " + PersianText.Digits(incomplete.ToString(CultureInfo.InvariantCulture)) +
                    "؛ تکراری " + PersianText.Digits(plan.Rows.Count(row => row.AlreadyImported).ToString(CultureInfo.InvariantCulture)) +
                    "؛ تعارض مبدأ " + PersianText.Digits(plan.Rows.Count(row => row.HasConflict).ToString(CultureInfo.InvariantCulture)) +
                    ". ردیف‌های تکراری بدون تغییر می‌مانند و تعارض‌ها جایگزین نمی‌شوند؛ پس از بازبینی، شیت را به صف بیفزایید.";
                stageButton.IsEnabled = plan.Rows.Count > 0;
                importButton.IsEnabled = batchPlan != null && batchPlan.NewRows > 0;
            }
            catch (Exception ex)
            {
                plan = null;
                stageButton.IsEnabled = false;
                string diagnosticPath = RuntimeDiagnostics.Record("bank-import-preview", ex);
                statusText.Text = "پیش‌نمایش ساخته نشد؛ هیچ ردیفی ثبت نشده است. " + ex.Message +
                    (string.IsNullOrWhiteSpace(diagnosticPath) ? "" : " گزارش فنی: " + diagnosticPath);
                previewGrid.ItemsSource = null;
            }
        }

        private void StageCurrentSheet()
        {
            if (plan == null) BuildPreview();
            if (plan == null || plan.Rows.Count == 0) return;
            string sheet = plan.SourceSheet ?? "";
            if (stagedPlans.Any(item => string.Equals(item.SourceSheet ?? "", sheet, StringComparison.Ordinal)))
            {
                statusText.Text = "این شیت از همین فایل پیش‌تر در صف است؛ برای جلوگیری از ثبت تکراری، ابتدا مورد قبلی را حذف کنید.";
                return;
            }
            BankTransactionImportPlan staged = plan;
            stagedPlans.Add(staged);
            stagedSheetLabels.Add(Path.GetFileName(filePath) + (sheet.Length == 0 ? "" : " / " + sheet) +
                " · " + PersianText.Digits(staged.Rows.Count.ToString(CultureInfo.InvariantCulture)) + " ردیف");
            plan = null;
            batchPlan = null;
            stageButton.IsEnabled = false;
            batchPreviewButton.IsEnabled = stagedPlans.Count > 0;
            removeStageButton.IsEnabled = stagedSheets.SelectedIndex >= 0;
            clearStagesButton.IsEnabled = stagedPlans.Count > 0;
            importButton.IsEnabled = false;
            statusText.Text = "شیت به صف اضافه شد. شیت بعدی را از فهرست بالا انتخاب و نگاشت کنید؛ سپس پیش‌نمایش کل صف را بسازید.";
        }

        private void BuildBatchPreview()
        {
            try
            {
                if (stagedPlans.Count == 0) throw new InvalidOperationException("صف خالی است؛ ابتدا یک یا چند شیت را پیش‌نمایش و به صف اضافه کنید.");
                var combined = new BankTransactionImportPlan
                {
                    SourceFileName = Path.GetFileName(filePath),
                    SourceSheet = string.Join("، ", stagedPlans.Select(item => item.SourceSheet).Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.Ordinal))
                };
                foreach (BankTransactionImportPlan staged in stagedPlans)
                {
                    combined.Rows.AddRange(staged.Rows);
                    foreach (DataRow row in staged.Preview.Rows) combined.Preview.ImportRow(row);
                }
                BankTransactionImportService.Analyze(combined);
                batchPlan = combined;
                previewGrid.ItemsSource = batchPlan.Preview.DefaultView;
                tabs.SelectedIndex = 1;
                statusText.Text = "پیش‌نمایش کل صف آماده است: " + PersianText.Digits(batchPlan.Rows.Count.ToString(CultureInfo.InvariantCulture)) +
                    " ردیف از " + PersianText.Digits(stagedPlans.Count.ToString(CultureInfo.InvariantCulture)) + " شیت؛ جدید " +
                    PersianText.Digits(batchPlan.NewRows.ToString(CultureInfo.InvariantCulture)) + "؛ ناقص " +
                    PersianText.Digits(batchPlan.IncompleteRows.ToString(CultureInfo.InvariantCulture)) + "؛ تکراری " +
                    PersianText.Digits(batchPlan.Rows.Count(item => item.AlreadyImported).ToString(CultureInfo.InvariantCulture)) +
                    "؛ تعارض " + PersianText.Digits(batchPlan.Rows.Count(item => item.HasConflict).ToString(CultureInfo.InvariantCulture)) +
                    ". هر ردیف مستقل می‌ماند؛ تکرار شناسه بدون تغییر رد و تعارض‌ها جایگزین نمی‌شوند.";
                importButton.IsEnabled = batchPlan.NewRows > 0;
            }
            catch (Exception ex)
            {
                batchPlan = null;
                importButton.IsEnabled = false;
                string diagnosticPath = RuntimeDiagnostics.Record("bank-import-batch-preview", ex);
                statusText.Text = "پیش‌نمایش صف ساخته نشد؛ هیچ ردیفی ثبت نشده است. " + ex.Message +
                    (string.IsNullOrWhiteSpace(diagnosticPath) ? "" : " گزارش فنی: " + diagnosticPath);
            }
        }

        private void RemoveStagedSheet()
        {
            int index = stagedSheets.SelectedIndex;
            if (index < 0 || index >= stagedPlans.Count) return;
            stagedPlans.RemoveAt(index);
            stagedSheetLabels.RemoveAt(index);
            batchPlan = null;
            previewGrid.ItemsSource = null;
            importButton.IsEnabled = false;
            batchPreviewButton.IsEnabled = stagedPlans.Count > 0;
            removeStageButton.IsEnabled = false;
            clearStagesButton.IsEnabled = stagedPlans.Count > 0;
            statusText.Text = "شیت منتخب از صف حذف شد؛ پیش‌نمایش کل صف را دوباره بسازید.";
        }

        private void ClearStagedSheets()
        {
            stagedPlans.Clear();
            stagedSheetLabels.Clear();
            batchPlan = null;
            previewGrid.ItemsSource = null;
            importButton.IsEnabled = false;
            stageButton.IsEnabled = false;
            batchPreviewButton.IsEnabled = false;
            removeStageButton.IsEnabled = false;
            clearStagesButton.IsEnabled = false;
            statusText.Text = "صف شیت‌ها پاک شد؛ هیچ داده‌ای در دفتر تغییر نکرد.";
        }

        private void ImportRows()
        {
            if (batchPlan == null || batchPlan.NewRows == 0) return;
            string warning = "تعداد ردیف جدید: " + PersianText.Digits(batchPlan.NewRows.ToString(CultureInfo.InvariantCulture)) +
                "؛ ردیف ناقص: " + PersianText.Digits(batchPlan.IncompleteRows.ToString(CultureInfo.InvariantCulture)) +
                ". ردیف ناقص با فیلدهای خالی ذخیره می‌شود و قابل تخصیص به فاکتور نیست. تأیید بانکی جداگانه باقی می‌ماند. ادامه می‌دهید؟";
            if (MessageBox.Show(this, warning, "تأیید واردسازی دفتر بانکی", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;

            try
            {
                Result = BankTransactionImportService.SaveImportedRows(batchPlan);
                statusText.Text = "ثبت امن کل صف کامل شد؛ ردیف‌های همه شیت‌ها مستقل در دفتر بانکی ثبت شدند.";
                DialogResult = true;
            }
            catch (Exception ex)
            {
                string diagnosticPath = RuntimeDiagnostics.Record("bank-import-persist", ex);
                statusText.Text = "ثبت انجام نشد و تراکنش پایگاه داده بازگردانده شد؛ هیچ ردیفی از این نوبت ثبت نشد. " + ex.Message +
                    (string.IsNullOrWhiteSpace(diagnosticPath) ? "" : " گزارش فنی: " + diagnosticPath);
            }
        }

        private static string AsciiDigits(string value)
        {
            var chars = (value ?? "").ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] >= '۰' && chars[i] <= '۹') chars[i] = (char)('0' + chars[i] - '۰');
                else if (chars[i] >= '٠' && chars[i] <= '٩') chars[i] = (char)('0' + chars[i] - '٠');
            }
            return new string(chars);
        }
    }
}

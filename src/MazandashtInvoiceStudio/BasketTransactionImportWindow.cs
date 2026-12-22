using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public sealed class BasketTransactionColumnMapping : INotifyPropertyChanged
    {
        private string sourceHeader = "";
        public string TargetKey { get; set; } = "";
        public string TargetLabel { get; set; } = "";
        public string SourceHeader
        {
            get => sourceHeader;
            set
            {
                string next = value ?? "";
                if (sourceHeader == next) return;
                sourceHeader = next;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SourceHeader)));
            }
        }
        public event PropertyChangedEventHandler PropertyChanged;
    }

    public sealed class BasketTransactionMappingTarget
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
    }

    /// <summary>Review-first importer for one or more sheets from a local CSV/XLSX file.</summary>
    public sealed class BasketTransactionImportWindow : WorkspaceView
    {
        private sealed class ChoiceItem
        {
            public string Code { get; set; } = "";
            public string Name { get; set; } = "";
            public int? BasketId { get; set; }
            public string Label { get; set; } = "";
            public override string ToString() => Label;
        }

        private sealed class DelimiterChoice
        {
            internal char Character { get; set; }
            internal string Label { get; set; }
            public override string ToString() => Label;
        }

        private sealed class EncodingChoice
        {
            internal string Name { get; set; }
            internal string Label { get; set; }
            public override string ToString() => Label;
        }

        private sealed class NumberFormatChoice
        {
            internal string Key { get; set; }
            internal string Label { get; set; }
            public override string ToString() => Label;
        }

        private readonly string filePath;
        private readonly Grid root;
        private readonly ComboBox sheetBox;
        private readonly TextBox headerRowBox;
        private readonly ComboBox operationBox;
        private readonly ComboBox accountBox;
        private readonly ComboBox basketBox;
        private readonly ComboBox quantityUnitBox;
        private readonly ComboBox currencyBox;
        private readonly ComboBox delimiterBox;
        private readonly ComboBox encodingBox;
        private readonly ComboBox numberFormatBox;
        private readonly CheckBox evaluateFormulasBox;
        private readonly DataGrid mappingGrid;
        private readonly DataGrid previewGrid;
        private readonly ObservableCollection<BasketTransactionColumnMapping> mappingRows = new ObservableCollection<BasketTransactionColumnMapping>();
        private readonly ObservableCollection<string> stagedLabels = new ObservableCollection<string>();
        private readonly List<BasketTransactionImportPlan> stagedPlans = new List<BasketTransactionImportPlan>();
        private readonly ListBox stagedSheets;
        private readonly TextBlock statusText;
        private readonly Button previewButton;
        private readonly Button stageButton;
        private readonly Button batchPreviewButton;
        private readonly Button removeStageButton;
        private readonly Button clearStagesButton;
        private readonly Button importButton;
        private readonly TabControl tabs;
        private DataTable source;
        private BasketTransactionImportPlan plan;
        private string mappingSignature = "";
        private string sourceReadSignature = "";
        private bool loading;
        private bool detectingHeaderRow;
        private bool batchReviewed;
        private int metadataGeneration;
        private int previewGeneration;
        private int batchGeneration;
        private int batchPreviewRequestInProgress;
        private readonly SemaphoreSlim previewGate = new SemaphoreSlim(1, 1);
        private readonly DispatcherTimer previewTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher.CurrentDispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        private string batchAnalysisHash = "";
        internal Task InitializationTask { get; private set; } = Task.CompletedTask;

        public BasketTransactionImportResult Result { get; private set; }
        internal event Action<BasketTransactionImportResult> ImportCompleted;
        internal DataGrid PreviewGrid => previewGrid;
        internal DataGrid MappingGrid => mappingGrid;
        internal ListBox StagedSheets => stagedSheets;
        internal bool HasPreview => plan != null && previewGrid.ItemsSource != null;
        internal bool CanStagePreview => stageButton.IsEnabled;

        public BasketTransactionImportWindow(string sourcePath)
        {
            UserSecurityService.Demand(AppPermission.ImportBasketLedger);
            if (string.IsNullOrWhiteSpace(sourcePath)) throw new ArgumentException("فایل ورودی مشخص نشده است.", nameof(sourcePath));
            filePath = Path.GetFullPath(sourcePath);
            if (!File.Exists(filePath)) throw new FileNotFoundException("فایل انتخاب‌شده پیدا نشد.", filePath);
            string extension = Path.GetExtension(filePath);
            if (!new[] { ".xlsx", ".csv" }.Contains(extension, StringComparer.OrdinalIgnoreCase))
                throw new FormatException("فقط فایل‌های XLSX و CSV پشتیبانی می‌شوند.");

            Caption = "واردسازی دفتر گردش سبد · نگاشت و بازبینی";
            MinWidth = 820;
            MinHeight = 460;
            FlowDirection = FlowDirection.RightToLeft;
            Background = Brush("#F4F7F5");

            root = new Grid { Margin = new Thickness(12) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var settings = new StackPanel { Margin = new Thickness(0, 0, 0, 7) };
            settings.Children.Add(new TextBlock
            {
                Text = "فایل محلی: " + Path.GetFileName(filePath),
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(3, 0, 3, 5)
            });
            settings.Children.Add(new TextBlock
            {
                Text = "دفتر مستقل و خنثی است: مقدار Qty به‌تنهایی تعداد سبد نیست؛ واحد پول و جهت مالی حدس زده نمی‌شود. فیلدهای مقصد دفتر ثابت‌اند؛ برای هر فیلد ستون مبدأ را از فهرست انتخاب کنید و پیش‌نمایش همان لحظه بازسازی می‌شود. فرمول‌های Excel، متن فارسی و مقادیر خام در پیش‌نمایش قابل بازبینی‌اند؛ هیچ فاکتور یا پرداخت ساخته نمی‌شود.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("#405C50"),
                Margin = new Thickness(3, 0, 3, 5)
            });

            var rowOne = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            rowOne.Children.Add(FieldLabel("شیت / جدول"));
            sheetBox = new ComboBox { MinWidth = 170, Margin = new Thickness(2, 2, 8, 2), IsEnabled = false };
            sheetBox.Items.Add("در حال خواندن فهرست شیت‌ها…");
            sheetBox.SelectedIndex = 0;
            rowOne.Children.Add(sheetBox);
            rowOne.Children.Add(FieldLabel("ردیف سرستون"));
            headerRowBox = new TextBox { Width = 62, Margin = new Thickness(2, 2, 8, 2), FlowDirection = FlowDirection.LeftToRight, Text = "1", IsEnabled = false };
            rowOne.Children.Add(headerRowBox);
            rowOne.Children.Add(FieldLabel("نوع رویداد پیش‌فرض"));
            operationBox = new ComboBox { MinWidth = 175, Margin = new Thickness(2, 2, 8, 2) };
            operationBox.Items.Add(new ChoiceItem { Label = "— نامشخص —" });
            foreach (string operation in BasketTransactionImportWizard.DefinedOperations)
                operationBox.Items.Add(new ChoiceItem { Code = operation, Label = operation });
            operationBox.SelectedIndex = 0;
            rowOne.Children.Add(operationBox);
            settings.Children.Add(rowOne);

            var rowTwo = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            rowTwo.Children.Add(FieldLabel("حساب پیش‌فرض · انتخاب صریح"));
            accountBox = new ComboBox { MinWidth = 220, Margin = new Thickness(2, 2, 8, 2), DisplayMemberPath = nameof(ChoiceItem.Label) };
            accountBox.Items.Add(new ChoiceItem { Label = "در حال خواندن حساب‌ها…" });
            accountBox.SelectedIndex = 0;
            rowTwo.Children.Add(accountBox);
            rowTwo.Children.Add(FieldLabel("سبد پیش‌فرض"));
            basketBox = new ComboBox { MinWidth = 210, Margin = new Thickness(2, 2, 8, 2), DisplayMemberPath = nameof(ChoiceItem.Label) };
            basketBox.Items.Add(new ChoiceItem { Label = "در حال خواندن سبدها…" });
            basketBox.SelectedIndex = 0;
            rowTwo.Children.Add(basketBox);
            rowTwo.Children.Add(FieldLabel("واحد مقدار پیش‌فرض"));
            quantityUnitBox = CreateChoice(BasketTransactionImportWizard.QuantityUnits);
            rowTwo.Children.Add(quantityUnitBox);
            rowTwo.Children.Add(FieldLabel("واحد مبلغ پیش‌فرض"));
            currencyBox = CreateChoice(BasketTransactionImportWizard.CurrencyUnits);
            rowTwo.Children.Add(currencyBox);
            settings.Children.Add(rowTwo);

            var rowThree = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            rowThree.Children.Add(FieldLabel("جداکنندهٔ CSV"));
            delimiterBox = new ComboBox { MinWidth = 115, Margin = new Thickness(2, 2, 8, 2) };
            delimiterBox.Items.Add(new DelimiterChoice { Character = ',', Label = "کاما (,)" });
            delimiterBox.Items.Add(new DelimiterChoice { Character = ';', Label = "نقطه‌ویرگول (;)" });
            delimiterBox.Items.Add(new DelimiterChoice { Character = '\t', Label = "تب (Tab)" });
            delimiterBox.SelectedIndex = 0;
            delimiterBox.IsEnabled = extension.Equals(".csv", StringComparison.OrdinalIgnoreCase);
            rowThree.Children.Add(delimiterBox);
            rowThree.Children.Add(FieldLabel("کدگذاری CSV"));
            encodingBox = new ComboBox { MinWidth = 140, Margin = new Thickness(2, 2, 8, 2) };
            encodingBox.Items.Add(new EncodingChoice { Name = "utf-8", Label = "UTF-8 / Unicode" });
            encodingBox.Items.Add(new EncodingChoice { Name = "windows-1256", Label = "فارسی · Windows-1256" });
            encodingBox.SelectedIndex = 0;
            encodingBox.IsEnabled = delimiterBox.IsEnabled;
            rowThree.Children.Add(encodingBox);
            rowThree.Children.Add(FieldLabel("قالب عدد مبدأ"));
            numberFormatBox = new ComboBox { MinWidth = 245, Margin = new Thickness(2, 2, 8, 2), DisplayMemberPath = nameof(NumberFormatChoice.Label), SelectedValuePath = nameof(NumberFormatChoice.Key) };
            numberFormatBox.ItemsSource = new[]
            {
                new NumberFormatChoice { Key = BasketTransactionImportWizard.NumberFormatUnknown, Label = "نامشخص · جداکننده‌ها را حدس نزن" },
                new NumberFormatChoice { Key = BasketTransactionImportWizard.NumberFormatLocalized, Label = "فارسی/انگلیسی · ممیز نقطه (1,234.56)" },
                new NumberFormatChoice { Key = BasketTransactionImportWizard.NumberFormatEuropean, Label = "اروپایی · ممیز ویرگول (1.234,56)" }
            };
            numberFormatBox.SelectedValue = BasketTransactionImportWizard.NumberFormatUnknown;
            rowThree.Children.Add(numberFormatBox);
            evaluateFormulasBox = new CheckBox
            {
                Content = "محاسبهٔ نتیجهٔ فرمول‌های Excel",
                IsChecked = true,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5),
                ToolTip = "در حالت فعال، نتیجهٔ قابل‌محاسبهٔ فرمول‌ها خوانده می‌شود؛ فرمول خطادار در پیش‌نمایش مشخص خواهد شد."
            };
            rowThree.Children.Add(evaluateFormulasBox);
            previewButton = new Button { Content = "ساخت پیش‌نمایش شیت", MinWidth = 165, Margin = new Thickness(4) };
            rowThree.Children.Add(previewButton);
            settings.Children.Add(rowThree);
            Grid.SetRow(settings, 0);
            root.Children.Add(settings);

            tabs = new TabControl { Margin = new Thickness(0, 2, 0, 7) };
            mappingGrid = new DataGrid
            {
                Name = "BasketImportMappingGrid", AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column, RowHeight = 34, ItemsSource = mappingRows,
                Margin = new Thickness(2), HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            mappingGrid.Columns.Add(new DataGridTextColumn
            {
                Header = "فیلد ثابت دفتر سبد", Binding = new Binding(nameof(BasketTransactionColumnMapping.TargetLabel)), IsReadOnly = true,
                Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 240
            });
            mappingGrid.Columns.Add(new DataGridComboBoxColumn
            {
                Header = "انتخاب ستون مبدأ", ItemsSource = new[] { new BasketTransactionMappingTarget { Key = "", Label = "— بدون نگاشت —" } },
                DisplayMemberPath = nameof(BasketTransactionMappingTarget.Label), SelectedValuePath = nameof(BasketTransactionMappingTarget.Key),
                SelectedValueBinding = new Binding(nameof(BasketTransactionColumnMapping.SourceHeader)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
                Width = new DataGridLength(360), MinWidth = 290
            });
            tabs.Items.Add(new TabItem { Header = "۱ · نگاشت ستون‌ها", Content = mappingGrid, Tag = "imports" });

            previewGrid = new DataGrid
            {
                Name = "BasketImportPreviewGrid", AutoGenerateColumns = true, IsReadOnly = true, CanUserAddRows = false,
                CanUserDeleteRows = false, SelectionMode = DataGridSelectionMode.Single, HeadersVisibility = DataGridHeadersVisibility.Column,
                RowHeight = 36, EnableRowVirtualization = true, EnableColumnVirtualization = true,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(2)
            };
            previewGrid.AutoGeneratingColumn += PreviewGrid_AutoGeneratingColumn;
            tabs.Items.Add(new TabItem { Header = "۲ · پیش‌نمایش و مقادیر خام", Content = previewGrid, Tag = "imports" });
            Grid.SetRow(tabs, 1);
            root.Children.Add(tabs);

            var queuePanel = new DockPanel { Margin = new Thickness(3, 0, 3, 5) };
            var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            stageButton = new Button { Content = "افزودن شیتِ بازبینی‌شده به صف", MinWidth = 210, Margin = new Thickness(3), IsEnabled = false };
            batchPreviewButton = new Button { Content = "پیش‌نمایش کل صف", MinWidth = 135, Margin = new Thickness(3), IsEnabled = false };
            removeStageButton = new Button { Content = "حذف شیت منتخب", Margin = new Thickness(3), IsEnabled = false };
            clearStagesButton = new Button { Content = "پاک‌کردن صف", Margin = new Thickness(3), IsEnabled = false };
            actions.Children.Add(stageButton); actions.Children.Add(batchPreviewButton); actions.Children.Add(removeStageButton); actions.Children.Add(clearStagesButton);
            DockPanel.SetDock(actions, Dock.Right); queuePanel.Children.Add(actions);
            stagedSheets = new ListBox { ItemsSource = stagedLabels, MinHeight = 54, MaxHeight = 94, Margin = new Thickness(4, 3, 8, 3) };
            queuePanel.Children.Add(stagedSheets);
            Grid.SetRow(queuePanel, 2); root.Children.Add(queuePanel);

            statusText = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brush("#3F5F52"), Margin = new Thickness(5, 1, 5, 5), MinHeight = 24 };
            Grid.SetRow(statusText, 3); root.Children.Add(statusText);
            var footer = new DockPanel { LastChildFill = false, Margin = new Thickness(2) };
            importButton = new Button { Content = "ثبت اتمیک صف…", MinWidth = 160, Margin = new Thickness(4), IsEnabled = false };
            var closeButton = new Button { Content = "بازگشت", MinWidth = 92, Margin = new Thickness(4) };
            DockPanel.SetDock(closeButton, Dock.Left); footer.Children.Add(closeButton); DockPanel.SetDock(importButton, Dock.Right); footer.Children.Add(importButton);
            Grid.SetRow(footer, 4); root.Children.Add(footer);
            Content = root;

            previewButton.Click += async (sender, args) => { previewTimer.Stop(); await BuildPreviewAsync(); };
            stageButton.Click += async (sender, args) => await StageCurrentSheetAsync();
            batchPreviewButton.Click += async (sender, args) => await BuildBatchPreviewAsync();
            removeStageButton.Click += (sender, args) => RemoveStagedSheet();
            clearStagesButton.Click += (sender, args) => ClearStagedSheets();
            importButton.Click += async (sender, args) => await ImportRowsAsync();
            closeButton.Click += (sender, args) => CloseImportView();
            stagedSheets.SelectionChanged += (sender, args) => removeStageButton.IsEnabled = stagedSheets.SelectedIndex >= 0;
            headerRowBox.TextChanged += InputChanged;
            sheetBox.SelectionChanged += async (sender, args) => await SelectedSheetChangedAsync();
            foreach (ComboBox combo in new[] { operationBox, accountBox, basketBox, quantityUnitBox, currencyBox, delimiterBox, encodingBox, numberFormatBox })
                combo.SelectionChanged += InputChanged;
            evaluateFormulasBox.Checked += InputChanged;
            evaluateFormulasBox.Unchecked += InputChanged;
            mappingGrid.CellEditEnding += (sender, args) => ScheduleBuildPreview();
            previewTimer.Tick += async (sender, args) =>
            {
                previewTimer.Stop();
                await BuildPreviewAsync();
            };
            Closed += (sender, args) => InvalidatePendingWork();
            root.Unloaded += (sender, args) => InvalidatePendingWork();

            loading = true;
            SetDefaultChoice(quantityUnitBox, "نامشخص");
            SetDefaultChoice(currencyBox, "نامشخص");
            loading = false;
            InitializationTask = InitializeAsync();
        }

        private async Task InitializeAsync()
        {
            int request = ++metadataGeneration;
            loading = true;
            previewButton.IsEnabled = false;
            stageButton.IsEnabled = false;
            statusText.Text = "در حال خواندن ساختار فایل و داده‌های دفتر…";
            try
            {
                Tuple<string[], int, List<ChoiceItem>, List<Basket>> metadata = await Task.Run(() =>
                {
                    string[] sheets = CatalogWorkbook.Worksheets(filePath);
                    int headerRow = BasketTransactionImportWizard.DetectHeaderRow(filePath, sheets.FirstOrDefault());
                    return Tuple.Create(sheets, headerRow, LoadAccounts(), Catalog.BasketsForManagement().ToList());
                });
                if (request != metadataGeneration) return;

                loading = true;
                headerRowBox.IsEnabled = true;
                sheetBox.Items.Clear();
                if (metadata.Item1.Length == 0)
                {
                    sheetBox.Items.Add("فایل CSV");
                    sheetBox.SelectedIndex = 0;
                    sheetBox.IsEnabled = false;
                }
                else
                {
                    foreach (string sheet in metadata.Item1) sheetBox.Items.Add(sheet);
                    sheetBox.SelectedIndex = 0;
                    sheetBox.IsEnabled = true;
                }
                headerRowBox.Text = PersianText.Digits(metadata.Item2.ToString(CultureInfo.InvariantCulture));

                accountBox.Items.Clear();
                accountBox.Items.Add(new ChoiceItem { Label = "— نامشخص —" });
                foreach (ChoiceItem item in metadata.Item3) accountBox.Items.Add(item);
                accountBox.SelectedIndex = 0;

                basketBox.Items.Clear();
                basketBox.Items.Add(new ChoiceItem { Label = "— نامشخص —" });
                foreach (Basket basket in metadata.Item4)
                    basketBox.Items.Add(new ChoiceItem
                    {
                        BasketId = basket.Id,
                        Name = basket.Name,
                        Label = basket.Name + " · " + basket.TareKg.ToString("0.####", CultureInfo.InvariantCulture) + " kg"
                    });
                basketBox.SelectedIndex = 0;
                source = null;
                sourceReadSignature = "";
                if (request != metadataGeneration) return;
                loading = false;
                await BuildPreviewAsync();
            }
            catch (Exception ex)
            {
                loading = false;
                if (request != metadataGeneration) return;
                headerRowBox.IsEnabled = true;
                previewButton.IsEnabled = true;
                statusText.Text = "ساختار فایل یا داده‌های دفتر خوانده نشد؛ هیچ ردیفی ثبت نشده است. " + ex.Message;
            }
            finally
            {
                if (request == metadataGeneration) loading = false;
            }
        }

        private async Task SelectedSheetChangedAsync()
        {
            if (loading || !sheetBox.IsEnabled) return;
            int request = ++metadataGeneration;
            detectingHeaderRow = true;
            previewButton.IsEnabled = false;
            previewTimer.Stop();
            source = null;
            sourceReadSignature = "";
            mappingSignature = "";
            mappingRows.Clear();
            InvalidateCurrentPreview();
            statusText.Text = "در حال تشخیص ردیف سرستون شیت…";
            try
            {
                string selectedSheet = SelectedSheet();
                int headerRow = await Task.Run(() => BasketTransactionImportWizard.DetectHeaderRow(filePath, selectedSheet));
                if (request != metadataGeneration) return;
                loading = true;
                headerRowBox.Text = PersianText.Digits(headerRow.ToString(CultureInfo.InvariantCulture));
                loading = false;
                detectingHeaderRow = false;
                previewButton.IsEnabled = true;
                ScheduleBuildPreview();
            }
            catch (Exception ex)
            {
                loading = false;
                if (request == metadataGeneration)
                {
                    detectingHeaderRow = false;
                    previewButton.IsEnabled = true;
                    statusText.Text = "تشخیص سرستون انجام نشد؛ ردیف را دستی وارد کنید. " + ex.Message;
                }
            }
            finally
            {
                if (request == metadataGeneration) loading = false;
            }
        }

        private void InvalidatePendingWork()
        {
            previewTimer.Stop();
            metadataGeneration++;
            previewGeneration++;
            batchGeneration++;
        }

        private void CloseImportView()
        {
            var host = Application.Current?.MainWindow as MainWindow;
            if (host != null) host.CloseInlineSubpage();
            else Close();
        }

        private async Task BuildPreviewAsync()
        {
            int request = ++previewGeneration;
            await previewGate.WaitAsync();
            try
            {
                if (request != previewGeneration) return;
                await BuildPreviewCoreAsync(request);
            }
            finally { previewGate.Release(); }
        }

        private async Task BuildPreviewCoreAsync(int request)
        {
            plan = null;
            stageButton.IsEnabled = false;
            previewButton.IsEnabled = false;
            InvalidateBatchReview();
            previewGrid.ItemsSource = null;
            statusText.Text = "در حال خواندن فایل و آماده‌سازی پیش‌نمایش؛ پنجره پاسخ‌گو می‌ماند…";
            try
            {
                string rowText = AsciiDigits(headerRowBox.Text.Trim());
                if (!int.TryParse(rowText, NumberStyles.None, CultureInfo.InvariantCulture, out int headerRow) || headerRow < 1 || headerRow > 20001)
                    throw new FormatException("ردیف سرستون باید عددی بین ۱ تا ۲۰۰۰۱ باشد.");
                string selectedSheet = SelectedSheet();
                char delimiter = (delimiterBox.SelectedItem as DelimiterChoice)?.Character ?? ',';
                string encoding = (encodingBox.SelectedItem as EncodingChoice)?.Name ?? "utf-8";
                bool evaluateFormulas = evaluateFormulasBox.IsChecked == true;
                var fileInfo = new FileInfo(filePath);
                string readSignature = string.Join("\u001f", filePath, fileInfo.Length.ToString(CultureInfo.InvariantCulture),
                    fileInfo.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture), selectedSheet ?? "",
                    headerRow.ToString(CultureInfo.InvariantCulture), delimiter.ToString(), encoding,
                    evaluateFormulas.ToString(CultureInfo.InvariantCulture));

                DataTable sourceSnapshot = source;
                if (sourceSnapshot == null || !string.Equals(readSignature, sourceReadSignature, StringComparison.Ordinal))
                {
                    sourceSnapshot = await Task.Run(() => CatalogWorkbook.Read(filePath, selectedSheet, delimiter, encoding, true,
                        headerRow - 1, evaluateFormulas));
                    if (request != previewGeneration) return;
                    source = sourceSnapshot;
                    sourceReadSignature = readSignature;
                }
                if (sourceSnapshot.Rows.Count == 0) throw new FormatException("پس از سرستون، ردیف داده‌ای پیدا نشد.");

                string signature = filePath + "|" + (selectedSheet ?? "") + "|" + headerRow.ToString(CultureInfo.InvariantCulture) + "|" +
                    string.Join("|", sourceSnapshot.Columns.Cast<DataColumn>().Select(column => column.ColumnName));
                KeyValuePair<string, string>[] destinations = BasketTransactionImportWizard.MappingTargets
                    .Where(pair => pair.Key != BasketTransactionImportWizard.ExtraFieldKey).ToArray();
                var sourceChoices = new List<BasketTransactionMappingTarget>
                {
                    new BasketTransactionMappingTarget { Key = "", Label = "— بدون نگاشت —" }
                };
                sourceChoices.AddRange(sourceSnapshot.Columns.Cast<DataColumn>().Select(column =>
                    new BasketTransactionMappingTarget { Key = column.ColumnName, Label = column.ColumnName }));
                ((DataGridComboBoxColumn)mappingGrid.Columns[1]).ItemsSource = sourceChoices;

                bool sameSource = string.Equals(signature, mappingSignature, StringComparison.Ordinal) && mappingRows.Count == destinations.Length;
                if (!sameSource)
                {
                    Dictionary<string, string> suggested = BasketTransactionImportWizard.SuggestMapping(sourceSnapshot);
                    Dictionary<string, string> fixedSelections = FixedImportColumnMapping.SuggestDestinations(
                        destinations, suggested, BasketTransactionImportWizard.ExtraFieldKey);
                    mappingRows.Clear();
                    foreach (KeyValuePair<string, string> destination in destinations)
                    {
                        var row = new BasketTransactionColumnMapping
                        {
                            TargetKey = destination.Key,
                            TargetLabel = destination.Value,
                            SourceHeader = fixedSelections[destination.Key]
                        };
                        row.PropertyChanged += MappingRow_PropertyChanged;
                        mappingRows.Add(row);
                    }
                    mappingSignature = signature;
                    tabs.SelectedIndex = 0;
                }
                else
                {
                    mappingGrid.CommitEdit(DataGridEditingUnit.Cell, true);
                    mappingGrid.CommitEdit(DataGridEditingUnit.Row, true);
                }

                var destinationSelections = mappingRows.ToDictionary(item => item.TargetKey, item => item.SourceHeader, StringComparer.Ordinal);
                Dictionary<string, string> mapping = FixedImportColumnMapping.ToSourceDestinations(
                    sourceSnapshot, destinationSelections, BasketTransactionImportWizard.ExtraFieldKey);
                ChoiceItem account = accountBox.SelectedItem as ChoiceItem;
                ChoiceItem basket = basketBox.SelectedItem as ChoiceItem;
                string operation = (operationBox.SelectedItem as ChoiceItem)?.Code ?? "";
                string unit = Convert.ToString(quantityUnitBox.SelectedItem, CultureInfo.InvariantCulture);
                string currency = Convert.ToString(currencyBox.SelectedItem, CultureInfo.InvariantCulture);
                if (unit == "نامشخص") unit = "";
                if (currency == "نامشخص") currency = "";
                string numberFormat = (numberFormatBox.SelectedItem as NumberFormatChoice)?.Key ?? BasketTransactionImportWizard.NumberFormatUnknown;
                string sourceFileName = Path.GetFileName(filePath);
                string accountCode = account?.Code;
                string accountName = account?.Name;
                int? basketId = basket?.BasketId;
                string basketName = basket?.Name;

                BasketTransactionImportPlan nextPlan = await Task.Run(() =>
                {
                    BasketTransactionImportPlan built = BasketTransactionImportWizard.BuildPreview(sourceSnapshot, sourceFileName,
                        selectedSheet, headerRow, mapping, operation, accountCode, accountName, basketId, basketName, unit, currency, numberFormat);
                    BasketLedgerService.AnalyzeBatch(new[] { built });
                    return built;
                });
                if (request != previewGeneration) return;

                plan = nextPlan;
                previewGrid.ItemsSource = ImportPreviewRows.FirstRows(plan.Preview).DefaultView;
                tabs.SelectedIndex = 1;
                stageButton.IsEnabled = plan.Rows.Count > 0;
                statusText.Text = "پیش‌نمایش شیت آماده است: " + PersianText.Digits(plan.Rows.Count.ToString(CultureInfo.InvariantCulture)) +
                    " ردیف؛ جدید " + PersianText.Digits(plan.NewRows.ToString(CultureInfo.InvariantCulture)) +
                    "، ناقص " + PersianText.Digits(plan.IncompleteRows.ToString(CultureInfo.InvariantCulture)) +
                    "، تکراری " + PersianText.Digits(plan.DuplicateRows.ToString(CultureInfo.InvariantCulture)) +
                    "، تعارض " + PersianText.Digits(plan.ConflictingRows.ToString(CultureInfo.InvariantCulture)) +
                    ". پیش از افزودن به صف، واحدهای مبهم و هشدارهای مبدأ را بررسی کنید." +
                    (plan.Rows.Count > ImportPreviewRows.MaximumDisplayedRows
                        ? " جدول، " + PersianText.Digits(ImportPreviewRows.MaximumDisplayedRows.ToString(CultureInfo.InvariantCulture)) +
                          " ردیف نخست را نمایش می‌دهد؛ آمار و ثبت شامل همهٔ " + PersianText.Digits(plan.Rows.Count.ToString(CultureInfo.InvariantCulture)) + " ردیف است."
                        : "");
            }
            catch (Exception ex)
            {
                if (request != previewGeneration) return;
                plan = null;
                previewGrid.ItemsSource = null;
                stageButton.IsEnabled = false;
                statusText.Text = "پیش‌نمایش ساخته نشد؛ هیچ ردیفی ثبت نشده است. " + ex.Message;
            }
            finally
            {
                if (request == previewGeneration) previewButton.IsEnabled = true;
            }
        }

        private async Task StageCurrentSheetAsync()
        {
            mappingGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            mappingGrid.CommitEdit(DataGridEditingUnit.Row, true);
            previewTimer.Stop();
            if (plan == null) await BuildPreviewAsync();
            if (plan == null) return;
            if (stagedPlans.Any(item => string.Equals(item.SourceSheet ?? "", plan.SourceSheet ?? "", StringComparison.Ordinal)))
            {
                statusText.Text = "این شیت از همین فایل پیش‌تر در صف است؛ برای جلوگیری از ثبت دوباره، شیت قبلی را حذف کنید.";
                return;
            }
            stagedPlans.Add(plan);
            stagedLabels.Add(Path.GetFileName(filePath) + (string.IsNullOrWhiteSpace(plan.SourceSheet) ? "" : " / " + plan.SourceSheet) +
                " · " + PersianText.Digits(plan.Rows.Count.ToString(CultureInfo.InvariantCulture)) + " ردیف");
            plan = null;
            previewGrid.ItemsSource = null;
            stageButton.IsEnabled = false;
            batchPreviewButton.IsEnabled = stagedPlans.Count > 0;
            clearStagesButton.IsEnabled = stagedPlans.Count > 0;
            InvalidateBatchReview();
            statusText.Text = "شیت به صف افزوده شد. شیت بعدی را انتخاب و پیش‌نمایش کنید؛ سپس پیش‌نمایش کل صف را بازبینی کنید.";
        }

        private async Task BuildBatchPreviewAsync()
        {
            int request = ++batchGeneration;
            batchPreviewRequestInProgress = request;
            BasketTransactionImportPlan[] staged = stagedPlans.ToArray();
            batchPreviewButton.IsEnabled = false;
            importButton.IsEnabled = false;
            try
            {
                if (staged.Length == 0) throw new InvalidOperationException("صف خالی است؛ ابتدا یک یا چند شیت را بررسی و اضافه کنید.");
                statusText.Text = "در حال ساخت پیش‌نمایش کل صف؛ پنجره پاسخ‌گو می‌ماند…";
                previewGrid.ItemsSource = null;
                Tuple<string, DataTable> result = await Task.Run(() =>
                {
                    string hash = BasketLedgerService.AnalyzeBatch(staged);
                    var combined = new DataTable("BasketLedgerQueuePreview") { Locale = CultureInfo.InvariantCulture };
                    combined.Columns.Add("شیت");
                    foreach (DataColumn column in staged[0].Preview.Columns) combined.Columns.Add(column.ColumnName);
                    foreach (BasketTransactionImportPlan item in staged)
                    {
                        if (combined.Rows.Count >= ImportPreviewRows.MaximumDisplayedRows) break;
                        foreach (DataRow row in item.Preview.Rows)
                        {
                            if (combined.Rows.Count >= ImportPreviewRows.MaximumDisplayedRows) break;
                            var values = new object[combined.Columns.Count];
                            values[0] = item.SourceSheet;
                            for (int index = 0; index < item.Preview.Columns.Count; index++) values[index + 1] = row[index];
                            combined.Rows.Add(values);
                        }
                    }
                    return Tuple.Create(hash, combined);
                });
                if (request != batchGeneration) return;
                batchAnalysisHash = result.Item1;
                previewGrid.ItemsSource = result.Item2.DefaultView;
                tabs.SelectedIndex = 1;
                batchReviewed = true;
                int totalRows = stagedPlans.Sum(item => item.Rows.Count);
                importButton.IsEnabled = stagedPlans.Sum(item => item.NewRows) > 0;
                statusText.Text = "پیش‌نمایش کل صف: " + PersianText.Digits(stagedPlans.Count.ToString(CultureInfo.InvariantCulture)) +
                    " شیت، " + PersianText.Digits(totalRows.ToString(CultureInfo.InvariantCulture)) +
                    " ردیف؛ جدید " + PersianText.Digits(stagedPlans.Sum(item => item.NewRows).ToString(CultureInfo.InvariantCulture)) +
                    "، ناقص " + PersianText.Digits(stagedPlans.Sum(item => item.IncompleteRows).ToString(CultureInfo.InvariantCulture)) +
                    "، تکراری " + PersianText.Digits(stagedPlans.Sum(item => item.DuplicateRows).ToString(CultureInfo.InvariantCulture)) +
                    "، تعارض " + PersianText.Digits(stagedPlans.Sum(item => item.ConflictingRows).ToString(CultureInfo.InvariantCulture)) +
                    ". تعارض‌ها جایگزین نمی‌شوند و ثبت کل صف اتمیک است." +
                    (totalRows > result.Item2.Rows.Count
                        ? " جدول، " + PersianText.Digits(result.Item2.Rows.Count.ToString(CultureInfo.InvariantCulture)) +
                          " ردیف نخست را نمایش می‌دهد؛ آمار و ثبت شامل همهٔ " + PersianText.Digits(totalRows.ToString(CultureInfo.InvariantCulture)) + " ردیف است."
                        : "");
            }
            catch (Exception ex)
            {
                if (request != batchGeneration) return;
                InvalidateBatchReview();
                if (plan != null) previewGrid.ItemsSource = ImportPreviewRows.FirstRows(plan.Preview).DefaultView;
                statusText.Text = "پیش‌نمایش کل صف ساخته نشد؛ هیچ ردیفی ثبت نشده است. " + ex.Message;
            }
            finally
            {
                if (batchPreviewRequestInProgress == request)
                {
                    batchPreviewRequestInProgress = 0;
                    if (root.IsLoaded) batchPreviewButton.IsEnabled = stagedPlans.Count > 0;
                }
            }
        }

        private async Task ImportRowsAsync()
        {
            if (!batchReviewed || stagedPlans.Count == 0 || stagedPlans.Sum(item => item.NewRows) == 0)
            {
                importButton.IsEnabled = false;
                statusText.Text = "ابتدا پیش‌نمایش کل صف را بازبینی کنید و ردیف جدید برای ثبت داشته باشید.";
                return;
            }
            string confirmation = "ردیف جدید: " + PersianText.Digits(stagedPlans.Sum(item => item.NewRows).ToString(CultureInfo.InvariantCulture)) +
                "؛ ردیف ناقص: " + PersianText.Digits(stagedPlans.Sum(item => item.IncompleteRows).ToString(CultureInfo.InvariantCulture)) +
                ". ردیف ناقص با هشدار و داده خام ثبت می‌شود. هیچ پرداخت یا فاکتوری ساخته نمی‌شود. ادامه می‌دهید؟";
            if (UiNotice.Show(confirmation, "تأیید ثبت دفتر گردش سبد", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;

            try
            {
                BasketTransactionImportPlan[] batch = stagedPlans.ToArray();
                string expected = batchAnalysisHash;
                previewTimer.Stop();
                previewGeneration++;
                previewGrid.ItemsSource = null;
                root.IsEnabled = false;
                importButton.IsEnabled = false;
                statusText.Text = "در حال تهیهٔ پشتیبان و ثبت اتمیک صف…";
                Result = await Task.Run(() => BasketLedgerService.CommitBatch(batch, expected));
                statusText.Text = "ثبت دفتر با موفقیت انجام شد؛ در حال بازگشت به دفتر گردش سبد…";
                try { ImportCompleted?.Invoke(Result); }
                catch (Exception ex) { statusText.Text = "ثبت انجام شد، اما بازخوانی فهرست اصلی ناموفق بود: " + ex.Message; }
                if (root.IsLoaded) CloseImportView();
            }
            catch (Exception ex)
            {
                InvalidateBatchReview();
                previewGrid.ItemsSource = null;
                statusText.Text = "صف ثبت نشد؛ همهٔ تغییرات پایگاه‌داده بازگردانده شد. " + ex.Message;
            }
            finally { root.IsEnabled = true; }
        }

        private void RemoveStagedSheet()
        {
            int index = stagedSheets.SelectedIndex;
            if (index < 0 || index >= stagedPlans.Count) return;
            stagedPlans.RemoveAt(index);
            stagedLabels.RemoveAt(index);
            stagedSheets.SelectedIndex = -1;
            previewGrid.ItemsSource = null;
            batchPreviewButton.IsEnabled = stagedPlans.Count > 0;
            clearStagesButton.IsEnabled = stagedPlans.Count > 0;
            InvalidateBatchReview();
            statusText.Text = "شیت از صف حذف شد؛ برای ثبت ردیف‌های باقی‌مانده، پیش‌نمایش کل صف را دوباره بسازید.";
        }

        private void ClearStagedSheets()
        {
            stagedPlans.Clear(); stagedLabels.Clear(); stagedSheets.SelectedIndex = -1;
            previewGrid.ItemsSource = null; batchPreviewButton.IsEnabled = false; clearStagesButton.IsEnabled = false;
            InvalidateBatchReview();
            statusText.Text = "صف پاک شد؛ تغییری در دفتر انجام نشد.";
        }

        private void InputChanged(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            if (ReferenceEquals(sender, headerRowBox))
            {
                metadataGeneration++;
                detectingHeaderRow = false;
            }
            ScheduleBuildPreview();
        }

        private void ScheduleBuildPreview()
        {
            if (loading) return;
            InvalidateCurrentPreview();
            previewTimer.Stop();
            if (detectingHeaderRow) return;
            previewTimer.Start();
        }

        private void MappingRow_PropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(BasketTransactionColumnMapping.SourceHeader)) ScheduleBuildPreview();
        }

        private void InvalidateCurrentPreview()
        {
            previewGeneration++;
            plan = null;
            if (previewGrid != null) previewGrid.ItemsSource = null;
            if (stageButton != null) stageButton.IsEnabled = false;
            InvalidateBatchReview();
        }

        private void InvalidateBatchReview()
        {
            batchGeneration++;
            batchReviewed = false;
            batchAnalysisHash = "";
            if (importButton != null) importButton.IsEnabled = false;
        }

        private void PreviewGrid_AutoGeneratingColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
        {
            if (!(e.Column is DataGridTextColumn column)) return;
            column.MinWidth = 92;
            column.Width = e.PropertyName.Contains("خام") || e.PropertyName.Contains("هشدار") || e.PropertyName.Contains("توضیحات")
                ? new DataGridLength(2, DataGridLengthUnitType.Star) : new DataGridLength(145);
            if (!e.PropertyName.Contains("خام")) return;
            Style elementStyle = column.ElementStyle ?? new Style(typeof(TextBlock));
            elementStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(e.PropertyName)));
            column.ElementStyle = elementStyle;
        }

        private string SelectedSheet() => sheetBox == null || !sheetBox.IsEnabled ? null : Convert.ToString(sheetBox.SelectedItem, CultureInfo.InvariantCulture);
        private static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color);

        private static TextBlock FieldLabel(string text) => new TextBlock
        {
            Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 2, 2, 2),
            Foreground = Brush("#354D42")
        };

        private static ComboBox CreateChoice(IEnumerable<string> values)
        {
            var combo = new ComboBox { MinWidth = 120, Margin = new Thickness(2, 2, 8, 2) };
            foreach (string value in values) combo.Items.Add(value);
            combo.SelectedIndex = 0;
            return combo;
        }

        private static void SetDefaultChoice(ComboBox combo, string label)
        {
            if (combo != null) combo.SelectedItem = label;
        }

        private static List<ChoiceItem> LoadAccounts()
        {
            var result = new List<ChoiceItem>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Code,Name FROM Customers ORDER BY Name,Code";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) result.Add(new ChoiceItem
                    {
                        Code = reader.GetString(0), Name = reader.GetString(1), Label = reader.GetString(1) + " · " + reader.GetString(0)
                    });
            }
            return result;
        }

        private static string AsciiDigits(string value)
        {
            char[] chars = (value ?? "").ToCharArray();
            for (int index = 0; index < chars.Length; index++)
            {
                if (chars[index] >= '۰' && chars[index] <= '۹') chars[index] = (char)('0' + chars[index] - '۰');
                else if (chars[index] >= '٠' && chars[index] <= '٩') chars[index] = (char)('0' + chars[index] - '٠');
            }
            return new string(chars);
        }
    }
}

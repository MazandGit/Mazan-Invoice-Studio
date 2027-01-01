using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading.Tasks;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public sealed class BankTransactionColumnMapping : INotifyPropertyChanged
    {
        private string sourceHeader = "";
        private bool isRequiredForReview;
        public string TargetKey { get; set; } = "";
        public string TargetLabel { get; set; } = "";
        public List<string> SourceHeaders { get; set; } = new List<string>();
        public bool IsRequiredForReview
        {
            get => isRequiredForReview;
            set
            {
                if (isRequiredForReview == value) return;
                isRequiredForReview = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRequiredForReview)));
            }
        }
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

    public sealed class BankTransactionMappingTarget
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
    }

    /// <summary>A two-step, review-first importer for ordinary bank statement files.</summary>
    public sealed class BankTransactionImportWindow : WorkspaceView
    {
        private readonly string filePath;
        private readonly Grid root;
        private readonly ComboBox sheetBox;
        private readonly TextBox headerRowBox;
        private readonly ComboBox currencyBox;
        private readonly ComboBox delimiterBox;
        private readonly ComboBox encodingBox;
        private readonly ComboBox numberFormatBox;
        private readonly CheckBox evaluateFormulasBox;
        private readonly WrapPanel mappingCardsPanel;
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
        private string sourceReadSignature = "";
        private DataTable source;
        private bool loadingSettings;
        private bool detectingHeaderRow;
        private int metadataGeneration;
        private int previewGeneration;
        private int batchGeneration;
        private int batchPreviewRequestInProgress;
        private readonly SemaphoreSlim previewGate = new SemaphoreSlim(1, 1);
        private readonly DispatcherTimer previewTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher.CurrentDispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        internal Task InitializationTask { get; private set; } = Task.CompletedTask;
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
        internal event Action<BankTransactionImportResult> ImportCompleted;
        internal WrapPanel MappingCardsPanel => mappingCardsPanel;
        internal bool HasPreview => plan != null && previewGrid.ItemsSource != null;
        internal bool CanStagePreview => stageButton.IsEnabled;

        public BankTransactionImportWindow(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath)) throw new ArgumentException("فایل ورودی مشخص نشده است.", nameof(sourcePath));
            filePath = Path.GetFullPath(sourcePath);
            if (!File.Exists(filePath)) throw new FileNotFoundException("فایل انتخاب‌شده پیدا نشد.", filePath);

            Caption = "واردسازی تراکنش بانکی · پیش‌نمایش و تأیید";
            MinWidth = 760;
            MinHeight = 460;
            FlowDirection = FlowDirection.RightToLeft;
            Background = new SolidColorBrush(Color.FromRgb(247, 249, 248));

            root = new Grid { Margin = new Thickness(12) };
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
            sheetBox = new ComboBox { MinWidth = 165, Margin = new Thickness(2, 2, 10, 2), IsEnabled = false };
            sheetBox.Items.Add("در حال خواندن فهرست شیت‌ها…");
            sheetBox.SelectedIndex = 0;
            options.Children.Add(sheetBox);
            options.Children.Add(FieldLabel("ردیف سرستون"));
            headerRowBox = new TextBox { Width = 78, Margin = new Thickness(2, 2, 10, 2), FlowDirection = FlowDirection.LeftToRight, Text = "1", IsEnabled = false };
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
            evaluateFormulasBox = new CheckBox
            {
                Content = "محاسبهٔ نتیجهٔ فرمول‌های Excel",
                IsChecked = true,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5),
                ToolTip = "در حالت فعال، نتیجهٔ قابل‌محاسبهٔ فرمول‌ها خوانده می‌شود؛ فرمول خطادار در پیش‌نمایش مشخص خواهد شد."
            };
            options.Children.Add(evaluateFormulasBox);
            previewButton = new Button { Content = "خواندن و ساخت پیش‌نمایش", MinWidth = 170, Margin = new Thickness(4) };
            options.Children.Add(previewButton);
            settings.Children.Add(options);

            var info = new TextBlock
            {
                Text = "برای CSV/TSV/TXT، جداکننده و کدگذاری UTF-8 یا Windows-1256 را انتخاب کنید؛ در Excel می‌توانید محاسبهٔ فرمول را روشن یا خاموش کنید. فیلدهای مقصد دفتر ثابت‌اند؛ برای هر مقصد چند ستون مبدأ هم می‌توان انتخاب کرد و با تیک «اجباری برای بازبینی» معیارهای بازبینی این واردسازی را تعیین کنید؛ این معیارها به کنترل‌های پایهٔ ایمنی دفتر اضافه می‌شوند. اگر چند مقدار متفاوت به یک مقصد برسد، اولین مقدار غیرخالی در فیلد ثبت و بقیه با هشدار در شرح حفظ می‌شوند؛ پیش‌نمایش خودکار به‌روز می‌شود. در قالب شناخته‌شدهٔ صورت‌حساب بانکی، ردیف‌های بی‌نشانهٔ تراکنش کنار گذاشته می‌شوند و شمارشان نمایش داده می‌شود؛ وضعیت/ردیف نمایشی و خروجی کدهای کمکیِ فرمولی به‌تنهایی نشانه نیستند و ردیف ناقصِ دارای نشانه برای بازبینی می‌ماند. ماندهٔ صورت‌حساب فقط در «ماندهٔ مبدأ» می‌ماند؛ ماندهٔ محاسباتی را خود دفتر می‌سازد و وارد نمی‌کنیم. اعداد فارسی و قالب اروپایی خوانده می‌شوند؛ ستون‌های بدون نگاشت در شرح حفظ می‌شوند.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(65, 87, 78)),
                Margin = new Thickness(3, 4, 3, 0)
            };
            settings.Children.Add(info);
            Grid.SetRow(settings, 0);
            root.Children.Add(settings);

            tabs = new TabControl { Margin = new Thickness(0, 2, 0, 8) };
            mappingCardsPanel = CreateMappingCardsPanel();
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
                EnableRowVirtualization = true,
                EnableColumnVirtualization = true,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            previewGrid.AutoGeneratingColumn += PreviewGrid_AutoGeneratingColumn;
            var mappingScroll = new ScrollViewer
            {
                Content = mappingCardsPanel,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(4)
            };
            tabs.Items.Add(new TabItem { Header = "نگاشت ستون‌های فایل", Content = mappingScroll, Tag = "imports" });
            tabs.Items.Add(new TabItem { Header = "پیش‌نمایش ردیف‌ها", Content = previewGrid, Tag = "imports" });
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
            var closeButton = new Button { Content = "بازگشت", MinWidth = 90, Margin = new Thickness(3) };
            buttons.Children.Add(importButton);
            buttons.Children.Add(closeButton);
            Grid.SetRow(buttons, 4);
            root.Children.Add(buttons);
            Content = root;

            sheetBox.SelectionChanged += async (sender, args) => await SelectedSheetChangedAsync();
            Action schedulePreview = () => SchedulePreviewRebuild();
            headerRowBox.TextChanged += (sender, args) =>
            {
                if (!loadingSettings)
                {
                    metadataGeneration++;
                    detectingHeaderRow = false;
                }
                schedulePreview();
            };
            currencyBox.SelectionChanged += (sender, args) => schedulePreview();
            delimiterBox.SelectionChanged += (sender, args) => schedulePreview();
            encodingBox.SelectionChanged += (sender, args) => schedulePreview();
            numberFormatBox.SelectionChanged += (sender, args) => schedulePreview();
            evaluateFormulasBox.Checked += (sender, args) => schedulePreview();
            evaluateFormulasBox.Unchecked += (sender, args) => schedulePreview();
            previewButton.Click += async (sender, args) => { previewTimer.Stop(); await BuildPreviewAsync(); };
            stageButton.Click += (sender, args) => StageCurrentSheet();
            batchPreviewButton.Click += async (sender, args) => await BuildBatchPreviewAsync();
            removeStageButton.Click += (sender, args) => RemoveStagedSheet();
            clearStagesButton.Click += (sender, args) => ClearStagedSheets();
            stagedSheets.SelectionChanged += (sender, args) => removeStageButton.IsEnabled = stagedSheets.SelectedIndex >= 0;
            importButton.Click += async (sender, args) => await ImportRowsAsync();
            closeButton.Click += (sender, args) => CloseImportView();
            previewTimer.Tick += async (sender, args) =>
            {
                previewTimer.Stop();
                await BuildPreviewAsync();
            };
            Closed += (sender, args) => InvalidatePendingWork();
            root.Unloaded += (sender, args) => InvalidatePendingWork();
            InitializationTask = InitializeFileAsync();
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

        private static TextBlock FieldLabel(string text)
        {
            return new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 2, 2, 2) };
        }

        private WrapPanel CreateMappingCardsPanel()
        {
            return new WrapPanel
            {
                Name = "BankStatementMappingCards",
                Margin = new Thickness(2)
            };
        }

        private string SelectedSheet()
        {
            return sheetBox?.IsEnabled == true ? Convert.ToString(sheetBox.SelectedItem, CultureInfo.InvariantCulture) : null;
        }

        private async Task InitializeFileAsync()
        {
            int request = ++metadataGeneration;
            loadingSettings = true;
            previewButton.IsEnabled = false;
            stageButton.IsEnabled = false;
            statusText.Text = "در حال خواندن ساختار فایل و آماده‌سازی پیش‌نمایش…";
            try
            {
                Tuple<string[], int> metadata = await Task.Run(() =>
                {
                    string[] sheets = CatalogWorkbook.Worksheets(filePath);
                    string selectedSheet = sheets.FirstOrDefault();
                    int headerRow = BankTransactionImportWizard.DetectHeaderRow(filePath, selectedSheet);
                    return Tuple.Create(sheets, headerRow);
                });
                if (request != metadataGeneration) return;

                sheetBox.Items.Clear();
                if (metadata.Item1.Length == 0)
                {
                    sheetBox.Items.Add("—");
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
                headerRowBox.IsEnabled = true;
                source = null;
                sourceReadSignature = "";
                if (request != metadataGeneration) return;
                loadingSettings = false;
                await BuildPreviewAsync();
            }
            catch (Exception ex)
            {
                loadingSettings = false;
                if (request != metadataGeneration) return;
                headerRowBox.IsEnabled = true;
                previewButton.IsEnabled = true;
                string diagnosticPath = RuntimeDiagnostics.Record("bank-import-file-open", ex);
                statusText.Text = "ساختار فایل خوانده نشد. " + ex.Message +
                    (string.IsNullOrWhiteSpace(diagnosticPath) ? "" : " گزارش فنی: " + diagnosticPath);
            }
            finally
            {
                if (request == metadataGeneration) loadingSettings = false;
            }
        }

        private async Task SelectedSheetChangedAsync()
        {
            if (loadingSettings || !sheetBox.IsEnabled) return;
            int request = ++metadataGeneration;
            detectingHeaderRow = true;
            previewButton.IsEnabled = false;
            previewTimer.Stop();
            source = null;
            sourceReadSignature = "";
            mappingSignature = "";
            mappingRows.Clear();
            mappingCardsPanel.Children.Clear();
            InvalidateCurrentPreview();
            statusText.Text = "در حال تشخیص ردیف سرستون شیت…";
            try
            {
                string selectedSheet = SelectedSheet();
                int headerRow = await Task.Run(() => BankTransactionImportWizard.DetectHeaderRow(filePath, selectedSheet));
                if (request != metadataGeneration) return;
                loadingSettings = true;
                headerRowBox.Text = PersianText.Digits(headerRow.ToString(CultureInfo.InvariantCulture));
                loadingSettings = false;
                detectingHeaderRow = false;
                previewButton.IsEnabled = true;
                SchedulePreviewRebuild();
            }
            catch (Exception ex)
            {
                loadingSettings = false;
                if (request == metadataGeneration)
                {
                    detectingHeaderRow = false;
                    previewButton.IsEnabled = true;
                    statusText.Text = "تشخیص سرستون انجام نشد؛ ردیف را دستی وارد کنید. " + ex.Message;
                }
            }
            finally
            {
                if (request == metadataGeneration) loadingSettings = false;
            }
        }

        private void InvalidateCurrentPreview()
        {
            previewGeneration++;
            plan = null;
            if (previewGrid != null) previewGrid.ItemsSource = null;
            if (stageButton != null) stageButton.IsEnabled = false;
            if (importButton != null) importButton.IsEnabled = batchPlan != null && batchPlan.NewRows > 0;
            if (statusText != null && !loadingSettings) statusText.Text = "تنظیمات یا نگاشت شیت جاری تغییر کرد؛ پیش‌نمایش تازه را بررسی کنید.";
        }

        private void SchedulePreviewRebuild()
        {
            if (loadingSettings) return;
            InvalidateCurrentPreview();
            previewTimer.Stop();
            if (detectingHeaderRow) return;
            previewTimer.Start();
        }

        private void MappingRow_PropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(BankTransactionColumnMapping.SourceHeader) ||
                args.PropertyName == nameof(BankTransactionColumnMapping.IsRequiredForReview)) SchedulePreviewRebuild();
        }

        private void PreviewGrid_AutoGeneratingColumn(object sender, DataGridAutoGeneratingColumnEventArgs args)
        {
            if (!(args.Column is DataGridTextColumn column)) return;
            string name = args.PropertyName ?? "";
            column.MinWidth = 92;
            column.Width = new DataGridLength(name.Contains("شرح") || name.Contains("هشدار") ? 240 : 140);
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
            previewButton.IsEnabled = false;
            stageButton.IsEnabled = false;
            plan = null;
            previewGrid.ItemsSource = null;
            statusText.Text = "در حال خواندن و ساخت پیش‌نمایش؛ پنجره در همین حین پاسخ‌گو می‌ماند…";
            try
            {
                string headerText = AsciiDigits(headerRowBox.Text.Trim());
                if (!int.TryParse(headerText, NumberStyles.None, CultureInfo.InvariantCulture, out int headerRow) || headerRow < 1 || headerRow > 20001)
                    throw new FormatException("ردیف سرستون باید عددی بین ۱ تا ۲۰۰۰۱ باشد.");
                string sheet = SelectedSheet();
                char delimiter = (delimiterBox.SelectedItem as DelimiterChoice)?.Character ?? ',';
                string encoding = (encodingBox.SelectedItem as EncodingChoice)?.Name ?? "utf-8";
                bool evaluateFormulas = evaluateFormulasBox.IsChecked == true;
                var fileInfo = new FileInfo(filePath);
                string readSignature = string.Join("\u001f", filePath, fileInfo.Length.ToString(CultureInfo.InvariantCulture),
                    fileInfo.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture), sheet ?? "", headerRow.ToString(CultureInfo.InvariantCulture),
                    delimiter.ToString(), encoding, evaluateFormulas.ToString(CultureInfo.InvariantCulture));

                DataTable sourceSnapshot = source;
                if (sourceSnapshot == null || !string.Equals(readSignature, sourceReadSignature, StringComparison.Ordinal))
                {
                    sourceSnapshot = await Task.Run(() => CatalogWorkbook.Read(filePath, sheet, delimiter: delimiter, encoding: encoding,
                        header: true, skipRows: headerRow - 1, evaluateFormulas: evaluateFormulas));
                    if (request != previewGeneration) return;
                    source = sourceSnapshot;
                    sourceReadSignature = readSignature;
                }
                if (sourceSnapshot.Rows.Count == 0) throw new FormatException("در فایل، ردیف داده‌ای پس از سرستون پیدا نشد.");

                string signature = filePath + "|" + (sheet ?? "") + "|" + headerRow.ToString(CultureInfo.InvariantCulture) + "|" +
                    string.Join("|", sourceSnapshot.Columns.Cast<DataColumn>().Select(column => column.ColumnName));
                var targetLabels = BankTransactionImportWizard.MappingTargets
                    .Where(pair => pair.Key != BankTransactionImportWizard.ExtraFieldKey)
                    .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
                string[] targetOrder =
                {
                    BankTransactionImportWizard.DateKey, BankTransactionImportWizard.TimeKey,
                    BankTransactionImportWizard.OperationKey, BankTransactionImportWizard.AccountNameKey,
                    BankTransactionImportWizard.GroupKey, BankTransactionImportWizard.SubgroupKey,
                    BankTransactionImportWizard.WithdrawalKey, BankTransactionImportWizard.DepositKey,
                    BankTransactionImportWizard.BalanceKey, BankTransactionImportWizard.AccountCodeKey,
                    BankTransactionImportWizard.BankKey, BankTransactionImportWizard.CurrencyKey,
                    BankTransactionImportWizard.ConfirmationStateKey, BankTransactionImportWizard.SourceRowKey,
                    BankTransactionImportWizard.ReferenceKey, BankTransactionImportWizard.ExternalIdKey,
                    BankTransactionImportWizard.DirectAmountKey, BankTransactionImportWizard.DirectDirectionKey,
                    BankTransactionImportWizard.DescriptionKey
                };
                KeyValuePair<string, string>[] destinations = targetOrder
                    .Select(key => new KeyValuePair<string, string>(key, targetLabels[key])).ToArray();
                var sourceChoices = sourceSnapshot.Columns.Cast<DataColumn>().Select(column =>
                    new BankTransactionMappingTarget { Key = column.ColumnName, Label = column.ColumnName }).ToList();

                bool sameMappingSource = string.Equals(signature, mappingSignature, StringComparison.Ordinal) &&
                    mappingRows.Count == destinations.Length;
                if (!sameMappingSource)
                {
                    Dictionary<string, string> suggested = BankTransactionImportWizard.SuggestMapping(sourceSnapshot);
                    Dictionary<string, string> fixedSelections = FixedImportColumnMapping.SuggestDestinations(
                        destinations, suggested, BankTransactionImportWizard.ExtraFieldKey);
                    mappingRows = destinations.Select(destination => new BankTransactionColumnMapping
                    {
                        TargetKey = destination.Key,
                        TargetLabel = destination.Value,
                        SourceHeader = fixedSelections[destination.Key],
                        SourceHeaders = string.IsNullOrWhiteSpace(fixedSelections[destination.Key])
                            ? new List<string>() : new List<string> { fixedSelections[destination.Key] }
                    }).ToList();
                    mappingCardsPanel.Children.Clear();
                    foreach (BankTransactionColumnMapping row in mappingRows)
                    {
                        row.PropertyChanged += MappingRow_PropertyChanged;
                        var selector = new ListBox
                        {
                            ItemsSource = sourceChoices,
                            DisplayMemberPath = nameof(BankTransactionMappingTarget.Label),
                            SelectionMode = SelectionMode.Multiple,
                            MinWidth = 220,
                            MaxHeight = 120,
                            DataContext = row
                        };
                        foreach (BankTransactionMappingTarget choice in sourceChoices)
                            if (row.SourceHeaders.Contains(choice.Key)) selector.SelectedItems.Add(choice);
                        selector.SelectionChanged += (sender, args) =>
                        {
                            row.SourceHeaders = selector.SelectedItems.Cast<BankTransactionMappingTarget>()
                                .Select(choice => choice.Key).ToList();
                            SchedulePreviewRebuild();
                        };
                        var requiredCheck = new CheckBox
                        {
                            Content = "الزامی برای بازبینی",
                            DataContext = row,
                            ToolTip = "اگر این مقصد خالی یا نامعتبر باشد، ردیف واردشده برای بازبینی علامت می‌خورد."
                        };
                        requiredCheck.SetBinding(CheckBox.IsCheckedProperty,
                            new Binding(nameof(BankTransactionColumnMapping.IsRequiredForReview))
                            {
                                Mode = BindingMode.TwoWay,
                                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                            });
                        mappingCardsPanel.Children.Add(ImportMappingCardUi.Create(row.TargetLabel, selector, 270, requiredCheck));
                    }
                    mappingSignature = signature;
                    tabs.SelectedIndex = 0;
                }

                string currency = Convert.ToString(currencyBox.SelectedItem, CultureInfo.InvariantCulture);
                if (currency == "نامشخص") currency = "";
                var destinationSelections = mappingRows.ToDictionary(row => row.TargetKey,
                    row => (IEnumerable<string>)row.SourceHeaders, StringComparer.Ordinal);
                Dictionary<string, List<string>> mapping = FixedImportColumnMapping.ToMultipleSourceDestinations(
                    sourceSnapshot, destinationSelections);
                string[] requiredReviewTargets = mappingRows.Where(row => row.IsRequiredForReview)
                    .Select(row => row.TargetKey).ToArray();
                string numberFormat = numberFormatBox.SelectedIndex == 1
                    ? BankTransactionImportWizard.NumberFormatEuropean
                    : BankTransactionImportWizard.NumberFormatLocalized;
                string sourceFileName = Path.GetFileName(filePath);
                BankTransactionImportPlan nextPlan = await Task.Run(() =>
                {
                    BankTransactionImportPlan built = BankTransactionImportWizard.BuildPreviewWithMultipleSources(
                        sourceSnapshot, sourceFileName, sheet, headerRow, currency, mapping, numberFormat, requiredReviewTargets);
                    BankTransactionImportService.Analyze(built);
                    return built;
                });
                if (request != previewGeneration) return;

                plan = nextPlan;
                previewGrid.ItemsSource = ImportPreviewRows.FirstRows(plan.Preview).DefaultView;
                tabs.SelectedIndex = 1;
                int incomplete = plan.IncompleteRows;
                statusText.Text = "پیش‌نمایش شیت «" + (sheet ?? "جدول") + "» آماده است: " + PersianText.Digits(plan.Rows.Count.ToString(CultureInfo.InvariantCulture)) +
                    " ردیف؛ جدید " + PersianText.Digits(plan.NewRows.ToString(CultureInfo.InvariantCulture)) +
                    "؛ ناقص " + PersianText.Digits(incomplete.ToString(CultureInfo.InvariantCulture)) +
                    "؛ تکراری " + PersianText.Digits(plan.Rows.Count(row => row.AlreadyImported).ToString(CultureInfo.InvariantCulture)) +
                    "؛ تعارض مبدأ " + PersianText.Digits(plan.Rows.Count(row => row.HasConflict).ToString(CultureInfo.InvariantCulture)) +
                    (plan.DuplicateExternalIdRows > 0
                        ? "؛ شناسهٔ بیرونی تکراری " + PersianText.Digits(plan.DuplicateExternalIdRows.ToString(CultureInfo.InvariantCulture)) +
                          " ردیف در " + PersianText.Digits(plan.DuplicateExternalIdGroups.ToString(CultureInfo.InvariantCulture)) + " گروه، برای بازبینی"
                        : "") +
                    (plan.SkippedTemplateRows > 0
                        ? "؛ ردیف‌های قالبیِ فاقد نشانهٔ تراکنش نادیده‌گرفته‌شده " + PersianText.Digits(plan.SkippedTemplateRows.ToString(CultureInfo.InvariantCulture))
                        : "") +
                    ". ردیف‌های تکراری بدون تغییر می‌مانند و تعارض‌ها جایگزین نمی‌شوند؛ پس از بازبینی، شیت را به صف بیفزایید." +
                    (plan.Rows.Count > ImportPreviewRows.MaximumDisplayedRows
                        ? " جدول، " + PersianText.Digits(ImportPreviewRows.MaximumDisplayedRows.ToString(CultureInfo.InvariantCulture)) +
                          " ردیف نخست را نمایش می‌دهد؛ آمار و ثبت شامل همهٔ " + PersianText.Digits(plan.Rows.Count.ToString(CultureInfo.InvariantCulture)) + " ردیف است."
                        : "");
                stageButton.IsEnabled = plan.Rows.Count > 0;
                importButton.IsEnabled = batchPlan != null && batchPlan.NewRows > 0;
            }
            catch (Exception ex)
            {
                if (request != previewGeneration) return;
                plan = null;
                stageButton.IsEnabled = false;
                string diagnosticPath = RuntimeDiagnostics.Record("bank-import-preview", ex);
                statusText.Text = "پیش‌نمایش ساخته نشد؛ هیچ ردیفی ثبت نشده است. " + ex.Message +
                    (string.IsNullOrWhiteSpace(diagnosticPath) ? "" : " گزارش فنی: " + diagnosticPath);
                previewGrid.ItemsSource = null;
            }
            finally
            {
                if (request == previewGeneration) previewButton.IsEnabled = true;
            }
        }

        private void StageCurrentSheet()
        {
            if (plan == null || plan.Rows.Count == 0)
            {
                SchedulePreviewRebuild();
                return;
            }
            string sheet = plan.SourceSheet ?? "";
            if (stagedPlans.Any(item => string.Equals(item.SourceSheet ?? "", sheet, StringComparison.Ordinal)))
            {
                statusText.Text = "این شیت از همین فایل پیش‌تر در صف است؛ برای جلوگیری از ثبت تکراری، ابتدا مورد قبلی را حذف کنید.";
                return;
            }
            BankTransactionImportPlan staged = plan;
            stagedPlans.Add(staged);
            batchGeneration++;
            batchPlan = null;
            stagedSheetLabels.Add(Path.GetFileName(filePath) + (sheet.Length == 0 ? "" : " / " + sheet) +
                " · " + PersianText.Digits(staged.Rows.Count.ToString(CultureInfo.InvariantCulture)) + " ردیف" +
                (staged.SkippedTemplateRows > 0
                    ? " · قالب نادیده: " + PersianText.Digits(staged.SkippedTemplateRows.ToString(CultureInfo.InvariantCulture))
                    : "") +
                (staged.DuplicateExternalIdRows > 0
                    ? " · شناسهٔ تکراری: " + PersianText.Digits(staged.DuplicateExternalIdRows.ToString(CultureInfo.InvariantCulture))
                    : ""));
            plan = null;
            stageButton.IsEnabled = false;
            batchPreviewButton.IsEnabled = stagedPlans.Count > 0;
            removeStageButton.IsEnabled = stagedSheets.SelectedIndex >= 0;
            clearStagesButton.IsEnabled = stagedPlans.Count > 0;
            importButton.IsEnabled = false;
            statusText.Text = "شیت به صف اضافه شد. شیت بعدی را از فهرست بالا انتخاب و نگاشت کنید؛ سپس پیش‌نمایش کل صف را بسازید.";
        }

        private async Task BuildBatchPreviewAsync()
        {
            int request = ++batchGeneration;
            batchPreviewRequestInProgress = request;
            BankTransactionImportPlan[] staged = stagedPlans.ToArray();
            batchPreviewButton.IsEnabled = false;
            importButton.IsEnabled = false;
            try
            {
                if (staged.Length == 0) throw new InvalidOperationException("صف خالی است؛ ابتدا یک یا چند شیت را پیش‌نمایش و به صف اضافه کنید.");
                statusText.Text = "در حال ساخت پیش‌نمایش کل صف؛ پنجره پاسخ‌گو می‌ماند…";
                BankTransactionImportPlan combined = await Task.Run(() =>
                {
                    var result = new BankTransactionImportPlan
                    {
                        SourceFileName = Path.GetFileName(filePath),
                        SourceSheet = string.Join("، ", staged.Select(item => item.SourceSheet)
                            .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.Ordinal)),
                        SkippedTemplateRows = staged.Sum(item => item.SkippedTemplateRows)
                    };
                    foreach (BankTransactionImportPlan item in staged) result.Rows.AddRange(item.Rows);
                    foreach (BankTransactionImportPlan item in staged)
                    {
                        if (result.Preview.Rows.Count >= ImportPreviewRows.MaximumDisplayedRows) break;
                        foreach (DataRow row in item.Preview.Rows)
                        {
                            if (result.Preview.Rows.Count >= ImportPreviewRows.MaximumDisplayedRows) break;
                            result.Preview.ImportRow(row);
                        }
                    }
                    BankTransactionImportWizard.ReconcileDuplicateExternalIds(result);
                    BankTransactionImportService.Analyze(result);
                    return result;
                });
                if (request != batchGeneration) return;
                batchPlan = combined;
                previewGrid.ItemsSource = ImportPreviewRows.FirstRows(batchPlan.Preview).DefaultView;
                tabs.SelectedIndex = 1;
                statusText.Text = "پیش‌نمایش کل صف آماده است: " + PersianText.Digits(batchPlan.Rows.Count.ToString(CultureInfo.InvariantCulture)) +
                    " ردیف از " + PersianText.Digits(staged.Length.ToString(CultureInfo.InvariantCulture)) + " شیت؛ جدید " +
                    PersianText.Digits(batchPlan.NewRows.ToString(CultureInfo.InvariantCulture)) + "؛ ناقص " +
                    PersianText.Digits(batchPlan.IncompleteRows.ToString(CultureInfo.InvariantCulture)) + "؛ تکراری " +
                    PersianText.Digits(batchPlan.Rows.Count(item => item.AlreadyImported).ToString(CultureInfo.InvariantCulture)) +
                    "؛ تعارض " + PersianText.Digits(batchPlan.Rows.Count(item => item.HasConflict).ToString(CultureInfo.InvariantCulture)) +
                    (batchPlan.DuplicateExternalIdRows > 0
                        ? "؛ شناسهٔ بیرونی تکراری " + PersianText.Digits(batchPlan.DuplicateExternalIdRows.ToString(CultureInfo.InvariantCulture)) +
                          " ردیف در " + PersianText.Digits(batchPlan.DuplicateExternalIdGroups.ToString(CultureInfo.InvariantCulture)) + " گروه، برای بازبینی"
                        : "") +
                    (batchPlan.SkippedTemplateRows > 0
                        ? "؛ ردیف‌های قالبیِ فاقد نشانهٔ تراکنش نادیده‌گرفته‌شده " + PersianText.Digits(batchPlan.SkippedTemplateRows.ToString(CultureInfo.InvariantCulture))
                        : "") +
                    ". هر ردیف مستقل می‌ماند؛ تکرار شناسه بدون تغییر رد و تعارض‌ها جایگزین نمی‌شوند." +
                    (batchPlan.Rows.Count > ImportPreviewRows.MaximumDisplayedRows
                        ? " جدول، " + PersianText.Digits(ImportPreviewRows.MaximumDisplayedRows.ToString(CultureInfo.InvariantCulture)) +
                          " ردیف نخست را نمایش می‌دهد؛ آمار و ثبت شامل همهٔ " + PersianText.Digits(batchPlan.Rows.Count.ToString(CultureInfo.InvariantCulture)) + " ردیف است."
                        : "");
                importButton.IsEnabled = batchPlan.NewRows > 0;
            }
            catch (Exception ex)
            {
                if (request != batchGeneration) return;
                batchPlan = null;
                importButton.IsEnabled = false;
                string diagnosticPath = RuntimeDiagnostics.Record("bank-import-batch-preview", ex);
                statusText.Text = "پیش‌نمایش صف ساخته نشد؛ هیچ ردیفی ثبت نشده است. " + ex.Message +
                    (string.IsNullOrWhiteSpace(diagnosticPath) ? "" : " گزارش فنی: " + diagnosticPath);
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

        private void RemoveStagedSheet()
        {
            int index = stagedSheets.SelectedIndex;
            if (index < 0 || index >= stagedPlans.Count) return;
            stagedPlans.RemoveAt(index);
            stagedSheetLabels.RemoveAt(index);
            batchGeneration++;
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
            batchGeneration++;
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

        private async Task ImportRowsAsync()
        {
            if (batchPlan == null || batchPlan.NewRows == 0) return;
            BankTransactionImportPlan importSnapshot = batchPlan;
            string warning = "تعداد ردیف جدید: " + PersianText.Digits(importSnapshot.NewRows.ToString(CultureInfo.InvariantCulture)) +
                "؛ ردیف ناقص: " + PersianText.Digits(importSnapshot.IncompleteRows.ToString(CultureInfo.InvariantCulture)) +
                ". ردیف ناقص با فیلدهای خالی ذخیره می‌شود و قابل تخصیص به فاکتور نیست. تأیید بانکی جداگانه باقی می‌ماند. ادامه می‌دهید؟";
            if (UiNotice.Show(warning, "تأیید واردسازی دفتر بانکی", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;

            root.IsEnabled = false;
            previewTimer.Stop();
            previewGeneration++;
            previewGrid.ItemsSource = null;
            statusText.Text = "در حال تهیهٔ پشتیبان و ثبت صف؛ پنجره پاسخ‌گو می‌ماند…";
            try
            {
                Result = await Task.Run(() => BankTransactionImportService.SaveImportedRows(importSnapshot));
                statusText.Text = "ثبت امن کل صف کامل شد؛ ردیف‌های همه شیت‌ها مستقل در دفتر بانکی ثبت شدند.";
                try { ImportCompleted?.Invoke(Result); }
                catch (Exception ex) { statusText.Text += " بازخوانی فهرست اصلی ناموفق بود: " + ex.Message; }
                if (root.IsLoaded) CloseImportView();
            }
            catch (Exception ex)
            {
                string diagnosticPath = RuntimeDiagnostics.Record("bank-import-persist", ex);
                statusText.Text = "ثبت انجام نشد و تراکنش پایگاه داده بازگردانده شد؛ هیچ ردیفی از این نوبت ثبت نشد. " + ex.Message +
                    (string.IsNullOrWhiteSpace(diagnosticPath) ? "" : " گزارش فنی: " + diagnosticPath);
                previewGrid.ItemsSource = ImportPreviewRows.FirstRows(importSnapshot.Preview).DefaultView;
                importButton.IsEnabled = batchPlan != null && batchPlan.NewRows > 0;
                batchPreviewButton.IsEnabled = stagedPlans.Count > 0;
            }
            finally { root.IsEnabled = true; }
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

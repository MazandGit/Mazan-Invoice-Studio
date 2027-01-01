using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio.Views
{
    /// <summary>Embedded browser and manual editor for basket/vendor statement events.</summary>
    public sealed class BasketLedgerWindow : WorkspaceView
    {
        private sealed class ChoiceItem
        {
            public string Name { get; set; } = "";
            public int? BasketId { get; set; }
            public string Label { get; set; } = "";
            public override string ToString() => Label;
        }

        private sealed class BasketExtraFieldValueConverter : IValueConverter
        {
            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                var fields = value as IDictionary<string, string>;
                string name = System.Convert.ToString(parameter, CultureInfo.InvariantCulture) ?? "";
                if (fields == null) return "";
                if (fields.TryGetValue(name, out string fieldValue)) return fieldValue;
                KeyValuePair<string, string> match = fields.FirstOrDefault(pair => string.Equals((pair.Key ?? "").Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));
                return match.Key == null ? "" : match.Value ?? "";
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
        }

        private readonly List<DataGridColumn> dynamicExtraFieldColumns = new List<DataGridColumn>();
        private static readonly IValueConverter ExtraFieldValueConverter = new BasketExtraFieldValueConverter();
        private readonly DataGrid ledgerGrid;
        private FrameworkElement editor;
        private readonly TextBox searchBox;
        private TextBox dateBox;
        private TextBox timeBox;
        private ComboBox operationBox;
        private TextBox accountCodeBox;
        private TextBox accountNameBox;
        private ComboBox basketBox;
        private TextBox quantityBox;
        private TextBox unitPriceBox;
        private TextBox amountBox;
        private ComboBox currencyBox;
        private WrapPanel operationFieldsPanel;
        private Border basketFieldBubble, quantityFieldBubble, unitPriceFieldBubble, amountFieldBubble, currencyFieldBubble;
        private TextBlock basketFieldLabel, quantityFieldLabel, unitPriceFieldLabel, amountFieldLabel, currencyFieldLabel;
        private TextBlock operationFieldHint;
        private StackPanel customFieldsSection;
        private WrapPanel customFieldsPanel;
        private readonly Dictionary<string, TextBox> extraFieldEditors = new Dictionary<string, TextBox>(StringComparer.OrdinalIgnoreCase);
        private readonly TextBlock statusText;
        private readonly Button saveButton;
        private readonly Button addExtraFieldButton;
        private readonly Button importButton;
        private List<BasketLedgerEntry> allRows = new List<BasketLedgerEntry>();
        private BasketLedgerEntry selectedEntry;
        private bool quickAddingBasket;
        private bool entryWritable;
        private string previousOperationType = "";
        private string lastBasketText = "";

        internal DataGrid LedgerGrid => ledgerGrid;
        internal TextBox BasketEventDateInput => dateBox;
        internal TextBox BasketEventTimeInput => timeBox;
        internal ComboBox BasketOperationInput => operationBox;
        internal TextBox BasketAccountCodeInput => accountCodeBox;
        internal TextBox BasketAccountNameInput => accountNameBox;
        internal ComboBox BasketTypeInput => basketBox;
        internal TextBox BasketCountInput => quantityBox;
        internal TextBox BasketUnitPriceInput => unitPriceBox;
        internal TextBox BasketAmountInput => amountBox;
        internal ComboBox BasketCurrencyInput => currencyBox;
        internal WrapPanel BasketOperationFieldsPanel => operationFieldsPanel;
        internal Border BasketCountFieldBubble => quantityFieldBubble;
        internal Border BasketPriceFieldBubble => unitPriceFieldBubble;
        internal Border BasketMoneyFieldBubble => amountFieldBubble;
        internal Border BasketCurrencyFieldBubble => currencyFieldBubble;
        internal Button BasketSaveButton => saveButton;
        internal Button BasketAddExtraFieldButton => addExtraFieldButton;
        internal WrapPanel BasketCustomFieldsPanel => customFieldsPanel;

        public BasketLedgerWindow(string selectedTransactionId = null)
        {
            UserSecurityService.Demand(AppPermission.ViewBasketLedger);
            Caption = "دفتر مستقل خرید و جابه‌جایی سبد";
            MinWidth = 1080;
            MinHeight = 600;
            FlowDirection = FlowDirection.RightToLeft;
            Background = Brush("#F3F7F5");

            var root = new Grid { Margin = new Thickness(12) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var heading = new StackPanel { Margin = new Thickness(3, 0, 3, 6) };
            heading.Children.Add(new TextBlock
            {
                Text = "دفتر مستقل خرید و جابه‌جایی سبد",
                FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Brush("#164B3D")
            });
            heading.Children.Add(new TextBlock
            {
                Text = "ثبت دستی با تاریخ، ساعت، نوع عملیات و طرف حساب آغاز می‌شود؛ پس از انتخاب عملیات فقط فیلدهای الزامی همان رویداد به شکل حبابی نمایش داده می‌شوند. با + می‌توانید ستون اختصاصی همین ردیف را اضافه کنید. سبد حملِ ردیف خرید باسکول فقط برای محاسبهٔ تاره است و هرگز تراکنش این دفتر نیست؛ اطلاعات خام واردسازی برای ممیزی جداگانه حفظ می‌شود.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#4D675C"), Margin = new Thickness(0, 4, 0, 0)
            });
            Grid.SetRow(heading, 0); root.Children.Add(heading);

            var filterRow = new WrapPanel { Margin = new Thickness(2, 2, 2, 5), VerticalAlignment = VerticalAlignment.Center };
            filterRow.Children.Add(Label("جست‌وجو"));
            searchBox = new TextBox { Width = 300, Margin = new Thickness(2, 2, 8, 2) };
            filterRow.Children.Add(searchBox);
            var refresh = new Button { Content = "بازخوانی دفتر", Margin = new Thickness(3), MinWidth = 110 };
            refresh.Click += (sender, args) => RefreshRows();
            filterRow.Children.Add(refresh);
            var newRow = new Button { Content = "ردیف دستی تازه", Margin = new Thickness(3), MinWidth = 130,
                IsEnabled = UserSecurityService.HasPermission(AppPermission.EditBasketLedger) };
            newRow.Click += (sender, args) => BeginNewEntry();
            filterRow.Children.Add(newRow);
            importButton = new Button { Content = "واردسازی CSV / XLSX…", Margin = new Thickness(3), MinWidth = 170,
                IsEnabled = UserSecurityService.HasPermission(AppPermission.ImportBasketLedger) };
            importButton.Click += Import_Click;
            filterRow.Children.Add(importButton);
            var countText = new TextBlock { Name = "CountMovementNote", Text = "فیلدهای لازم با انتخاب عملیات نمایش داده می‌شوند؛ گردش تعداد فقط برای رویدادهای واقعی سبد ثبت می‌شود.", VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("#526C61"), Margin = new Thickness(8, 2, 2, 2) };
            filterRow.Children.Add(countText);
            Grid.SetRow(filterRow, 1); root.Children.Add(filterRow);

            ledgerGrid = new DataGrid
            {
                Name = "BasketLedgerGrid", AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false,
                CanUserDeleteRows = false, SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow,
                HeadersVisibility = DataGridHeadersVisibility.Column, RowHeight = 34, Margin = new Thickness(2),
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                EnableRowVirtualization = true, EnableColumnVirtualization = true
            };
            AddColumn("تاریخ", nameof(BasketLedgerEntry.DateLabel), 108);
            AddColumn("ساعت", nameof(BasketLedgerEntry.EventTime), 74);
            AddColumn("نوع عملیات", nameof(BasketLedgerEntry.OperationType), 170);
            AddColumn("کد طرف حساب", nameof(BasketLedgerEntry.AccountCode), 115);
            AddColumn("نام طرف حساب", nameof(BasketLedgerEntry.AccountNameSnapshot), 155);
            AddColumn("نوع سبد", nameof(BasketLedgerEntry.BasketNameSnapshot), 125);
            AddColumn("تعداد سبد", nameof(BasketLedgerEntry.BasketCountLabel), 105);
            AddColumn("فی واحد", nameof(BasketLedgerEntry.UnitPriceLabel), 110);
            AddColumn("مبلغ", nameof(BasketLedgerEntry.AmountLabel), 110);
            AddColumn("واحد پول", nameof(BasketLedgerEntry.Currency), 85);
            Grid.SetRow(ledgerGrid, 2); root.Children.Add(ledgerGrid);

            editor = BuildEditor();
            editor.IsEnabled = UserSecurityService.HasPermission(AppPermission.EditBasketLedger);
            Grid.SetRow(editor, 3); root.Children.Add(editor);
            var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(2, 4, 2, 0) };
            var closeButton = new Button { Content = "بستن", MinWidth = 90, Margin = new Thickness(3) };
            closeButton.Click += (sender, args) => Close();
            DockPanel.SetDock(closeButton, Dock.Left); footer.Children.Add(closeButton);
            var registrationActions = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center };
            saveButton = new Button
            {
                Content = "✓", ToolTip = "بررسی و ثبت این ردیف", Width = 36, Height = 32, MinWidth = 36,
                FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Brush("#176B3A"), Background = Brush("#E8F5EC"),
                BorderBrush = Brush("#A9D6B7"), Margin = new Thickness(3), Padding = new Thickness(0),
                IsEnabled = UserSecurityService.HasPermission(AppPermission.EditBasketLedger)
            };
            System.Windows.Automation.AutomationProperties.SetName(saveButton, "بررسی و ثبت ردیف دفتر سبد");
            saveButton.Click += Save_Click;
            addExtraFieldButton = new Button
            {
                Content = "+", ToolTip = "افزودن یا تعریف ستون اختصاصی همین ردیف", Width = 31, Height = 30, MinWidth = 31,
                FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Brush("#176B5B"),
                Margin = new Thickness(9, 3, 3, 3), Padding = new Thickness(0),
                IsEnabled = UserSecurityService.HasPermission(AppPermission.EditBasketLedger)
            };
            System.Windows.Automation.AutomationProperties.SetName(addExtraFieldButton, "افزودن ستون اختصاصی ردیف");
            addExtraFieldButton.Click += AddExtraField_Click;
            registrationActions.Children.Add(saveButton);
            registrationActions.Children.Add(addExtraFieldButton);
            DockPanel.SetDock(registrationActions, Dock.Right); footer.Children.Add(registrationActions);
            statusText = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5), Foreground = Brush("#3D5D4E") };
            footer.Children.Add(statusText);
            Grid.SetRow(footer, 4); root.Children.Add(footer);
            Content = root;

            operationBox.SelectionChanged += OperationBox_SelectionChanged;
            basketBox.SelectionChanged += BasketBox_SelectionChanged;
            basketBox.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,new TextChangedEventHandler((sender,args)=>
            {
                if(!QuickAddItems.IsChoice(basketBox.SelectedItem) && !string.Equals(basketBox.Text,QuickAddChoice.Instance.Name,StringComparison.Ordinal))
                    lastBasketText=basketBox.Text??"";
            }));
            ledgerGrid.SelectionChanged += LedgerGrid_SelectionChanged;
            searchBox.TextChanged += (sender, args) => ApplySearch();
            BeginNewEntry();
            RefreshRows();
            if (!string.IsNullOrWhiteSpace(selectedTransactionId))
                ledgerGrid.SelectedItem = allRows.FirstOrDefault(row =>
                    string.Equals(row.TransactionId, selectedTransactionId, StringComparison.Ordinal));
        }

        private FrameworkElement BuildEditor()
        {
            var border = new Border { Background = Brushes.White, BorderBrush = Brush("#CCDAD3"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(9), Margin = new Thickness(2, 6, 2, 2) };
            var grid = new Grid();
            for (int i = 0; i < 5; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var baseRow = new WrapPanel { Margin = new Thickness(1, 2, 1, 5) };
            dateBox = AddTextField(baseRow, "تاریخ شمسی / ISO", JalaliDate.Format(DateTime.Today), 120);
            timeBox = AddTextField(baseRow, "ساعت", DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture), 88);
            operationBox = AddChoices(baseRow, "نوع عملیات", OperationalRegisterOperationSettings.Load(OperationalRegisterOperationSettings.BasketRegister), "", 190);
            accountCodeBox = AddTextField(baseRow, "کد طرف حساب", "", 125);
            accountNameBox = AddTextField(baseRow, "نام طرف حساب", "", 170);
            Grid.SetRow(baseRow, 0); grid.Children.Add(baseRow);

            operationFieldsPanel = new WrapPanel { Margin = new Thickness(1, 1, 1, 2), Visibility = Visibility.Collapsed };
            basketBox = new ComboBox { Width = 190, IsEditable = true, Margin = new Thickness(2), MinHeight = 30, VerticalContentAlignment = VerticalAlignment.Center };
            RefreshBasketChoices();
            quantityBox = new TextBox { Width = 105, Margin = new Thickness(2), MinHeight = 30, VerticalContentAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
            NumericSpinner.Configure(quantityBox, 1m, 0m);
            unitPriceBox = new TextBox { Width = 120, Margin = new Thickness(2), MinHeight = 30, VerticalContentAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
            NumericSpinner.Configure(unitPriceBox, 1m, 0m);
            amountBox = new TextBox { Width = 120, Margin = new Thickness(2), MinHeight = 30, VerticalContentAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
            NumericSpinner.Configure(amountBox, 1m, 0m);
            currencyBox = new ComboBox { Width = 100, Margin = new Thickness(2), MinHeight = 30, VerticalContentAlignment = VerticalAlignment.Center };
            currencyBox.Items.Add("تومان");
            currencyBox.Items.Add("ریال");

            basketFieldBubble = FieldBubble(operationFieldsPanel, "نوع سبد", basketBox, 220, out basketFieldLabel);
            quantityFieldBubble = FieldBubble(operationFieldsPanel, "تعداد سبد", quantityBox, 132, out quantityFieldLabel);
            unitPriceFieldBubble = FieldBubble(operationFieldsPanel, "فی هر سبد", unitPriceBox, 147, out unitPriceFieldLabel);
            amountFieldBubble = FieldBubble(operationFieldsPanel, "مبلغ", amountBox, 147, out amountFieldLabel);
            currencyFieldBubble = FieldBubble(operationFieldsPanel, "واحد پول", currencyBox, 128, out currencyFieldLabel);
            Grid.SetRow(operationFieldsPanel, 1); grid.Children.Add(operationFieldsPanel);

            operationFieldHint = new TextBlock
            {
                Text = "ابتدا نوع عملیات را انتخاب کنید؛ فیلدهای لازم بلافاصله نمایش داده می‌شوند.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#587064"), Margin = new Thickness(5, 1, 5, 5)
            };
            Grid.SetRow(operationFieldHint, 2); grid.Children.Add(operationFieldHint);

            customFieldsSection = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(1, 0, 1, 3) };
            customFieldsSection.Children.Add(new TextBlock
            {
                Text = "ستون‌های اختصاصی همین ردیف", FontWeight = FontWeights.SemiBold, Foreground = Brush("#365B4A"),
                Margin = new Thickness(4, 2, 4, 1)
            });
            customFieldsPanel = new WrapPanel();
            customFieldsSection.Children.Add(customFieldsPanel);
            Grid.SetRow(customFieldsSection, 3); grid.Children.Add(customFieldsSection);

            var guidance = new TextBlock
            {
                Text = "خرید واقعی سبد به نوع سبد، تعداد و فی نیاز دارد؛ تحویل/دریافت به نوع سبد و تعداد؛ عملیات مالی به مبلغ و واحد پول. موارد دیگر فقط فیلدهای پایه را می‌خواهند و می‌توان برایشان با + ستون اختصاصی افزود. ثبت/ویرایش با پشتیبان و ممیزی انجام می‌شود.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#60796E"), Margin = new Thickness(3, 2, 3, 0)
            };
            Grid.SetRow(guidance, 4); grid.Children.Add(guidance);
            border.Child = grid;
            return border;
        }

        private static Border FieldBubble(Panel panel, string title, FrameworkElement editor, double width, out TextBlock titleText)
        {
            var content = new StackPanel();
            titleText = new TextBlock
            {
                Text = title, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brush("#365B4A"),
                Margin = new Thickness(1, 0, 1, 2)
            };
            editor.Margin = new Thickness(1, 1, 1, 0);
            content.Children.Add(titleText);
            content.Children.Add(editor);
            var bubble = new Border
            {
                Width = width, Padding = new Thickness(6, 5, 6, 5), Margin = new Thickness(3, 2, 3, 3),
                CornerRadius = new CornerRadius(12), Background = Brush("#F7FBF8"),
                BorderBrush = Brush("#CFE0D5"), BorderThickness = new Thickness(1), Child = content
            };
            panel.Children.Add(bubble);
            return bubble;
        }

        private void OperationBox_SelectionChanged(object sender, SelectionChangedEventArgs args)
        {
            string operation = Convert.ToString(operationBox.SelectedItem, CultureInfo.InvariantCulture) ?? "";
            if (selectedEntry != null && string.IsNullOrWhiteSpace(selectedEntry.TransactionId) &&
                !string.Equals(previousOperationType, operation, StringComparison.Ordinal))
            {
                IReadOnlyList<string> required = BasketTransactionImportWizard.RequiredManualFields(operation);
                if (!required.Contains(BasketTransactionImportWizard.ManualBasketNameField)) basketBox.Text = "";
                if (!required.Contains(BasketTransactionImportWizard.ManualQuantityField)) quantityBox.Text = "";
                if (!required.Contains(BasketTransactionImportWizard.ManualUnitPriceField)) unitPriceBox.Text = "";
                if (!required.Contains(BasketTransactionImportWizard.ManualAmountField)) amountBox.Text = "";
                if (!required.Contains(BasketTransactionImportWizard.ManualCurrencyField)) currencyBox.SelectedItem = null;
            }
            previousOperationType = operation;
            UpdateOperationFields();
        }

        private void UpdateOperationFields()
        {
            if (operationFieldsPanel == null || operationFieldHint == null) return;
            string operation = Convert.ToString(operationBox.SelectedItem, CultureInfo.InvariantCulture) ?? "";
            IReadOnlyList<string> required = BasketTransactionImportWizard.RequiredManualFields(operation);
            bool basketRequired = required.Contains(BasketTransactionImportWizard.ManualBasketNameField);
            bool quantityRequired = required.Contains(BasketTransactionImportWizard.ManualQuantityField);
            bool priceRequired = required.Contains(BasketTransactionImportWizard.ManualUnitPriceField);
            bool amountRequired = required.Contains(BasketTransactionImportWizard.ManualAmountField);
            bool currencyRequired = required.Contains(BasketTransactionImportWizard.ManualCurrencyField);
            bool hasVisibleField = SetOperationField(basketFieldBubble, basketFieldLabel, "نوع سبد", basketRequired,
                    basketBox != null && !string.IsNullOrWhiteSpace(basketBox.Text)) |
                SetOperationField(quantityFieldBubble, quantityFieldLabel, "تعداد سبد", quantityRequired,
                    quantityBox != null && !string.IsNullOrWhiteSpace(quantityBox.Text)) |
                SetOperationField(unitPriceFieldBubble, unitPriceFieldLabel, "فی هر سبد", priceRequired,
                    unitPriceBox != null && !string.IsNullOrWhiteSpace(unitPriceBox.Text)) |
                SetOperationField(amountFieldBubble, amountFieldLabel, "مبلغ", amountRequired,
                    amountBox != null && !string.IsNullOrWhiteSpace(amountBox.Text)) |
                SetOperationField(currencyFieldBubble, currencyFieldLabel, "واحد پول", currencyRequired,
                    currencyBox != null && currencyBox.SelectedItem != null);
            operationFieldsPanel.Visibility = hasVisibleField ? Visibility.Visible : Visibility.Collapsed;
            if (addExtraFieldButton != null) addExtraFieldButton.IsEnabled = entryWritable && !string.IsNullOrWhiteSpace(operation);

            if (string.IsNullOrWhiteSpace(operation))
                operationFieldHint.Text = "ابتدا نوع عملیات را انتخاب کنید؛ فیلدهای لازم بلافاصله نمایش داده می‌شوند.";
            else if (required.Count == 0)
                operationFieldHint.Text = "برای این عملیات فیلد ثابت الزامی نیست؛ ستون تکمیلی را با + به همین ردیف اضافه کنید.";
            else
            {
                string[] labels = required.Select(field =>
                    field == BasketTransactionImportWizard.ManualBasketNameField ? "نوع سبد" :
                    field == BasketTransactionImportWizard.ManualQuantityField ? "تعداد سبد" :
                    field == BasketTransactionImportWizard.ManualUnitPriceField ? "فی هر سبد" :
                    field == BasketTransactionImportWizard.ManualAmountField ? "مبلغ" : "واحد پول").ToArray();
                operationFieldHint.Text = "فیلدهای الزامی این عملیات: " + string.Join("، ", labels) + " · با * مشخص شده‌اند.";
            }
        }

        private static bool SetOperationField(Border bubble, TextBlock label, string title, bool required, bool hasValue)
        {
            if (bubble == null || label == null) return false;
            bool visible = required || hasValue;
            bubble.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            label.Text = title + (required ? " *" : "");
            label.ToolTip = required ? "برای ثبت این نوع عملیات الزامی است." : null;
            return visible;
        }

        private void BasketBox_SelectionChanged(object sender,SelectionChangedEventArgs args)
        {
            if(quickAddingBasket || !QuickAddItems.IsChoice(basketBox.SelectedItem))return;
            ChoiceItem previous=args.RemovedItems.Cast<object>().OfType<ChoiceItem>().FirstOrDefault();
            int? previousBasketId=previous?.BasketId;
            string previousText=lastBasketText;
            quickAddingBasket=true;
            try
            {
                QuickAddResult result=QuickAddItems.Show(Application.Current?.MainWindow,QuickAddEntity.Basket);
                int? selectId=result?.Id??previousBasketId;
                string fallback=result==null?previousText:result.Name;
                RefreshBasketChoices(selectId,fallback);
                if(result!=null)statusText.Text="سبد افزوده و انتخاب شد؛ ردیف گردش پس از ثبت به آن پیوند می‌خورد.";
            }
            catch(Exception ex)
            {
                RefreshBasketChoices(previousBasketId,previousText);
                statusText.Text="افزودن سبد انجام نشد: "+ex.Message;
            }
            finally {quickAddingBasket=false;}
        }

        private void RefreshBasketChoices(int? selectedBasketId = null,string fallbackText = null)
        {
            basketBox.Items.Clear();
            foreach(Basket basket in Catalog.BasketsForManagement())
                basketBox.Items.Add(new ChoiceItem {BasketId=basket.Id,Name=basket.Name,Label=basket.Name});
            if(QuickAddItems.CanAdd(QuickAddEntity.Basket))basketBox.Items.Add(QuickAddChoice.Instance);
            ChoiceItem selected=selectedBasketId.HasValue
                ?basketBox.Items.Cast<object>().OfType<ChoiceItem>().FirstOrDefault(item=>item.BasketId==selectedBasketId)
                :null;
            if(selected!=null)
            {
                basketBox.SelectedItem=selected;
                lastBasketText=selected.Name;
            }
            else
            {
                basketBox.SelectedIndex=-1;
                basketBox.Text=fallbackText??"";
                lastBasketText=basketBox.Text;
            }
        }

        private void AddColumn(string header, string property, double width)
        {
            ledgerGrid.Columns.Add(new DataGridTextColumn
            {
                Header = header, Binding = new Binding(property), IsReadOnly = true,
                Width = new DataGridLength(width), MinWidth = Math.Min(width, 70)
            });
        }

        private static TextBox AddTextField(Panel panel, string label, string value, double width)
        {
            panel.Children.Add(Label(label));
            var box = new TextBox { Text = value, Width = width, Margin = new Thickness(2), VerticalContentAlignment = VerticalAlignment.Center };
            panel.Children.Add(box);
            return box;
        }

        private static ComboBox AddChoices(Panel panel, string label, IEnumerable<string> items, string selected, double width)
        {
            panel.Children.Add(Label(label));
            var box = new ComboBox { Width = width, Margin = new Thickness(2) };
            foreach (string item in items) box.Items.Add(item);
            box.SelectedItem = selected;
            panel.Children.Add(box);
            return box;
        }

        private static TextBlock Label(string text) => new TextBlock
        {
            Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 2, 2, 2), Foreground = Brush("#365044")
        };

        private void RefreshExtraFieldColumns()
        {
            foreach (DataGridColumn column in dynamicExtraFieldColumns.ToArray())
                ledgerGrid.Columns.Remove(column);
            dynamicExtraFieldColumns.Clear();

            var titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BasketLedgerEntry row in allRows)
                foreach (string title in row.ExtraFieldValues.Keys)
                    if (!string.IsNullOrWhiteSpace(title)) titles.Add(title.Trim());

            foreach (string title in titles.OrderBy(value => value, StringComparer.CurrentCulture))
            {
                var column = new DataGridTextColumn
                {
                    Header = title,
                    Binding = new Binding(nameof(BasketLedgerEntry.ExtraFieldValues))
                    {
                        Mode = BindingMode.OneWay, Converter = ExtraFieldValueConverter, ConverterParameter = title
                    },
                    IsReadOnly = true, Width = new DataGridLength(150), MinWidth = 96
                };
                ledgerGrid.Columns.Add(column);
                dynamicExtraFieldColumns.Add(column);
            }
        }

        private void RefreshRows()
        {
            try
            {
                allRows = BasketLedgerService.LoadRows();
                RefreshExtraFieldColumns();
                ApplySearch();
                statusText.Text = "تعداد کل ردیف‌ها: " + PersianText.Digits(allRows.Count.ToString(CultureInfo.InvariantCulture)) +
                    " · مقدارهای خام واردسازی حفظ می‌شوند؛ واحدهای غیرسبد در شمارش تعداد سبد وارد نمی‌شوند.";
            }
            catch (Exception ex)
            {
                allRows = new List<BasketLedgerEntry>();
                ledgerGrid.ItemsSource = null;
                statusText.Text = "بارگذاری دفتر گردش سبد ناموفق بود: " + ex.Message;
            }
        }

        private void ApplySearch()
        {
            string query = (searchBox?.Text ?? "").Trim();
            IEnumerable<BasketLedgerEntry> rows = allRows;
            if (query.Length > 0)
                rows = rows.Where(row => new[] { row.EventDateFA, row.EventTime, row.OperationType, row.AccountCode, row.AccountNameSnapshot,
                    row.BasketNameSnapshot, row.QuantityExact, row.QuantityUnit, row.UnitPriceExact, row.AmountExact, row.Currency, row.Reference,
                    row.Description, row.ExtraFieldsLabel, row.SourceFileName, row.SourceSheet, row.ImportWarnings }
                    .Any(value => (value ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));
            ledgerGrid.ItemsSource = rows.ToList();
        }

        private void LedgerGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!(ledgerGrid.SelectedItem is BasketLedgerEntry row)) return;
            selectedEntry = Clone(row);
            FillEditor(selectedEntry);
            bool basketQuantity = !selectedEntry.IsImported || selectedEntry.QuantityUnit == "سبد";
            SetEditorWritable(basketQuantity);
            saveButton.ToolTip = selectedEntry.IsImported ? "✓ ثبت ویرایش ممیزی‌شدهٔ ردیف" : "✓ ثبت ویرایش دستی ردیف";
            statusText.Text = !basketQuantity
                ? "واحد مقدار این ردیف واردشده «سبد» نیست؛ برای جلوگیری از تبدیل یا بازنویسی خامِ فایل، فرم محدود تعداد سبد برای آن غیرفعال است."
                : selectedEntry.IsImported
                    ? "ردیف فایل انتخاب شد؛ شناسه و فرادادهٔ مبدأ ثابت می‌ماند و تغییر محتوای رویداد با ممیزی ثبت می‌شود."
                    : "ردیف دستی انتخاب شد؛ ویرایش هم‌زمان با هش نسخه کنترل می‌شود.";
        }

        private void BeginNewEntry()
        {
            selectedEntry = new BasketLedgerEntry
            {
                EventDateFA = JalaliDate.Format(DateTime.Today),
                EventTime = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                OperationType = "",
                QuantityUnit = "سبد",
                Currency = ""
            };
            ledgerGrid.SelectedItem = null;
            FillEditor(selectedEntry);
            SetEditorWritable(true);
            saveButton.Content = "✓";
            saveButton.ToolTip = "بررسی و ثبت ردیف دستی تازه";
            statusText.Text = "ردیف آماده است؛ ابتدا تاریخ، ساعت، نوع عملیات و طرف حساب را تکمیل کنید. فیلدهای لازم پس از انتخاب عملیات نمایش داده می‌شوند.";
        }

        private void SetEditorWritable(bool isBasketTransaction)
        {
            bool enabled = isBasketTransaction && UserSecurityService.HasPermission(AppPermission.EditBasketLedger);
            entryWritable = enabled;
            editor.IsEnabled = enabled;
            saveButton.IsEnabled = enabled;
            dateBox.IsEnabled = enabled;
            timeBox.IsEnabled = enabled;
            operationBox.IsEnabled = enabled;
            accountCodeBox.IsEnabled = enabled;
            accountNameBox.IsEnabled = enabled;
            basketBox.IsEnabled = enabled;
            quantityBox.IsEnabled = enabled;
            unitPriceBox.IsEnabled = enabled;
            amountBox.IsEnabled = enabled;
            currencyBox.IsEnabled = enabled;
            addExtraFieldButton.IsEnabled = enabled && !string.IsNullOrWhiteSpace(Convert.ToString(operationBox.SelectedItem, CultureInfo.InvariantCulture));
        }

        private void FillEditor(BasketLedgerEntry entry)
        {
            dateBox.Text = entry.EventDateFA ?? "";
            timeBox.Text = entry.EventTime ?? "";
            string savedOperation = operationBox.Items.Cast<object>().Select(item => Convert.ToString(item, CultureInfo.InvariantCulture))
                .FirstOrDefault(operation => string.Equals(operation, entry.OperationType, StringComparison.Ordinal));
            if (savedOperation == null && !string.IsNullOrWhiteSpace(entry.OperationType))
            {
                operationBox.Items.Insert(0, entry.OperationType);
                savedOperation = entry.OperationType;
            }
            operationBox.SelectedItem = savedOperation;
            accountCodeBox.Text = entry.AccountCode ?? "";
            accountNameBox.Text = entry.AccountNameSnapshot ?? "";
            basketBox.Text = entry.BasketNameSnapshot ?? "";
            if (entry.BasketId.HasValue)
                basketBox.SelectedItem = basketBox.Items.Cast<object>().OfType<ChoiceItem>().FirstOrDefault(item => item.BasketId == entry.BasketId);
            quantityBox.Text = entry.QuantityExact ?? "";
            unitPriceBox.Text = entry.UnitPriceExact ?? "";
            amountBox.Text = entry.AmountExact ?? "";
            currencyBox.SelectedItem = new[] { "تومان", "ریال" }.Contains(entry.Currency) ? entry.Currency : null;
            LoadExtraFieldEditors(entry);
            UpdateOperationFields();
        }

        private void LoadExtraFieldEditors(BasketLedgerEntry entry)
        {
            extraFieldEditors.Clear();
            customFieldsPanel.Children.Clear();
            customFieldsSection.Visibility = Visibility.Collapsed;
            Dictionary<string, string> fields;
            try { fields = BasketTransactionImportWizard.DeserializeValues(entry?.ExtraFieldsJson); }
            catch { fields = new Dictionary<string, string>(StringComparer.Ordinal); }
            foreach (KeyValuePair<string, string> field in fields.OrderBy(pair => pair.Key, StringComparer.CurrentCulture))
                AddExtraFieldEditor(field.Key, field.Value);
        }

        private void AddExtraFieldEditor(string name, string value)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) return;
            if (extraFieldEditors.TryGetValue(name, out TextBox existing))
            {
                existing.Text = value ?? "";
                customFieldsSection.Visibility = Visibility.Visible;
                return;
            }

            var valueBox = new TextBox
            {
                Text = value ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                MinHeight = 52, MaxHeight = 110, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(5), Margin = new Thickness(1, 2, 1, 0)
            };
            var titleRow = new DockPanel();
            var title = new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, Foreground = Brush("#365B4A"), VerticalAlignment = VerticalAlignment.Center };
            var remove = new Button
            {
                Content = "×", Width = 23, Height = 22, MinWidth = 23, Padding = new Thickness(0),
                Margin = new Thickness(4, 0, 0, 0), ToolTip = "حذف این ستون از پیش‌نویس همین ردیف",
                Foreground = Brush("#8B3A3A")
            };
            DockPanel.SetDock(remove, Dock.Left);
            titleRow.Children.Add(remove);
            titleRow.Children.Add(title);
            var body = new StackPanel();
            body.Children.Add(titleRow);
            body.Children.Add(valueBox);
            var bubble = new Border
            {
                Width = 235, Padding = new Thickness(7), Margin = new Thickness(3),
                CornerRadius = new CornerRadius(12), Background = Brush("#FBFCF9"),
                BorderBrush = Brush("#D4E0D7"), BorderThickness = new Thickness(1), Child = body
            };
            extraFieldEditors[name] = valueBox;
            customFieldsPanel.Children.Add(bubble);
            customFieldsSection.Visibility = Visibility.Visible;
            remove.Click += (sender, args) =>
            {
                extraFieldEditors.Remove(name);
                customFieldsPanel.Children.Remove(bubble);
                customFieldsSection.Visibility = customFieldsPanel.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            };
        }

        private void AddExtraField_Click(object sender, RoutedEventArgs e)
        {
            if (!UserSecurityService.HasPermission(AppPermission.EditBasketLedger))
            {
                statusText.Text = "این حساب اجازهٔ افزودن ستون به دفتر گردش سبد را ندارد.";
                return;
            }
            if (selectedEntry == null) BeginNewEntry();
            if (string.IsNullOrWhiteSpace(Convert.ToString(operationBox.SelectedItem, CultureInfo.InvariantCulture)))
            {
                statusText.Text = "ابتدا نوع عملیات را انتخاب کنید؛ سپس می‌توانید ستون اختصاصی همان ردیف را تعریف کنید.";
                operationBox.Focus();
                return;
            }
            if (!ShowExtraFieldDialog(out string name, out string value)) return;
            AddExtraFieldEditor(name, value);
            statusText.Text = "ستون «" + name + "» به پیش‌نویس همین ردیف افزوده شد؛ مقدار هنگام ثبت در payload ذخیره می‌شود.";
        }

        private bool ShowExtraFieldDialog(out string name, out string value)
        {
            name = "";
            value = "";
            var nameBox = new TextBox { MaxLength = 60, MinHeight = 32, Padding = new Thickness(7, 4, 7, 4) };
            var valueBox = new TextBox
            {
                Name = "BasketCustomFieldFreeText",
                AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 90, MaxHeight = 180,
                MaxLength = 20000, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(7, 5, 7, 5)
            };
            var body = new StackPanel { Margin = new Thickness(16) };
            body.Children.Add(new TextBlock { Text = "نام ستون اختصاصی", FontWeight = FontWeights.SemiBold, Margin = new Thickness(1, 0, 1, 4) });
            body.Children.Add(nameBox);
            body.Children.Add(new TextBlock { Text = "مقدار این ردیف", FontWeight = FontWeights.SemiBold, Margin = new Thickness(1, 10, 1, 4) });
            body.Children.Add(valueBox);
            body.Children.Add(new TextBlock
            {
                Text = "نام یکسان در ردیف‌های دیگر، ستون قابل ردیابی مشترکی می‌سازد؛ مقدارها مستقل از هم ذخیره می‌شوند.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#61756A"), Margin = new Thickness(1, 8, 1, 2)
            });
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
            var accept = new Button { Content = "افزودن ستون", MinWidth = 112, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(3), IsDefault = true };
            var cancel = new Button { Content = "انصراف", MinWidth = 82, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(3), IsCancel = true };
            buttons.Children.Add(accept); buttons.Children.Add(cancel); body.Children.Add(buttons);
            var dialog = new Window
            {
                Title = "ستون اختصاصی ردیف سبد", Owner = Window.GetWindow(this), Width = 400, MinWidth = 360,
                SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false, FlowDirection = FlowDirection.RightToLeft, Background = Brushes.White, Content = body
            };
            string acceptedName = null, acceptedValue = null;
            accept.Click += (control, args) =>
            {
                string candidate = (nameBox.Text ?? "").Trim();
                if (candidate.Length == 0 || candidate.Length > 60 || candidate.IndexOfAny(new[] { '\r', '\n', '|', '[', ']' }) >= 0)
                {
                    UiNotice.Show("نام ستون باید ۱ تا ۶۰ نویسه و در یک سطر باشد.", "نام ستون نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
                    nameBox.Focus();
                    return;
                }
                string[] reservedNames = { "تاریخ", "ساعت", "نوع عملیات", "نوع رویداد", "کد طرف حساب", "نام طرف حساب", "طرف حساب", "نوع سبد", "تعداد سبد", "فی هر سبد", "مبلغ", "واحد پول" };
                if (reservedNames.Any(reserved => string.Equals(reserved, candidate, StringComparison.OrdinalIgnoreCase)) ||
                    extraFieldEditors.Keys.Any(existing => string.Equals(existing, candidate, StringComparison.OrdinalIgnoreCase)))
                {
                    if (!extraFieldEditors.Keys.Any(existing => string.Equals(existing, candidate, StringComparison.OrdinalIgnoreCase)))
                    {
                        UiNotice.Show("این نام متعلق به یکی از فیلدهای ثابت دفتر است؛ نام دیگری انتخاب کنید.", "نام ستون تکراری", MessageBoxButton.OK, MessageBoxImage.Warning);
                        nameBox.Focus();
                        return;
                    }
                }
                acceptedName = candidate;
                acceptedValue = valueBox.Text ?? "";
                dialog.DialogResult = true;
            };
            dialog.Loaded += (control, args) => nameBox.Focus();
            if (dialog.ShowDialog() != true) return false;
            name = acceptedName;
            value = acceptedValue;
            return true;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                BasketLedgerEntry draft = Clone(selectedEntry ?? new BasketLedgerEntry());
                if (!BasketTransactionImportWizard.TryParseDate(dateBox.Text, out DateTime eventDate))
                {
                    statusText.Text = "تاریخ معتبر شمسی یا میلادی وارد کنید.";
                    dateBox.Focus();
                    return;
                }
                if (!BasketTransactionImportWizard.TryParseTime(timeBox.Text, out string eventTime))
                {
                    statusText.Text = "ساعت معتبر وارد کنید؛ نمونه: ۰۸:۳۰.";
                    timeBox.Focus();
                    return;
                }
                draft.EventDateFA = JalaliDate.Format(eventDate.Date);
                draft.EventTime = eventTime;
                draft.OperationType = Convert.ToString(operationBox.SelectedItem, CultureInfo.InvariantCulture)?.Trim() ?? "";
                if (draft.OperationType.Length == 0)
                {
                    statusText.Text = "نوع عملیات دفتر سبد را انتخاب کنید.";
                    operationBox.Focus();
                    return;
                }
                bool isExistingEntry = !string.IsNullOrWhiteSpace(selectedEntry?.TransactionId);
                bool isConfiguredOperation = OperationalRegisterOperationSettings.Load(OperationalRegisterOperationSettings.BasketRegister)
                    .Contains(draft.OperationType, StringComparer.Ordinal);
                if (!isConfiguredOperation && !(isExistingEntry && string.Equals(draft.OperationType, selectedEntry.OperationType, StringComparison.Ordinal)))
                {
                    statusText.Text = "نوع عملیات در تنظیمات دفتر سبد تعریف نشده است؛ ابتدا آن را در تنظیمات همین دفتر اضافه کنید.";
                    operationBox.Focus();
                    return;
                }
                draft.AccountCode = (accountCodeBox.Text ?? "").Trim();
                draft.AccountNameSnapshot = (accountNameBox.Text ?? "").Trim();
                if (draft.AccountCode.Length == 0)
                {
                    statusText.Text = "طرف حساب را با کد حساب وارد کنید.";
                    accountCodeBox.Focus();
                    return;
                }

                draft.BasketNameSnapshot = (basketBox.Text ?? "").Trim();
                ChoiceItem basket = basketBox.SelectedItem as ChoiceItem;
                draft.BasketId = basket?.BasketId;
                if (basket == null && selectedEntry != null &&
                    string.Equals(basketBox.Text, selectedEntry.BasketNameSnapshot, StringComparison.Ordinal))
                    draft.BasketId = selectedEntry.BasketId;
                draft.QuantityExact = (quantityBox.Text ?? "").Trim();
                draft.QuantityUnit = selectedEntry != null && selectedEntry.IsImported ? selectedEntry.QuantityUnit : "سبد";
                draft.UnitPriceExact = (unitPriceBox.Text ?? "").Trim();
                draft.AmountExact = (amountBox.Text ?? "").Trim();
                string selectedCurrency = Convert.ToString(currencyBox.SelectedItem, CultureInfo.InvariantCulture);
                draft.Currency = string.IsNullOrWhiteSpace(selectedCurrency) ? selectedEntry?.Currency ?? "" : selectedCurrency;
                draft.ExtraFieldsJson = BasketTransactionImportWizard.SerializeValues(extraFieldEditors
                    .ToDictionary(pair => pair.Key, pair => pair.Value.Text ?? "", StringComparer.Ordinal));

                IReadOnlyList<string> required = BasketTransactionImportWizard.RequiredManualFields(draft.OperationType);
                if (required.Contains(BasketTransactionImportWizard.ManualBasketNameField) && string.IsNullOrWhiteSpace(draft.BasketNameSnapshot))
                {
                    statusText.Text = "برای این عملیات نوع سبد الزامی است.";
                    basketBox.Focus();
                    return;
                }
                if (required.Contains(BasketTransactionImportWizard.ManualQuantityField))
                {
                    if (!NormalizeRequiredNumber(quantityBox, "تعداد سبد", requireWhole: true, allowZero: false, out string quantityExact)) return;
                    draft.QuantityExact = quantityExact;
                }
                if (required.Contains(BasketTransactionImportWizard.ManualUnitPriceField))
                {
                    if (!NormalizeRequiredNumber(unitPriceBox, "فی هر سبد", requireWhole: false, allowZero: true, out string unitPriceExact)) return;
                    draft.UnitPriceExact = unitPriceExact;
                }
                if (required.Contains(BasketTransactionImportWizard.ManualAmountField))
                {
                    if (!NormalizeRequiredNumber(amountBox, "مبلغ", requireWhole: false, allowZero: true, out string amountExact)) return;
                    draft.AmountExact = amountExact;
                }
                if (required.Contains(BasketTransactionImportWizard.ManualCurrencyField) && draft.Currency != "تومان" && draft.Currency != "ریال")
                {
                    statusText.Text = "برای مبلغ، واحد پول تومان یا ریال را انتخاب کنید.";
                    currencyBox.Focus();
                    return;
                }

                string backup = BasketLedgerService.SaveEntry(draft);
                selectedEntry = Clone(draft);
                RefreshRows();
                ledgerGrid.SelectedItem = allRows.FirstOrDefault(row => row.TransactionId == draft.TransactionId);
                statusText.Text = "ردیف با پشتیبان و ممیزی ثبت شد: " + System.IO.Path.GetFileName(backup) +
                    (draft.IsCountMovement ? " · گردش شمارشی: " + draft.MovementLabel : " · این ردیف در شمارش سبد منظور نمی‌شود.");
            }
            catch (Exception ex) { statusText.Text = ex.Message; }
        }

        private bool NormalizeRequiredNumber(TextBox box, string label, bool requireWhole, bool allowZero, out string exact)
        {
            exact = "";
            string input = (box.Text ?? "").Trim();
            if (input.Length == 0 || !BasketTransactionImportWizard.TryNormalizeManualNumber(input, out exact) ||
                !BasketTransactionImportWizard.TryParseInvariant(exact, out decimal value) || value < 0m ||
                (!allowZero && value == 0m) || (requireWhole && value != decimal.Truncate(value)))
            {
                statusText.Text = requireWhole
                    ? "«" + label + "» باید عدد صحیح مثبت باشد."
                    : "«" + label + "» باید عدد صفر یا مثبتِ معتبر باشد.";
                box.Focus();
                return false;
            }
            exact = value.ToString("0.############################", CultureInfo.InvariantCulture);
            return true;
        }

        private void Import_Click(object sender, RoutedEventArgs e)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ImportBasketLedger))
            {
                UiNotice.Show("این حساب مجوز واردسازی فایل را ندارد؛ اپراتور می‌تواند ردیف‌ها را دستی ثبت یا ویرایش کند.", "دسترسی محدود");
                return;
            }
            var dialog = new OpenFileDialog
            {
                Title = "انتخاب فایل گردش سبد",
                Filter = "Excel / CSV (*.xlsx;*.csv)|*.xlsx;*.csv",
                CheckFileExists = true,
                Multiselect = false
            };
            var host = Application.Current?.MainWindow as MainWindow;
            if (host == null || dialog.ShowDialog(host) != true) return;
            try
            {
                var importer = new BasketTransactionImportWindow(dialog.FileName);
                importer.ImportCompleted += result =>
                {
                    try
                    {
                        RefreshRows();
                        statusText.Text = "ثبت شد: " + PersianText.Digits(result.InsertedRows.ToString(CultureInfo.InvariantCulture)) +
                            " ردیف، ناقص " + PersianText.Digits(result.IncompleteRows.ToString(CultureInfo.InvariantCulture)) +
                            "، تکراری " + PersianText.Digits(result.AlreadyImportedRows.ToString(CultureInfo.InvariantCulture)) +
                            "، تعارض " + PersianText.Digits(result.ConflictingRows.ToString(CultureInfo.InvariantCulture)) +
                            " · پشتیبان: " + System.IO.Path.GetFileName(result.BackupPath);
                    }
                    catch (Exception ex) { statusText.Text = "ثبت انجام شد؛ بازخوانی فهرست ناموفق بود: " + ex.Message; }
                };
                FrameworkElement content = importer.Content as FrameworkElement;
                importer.Content = null;
                if (!host.ShowInlineSubpage(content, importer.Caption)) importer.Content = content;
            }
            catch (Exception ex) { statusText.Text = "واردسازی انجام نشد: " + ex.Message; }
        }

        private static BasketLedgerEntry Clone(BasketLedgerEntry value) => new BasketLedgerEntry
        {
            TransactionId=value.TransactionId,EventDateFA=value.EventDateFA,EventTime=value.EventTime,OperationType=value.OperationType,
            AccountCode=value.AccountCode,AccountNameSnapshot=value.AccountNameSnapshot,BasketId=value.BasketId,BasketNameSnapshot=value.BasketNameSnapshot,
            QuantityExact=value.QuantityExact,QuantityUnit=value.QuantityUnit,AmountExact=value.AmountExact,UnitPriceExact=value.UnitPriceExact,
            DepositExact=value.DepositExact,PurchaseExact=value.PurchaseExact,SourceBalanceExact=value.SourceBalanceExact,Currency=value.Currency,
            Reference=value.Reference,Description=value.Description,ExtraFieldsJson=value.ExtraFieldsJson,RawSourceJson=value.RawSourceJson,
            ImportWarnings=value.ImportWarnings,SourceFileName=value.SourceFileName,SourceSheet=value.SourceSheet,SourceRowNumber=value.SourceRowNumber,
            SourceRecordNumber=value.SourceRecordNumber,ExternalTransactionId=value.ExternalTransactionId,SourceKey=value.SourceKey,
            PayloadHash=value.PayloadHash,CreatedAt=value.CreatedAt,UpdatedAt=value.UpdatedAt
        };

        private static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color);
    }
}

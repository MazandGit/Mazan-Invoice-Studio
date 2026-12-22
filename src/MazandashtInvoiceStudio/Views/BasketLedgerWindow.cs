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

        private readonly DataGrid ledgerGrid;
        private readonly TextBox searchBox;
        private TextBox dateBox;
        private TextBox timeBox;
        private ComboBox operationBox;
        private TextBox accountCodeBox;
        private TextBox accountNameBox;
        private ComboBox basketBox;
        private TextBox quantityBox;
        private ComboBox unitBox;
        private TextBox amountBox;
        private TextBox unitPriceBox;
        private TextBox depositBox;
        private TextBox purchaseBox;
        private TextBox balanceBox;
        private ComboBox currencyBox;
        private TextBox referenceBox;
        private TextBox descriptionBox;
        private readonly TextBlock statusText;
        private readonly Button saveButton;
        private readonly Button importButton;
        private List<BasketLedgerEntry> allRows = new List<BasketLedgerEntry>();
        private BasketLedgerEntry selectedEntry;
        private bool quickAddingBasket;
        private string lastBasketText = "";

        internal DataGrid LedgerGrid => ledgerGrid;

        public BasketLedgerWindow(string selectedTransactionId = null)
        {
            UserSecurityService.Demand(AppPermission.ViewBasketLedger);
            Caption = "دفتر مستقل گردش سبد و صورت‌حساب فروشندگان";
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
                Text = "دفتر مستقل گردش سبد و صورت‌حساب فروشندگان",
                FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Brush("#164B3D")
            });
            heading.Children.Add(new TextBlock
            {
                Text = "این دفتر پرداخت، فاکتور، تراکنش بانکی یا موجودی کاتالوگ را تغییر نمی‌دهد. فقط مقدار صحیح با واحد صریح «سبد» در رویداد تحویل/دریافت در شمارش گردش می‌آید؛ مانده و واحد پول نامعلوم حدس زده نمی‌شوند.",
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
            var countText = new TextBlock { Name = "CountMovementNote", Text = "شمارش صریح سبد: فقط تحویل/دریافت + واحد «سبد» + عدد صحیح مثبت", VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("#526C61"), Margin = new Thickness(8, 2, 2, 2) };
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
            AddColumn("تاریخ شمسی", nameof(BasketLedgerEntry.DateLabel), 108);
            AddColumn("ساعت", nameof(BasketLedgerEntry.EventTime), 74);
            AddColumn("نوع رویداد", nameof(BasketLedgerEntry.OperationType), 170);
            AddColumn("کد حساب", nameof(BasketLedgerEntry.AccountCode), 115);
            AddColumn("نام طرف حساب", nameof(BasketLedgerEntry.AccountNameSnapshot), 155);
            AddColumn("سبد", nameof(BasketLedgerEntry.BasketNameSnapshot), 118);
            AddColumn("مقدار / واحد", nameof(BasketLedgerEntry.QuantityLabel), 105);
            AddColumn("گردش شمارشی", nameof(BasketLedgerEntry.MovementLabel), 110);
            AddColumn("مبلغ", nameof(BasketLedgerEntry.AmountLabel), 100);
            AddColumn("واریز / سپرده", nameof(BasketLedgerEntry.DepositLabel), 110);
            AddColumn("خرید", nameof(BasketLedgerEntry.PurchaseLabel), 100);
            AddColumn("مانده مبدأ", nameof(BasketLedgerEntry.BalanceLabel), 100);
            AddColumn("واحد پول", nameof(BasketLedgerEntry.Currency), 85);
            AddColumn("تکمیل", nameof(BasketLedgerEntry.CompletionLabel), 210);
            AddColumn("مبدأ", nameof(BasketLedgerEntry.SourceLocation), 190);
            Grid.SetRow(ledgerGrid, 2); root.Children.Add(ledgerGrid);

            var editor = BuildEditor();
            editor.IsEnabled = UserSecurityService.HasPermission(AppPermission.EditBasketLedger);
            Grid.SetRow(editor, 3); root.Children.Add(editor);
            var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(2, 4, 2, 0) };
            var closeButton = new Button { Content = "بستن", MinWidth = 90, Margin = new Thickness(3) };
            closeButton.Click += (sender, args) => Close();
            DockPanel.SetDock(closeButton, Dock.Left); footer.Children.Add(closeButton);
            saveButton = new Button { Content = "ثبت ردیف دستی…", MinWidth = 155, Margin = new Thickness(3),
                IsEnabled = UserSecurityService.HasPermission(AppPermission.EditBasketLedger) };
            saveButton.Click += Save_Click;
            DockPanel.SetDock(saveButton, Dock.Right); footer.Children.Add(saveButton);
            statusText = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5), Foreground = Brush("#3D5D4E") };
            footer.Children.Add(statusText);
            Grid.SetRow(footer, 4); root.Children.Add(footer);
            Content = root;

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
            var row1 = new WrapPanel { Margin = new Thickness(1, 2, 1, 5) };
            dateBox = AddTextField(row1, "تاریخ شمسی / ISO", "1405/01/01", 120);
            timeBox = AddTextField(row1, "ساعت", "", 80);
            operationBox = AddChoices(row1, "نوع رویداد", BasketTransactionImportWizard.DefinedOperations, BasketTransactionImportWizard.OtherOperation, 190);
            accountCodeBox = AddTextField(row1, "کد طرف حساب", "", 125);
            accountNameBox = AddTextField(row1, "نام طرف حساب", "", 170);
            Grid.SetRow(row1, 0); grid.Children.Add(row1);

            var row2 = new WrapPanel { Margin = new Thickness(1, 2, 1, 5) };
            row2.Children.Add(Label("نوع / نام سبد"));
            basketBox = new ComboBox { Width = 190, IsEditable = true, Margin = new Thickness(2) };
            RefreshBasketChoices();
            row2.Children.Add(basketBox);
            quantityBox = AddTextField(row2, "مقدار دقیق", "", 105);
            unitBox = AddChoices(row2, "واحد مقدار", BasketTransactionImportWizard.QuantityUnits, "نامشخص", 125);
            amountBox = AddTextField(row2, "مبلغ دقیق · خنثی", "", 125);
            unitPriceBox = AddTextField(row2, "فی دقیق", "", 105);
            Grid.SetRow(row2, 1); grid.Children.Add(row2);

            var row3 = new WrapPanel { Margin = new Thickness(1, 2, 1, 5) };
            depositBox = AddTextField(row3, "واریز / سپرده", "", 125);
            purchaseBox = AddTextField(row3, "خرید", "", 115);
            balanceBox = AddTextField(row3, "مانده مبدأ · تطبیق", "", 140);
            currencyBox = AddChoices(row3, "واحد پول", BasketTransactionImportWizard.CurrencyUnits, "نامشخص", 120);
            referenceBox = AddTextField(row3, "مرجع / سند / بانک", "", 200);
            Grid.SetRow(row3, 2); grid.Children.Add(row3);

            var row4 = new WrapPanel { Margin = new Thickness(1, 2, 1, 3) };
            descriptionBox = AddTextField(row4, "توضیحات", "", 650);
            Grid.SetRow(row4, 3); grid.Children.Add(row4);
            var guidance = new TextBlock
            {
                Text = "ثبت دستی با پشتیبان و رویداد ممیزی انجام می‌شود. ورودی نامعتبر با هشدار حفظ می‌شود؛ برای شمارش سبد، نوع رویداد، واحد و مقدار صحیح را صریح وارد کنید.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#60796E"), Margin = new Thickness(3, 0, 3, 0)
            };
            Grid.SetRow(guidance, 4); grid.Children.Add(guidance);
            border.Child = grid;
            return border;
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

        private void RefreshRows()
        {
            try
            {
                allRows = BasketLedgerService.LoadRows();
                ApplySearch();
                statusText.Text = "تعداد کل ردیف‌ها: " + PersianText.Digits(allRows.Count.ToString(CultureInfo.InvariantCulture)) +
                    " · موارد ناقص جداگانه مشخص‌اند و ماندهٔ مبدأ فقط برای تطبیق است.";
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
                rows = rows.Where(row => new[] { row.EventDateFA, row.OperationType, row.AccountCode, row.AccountNameSnapshot,
                    row.BasketNameSnapshot, row.QuantityExact, row.QuantityUnit, row.AmountExact, row.Currency, row.Reference,
                    row.Description, row.SourceFileName, row.SourceSheet, row.ImportWarnings }
                    .Any(value => (value ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));
            ledgerGrid.ItemsSource = rows.ToList();
        }

        private void LedgerGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!(ledgerGrid.SelectedItem is BasketLedgerEntry row)) return;
            selectedEntry = Clone(row);
            FillEditor(selectedEntry);
            saveButton.Content = selectedEntry.IsImported ? "ثبت ویرایشِ ممیزی‌شده…" : "ثبت ویرایش دستی…";
            statusText.Text = selectedEntry.IsImported
                ? "ردیف فایل انتخاب شد؛ شناسه و فرادادهٔ مبدأ ثابت می‌ماند و تغییر محتوای رویداد با ممیزی ثبت می‌شود."
                : "ردیف دستی انتخاب شد؛ ویرایش هم‌زمان با هش نسخه کنترل می‌شود.";
        }

        private void BeginNewEntry()
        {
            selectedEntry = new BasketLedgerEntry
            {
                EventDateFA = JalaliDate.Format(DateTime.Today),
                OperationType = BasketTransactionImportWizard.OtherOperation,
                QuantityUnit = "نامشخص",
                Currency = ""
            };
            ledgerGrid.SelectedItem = null;
            FillEditor(selectedEntry);
            saveButton.Content = "ثبت ردیف دستی…";
            statusText.Text = "ردیف دستی تازه؛ دست‌کم یک مقدار واقعی وارد کنید. واحد و ارز پیش‌فرض نمی‌شوند.";
        }

        private void FillEditor(BasketLedgerEntry entry)
        {
            dateBox.Text = entry.EventDateFA ?? "";
            timeBox.Text = entry.EventTime ?? "";
            operationBox.SelectedItem = BasketTransactionImportWizard.DefinedOperations.Contains(entry.OperationType, StringComparer.Ordinal)
                ? entry.OperationType : BasketTransactionImportWizard.OtherOperation;
            accountCodeBox.Text = entry.AccountCode ?? "";
            accountNameBox.Text = entry.AccountNameSnapshot ?? "";
            basketBox.Text = entry.BasketNameSnapshot ?? "";
            if (entry.BasketId.HasValue)
                basketBox.SelectedItem = basketBox.Items.Cast<object>().OfType<ChoiceItem>().FirstOrDefault(item => item.BasketId == entry.BasketId);
            quantityBox.Text = entry.QuantityExact ?? "";
            unitBox.SelectedItem = BasketTransactionImportWizard.QuantityUnits.Contains(entry.QuantityUnit, StringComparer.Ordinal)
                ? entry.QuantityUnit : "نامشخص";
            amountBox.Text = entry.AmountExact ?? "";
            unitPriceBox.Text = entry.UnitPriceExact ?? "";
            depositBox.Text = entry.DepositExact ?? "";
            purchaseBox.Text = entry.PurchaseExact ?? "";
            balanceBox.Text = entry.SourceBalanceExact ?? "";
            currencyBox.SelectedItem = BasketTransactionImportWizard.CurrencyUnits.Contains(entry.Currency, StringComparer.Ordinal)
                ? entry.Currency : "نامشخص";
            referenceBox.Text = entry.Reference ?? "";
            descriptionBox.Text = entry.Description ?? "";
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                BasketLedgerEntry draft = Clone(selectedEntry ?? new BasketLedgerEntry());
                draft.EventDateFA = dateBox.Text;
                draft.EventTime = timeBox.Text;
                draft.OperationType = Convert.ToString(operationBox.SelectedItem, CultureInfo.InvariantCulture) ?? "";
                draft.AccountCode = accountCodeBox.Text;
                draft.AccountNameSnapshot = accountNameBox.Text;
                draft.BasketNameSnapshot = basketBox.Text;
                ChoiceItem basket = basketBox.SelectedItem as ChoiceItem;
                draft.BasketId = basket?.BasketId;
                draft.QuantityExact = quantityBox.Text;
                draft.QuantityUnit = Convert.ToString(unitBox.SelectedItem, CultureInfo.InvariantCulture) == "نامشخص" ? "" : Convert.ToString(unitBox.SelectedItem, CultureInfo.InvariantCulture);
                draft.AmountExact = amountBox.Text;
                draft.UnitPriceExact = unitPriceBox.Text;
                draft.DepositExact = depositBox.Text;
                draft.PurchaseExact = purchaseBox.Text;
                draft.SourceBalanceExact = balanceBox.Text;
                draft.Currency = Convert.ToString(currencyBox.SelectedItem, CultureInfo.InvariantCulture) == "نامشخص" ? "" : Convert.ToString(currencyBox.SelectedItem, CultureInfo.InvariantCulture);
                draft.Reference = referenceBox.Text;
                draft.Description = descriptionBox.Text;
                string backup = BasketLedgerService.SaveEntry(draft);
                selectedEntry = Clone(draft);
                RefreshRows();
                ledgerGrid.SelectedItem = allRows.FirstOrDefault(row => row.TransactionId == draft.TransactionId);
                statusText.Text = "ردیف با پشتیبان و ممیزی ثبت شد: " + System.IO.Path.GetFileName(backup) +
                    (draft.IsCountMovement ? " · گردش شمارشی: " + draft.MovementLabel : " · این ردیف در شمارش سبد منظور نمی‌شود.");
            }
            catch (Exception ex) { statusText.Text = ex.Message; }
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

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MazandashtInvoiceStudio;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio.Views
{
    /// <summary>Embedded editor for one-description, one-total purchases outside produce, basket and invoice flows.</summary>
    public sealed class MiscellaneousPurchaseView : WorkspaceView
    {
        private sealed class PartyChoice
        {
            public string Code { get; set; } = "";
            public string Label { get; set; } = "";
            public override string ToString() => Label;
        }

        private sealed class StateChoice
        {
            public string Value { get; set; }
            public string Label { get; set; }
            public override string ToString() => Label;
        }

        private sealed class BankChoice
        {
            public BankTransaction Transaction { get; set; }
            public string Label => Transaction == null ? "" : Transaction.DateLabel + " · " +
                (string.IsNullOrWhiteSpace(Transaction.Bank) ? "بانک نامشخص" : Transaction.Bank) +
                (string.IsNullOrWhiteSpace(Transaction.Reference) ? "" : " · " + Transaction.Reference) +
                " · آزاد: " + Transaction.AvailableAmountLabel + " " + Transaction.Currency +
                " · " + Transaction.ConfirmationLabel;
            public override string ToString() => Label;
        }

        private readonly DataGrid documentsGrid;
        private readonly DataGrid paymentsGrid;
        private readonly DataGrid allocationsGrid;
        private readonly TextBox numberBox, dateBox, descriptionBox, totalBox, notesBox;
        private readonly ComboBox partyBox, currencyBox;
        private readonly TextBox paymentAmountBox, paymentDateBox, paymentDueDateBox, paymentBankBox,
            paymentReferenceBox, paymentChequeBox, paymentNotesBox;
        private FrameworkElement paymentChequeField;
        private readonly ComboBox paymentMethodBox, paymentStateBox, bankTransactionBox;
        private readonly TextBox bankAllocationAmountBox;
        private readonly TextBlock statusText, summaryText;
        private readonly Button saveButton, issueButton, deleteButton, printButton, savePaymentsButton,
            applyPaymentButton, removePaymentButton, openPaymentReceiptButton, loadBankButton, allocateBankButton, unlinkBankButton;
        private readonly ObservableCollection<MiscellaneousPurchasePayment> paymentRows = new ObservableCollection<MiscellaneousPurchasePayment>();
        private MiscellaneousPurchaseDocument currentDocument;
        private MiscellaneousPurchasePayment editingPayment;
        private bool loading, documentDirty, paymentEditorDirty, paymentRowsDirty;
        private bool quickAddingParty, quickAddingPaymentMethod;
        private readonly bool canEdit;

        public MiscellaneousPurchaseView(string documentUid = null)
        {
            UserSecurityService.Demand(AppPermission.ViewMiscPurchases);
            canEdit = UserSecurityService.HasPermission(AppPermission.EditMiscPurchases);
            Caption = "دفتر خرید متفرقه | ثبت و صدور سند";
            MinWidth = 1040; MinHeight = 720;
            FlowDirection = FlowDirection.RightToLeft;
            Background = Brush("#F2F6F3");
            FontFamily = Application.Current?.TryFindResource("AppFont") as FontFamily;

            var root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(215) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var heading = new StackPanel { Margin = new Thickness(3, 0, 3, 8) };
            heading.Children.Add(new TextBlock { Text = "دفتر اسناد خرید متفرقه", FontSize = 23, FontWeight = FontWeights.Bold, Foreground = Brush("#174536") });
            heading.Children.Add(new TextBlock
            {
                Text = "برای هزینه‌هایی غیر از دستمزد، خرید مرکبات و خرید سبد؛ هر سند فقط یک شرح و یک مبلغ کل دارد. این دفتر مستقل از فاکتورهای خرید است.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#536C61"), Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetRow(heading, 0); root.Children.Add(heading);

            var toolbar = new WrapPanel { Margin = new Thickness(1, 3, 1, 8), VerticalAlignment = VerticalAlignment.Center };
            var newButton = Button("＋ سند تازه"); var refreshButton = Button("بازخوانی دفتر");
            saveButton = Button("ذخیرهٔ پیش‌نویس"); issueButton = Button("ثبت و صدور سند");
            deleteButton = Button("حذف پیش‌نویس"); printButton = Button("پیش‌نمایش / چاپ");
            foreach (Button button in new[] { newButton, refreshButton, saveButton, issueButton, deleteButton, printButton }) toolbar.Children.Add(button);
            statusText = new TextBlock { Text = "آماده", VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("#496456"), Margin = new Thickness(12, 2, 4, 2), TextWrapping = TextWrapping.Wrap };
            toolbar.Children.Add(statusText);
            Grid.SetRow(toolbar, 1); root.Children.Add(toolbar);

            documentsGrid = new DataGrid
            {
                IsReadOnly = true, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow,
                HeadersVisibility = DataGridHeadersVisibility.Column, RowHeight = 32, Margin = new Thickness(1, 0, 1, 8),
                EnableRowVirtualization = true, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            AddDocumentColumn("شماره سند", nameof(MiscellaneousPurchaseDocument.DocumentNumber), 135);
            AddDocumentColumn("تاریخ", nameof(MiscellaneousPurchaseDocument.DateLabel), 100);
            AddDocumentColumn("شرح / دسته", nameof(MiscellaneousPurchaseDocument.Description), new DataGridLength(2, DataGridLengthUnitType.Star));
            AddDocumentColumn("فروشنده", nameof(MiscellaneousPurchaseDocument.CustomerNameSnapshot), new DataGridLength(1.2, DataGridLengthUnitType.Star));
            AddDocumentColumn("مبلغ کل", nameof(MiscellaneousPurchaseDocument.TotalLabel), 105);
            AddDocumentColumn("پرداخت‌شده", nameof(MiscellaneousPurchaseDocument.PaidLabel), 105);
            AddDocumentColumn("مانده", nameof(MiscellaneousPurchaseDocument.BalanceLabel), 105);
            AddDocumentColumn("واحد", nameof(MiscellaneousPurchaseDocument.Currency), 65);
            AddDocumentColumn("وضعیت", nameof(MiscellaneousPurchaseDocument.StatusLabel), 85);
            Grid.SetRow(documentsGrid, 2); root.Children.Add(documentsGrid);

            var editorScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var sections = new StackPanel { Margin = new Thickness(1, 1, 1, 5) };
            var documentPanel = SectionPanel("اطلاعات سند · تک‌شرح و مبلغ کل");
            var documentFields = new Grid();
            for (int index = 0; index < 3; index++) documentFields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int index = 0; index < 3; index++) documentFields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            numberBox = Field(documentFields, "شماره سند", 0, 0, isReadOnly: true);
            dateBox = Field(documentFields, "تاریخ سند (شمسی یا میلادی)", 0, 1);
            currencyBox = Choice(documentFields, "واحد پول", new[] { "تومان", "ریال" }, 0, 2);
            partyBox = PartyChoiceField(documentFields, 1, 0);
            descriptionBox = Field(documentFields, "یک شرح / دستهٔ هزینه", 1, 1, columnSpan: 2);
            totalBox = Field(documentFields, "مبلغ کل", 2, 0);
            NumericSpinner.Configure(totalBox, 1m, 0m);
            notesBox = Field(documentFields, "توضیحات تکمیلی (اختیاری)", 2, 1, columnSpan: 2, acceptsReturn: true);
            summaryText = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brush("#315B49"), Margin = new Thickness(2, 8, 2, 0), FontWeight = FontWeights.SemiBold };
            documentPanel.Child = Stack(documentFields, summaryText);
            sections.Children.Add(documentPanel);

            var paymentPanel = SectionPanel("پرداخت‌های سند صادرشده");
            var paymentContent = (StackPanel)paymentPanel.Child;
            paymentContent.Children.Add(new TextBlock
            {
                Text = "پرداخت تأییدشده مانده را کم می‌کند؛ ردیف در انتظار در گزارش پرداخت‌های در انتظار می‌ماند. اگر یک تراکنش بانکی را تخصیص می‌دهید، همان مبلغ را دوباره در اینجا ثبت نکنید.",
                Foreground = Brush("#5B6E63"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 7)
            });
            paymentsGrid = new DataGrid
            {
                IsReadOnly = true, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow,
                HeadersVisibility = DataGridHeadersVisibility.Column, RowHeight = 30, MinHeight = 85, MaxHeight = 165, Margin = new Thickness(1, 1, 1, 5)
            };
            AddPaymentColumn("روش", nameof(MiscellaneousPurchasePayment.Method), 100);
            AddPaymentColumn("مبلغ", nameof(MiscellaneousPurchasePayment.AmountLabel), 100);
            AddPaymentColumn("وضعیت", nameof(MiscellaneousPurchasePayment.ConfirmationLabel), 85);
            AddPaymentColumn("تاریخ پرداخت", nameof(MiscellaneousPurchasePayment.PaymentDateLabel), 105);
            AddPaymentColumn("سررسید", nameof(MiscellaneousPurchasePayment.DueDateLabel), 100);
            AddPaymentColumn("رسید همین ردیف", nameof(MiscellaneousPurchasePayment.ReceiptLabel), 105);
            AddPaymentColumn("بانک / پیگیری / شرح", nameof(MiscellaneousPurchasePayment.Notes), new DataGridLength(1, DataGridLengthUnitType.Star));
            paymentsGrid.ItemsSource = paymentRows;
            paymentsGrid.SelectionChanged += PaymentSelectionChanged;
            paymentContent.Children.Add(paymentsGrid);
            var paymentFields = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            paymentMethodBox = ComboField("روش پرداخت", 120, paymentFields);
            paymentAmountBox = TextField("مبلغ پرداخت", 110, paymentFields);
            NumericSpinner.Configure(paymentAmountBox, 1m, 0m);
            paymentStateBox = ComboField("وضعیت", 120, paymentFields);
            paymentDateBox = TextField("تاریخ پرداخت", 110, paymentFields);
            paymentDueDateBox = TextField("سررسید", 110, paymentFields);
            paymentBankBox = TextField("بانک", 115, paymentFields);
            paymentChequeBox = TextField("شماره چک *", 110, paymentFields);
            paymentChequeField = paymentChequeBox.Parent as FrameworkElement;
            paymentReferenceBox = TextField("کد پیگیری", 110, paymentFields);
            paymentNotesBox = TextField("شرح پرداخت", 160, paymentFields);
            paymentContent.Children.Add(paymentFields);
            var paymentButtons = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            var newPaymentButton = Button("＋ ردیف پرداخت تازه"); applyPaymentButton = Button("اعمال ردیف");
            removePaymentButton = Button("حذف ردیف منتخب"); openPaymentReceiptButton = Button("رسید ردیف منتخب");
            savePaymentsButton = Button("ثبت پرداخت‌ها");
            foreach (Button button in new[] { newPaymentButton, applyPaymentButton, removePaymentButton, openPaymentReceiptButton, savePaymentsButton }) paymentButtons.Children.Add(button);
            paymentContent.Children.Add(paymentButtons);
            sections.Children.Add(paymentPanel);

            var bankPanel = SectionPanel("تخصیص صریح از دفتر تراکنش‌های بانکی");
            var bankContent = (StackPanel)bankPanel.Child;
            bankContent.Children.Add(new TextBlock
            {
                Text = "هیچ تراکنشی خودکار وصل نمی‌شود. فقط پس از انتخاب تراکنش و واردکردن مبلغ، تخصیص ثبت می‌شود؛ تراکنش باید برداشتِ همان فروشنده و همان واحد پول باشد.",
                Foreground = Brush("#5B6E63"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 7)
            });
            allocationsGrid = new DataGrid
            {
                IsReadOnly = true, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow,
                HeadersVisibility = DataGridHeadersVisibility.Column, RowHeight = 30, MinHeight = 72, MaxHeight = 145, Margin = new Thickness(1, 1, 1, 5)
            };
            AddAllocationColumn("تاریخ تراکنش", nameof(MiscPurchaseBankAllocation.DateLabel), 105);
            AddAllocationColumn("بانک", nameof(MiscPurchaseBankAllocation.Bank), 135);
            AddAllocationColumn("پیگیری", nameof(MiscPurchaseBankAllocation.Reference), 115);
            AddAllocationColumn("مبلغ", nameof(MiscPurchaseBankAllocation.AmountLabel), 100);
            AddAllocationColumn("وضعیت", nameof(MiscPurchaseBankAllocation.ConfirmationLabel), 95);
            AddAllocationColumn("شرح تراکنش", nameof(MiscPurchaseBankAllocation.Description), new DataGridLength(1, DataGridLengthUnitType.Star));
            bankContent.Children.Add(allocationsGrid);
            var allocationTools = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            loadBankButton = Button("بارگذاری برداشت‌های آزاد");
            bankTransactionBox = new ComboBox { Width = 380, MinHeight = 31, Margin = new Thickness(3), DisplayMemberPath = "Label", VerticalContentAlignment = VerticalAlignment.Center };
            allocationTools.Children.Add(bankTransactionBox);
            bankAllocationAmountBox = TextField("مبلغ تخصیص", 125, allocationTools);
            NumericSpinner.Configure(bankAllocationAmountBox, 1m, 0m);
            allocateBankButton = Button("تخصیص به همین سند"); unlinkBankButton = Button("لغو تخصیص منتخب");
            allocationTools.Children.Add(loadBankButton); allocationTools.Children.Add(allocateBankButton); allocationTools.Children.Add(unlinkBankButton);
            bankContent.Children.Add(allocationTools);
            sections.Children.Add(bankPanel);

            editorScroll.Content = sections;
            Grid.SetRow(editorScroll, 3); root.Children.Add(editorScroll);
            Content = root;

            ConfigurePaymentChoices();
            AttachDirtyHandlers();
            documentsGrid.SelectionChanged += DocumentSelectionChanged;
            newButton.Click += (sender, args) => BeginNewDocument();
            refreshButton.Click += (sender, args) => { if (ConfirmDiscardDocumentEdits()) RefreshDocuments(); };
            saveButton.Click += (sender, args) => SaveDocument(false);
            issueButton.Click += (sender, args) => SaveDocument(true);
            deleteButton.Click += DeleteDraft;
            printButton.Click += (sender, args) => ShowPrintPreview();
            newPaymentButton.Click += (sender, args) => { if (ConfirmDiscardPaymentEditor()) BeginNewPayment(); };
            applyPaymentButton.Click += (sender, args) => ApplyPaymentLine();
            removePaymentButton.Click += (sender, args) => RemovePaymentLine();
            openPaymentReceiptButton.Click += (sender, args) => OpenPaymentReceiptEvidence();
            savePaymentsButton.Click += (sender, args) => SavePaymentRows();
            loadBankButton.Click += (sender, args) => LoadEligibleBankRows();
            allocateBankButton.Click += (sender, args) => AllocateBankRow();
            unlinkBankButton.Click += (sender, args) => UnlinkBankRow();

            LoadParties();
            RefreshDocuments(documentUid);
            if (string.IsNullOrWhiteSpace(documentUid)) BeginNewDocument();
        }

        public override bool CanClose() => ConfirmDiscardDocumentEdits();

        private void AddDocumentColumn(string header, string property, double width)
        {
            documentsGrid.Columns.Add(new DataGridTextColumn { Header = header, Binding = new Binding(property), Width = width, IsReadOnly = true });
        }
        private void AddDocumentColumn(string header, string property, DataGridLength width)
        {
            documentsGrid.Columns.Add(new DataGridTextColumn { Header = header, Binding = new Binding(property), Width = width, IsReadOnly = true });
        }
        private void AddPaymentColumn(string header, string property, double width)
        {
            paymentsGrid.Columns.Add(new DataGridTextColumn { Header = header, Binding = new Binding(property), Width = width, IsReadOnly = true });
        }
        private void AddPaymentColumn(string header, string property, DataGridLength width)
        {
            paymentsGrid.Columns.Add(new DataGridTextColumn { Header = header, Binding = new Binding(property), Width = width, IsReadOnly = true });
        }
        private void AddAllocationColumn(string header, string property, double width)
        {
            allocationsGrid.Columns.Add(new DataGridTextColumn { Header = header, Binding = new Binding(property), Width = width, IsReadOnly = true });
        }
        private void AddAllocationColumn(string header, string property, DataGridLength width)
        {
            allocationsGrid.Columns.Add(new DataGridTextColumn { Header = header, Binding = new Binding(property), Width = width, IsReadOnly = true });
        }

        private static Border SectionPanel(string title)
        {
            var panel = new StackPanel();
            panel.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brush("#24483A"), Margin = new Thickness(1, 0, 1, 7) });
            return new Border { Child = panel, Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 9), Background = Brushes.White, BorderBrush = Brush("#D8E3DC"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9) };
        }
        private static StackPanel Stack(params UIElement[] elements)
        {
            var panel = new StackPanel(); foreach (UIElement element in elements) panel.Children.Add(element); return panel;
        }
        private static TextBox Field(Grid grid, string label, int row, int column, int columnSpan = 1, bool isReadOnly = false, bool acceptsReturn = false)
        {
            var panel = new StackPanel { Margin = new Thickness(4, 2, 4, 4) };
            panel.Children.Add(new TextBlock { Text = label, Foreground = Brush("#4B6257"), Margin = new Thickness(2, 0, 2, 2) });
            var text = new TextBox { MinHeight = acceptsReturn ? 54 : 31, IsReadOnly = isReadOnly, AcceptsReturn = acceptsReturn,
                TextWrapping = acceptsReturn ? TextWrapping.Wrap : TextWrapping.NoWrap, VerticalContentAlignment = acceptsReturn ? VerticalAlignment.Top : VerticalAlignment.Center,
                Margin = new Thickness(1), Padding = new Thickness(6, 4, 6, 4) };
            panel.Children.Add(text); Grid.SetRow(panel, row); Grid.SetColumn(panel, column); Grid.SetColumnSpan(panel, columnSpan); grid.Children.Add(panel); return text;
        }
        private static ComboBox Choice(Grid grid, string label, IEnumerable<string> choices, int row, int column)
        {
            var panel = new StackPanel { Margin = new Thickness(4, 2, 4, 4) };
            panel.Children.Add(new TextBlock { Text = label, Foreground = Brush("#4B6257"), Margin = new Thickness(2, 0, 2, 2) });
            var box = new ComboBox { ItemsSource = choices.ToList(), MinHeight = 31, Margin = new Thickness(1), VerticalContentAlignment = VerticalAlignment.Center };
            panel.Children.Add(box); Grid.SetRow(panel, row); Grid.SetColumn(panel, column); grid.Children.Add(panel); return box;
        }
        private static ComboBox PartyChoiceField(Grid grid, int row, int column)
        {
            var panel = new StackPanel { Margin = new Thickness(4, 2, 4, 4) };
            panel.Children.Add(new TextBlock { Text = "فروشنده / طرف حساب (اختیاری)", Foreground = Brush("#4B6257"), Margin = new Thickness(2, 0, 2, 2) });
            var box = new ComboBox { DisplayMemberPath = "Label", MinHeight = 31, Margin = new Thickness(1), VerticalContentAlignment = VerticalAlignment.Center };
            panel.Children.Add(box); Grid.SetRow(panel, row); Grid.SetColumn(panel, column); grid.Children.Add(panel); return box;
        }
        private static ComboBox ComboField(string label, double width, Panel parent)
        {
            var panel = new StackPanel { Margin = new Thickness(2), Width = width };
            panel.Children.Add(new TextBlock { Text = label, Foreground = Brush("#4B6257"), Margin = new Thickness(2, 0, 2, 2) });
            var box = new ComboBox { MinHeight = 30, VerticalContentAlignment = VerticalAlignment.Center };
            panel.Children.Add(box); parent.Children.Add(panel); return box;
        }
        private static TextBox TextField(string label, double width, Panel parent)
        {
            var panel = new StackPanel { Margin = new Thickness(2), Width = width };
            panel.Children.Add(new TextBlock { Text = label, Foreground = Brush("#4B6257"), Margin = new Thickness(2, 0, 2, 2) });
            var box = new TextBox { MinHeight = 30, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(5, 3, 5, 3) };
            panel.Children.Add(box); parent.Children.Add(panel); return box;
        }
        private static Button Button(string caption) => new Button { Content = caption, MinHeight = 33, MinWidth = 98, Margin = new Thickness(3), Padding = new Thickness(9, 4, 9, 4) };
        private static System.Windows.Media.Brush Brush(string color) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));

        private void ConfigurePaymentChoices()
        {
            PaymentMethods.Reload();
            IEnumerable<string> methods = PaymentMethods.Items.Count == 0
                ? (IEnumerable<string>)new[] { "نقدی", "انتقال بانکی", "چک", "سایر" }
                : PaymentMethods.Items.ToList();
            paymentMethodBox.ItemsSource = QuickAddItems.WithOption(methods,QuickAddItems.CanAdd(QuickAddEntity.PaymentMethod));
            paymentStateBox.ItemsSource = new[]
            {
                new StateChoice { Value = "confirmed", Label = "تأییدشده" },
                new StateChoice { Value = "pending", Label = "در انتظار پرداخت" }
            };
            paymentStateBox.DisplayMemberPath = "Label";
            paymentStateBox.SelectedValuePath = "Value";
            paymentMethodBox.SelectedIndex = 0;
            paymentStateBox.SelectedValue = "confirmed";
        }

        private void AttachDirtyHandlers()
        {
            foreach (TextBox box in new[] { dateBox, descriptionBox, totalBox, notesBox }) box.TextChanged += (sender, args) => { if (!loading) documentDirty = true; };
            partyBox.SelectionChanged += Party_SelectionChanged;
            currencyBox.SelectionChanged += (sender, args) => { if (!loading) documentDirty = true; };
            foreach (TextBox box in new[] { paymentAmountBox, paymentDateBox, paymentDueDateBox, paymentBankBox, paymentReferenceBox, paymentChequeBox, paymentNotesBox })
                box.TextChanged += (sender, args) => { if (!loading) paymentEditorDirty = true; };
            paymentMethodBox.SelectionChanged += PaymentMethod_SelectionChanged;
            paymentMethodBox.SelectionChanged += (sender, args) => UpdatePaymentChequeFieldVisibility();
            paymentStateBox.SelectionChanged += (sender, args) =>
            {
                if (loading) return;
                paymentEditorDirty = true;
                if (Convert.ToString(paymentStateBox.SelectedValue) == "pending") paymentDateBox.Text = "";
            };
        }

        private void Party_SelectionChanged(object sender,SelectionChangedEventArgs args)
        {
            if(loading || quickAddingParty)return;
            if(QuickAddItems.IsChoice(partyBox.SelectedItem))
            {
                QuickAddVendor(args);
                return;
            }
            documentDirty=true;
        }

        private void QuickAddVendor(SelectionChangedEventArgs args)
        {
            PartyChoice previous=args.RemovedItems.Cast<object>().OfType<PartyChoice>().FirstOrDefault();
            string previousCode=previous?.Code??"";
            quickAddingParty=true;
            try
            {
                QuickAddResult result=QuickAddItems.Show(Application.Current?.MainWindow,QuickAddEntity.Account,"فروشنده");
                string selectedCode=result?.Code??previousCode;
                LoadParties(selectedCode);
                if(result!=null)documentDirty=true;
            }
            catch(Exception ex)
            {
                LoadParties(previousCode);
                statusText.Text="افزودن فروشنده انجام نشد: "+ex.Message;
            }
            finally {quickAddingParty=false;}
        }

        private void PaymentMethod_SelectionChanged(object sender,SelectionChangedEventArgs args)
        {
            if(loading || quickAddingPaymentMethod)return;
            if(!QuickAddItems.IsChoice(paymentMethodBox.SelectedItem))
            {
                paymentEditorDirty=true;
                return;
            }
            string previous=args.RemovedItems.Cast<object>().OfType<string>().FirstOrDefault()??"";
            quickAddingPaymentMethod=true;
            try
            {
                QuickAddResult result=QuickAddItems.Show(Application.Current?.MainWindow,QuickAddEntity.PaymentMethod);
                PaymentMethods.Reload();
                var methods=PaymentMethods.Items.Count==0
                    ?new List<string>{"نقدی","انتقال بانکی","چک","سایر"}:PaymentMethods.Items.ToList();
                string selected=result?.Name??previous;
                if(!string.IsNullOrWhiteSpace(selected)&&!methods.Contains(selected,StringComparer.Ordinal))methods.Add(selected);
                paymentMethodBox.ItemsSource=QuickAddItems.WithOption(methods,QuickAddItems.CanAdd(QuickAddEntity.PaymentMethod));
                paymentMethodBox.SelectedItem=string.IsNullOrWhiteSpace(selected)?null:(object)selected;
                if(result!=null)paymentEditorDirty=true;
            }
            catch(Exception ex)
            {
                var methods=PaymentMethods.Items.ToList();
                if(methods.Count==0)methods.AddRange(new[]{"نقدی","انتقال بانکی","چک","سایر"});
                if(!string.IsNullOrWhiteSpace(previous)&&!methods.Contains(previous,StringComparer.Ordinal))methods.Add(previous);
                paymentMethodBox.ItemsSource=QuickAddItems.WithOption(methods,QuickAddItems.CanAdd(QuickAddEntity.PaymentMethod));
                paymentMethodBox.SelectedItem=string.IsNullOrWhiteSpace(previous)?null:(object)previous;
                statusText.Text="افزودن روش پرداخت انجام نشد: "+ex.Message;
            }
            finally {quickAddingPaymentMethod=false;}
        }

        private void LoadParties(string selectedCode = null)
        {
            if (selectedCode == null) selectedCode = (partyBox?.SelectedItem as PartyChoice)?.Code;
            loading = true;
            try
            {
                var choices = new List<PartyChoice> { new PartyChoice { Code = "", Label = "بدون انتخاب فروشنده" } };
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT Code,Name FROM Customers WHERE PartyRole IN ('فروشنده','هر دو') ORDER BY Name,Code";
                    using (var reader = command.ExecuteReader())
                        while (reader.Read()) choices.Add(new PartyChoice { Code = reader.GetString(0), Label = reader.GetString(1) + " · " + reader.GetString(0) });
                }
                var items = QuickAddItems.WithOption(choices,QuickAddItems.CanAdd(QuickAddEntity.Account));
                partyBox.ItemsSource = items;
                partyBox.SelectedItem = items.Cast<object>().OfType<PartyChoice>().FirstOrDefault(item => item.Code == (selectedCode ?? "")) ?? choices[0];
            }
            finally { loading = false; }
        }

        private void RefreshDocuments(string selectUid = null)
        {
            loading = true;
            try
            {
                List<MiscellaneousPurchaseDocument> rows = MiscellaneousPurchaseService.LoadAll(true);
                documentsGrid.ItemsSource = rows;
                string wanted = selectUid ?? currentDocument?.Uid;
                MiscellaneousPurchaseDocument selected = rows.FirstOrDefault(item => !string.IsNullOrWhiteSpace(wanted) && item.Uid == wanted);
                documentsGrid.SelectedItem = selected;
                if (selected != null) LoadDocument(selected);
                else if (!string.IsNullOrWhiteSpace(wanted))
                {
                    LoadDocument(null);
                    statusText.Text = "سند در فهرست پیدا نشد؛ دفتر بازخوانی شد.";
                }
                else if (currentDocument == null)
                {
                    LoadDocument(null);
                }
            }
            finally { loading = false; }
        }

        private void DocumentSelectionChanged(object sender, SelectionChangedEventArgs args)
        {
            if (loading) return;
            var selected = documentsGrid.SelectedItem as MiscellaneousPurchaseDocument;
            if (selected == null || ReferenceEquals(selected, currentDocument)) return;
            if (!ConfirmDiscardDocumentEdits())
            {
                loading = true; documentsGrid.SelectedItem = currentDocument != null && !string.IsNullOrWhiteSpace(currentDocument.Uid)
                    ? ((IEnumerable<MiscellaneousPurchaseDocument>)documentsGrid.ItemsSource).FirstOrDefault(item => item.Uid == currentDocument.Uid) : null;
                loading = false;
                return;
            }
            LoadDocument(selected);
        }

        private bool ConfirmDiscardDocumentEdits()
        {
            if (!documentDirty && !paymentEditorDirty && !paymentRowsDirty) return true;
            return MessageBox.Show(Application.Current?.MainWindow, "تغییرات ذخیره‌نشده کنار گذاشته شوند؟", "تغییرات ذخیره‌نشده",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        private bool ConfirmDiscardPaymentEditor()
        {
            if (!paymentEditorDirty) return true;
            return MessageBox.Show(Application.Current?.MainWindow, "تغییرات اعمال‌نشدهٔ فرم پرداخت کنار گذاشته شوند؟", "ردیف پرداخت",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        private void LoadDocument(MiscellaneousPurchaseDocument document)
        {
            loading = true;
            try
            {
                currentDocument = document;
                paymentRows.Clear();
                if (document == null)
                {
                    numberBox.Text = "پس از ذخیره شماره می‌گیرد";
                    dateBox.Text = PersianText.Digits(JalaliDate.Format(DateTime.Today));
                    descriptionBox.Text = ""; totalBox.Text = ""; notesBox.Text = "";
                    currencyBox.SelectedItem = "تومان"; partyBox.SelectedIndex = 0;
                    allocationsGrid.ItemsSource = null;
                    statusText.Text = "پیش‌نویس تازه · هنوز ذخیره نشده";
                    summaryText.Text = "شرح، مبلغ کل و واحد پول را وارد کنید. انتخاب فروشنده اختیاری است؛ برای تخصیص بانکی فروشندهٔ ثبت‌شده لازم است.";
                }
                else
                {
                    numberBox.Text = document.DocumentNumber;
                    dateBox.Text = PersianText.Digits(JalaliDate.Format(document.IssueDate));
                    descriptionBox.Text = document.Description;
                    totalBox.Text = PersianText.Digits(document.Total.ToString(CultureInfo.InvariantCulture));
                    notesBox.Text = document.Notes;
                    currencyBox.SelectedItem = document.Currency;
                    partyBox.SelectedItem = partyBox.Items.Cast<PartyChoice>().FirstOrDefault(item => item.Code == document.CustomerCode) ?? partyBox.Items[0];
                    foreach (MiscellaneousPurchasePayment payment in document.Payments) paymentRows.Add(Clone(payment));
                    allocationsGrid.ItemsSource = document.BankAllocations.ToList();
                    statusText.Text = document.DocumentNumber + " · " + document.StatusLabel;
                    RefreshSummary();
                }
                documentsGrid.SelectedItem = document;
                ApplyDocumentPermissions();
                BeginNewPayment();
                bankTransactionBox.ItemsSource = null; bankAllocationAmountBox.Text = "";
                documentDirty = false;
                paymentRowsDirty = false;
            }
            finally { loading = false; }
        }

        private void ApplyDocumentPermissions()
        {
            bool isDraft = currentDocument == null || !currentDocument.IsIssued;
            bool editableDocument = canEdit && isDraft;
            foreach (TextBox box in new[] { dateBox, descriptionBox, totalBox, notesBox }) box.IsReadOnly = !editableDocument;
            partyBox.IsEnabled = editableDocument; currencyBox.IsEnabled = editableDocument;
            saveButton.IsEnabled = canEdit && isDraft;
            issueButton.IsEnabled = canEdit && isDraft;
            deleteButton.IsEnabled = canEdit && currentDocument != null && !string.IsNullOrWhiteSpace(currentDocument.Uid) && isDraft;
            printButton.IsEnabled = currentDocument != null && currentDocument.IsIssued;
            bool canSettle = canEdit && currentDocument != null && currentDocument.IsIssued;
            foreach (Control control in new Control[] { paymentMethodBox, paymentAmountBox, paymentStateBox, paymentDateBox, paymentDueDateBox,
                paymentBankBox, paymentReferenceBox, paymentChequeBox, paymentNotesBox, applyPaymentButton, removePaymentButton, savePaymentsButton })
                control.IsEnabled = canSettle;
            openPaymentReceiptButton.IsEnabled = currentDocument != null && currentDocument.IsIssued &&
                paymentsGrid.SelectedItem is MiscellaneousPurchasePayment selectedPayment && selectedPayment.Id > 0 &&
                !string.IsNullOrWhiteSpace(selectedPayment.EvidenceKey);
            loadBankButton.IsEnabled = canSettle && !string.IsNullOrWhiteSpace(currentDocument?.CustomerCode);
            bankTransactionBox.IsEnabled = canSettle;
            bankAllocationAmountBox.IsEnabled = canSettle;
            allocateBankButton.IsEnabled = canSettle;
            unlinkBankButton.IsEnabled = canSettle;
        }

        private void RefreshSummary()
        {
            if (summaryText == null) return;
            if (currentDocument == null)
            {
                summaryText.Text = "پرداخت و مانده پس از صدور سند و ثبت تسویه محاسبه می‌شود.";
                return;
            }
            summaryText.Text = "وضعیت: " + currentDocument.StatusLabel + "  |  پرداخت تأییدشده: " + currentDocument.PaidLabel + " " + currentDocument.Currency +
                "  |  مانده: " + currentDocument.BalanceLabel + " " + currentDocument.Currency +
                (currentDocument.PendingAmount > 0 ? "  |  در انتظار تأیید: " + Money(currentDocument.PendingAmount) + " " + currentDocument.Currency : "");
        }

        private void BeginNewDocument()
        {
            if (!ConfirmDiscardDocumentEdits()) return;
            documentsGrid.SelectedItem = null;
            LoadDocument(null);
            if (!canEdit) statusText.Text = "این حساب فقط اجازهٔ مشاهده دارد.";
        }

        private void SaveDocument(bool issue)
        {
            try
            {
                if (!canEdit) throw new UnauthorizedAccessException("این حساب اجازهٔ ثبت یا صدور سند خرید متفرقه را ندارد.");
                if (issue && MessageBox.Show(Application.Current?.MainWindow, "این سند خرید متفرقه صادر و در گزارش‌های مالی قطعی شود؟", "صدور سند",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                MiscellaneousPurchaseDocument document = BuildDocumentFromFields();
                currentDocument = MiscellaneousPurchaseService.SaveDocument(document, issue);
                documentDirty = false;
                RefreshDocuments(currentDocument.Uid);
                statusText.Text = currentDocument.DocumentNumber + (issue ? " صادر شد." : " ذخیره شد.");
            }
            catch (Exception ex) { statusText.Text = "ذخیره / صدور انجام نشد: " + ex.Message; }
        }

        private MiscellaneousPurchaseDocument BuildDocumentFromFields()
        {
            DateTime issueDate = FinancialImport.ParseDate(dateBox.Text);
            if (!decimal.TryParse(NormalizeNumber(totalBox.Text), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out decimal total))
                throw new FormatException("مبلغ کل را بدون جداکنندهٔ هزارگان وارد کنید.");
            var party = partyBox.SelectedItem as PartyChoice;
            return new MiscellaneousPurchaseDocument
            {
                Uid = currentDocument?.Uid ?? "", DocumentNumber = currentDocument?.DocumentNumber ?? "",
                IssueDate = issueDate.Date, Description = descriptionBox.Text.Trim(), Total = total,
                Currency = Convert.ToString(currencyBox.SelectedItem), CustomerCode = party?.Code ?? "",
                CustomerNameSnapshot = party?.Label ?? "", Notes = notesBox.Text.Trim(),
                Status = currentDocument?.Status ?? "پیش‌نویس", UpdatedAt = currentDocument?.UpdatedAt ?? ""
            };
        }

        private void DeleteDraft(object sender, RoutedEventArgs args)
        {
            try
            {
                if (currentDocument == null || string.IsNullOrWhiteSpace(currentDocument.Uid)) return;
                if (MessageBox.Show(Application.Current?.MainWindow, "پیش‌نویس «" + currentDocument.DocumentNumber + "» حذف شود؟", "حذف پیش‌نویس",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                MiscellaneousPurchaseService.DeleteDraft(currentDocument.Uid, currentDocument.UpdatedAt);
                string deleted = currentDocument.DocumentNumber;
                currentDocument = null; RefreshDocuments(); BeginNewDocument();
                statusText.Text = "پیش‌نویس «" + deleted + "» حذف شد.";
            }
            catch (Exception ex) { statusText.Text = "حذف انجام نشد: " + ex.Message; }
        }

        private void BeginNewPayment()
        {
            editingPayment = null;
            paymentsGrid.SelectedItem = null;
            loading = true;
            try
            {
                paymentMethodBox.SelectedIndex = paymentMethodBox.Items.Count > 0 ? 0 : -1;
                paymentAmountBox.Text = ""; paymentDateBox.Text = PersianText.Digits(JalaliDate.Format(DateTime.Today));
                paymentDueDateBox.Text = ""; paymentBankBox.Text = ""; paymentReferenceBox.Text = "";
                paymentChequeBox.Text = ""; paymentNotesBox.Text = ""; paymentStateBox.SelectedValue = "confirmed";
                paymentEditorDirty = false;
            }
            finally { loading = false; }
            UpdatePaymentChequeFieldVisibility();
        }

        private void UpdatePaymentChequeFieldVisibility()
        {
            if (paymentChequeField == null) return;
            paymentChequeField.Visibility = IsChequeMethod(Convert.ToString(paymentMethodBox.SelectedItem))
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private static bool IsChequeMethod(string method)
        {
            return !string.IsNullOrWhiteSpace(method) &&
                (method.IndexOf("چک", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 method.IndexOf("cheque", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void UpdatePaymentReceiptButton()
        {
            if (openPaymentReceiptButton == null) return;
            var selected = paymentsGrid.SelectedItem as MiscellaneousPurchasePayment;
            openPaymentReceiptButton.IsEnabled = currentDocument != null && currentDocument.IsIssued &&
                selected != null && selected.Id > 0 && !string.IsNullOrWhiteSpace(selected.EvidenceKey);
        }

        private void OpenPaymentReceiptEvidence()
        {
            var payment = paymentsGrid.SelectedItem as MiscellaneousPurchasePayment;
            if (payment == null || payment.Id <= 0 || string.IsNullOrWhiteSpace(payment.EvidenceKey))
            {
                statusText.Text = "ابتدا پرداخت‌های سند را ثبت کنید؛ سپس ردیف پرداخت را انتخاب و رسید همان ردیف را پیوست کنید.";
                return;
            }
            try
            {
                EvidenceAttachment current = EvidenceAttachmentService.GetAttachment(
                    EvidenceOwnerType.MiscPurchasePayment, payment.EvidenceKey, EvidenceAttachmentKind.Receipt);
                byte[] stagedImage = current?.ImageData;
                string stagedName = current?.OriginalFileName ?? "";
                bool imageChanged = false;
                bool removeImage = false;

                var window = new Window
                {
                    Title = "رسید ردیف پرداخت خرید متفرقه · " + payment.Method + " · " + payment.AmountLabel,
                    Width = 760,
                    Height = 620,
                    MinWidth = 560,
                    MinHeight = 440,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Owner = Application.Current?.MainWindow,
                    FlowDirection = FlowDirection.RightToLeft,
                    Background = Brush("#F2F6F3"),
                    FontFamily = Application.Current?.TryFindResource("AppFont") as System.Windows.Media.FontFamily
                };
                var layout = new Grid { Margin = new Thickness(14) };
                layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var heading = new StackPanel { Margin = new Thickness(2, 0, 2, 8) };
                heading.Children.Add(new TextBlock
                {
                    Text = "دسته‌بندی پیوست: خرید متفرقه → ردیف پرداخت → رسید",
                    FontSize = 17,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brush("#174536")
                });
                heading.Children.Add(new TextBlock
                {
                    Text = "تصویر به‌صورت BLOB در پایگاه‌دادهٔ محلی و همراه با نسخهٔ پشتیبان نگهداری می‌شود؛ هیچ سرویس ابری یا ارسال اینترنتی استفاده نمی‌شود.",
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Brush("#536C61"),
                    Margin = new Thickness(0, 3, 0, 0)
                });
                Grid.SetRow(heading, 0);
                layout.Children.Add(heading);

                var preview = new System.Windows.Controls.Image
                {
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var empty = new TextBlock
                {
                    Text = "برای این ردیف رسیدی ثبت نشده است",
                    Foreground = Brushes.Gray,
                    FontSize = 17,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap
                };
                var previewGrid = new Grid();
                previewGrid.Children.Add(preview);
                previewGrid.Children.Add(empty);
                var frame = new Border
                {
                    Margin = new Thickness(0, 0, 0, 8),
                    Background = Brushes.White,
                    BorderBrush = Brush("#D2DCD8"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10),
                    Child = new ScrollViewer
                    {
                        Content = previewGrid,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
                    }
                };
                Grid.SetRow(frame, 1);
                layout.Children.Add(frame);

                var footer = new StackPanel();
                var actions = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
                var choose = Button("بارگذاری / جایگزینی تصویر…");
                var remove = Button("حذف رسید");
                var save = Button("ذخیره در پایگاه‌داده محلی");
                var close = Button("بستن");
                actions.Children.Add(choose);
                actions.Children.Add(remove);
                actions.Children.Add(save);
                actions.Children.Add(close);
                var fileLabel = new TextBlock { Margin = new Thickness(5, 3, 5, 2), TextWrapping = TextWrapping.Wrap, Foreground = Brush("#4E5F58") };
                var status = new TextBlock { Margin = new Thickness(5, 2, 5, 2), TextWrapping = TextWrapping.Wrap, Foreground = Brush("#4A5B54") };
                footer.Children.Add(actions);
                footer.Children.Add(fileLabel);
                footer.Children.Add(status);
                Grid.SetRow(footer, 2);
                layout.Children.Add(footer);
                window.Content = layout;

                Action refresh = () =>
                {
                    preview.Source = stagedImage == null ? null : BitmapSourceFromBytes(stagedImage);
                    empty.Visibility = stagedImage == null ? Visibility.Visible : Visibility.Collapsed;
                    choose.IsEnabled = canEdit;
                    remove.IsEnabled = canEdit && stagedImage != null;
                    save.IsEnabled = canEdit && imageChanged;
                    fileLabel.Text = stagedImage == null ? "بدون رسید" : stagedName + " · " + (stagedImage.Length / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
                    status.Text = imageChanged
                        ? (removeImage ? "حذف رسید پس از ذخیره اعمال می‌شود." : "تصویر آماده است؛ برای بایگانی محلی «ذخیره» را بزنید.")
                        : current == null ? "رسید اختیاری است؛ در حال حاضر پیوستی ثبت نشده است." : "رسید ثبت‌شده از پایگاه‌داده محلی بارگذاری شد.";
                };
                refresh();

                choose.Click += (sender, args) =>
                {
                    var dialog = new OpenFileDialog
                    {
                        Title = "انتخاب تصویر رسید همین پرداخت",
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
                    if (MessageBox.Show(window, "تصویر رسید از همین ردیف پرداخت حذف شود؟ تا ذخیره، حذف اعمال نمی‌شود.",
                        "حذف رسید ردیف پرداخت", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    stagedImage = null;
                    stagedName = "";
                    imageChanged = true;
                    removeImage = true;
                    refresh();
                };
                save.Click += (sender, args) =>
                {
                    if (!imageChanged) { status.Text = "تغییری برای ذخیره وجود ندارد."; return; }
                    try
                    {
                        string backup = removeImage
                            ? EvidenceAttachmentService.RemoveReceiptImage(EvidenceOwnerType.MiscPurchasePayment, payment.EvidenceKey)
                            : EvidenceAttachmentService.SaveReceiptImage(EvidenceOwnerType.MiscPurchasePayment, payment.EvidenceKey, stagedName, stagedImage);
                        payment.HasReceiptEvidence = !removeImage;
                        paymentsGrid.Items.Refresh();
                        current = removeImage ? null : EvidenceAttachmentService.GetAttachment(
                            EvidenceOwnerType.MiscPurchasePayment, payment.EvidenceKey, EvidenceAttachmentKind.Receipt);
                        imageChanged = false;
                        removeImage = false;
                        stagedImage = current?.ImageData;
                        stagedName = current?.OriginalFileName ?? "";
                        statusText.Text = "رسید «" + payment.Method + "» در پایگاه‌داده محلی ثبت شد؛ پشتیبان: " + System.IO.Path.GetFileName(backup);
                        refresh();
                    }
                    catch (Exception ex) { status.Text = ex.Message; }
                };
                close.Click += (sender, args) => window.Close();
                window.ShowDialog();
            }
            catch (Exception ex) { statusText.Text = "رسید ردیف پرداخت باز نشد: " + ex.Message; }
        }

        private void PaymentSelectionChanged(object sender, SelectionChangedEventArgs args)
        {
            var payment = paymentsGrid.SelectedItem as MiscellaneousPurchasePayment;
            if (loading) return;
            if (payment == null)
            {
                UpdatePaymentReceiptButton();
                return;
            }
            if (!ConfirmDiscardPaymentEditor())
            {
                loading = true;
                paymentsGrid.SelectedItem = editingPayment;
                loading = false;
                UpdatePaymentReceiptButton();
                return;
            }
            editingPayment = payment;
            loading = true;
            try
            {
                paymentMethodBox.SelectedItem = payment.Method;
                paymentAmountBox.Text = PersianText.Digits(payment.Amount.ToString(CultureInfo.InvariantCulture));
                paymentDateBox.Text = payment.PaymentDate.HasValue ? PersianText.Digits(JalaliDate.Format(payment.PaymentDate.Value)) : "";
                paymentDueDateBox.Text = payment.DueDate.HasValue ? PersianText.Digits(JalaliDate.Format(payment.DueDate.Value)) : "";
                paymentBankBox.Text = payment.Bank; paymentReferenceBox.Text = payment.TrackingCode;
                paymentChequeBox.Text = payment.ChequeNumber; paymentNotesBox.Text = payment.Notes;
                paymentStateBox.SelectedValue = payment.ConfirmationState;
                paymentEditorDirty = false;
            }
            finally { loading = false; }
            UpdatePaymentChequeFieldVisibility();
            UpdatePaymentReceiptButton();
        }

        private bool ApplyPaymentLine()
        {
            try
            {
                if (currentDocument == null || !currentDocument.IsIssued) throw new InvalidOperationException("ابتدا سند را صادر کنید.");
                if (!decimal.TryParse(NormalizeNumber(paymentAmountBox.Text), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out decimal amount))
                    throw new FormatException("مبلغ پرداخت را بدون جداکنندهٔ هزارگان وارد کنید.");
                string method = Convert.ToString(paymentMethodBox.SelectedItem);
                if (IsChequeMethod(method) && string.IsNullOrWhiteSpace(paymentChequeBox.Text))
                    throw new ArgumentException("برای هر ردیف چک، شمارهٔ آن را وارد کنید.");
                DateTime? paidDate = ParseOptionalDate(paymentDateBox.Text);
                DateTime? dueDate = ParseOptionalDate(paymentDueDateBox.Text);
                var payment = new MiscellaneousPurchasePayment
                {
                    Id = editingPayment?.Id ?? 0,
                    EvidenceKey = editingPayment?.EvidenceKey ?? "",
                    HasReceiptEvidence = editingPayment?.HasReceiptEvidence ?? false,
                    Method = method, Amount = amount,
                    PaymentDate = paidDate, DueDate = dueDate, Bank = paymentBankBox.Text.Trim(),
                    TrackingCode = paymentReferenceBox.Text.Trim(), ChequeNumber = paymentChequeBox.Text.Trim(),
                    Notes = paymentNotesBox.Text.Trim(), ConfirmationState = Convert.ToString(paymentStateBox.SelectedValue)
                };
                if (editingPayment == null) paymentRows.Add(payment);
                else
                {
                    int index = paymentRows.IndexOf(editingPayment);
                    if (index < 0) throw new InvalidOperationException("ردیف پرداخت انتخاب‌شده دیگر وجود ندارد.");
                    paymentRows[index] = payment;
                }
                paymentsGrid.Items.Refresh();
                paymentRowsDirty = true;
                BeginNewPayment();
                statusText.Text = "ردیف پرداخت آمادهٔ ثبت است؛ برای ذخیرهٔ پایدار «ثبت پرداخت‌ها» را بزنید.";
                return true;
            }
            catch (Exception ex) { statusText.Text = "ردیف پرداخت ثبت نشد: " + ex.Message; return false; }
        }

        private void RemovePaymentLine()
        {
            if (!ConfirmDiscardPaymentEditor()) return;
            if (!(paymentsGrid.SelectedItem is MiscellaneousPurchasePayment selected))
            {
                statusText.Text = "ابتدا یک ردیف پرداخت را انتخاب کنید."; return;
            }
            paymentRows.Remove(selected);
            paymentRowsDirty = true;
            BeginNewPayment();
            statusText.Text = "ردیف از فهرست ویرایش حذف شد؛ برای ثبت تغییرات «ثبت پرداخت‌ها» را بزنید.";
        }

        private void SavePaymentRows()
        {
            try
            {
                if (paymentEditorDirty)
                {
                    if (string.IsNullOrWhiteSpace(paymentAmountBox.Text) && editingPayment == null)
                        throw new InvalidOperationException("فرم پرداخت تغییر کرده است؛ مبلغ را وارد کنید یا با «ردیف پرداخت تازه» آن را پاک کنید.");
                    if (!ApplyPaymentLine()) return;
                }
                if (currentDocument == null || !currentDocument.IsIssued) throw new InvalidOperationException("پرداخت فقط برای سند صادرشده ثبت می‌شود.");
                MiscellaneousPurchaseService.SavePayments(currentDocument.Uid, paymentRows.ToList(), currentDocument.UpdatedAt);
                RefreshDocuments(currentDocument.Uid);
                statusText.Text = "پرداخت‌ها ذخیره شدند؛ ماندهٔ سند و دفتر روزنامه به‌روز شد.";
            }
            catch (Exception ex) { statusText.Text = "ثبت پرداخت‌ها انجام نشد: " + ex.Message; }
        }

        private void LoadEligibleBankRows()
        {
            try
            {
                if (currentDocument == null || !currentDocument.IsIssued) throw new InvalidOperationException("ابتدا سند را ذخیره و صادر کنید.");
                var choices = MiscellaneousPurchaseService.LoadEligibleBankTransactions(currentDocument.Uid)
                    .Select(transaction => new BankChoice { Transaction = transaction }).ToList();
                bankTransactionBox.ItemsSource = choices;
                bankTransactionBox.SelectedIndex = -1;
                bankAllocationAmountBox.Text = "";
                statusText.Text = choices.Count == 0 ? "برداشت بانکیِ آزاد و سازگار پیدا نشد؛ هیچ تراکنشی خودکار تخصیص نمی‌یابد." :
                    "هیچ تراکنشی پیش‌فرض انتخاب نشده است؛ برداشت را خودتان انتخاب و مبلغ دلخواه را وارد کنید.";
            }
            catch (Exception ex) { statusText.Text = "بارگذاری تراکنش‌های آزاد انجام نشد: " + ex.Message; }
        }

        private void AllocateBankRow()
        {
            if (!ConfirmDiscardDocumentEdits()) return;
            try
            {
                if (currentDocument == null) throw new InvalidOperationException("سند خرید متفرقه را انتخاب کنید.");
                var choice = bankTransactionBox.SelectedItem as BankChoice;
                if (choice?.Transaction == null) throw new InvalidOperationException("ابتدا یک تراکنش بانکی آزاد را انتخاب کنید.");
                if (!decimal.TryParse(NormalizeNumber(bankAllocationAmountBox.Text), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out decimal amount))
                    throw new FormatException("مبلغ تخصیص را بدون جداکنندهٔ هزارگان وارد کنید.");
                MiscellaneousPurchaseService.AllocateBankTransaction(currentDocument.Uid, choice.Transaction.TransactionId, amount, currentDocument.UpdatedAt);
                RefreshDocuments(currentDocument.Uid);
                LoadEligibleBankRows();
                statusText.Text = "تخصیص صریح ثبت شد؛ پرداخت و ماندهٔ سند و آزادبودن تراکنش به‌روز شدند.";
            }
            catch (Exception ex) { statusText.Text = "تخصیص انجام نشد: " + ex.Message; }
        }

        private void UnlinkBankRow()
        {
            if (!ConfirmDiscardDocumentEdits()) return;
            try
            {
                if (currentDocument == null) throw new InvalidOperationException("سند خرید متفرقه را انتخاب کنید.");
                if (!(allocationsGrid.SelectedItem is MiscPurchaseBankAllocation allocation))
                    throw new InvalidOperationException("ابتدا یک تخصیص بانکی را انتخاب کنید.");
                if (MessageBox.Show(Application.Current?.MainWindow, "پیوند این تراکنش از سند برداشته شود؟ مبلغ آزاد خواهد شد و در ماندهٔ پرداخت‌شده منظور نمی‌شود.",
                    "لغو تخصیص بانکی", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                MiscellaneousPurchaseService.UnlinkBankAllocation(allocation.AllocationId, currentDocument.Uid);
                RefreshDocuments(currentDocument.Uid);
                LoadEligibleBankRows();
                statusText.Text = "پیوند برداشته شد؛ تراکنش دوباره برای تخصیص صریح آزاد است.";
            }
            catch (Exception ex) { statusText.Text = "لغو تخصیص انجام نشد: " + ex.Message; }
        }

        private void ShowPrintPreview()
        {
            try
            {
                if (currentDocument == null || !currentDocument.IsIssued) throw new InvalidOperationException("پیش‌نمایش و چاپ پس از صدور سند فعال است.");
                MiscellaneousPurchaseDocument saved = MiscellaneousPurchaseService.LoadByUid(currentDocument.Uid);
                if (saved == null) throw new InvalidOperationException("سند صادرشده پیدا نشد.");
                var host = Application.Current?.MainWindow as MainWindow;
                if (host == null) throw new InvalidOperationException("پنجرهٔ اصلی برای نمایش پیش‌نمایش پیدا نشد.");
                host.ShowInlineSubpage(CreatePrintPreviewContent(saved), "پیش‌نمایش سند خرید متفرقه · " + saved.DocumentNumber);
            }
            catch (Exception ex) { statusText.Text = "پیش‌نمایش / چاپ انجام نشد: " + ex.Message; }
        }

        internal DockPanel CreatePrintPreviewContent(MiscellaneousPurchaseDocument saved)
        {
            if (saved == null || !saved.IsIssued) throw new InvalidOperationException("پیش‌نمایش و چاپ پس از صدور سند فعال است.");
            FlowDocument document = MiscellaneousPurchasePrintDocument.Printable(saved);
            var layout = new DockPanel { Margin = new Thickness(10) };
            var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
            var viewer = new FlowDocumentPageViewer { Document = document, Zoom = 90, MinWidth = 600 };
            MazandashtInvoiceStudio.MainWindow.AddPreviewZoomControls(toolbar, viewer, document);
            toolbar.Children.Add(MazandashtInvoiceStudio.MainWindow.CreatePreviewPrintButton(document, "Miscellaneous Purchase " + saved.DocumentNumber));
            DockPanel.SetDock(toolbar, Dock.Top);
            layout.Children.Add(toolbar);
            layout.Children.Add(viewer);
            return layout;
        }

        private static BitmapSource BitmapSourceFromBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            using (var stream = new MemoryStream(bytes, false))
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                if (image.CanFreeze) image.Freeze();
                return image;
            }
        }

        private static MiscellaneousPurchasePayment Clone(MiscellaneousPurchasePayment payment) => new MiscellaneousPurchasePayment
        {
            Id = payment.Id, EvidenceKey = payment.EvidenceKey, HasReceiptEvidence = payment.HasReceiptEvidence,
            Method = payment.Method, Amount = payment.Amount, PaymentDate = payment.PaymentDate,
            DueDate = payment.DueDate, Bank = payment.Bank, TrackingCode = payment.TrackingCode,
            ChequeNumber = payment.ChequeNumber, Notes = payment.Notes, ConfirmationState = payment.ConfirmationState
        };

        private static DateTime? ParseOptionalDate(string value) => string.IsNullOrWhiteSpace(value) ? (DateTime?)null : FinancialImport.ParseDate(value).Date;

        private static string NormalizeNumber(string text)
        {
            var result = new System.Text.StringBuilder();
            foreach (char value in (text ?? "").Trim())
                result.Append(value >= '۰' && value <= '۹' ? (char)('0' + value - '۰') : value >= '٠' && value <= '٩' ? (char)('0' + value - '٠') : value == '٫' ? '.' : value);
            return result.ToString();
        }

        private static string Money(decimal amount) => PersianText.Digits(amount.ToString("#,0.############################", CultureInfo.InvariantCulture));
    }

    internal static class MiscellaneousPurchasePrintDocument
    {
        internal static FlowDocument Printable(MiscellaneousPurchaseDocument document)
        {
            if (document == null || !document.IsIssued) throw new InvalidOperationException("سند صادرشده برای چاپ پیدا نشد.");
            var flow = InternalPrintLayout.Create();
            flow.FlowDirection = FlowDirection.RightToLeft;
            flow.FontFamily = Application.Current?.TryFindResource("AppFont") as FontFamily ?? new FontFamily("Arial");
            flow.ColumnWidth = InternalPrintLayout.UsableWidth(flow);
            flow.Background = Brushes.White;
            flow.Blocks.Add(new Paragraph(new Run("سند خرید متفرقه"))
            {
                FontSize = 23, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(23, 69, 54)), Margin = new Thickness(0, 0, 0, 14)
            });
            flow.Blocks.Add(new Paragraph(new Run("شماره سند: " + PersianText.Digits(document.DocumentNumber) + "     تاریخ: " + document.DateLabel))
            { FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
            flow.Blocks.Add(new Paragraph(new Run("فروشنده: " + (string.IsNullOrWhiteSpace(document.CustomerNameSnapshot) ? "ثبت نشده" : document.CustomerNameSnapshot)))
            { Margin = new Thickness(0, 0, 0, 8) });
            var table = new Table { CellSpacing = 0 };
            table.Columns.Add(new TableColumn { Width = new GridLength(5, GridUnitType.Star) });
            table.Columns.Add(new TableColumn { Width = new GridLength(2, GridUnitType.Star) });
            var group = new TableRowGroup(); table.RowGroups.Add(group);
            AddPrintRow(group, "شرح / دستهٔ هزینه", "مبلغ کل", true);
            AddPrintRow(group, document.Description, Money(document.Total) + " " + document.Currency, false);
            flow.Blocks.Add(table);
            flow.Blocks.Add(new Paragraph(new Run("پرداخت تأییدشده: " + Money(document.Paid) + " " + document.Currency))
            { Margin = new Thickness(0, 13, 0, 3), FontWeight = FontWeights.SemiBold });
            flow.Blocks.Add(new Paragraph(new Run("مانده: " + Money(document.Balance) + " " + document.Currency))
            { Margin = new Thickness(0, 0, 0, 8), FontSize = 16, FontWeight = FontWeights.Bold });
            if (!string.IsNullOrWhiteSpace(document.Notes)) flow.Blocks.Add(new Paragraph(new Run("توضیحات: " + document.Notes)) { Margin = new Thickness(0, 4, 0, 12) });
            if (document.PendingAmount > 0)
                flow.Blocks.Add(new Paragraph(new Run("مبلغ در انتظار تأیید: " + Money(document.PendingAmount) + " " + document.Currency))
                { Margin = new Thickness(0, 0, 0, 10), Foreground = new SolidColorBrush(Color.FromRgb(150, 99, 25)) });
            flow.Blocks.Add(new Paragraph(new Run("این سند به‌صورت یک شرح و مبلغ کل ثبت شده و مستقل از فاکتور خرید مرکبات و دفتر سبد است."))
            { Margin = new Thickness(0, 20, 0, 0), FontSize = 10, Foreground = Brushes.DimGray, TextAlignment = TextAlignment.Center });
            flow.Blocks.Add(new Paragraph(new Run("امضای تنظیم‌کننده: ..............................          تأییدکننده: .............................."))
            { Margin = new Thickness(0, 36, 0, 0), TextAlignment = TextAlignment.Center });
            return flow;
        }

        private static void AddPrintRow(TableRowGroup group, string description, string amount, bool header)
        {
            var row = new TableRow();
            group.Rows.Add(row);
            foreach (string text in new[] { description, amount })
            {
                var paragraph = new Paragraph(new Run(PersianText.Digits(text))) { TextAlignment = TextAlignment.Right };
                var cell = new TableCell(paragraph)
                {
                    BorderBrush = new SolidColorBrush(Color.FromRgb(170, 185, 176)), BorderThickness = new Thickness(0.5),
                    Padding = new Thickness(8), Background = header ? new SolidColorBrush(Color.FromRgb(231, 240, 234)) : Brushes.White
                };
                if (header) cell.FontWeight = FontWeights.Bold;
                row.Cells.Add(cell);
            }
        }

        private static string Money(decimal value) => PersianText.Digits(value.ToString("#,0.############################", CultureInfo.InvariantCulture));
    }
}

using System;
using System.Globalization;
using MazandashtInvoiceStudio.Core;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {

        private int AnimationLevel
        {
            get
            {
                if(!int.TryParse(Database.GetSetting("AnimationLevel",""),out int level))return Hardware.Recommended;
                return level>=0 && level<=2?level:Hardware.Recommended;
            }
        }
        private static TimeSpan AnimationDuration(int level)=>TimeSpan.FromMilliseconds(level==1?130:230);
        private void AnimateInlinePanel()
        {
            int level=AnimationLevel;
            StopInlineAnimation();
            if(level==0)return;
            StartVisualAnimation(InlinePanel,UIElement.OpacityProperty,0,1,level);
            if(level==2)
            {
                var slide=new TranslateTransform(0,0);InlinePanel.RenderTransform=slide;
                StartVisualAnimation(slide,TranslateTransform.YProperty,14,0,level);
            }
        }
        private void NavigationButton_MouseEnter(object sender,MouseEventArgs e)=>OpenNavigation(sender as Button);
        private void NavigationButton_MouseLeave(object sender,MouseEventArgs e)=>QueueNavigationClose();
        private void FullScreen_Click(object sender,RoutedEventArgs e)
        {
            CloseNavigation();
            WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.NoResize;
            WindowState=WindowState.Maximized;
        }
        private void InvoiceWorkspace_Click(object sender,RoutedEventArgs e)=>ShowDashboard();
        private static TabItem Tab(string title,object content)=>new TabItem {Header=title,Content=content,Padding=new Thickness(12,9,12,9)};
        private void ShowSettingsHub(int selected=0,int catalog=0)
        {
            var tabs=new TabControl();var definitions=new TabControl();foreach(var schema in CatalogTransfer.Schemas)definitions.Items.Add(Tab(schema.Title,schema.Key=="Accounts" ? AccountEditor() : DefinitionEditor(schema)));definitions.SelectedIndex=catalog;
            definitions.SelectionChanged+=(sender,args)=>
            {
                if(args.Source==definitions && definitions.SelectedItem is TabItem selectedTab && selectedTab.Content is FrameworkElement editor && editor.Tag is Action reload)reload();
            };
            tabs.Items.Add(Tab("اطلاعات پایه",definitions));tabs.Items.Add(Tab("الگوی ثابت محاسبات",FinanceEditor(true)));var company=new SettingsWindow();company.Closed+=(s,e)=>InlineClose_Click(s,new RoutedEventArgs());tabs.Items.Add(Tab("سربرگ، چاپ و پشتیبان",company));tabs.Items.Add(Tab("ظاهر و نمایش",AppearanceEditor()));tabs.Items.Add(Tab("ورود و خروج گروهی",TransferEditor()));tabs.Items.Add(Tab("ارتباطات و ارسال",CommunicationSettingsPanel()));tabs.SelectedIndex=selected;ShowInline(tabs,"تنظیمات و تعریف اطلاعات پایه");
        }
        private FrameworkElement AccountEditor()
        {
            var editor=new CustomerManagerWindow();editor.Closed+=(s,e)=>InlineClose_Click(s,new RoutedEventArgs());return editor;
        }
        private void Transfer_Click(object sender,RoutedEventArgs e)=>ShowSettingsHub(4);
        private FrameworkElement DefinitionEditor(CatalogSchema schema)
        {
            var panel = new DockPanel { Margin = new Thickness(8) };
            var top = new StackPanel();
            top.Children.Add(Label("برای هر تعریف، «افزودن ردیف» را بزنید؛ پس از تکمیل چند ردیف، «بررسی و پیش‌نمایش» و سپس «ثبت اطلاعات» را انتخاب کنید. ثبت نهایی با نسخه پشتیبان و در یک تراکنش انجام می‌شود."));
            var bar = new WrapPanel();
            var add = new Button { Name = "AddDefinitionRowButton", Content = "＋ افزودن ردیف", MinWidth = 118, Margin = new Thickness(3), Padding = new Thickness(12, 7, 12, 7) };
            var preview = new Button { Content = "بررسی و پیش‌نمایش", MinWidth = 132, Margin = new Thickness(3), Padding = new Thickness(12, 7, 12, 7) };
            var commit = new Button { Name = "DefinitionCommitButton", Content = "ثبت اطلاعات", MinWidth = 112, Margin = new Thickness(3), Padding = new Thickness(12, 7, 12, 7), IsEnabled = false };
            var refresh = new Button { Content = "بارگذاری مجدد", MinWidth = 112, Margin = new Thickness(3), Padding = new Thickness(12, 7, 12, 7) };
            bar.Children.Add(add); bar.Children.Add(preview); bar.Children.Add(commit); bar.Children.Add(refresh);
            top.Children.Add(bar);
            var message = Label("پس از ثبت، اطلاعات در فاکتورهای جدید قابل انتخاب هستند. حذف ردیف از این جدول، رکورد قبلی را از دیتابیس پاک نمی‌کند؛ برای توقف انتخاب‌های جدید، وضعیت را غیرفعال کنید.");
            top.Children.Add(message);
            DockPanel.SetDock(top, Dock.Top);
            panel.Children.Add(top);

            var split = new Grid();
            split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
            split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var table = new DataTable();
            table.ExtendedProperties["UseStableIds"] = true;
            foreach (var field in schema.Fields) table.Columns.Add(field.Key);
            table.Columns.Add("Id", typeof(int)); // Stable row identity for edits; excluded from import/export mapping.
            if (schema.Key == "CargoBaskets") table.Columns.Add("BasketId", typeof(int));

            var grid = new DataGrid
            {
                Name = "DefinitionGrid",
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = true,
                MinHeight = 220,
                Margin = new Thickness(0, 8, 0, 8),
                RowHeight = 38,
                HeadersVisibility = DataGridHeadersVisibility.Column
            };

            var colorOptions = new[]
            {
                new { Name = "⚪ سفید", Hex = "#FFFFFF" },
                new { Name = "◻ طوسی روشن", Hex = "#D8D8D8" },
                new { Name = "◼ طوسی", Hex = "#858585" },
                new { Name = "⚫ مشکی", Hex = "#30343B" },
                new { Name = "🔵 آبی", Hex = "#3478B8" },
                new { Name = "🟢 سبز", Hex = "#39845A" },
                new { Name = "🔴 قرمز", Hex = "#B94747" },
                new { Name = "🟡 زرد", Hex = "#E8C84A" },
                new { Name = "🟠 نارنجی", Hex = "#E58A36" },
                new { Name = "خاکستری آبی", Hex = "#D8E1E8" }
            };
            var statusOptions = new[]
            {
                new { Name = "فعال", Value = "1" },
                new { Name = "غیرفعال", Value = "0" }
            };

            foreach (var field in schema.Fields)
            {
                if (field.Key == "PartyRole")
                {
                    grid.Columns.Add(new DataGridComboBoxColumn
                    {
                        Header = field.Title,
                        ItemsSource = new[] { "خریدار", "فروشنده", "هر دو", "نامشخص" },
                        SelectedItemBinding = new System.Windows.Data.Binding(field.Key) { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                        Width = new DataGridLength(1, DataGridLengthUnitType.Star)
                    });
                }
                else if (field.Key == "ColorHex")
                {
                    grid.Columns.Add(CatalogColorColumn.Create(field.Title, field.Key, colorOptions.Select(color => color.Hex).ToArray()));
                }
                else if (field.Key == "IsActive")
                {
                    grid.Columns.Add(new DataGridComboBoxColumn
                    {
                        Header = field.Title,
                        ItemsSource = statusOptions,
                        DisplayMemberPath = "Name",
                        SelectedValuePath = "Value",
                        SelectedValueBinding = new System.Windows.Data.Binding(field.Key) { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                        Width = new DataGridLength(0.8, DataGridLengthUnitType.Star)
                    });
                }
                else if (field.Key == "CargoName" && schema.Key == "CargoBaskets")
                {
                    grid.Columns.Add(new DataGridComboBoxColumn
                    {
                        Header = field.Title,
                        ItemsSource = Catalog.LoadsForManagement(),
                        DisplayMemberPath = "Name",
                        SelectedValuePath = "Name",
                        SelectedValueBinding = new System.Windows.Data.Binding(field.Key) { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                        Width = new DataGridLength(1.2, DataGridLengthUnitType.Star)
                    });
                }
                else if (field.Key == "BasketName" && schema.Key == "CargoBaskets")
                {
                    grid.Columns.Add(new DataGridComboBoxColumn
                    {
                        Header = field.Title,
                        ItemsSource = Catalog.BasketsForManagement(),
                        DisplayMemberPath = "DisplayLabel",
                        SelectedValuePath = "Id",
                        SelectedValueBinding = new System.Windows.Data.Binding("BasketId") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                        SortMemberPath = "BasketId",
                        Width = new DataGridLength(1.5, DataGridLengthUnitType.Star)
                    });
                }
                else
                {
                    bool derivedTare = field.Key == "TareExact" && schema.Key == "CargoBaskets";
                    grid.Columns.Add(new DataGridTextColumn
                    {
                        Header = field.Title,
                        Binding = new System.Windows.Data.Binding(field.Key) { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                        IsReadOnly = derivedTare,
                        Width = new DataGridLength(field.Key == "Details" || field.Key == "ProductName" ? 2 : 1, DataGridLengthUnitType.Star)
                    });
                }
            }

            var result = new DataGrid { IsReadOnly = true, AutoGenerateColumns = true, MinHeight = 140 };
            Grid.SetRow(result, 1);
            split.Children.Add(grid);
            split.Children.Add(result);
            panel.Children.Add(split);
            ImportPlan plan = null;

            Action invalidate = () =>
            {
                plan = null;
                commit.IsEnabled = false;
                result.ItemsSource = null;
            };

            Action load = () =>
            {
                grid.ItemsSource = null;
                table.Clear();
                if(schema.Key=="CargoBaskets")
                {
                    foreach(var column in grid.Columns.OfType<DataGridComboBoxColumn>())
                        column.ItemsSource=column.SelectedValuePath=="Id"?(System.Collections.IEnumerable)Catalog.BasketsForManagement():Catalog.LoadsForManagement();
                }
                foreach (DataRow source in CatalogTransfer.Load(schema.Key).Rows)
                {
                    var values = schema.Fields.Select(field => Convert.ToString(source[field.Key], System.Globalization.CultureInfo.InvariantCulture)).Cast<object>().ToArray();
                    var row = table.NewRow();
                    for (int i = 0; i < schema.Fields.Length; i++) row[schema.Fields[i].Key] = values[i] ?? "";
                    row["Id"] = source["Id"] == DBNull.Value ? (object)DBNull.Value : Convert.ToInt32(source["Id"], System.Globalization.CultureInfo.InvariantCulture);
                    if (schema.Key == "CargoBaskets")
                    {
                        var basket = Catalog.BasketsForManagement().FirstOrDefault(item =>
                            item.Name == Convert.ToString(source["BasketName"]) &&
                            item.TareKg.ToString("0.############################", System.Globalization.CultureInfo.InvariantCulture) ==
                            Convert.ToString(source["TareExact"], System.Globalization.CultureInfo.InvariantCulture));
                        row["BasketId"] = basket == null ? (object)DBNull.Value : basket.Id;
                    }
                    table.Rows.Add(row);
                }
                table.AcceptChanges();
                grid.ItemsSource = table.DefaultView;
                invalidate();
                message.Text = "اطلاعات ثبت‌شده بارگذاری شد. برای تعریف جدید، افزودن ردیف را انتخاب کنید.";
            };

            table.RowChanged += (sender, args) => invalidate();
            table.RowDeleted += (sender, args) => invalidate();

            grid.CellEditEnding += (sender, args) =>
            {
                if (schema.Key != "CargoBaskets" || args.Column.SortMemberPath != "BasketId" || args.EditAction != DataGridEditAction.Commit) return;
                var row = args.Row.Item as DataRowView;
                var editor = args.EditingElement as ComboBox;
                if (row == null || row.Row.RowState == DataRowState.Deleted) return;
                var basket = editor == null ? null : editor.SelectedItem as MazandashtInvoiceStudio.Models.Basket;
                int basketId;
                if (basket != null) basketId = basket.Id;
                else if (editor != null && editor.SelectedValue != null) basketId = Convert.ToInt32(editor.SelectedValue, System.Globalization.CultureInfo.InvariantCulture);
                else if (row["BasketId"] != DBNull.Value) basketId = Convert.ToInt32(row["BasketId"], System.Globalization.CultureInfo.InvariantCulture);
                else return;
                if (basket == null) basket = Catalog.BasketsForManagement().FirstOrDefault(item => item.Id == basketId);
                if (basket == null) return;
                // The selected Basket object is authoritative; persist its ID, name and tare together.
                row["BasketId"] = basket.Id;
                row["BasketName"] = basket.Name;
                row["TareExact"] = basket.TareKg.ToString("0.############################", System.Globalization.CultureInfo.InvariantCulture);
            };

            add.Click += (sender, args) =>
            {
                var row = table.NewRow();
                row["Id"] = DBNull.Value;
                foreach (var field in schema.Fields)
                {
                    if (field.Key == "ColorHex") row[field.Key] = "#FFFFFF";
                    else if (field.Key == "IsActive") row[field.Key] = "1";
                    else if (field.Key == "PartyRole") row[field.Key] = "خریدار";
                    else if (field.Key == "LossExact" || field.Key == "PriceExact" || field.Key == "SortOrder") row[field.Key] = "0";
                    else if (field.Key == "TareExact" && schema.Key != "CargoBaskets") row[field.Key] = "0";
                    else row[field.Key] = "";
                }
                if (schema.Key == "CargoBaskets") row["BasketId"] = DBNull.Value;
                table.Rows.Add(row);
                var view = table.DefaultView[table.Rows.Count - 1];
                grid.SelectedItem = view;
                grid.ScrollIntoView(view);
                var first = grid.Columns.FirstOrDefault(column => !column.IsReadOnly && column.Visibility == Visibility.Visible);
                if (first != null)
                {
                    grid.CurrentCell = new DataGridCellInfo(view, first);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        grid.Focus();
                        grid.BeginEdit();
                    }), System.Windows.Threading.DispatcherPriority.Input);
                }
            };

            preview.Click += (sender, args) =>
            {
                try
                {
                    grid.CommitEdit(DataGridEditingUnit.Cell, true);
                    grid.CommitEdit(DataGridEditingUnit.Row, true);
                    plan = CatalogTransfer.Prepare(new[] { CatalogTransfer.Automatic(schema.Key, table, "replace") });
                    result.ItemsSource = plan.Preview.DefaultView;
                    commit.IsEnabled = !plan.HasErrors && plan.Changes.Count > 0;
                    message.Text = Summary(plan);
                }
                catch (Exception ex) { message.Text = "پیش‌نمایش ساخته نشد: " + ex.Message; }
            };

            commit.Click += async (sender, args) =>
            {
                if (plan == null) return;
                commit.IsEnabled = false;
                grid.IsEnabled = false;
                add.IsEnabled = false;
                preview.IsEnabled = false;
                refresh.IsEnabled = false;
                var approved = plan;
                try
                {
                    string backup = await Task.Run(() => CatalogTransfer.Commit(approved));
                    message.Text = "ثبت اطلاعات با موفقیت انجام شد. نسخه پشتیبان: " + backup;
                    LoadCustomers();
                    ReloadCatalog();
                    load();
                }
                catch (Exception ex) { message.Text = "ثبت انجام نشد: " + ex.Message; }
                finally
                {
                    grid.IsEnabled = true;
                    add.IsEnabled = true;
                    preview.IsEnabled = true;
                    refresh.IsEnabled = true;
                }
            };

            // Refresh reference choices after defining cargo/baskets in another tab, while preserving pending edits.
            panel.Tag = (Action)(() =>
            {
                if(!table.Rows.Cast<DataRow>().Any(row=>row.RowState!=DataRowState.Unchanged))load();
            });
            refresh.Click += (sender, args) => load();
            load();
            return panel;
        }

        private static string Summary(ImportPlan p)=>"جدید: "+p.Added+" | ادغام: "+p.Updated+" | بدون تغییر: "+p.Unchanged+(p.HasErrors?" — خطاها را پیش از ثبت اصلاح کنید.":" — آماده ثبت با نسخه پشتیبان.");
        private FrameworkElement TransferEditor()
        {
            var tabs=new TabControl();
            tabs.Items.Add(Tab("اطلاعات پایه",TransferTableEditor(false)));
            tabs.Items.Add(Tab("فاکتور و پرداخت",TransferTableEditor(true)));
            tabs.Items.Add(Tab("واردسازی چندشیتی دفاتر",MultiSheetLedgerImportEditor()));
            tabs.Items.Add(Tab("قالب و دفتر باسکول",WeighbridgeTemplateEditor()));
            return tabs;
        }

        private FrameworkElement MultiSheetLedgerImportEditor()
        {
            var root=new DockPanel {Margin=new Thickness(8)};
            var top=new StackPanel();
            top.Children.Add(Label("دفتر مقصد را انتخاب کنید، سپس یک یا چند شیت را به صف بیفزایید. هر ردیف یک رکورد مستقل می‌ماند؛ پیش از ثبت، موارد تکراری و نیازمند اصلاح را بررسی کنید. ثبت دفترها نسخهٔ پشتیبان و گزارش منبع دارد."));
            var destinationBar=new WrapPanel {Margin=new Thickness(0,2,0,8)};
            destinationBar.Children.Add(new TextBlock {Text="دفتر مقصد",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,3,8,3)});
            var destination=Choice(new[]{"دفتر باسکول","دفتر تراکنش‌های بانکی"});
            destination.MinWidth=220;
            destinationBar.Children.Add(destination);
            top.Children.Add(destinationBar);
            DockPanel.SetDock(top,Dock.Top);
            root.Children.Add(top);
            var content=new ContentControl();
            FrameworkElement weighbridge=WeighbridgeImportEditor();
            FrameworkElement bank=BankTransactionImportLauncherEditor();
            content.Content=weighbridge;
            root.Children.Add(content);
            destination.SelectionChanged+=(sender,args)=>content.Content=destination.SelectedIndex==1?bank:weighbridge;
            return root;
        }

        private FrameworkElement BankTransactionImportLauncherEditor()
        {
            var root=new StackPanel {Margin=new Thickness(8)};
            root.Children.Add(Label("واردسازی دفتر مستقل بانکی: شیت‌های یک فایل را جداگانه نگاشت و به صف اضافه کنید. ردیف ناقص با هشدار در دفتر می‌ماند و تا تکمیل، قابل تخصیص به فاکتور نیست؛ پرداخت فاکتوری ساخته نمی‌شود."));
            var open=new Button {Name="OpenBankLedgerImportButton",Content="۱ · انتخاب فایل گردش بانکی",MinWidth=210,Margin=new Thickness(3),ToolTip="فایل Excel، CSV یا HTML را انتخاب کنید؛ در پنجره بعد شیت‌های لازم را به یک صف واردسازی می‌افزایید."};
            var message=Label("فایل انتخاب نشده است.");
            message.TextWrapping=TextWrapping.Wrap;
            root.Children.Add(open);
            root.Children.Add(message);
            open.Click+=(sender,args)=>
            {
                var dialog=new OpenFileDialog {Title="انتخاب فایل صورت‌حساب بانکی",Filter="فایل‌های Excel، CSV و HTML|*.xlsx;*.xlsm;*.csv;*.html;*.htm|Excel Workbook (*.xlsx;*.xlsm)|*.xlsx;*.xlsm|CSV (*.csv)|*.csv|HTML table (*.html;*.htm)|*.html;*.htm",CheckFileExists=true,Multiselect=false};
                if(dialog.ShowDialog(this)!=true)return;
                try
                {
                    var importWindow=new BankTransactionImportWindow(dialog.FileName) {Owner=this};
                    if(importWindow.ShowDialog()==true)
                    {
                        var result=importWindow.Result;
                        message.Text="گزارش دفتر بانکی: "+PersianText.Digits(result.InsertedRows.ToString(CultureInfo.InvariantCulture))+" ردیف جدید؛ "+
                            PersianText.Digits(result.IncompleteRows.ToString(CultureInfo.InvariantCulture))+" ناقص؛ "+
                            PersianText.Digits(result.AlreadyImportedRows.ToString(CultureInfo.InvariantCulture))+" تکراری؛ "+
                            PersianText.Digits(result.ConflictingRows.ToString(CultureInfo.InvariantCulture))+" تعارض. منابع: "+result.SourceSummary+
                            " پشتیبان: "+(string.IsNullOrWhiteSpace(result.BackupPath)?"لازم نبود":Path.GetFileName(result.BackupPath));
                    }
                }
                catch(Exception ex){message.Text="واردسازی انجام نشد: "+ex.Message;}
            };
            return root;
        }
        private FrameworkElement WeighbridgeTemplateEditor()
        {
            var tabs=new TabControl();
            tabs.Items.Add(Tab("قالب و ستونها",WeighbridgeContractEditor()));
            FrameworkElement ledger=WeighbridgeLedgerEditor();
            tabs.Items.Add(Tab("دفتر عملیاتی",ledger));
            tabs.SelectionChanged+=(sender,args)=>
            {
                if(args.Source==tabs&&tabs.SelectedIndex==1&&ledger.Tag is Action reload)reload();
            };
            tabs.SelectedIndex=1;
            return tabs;
        }
        private FrameworkElement WeighbridgeLedgerEditor()
        {
            var root=new DockPanel {Margin=new Thickness(8),LastChildFill=true};
            Popup costPopup=null;
            NameScope.SetNameScope(root,new NameScope());
            var toolbar=new StackPanel();
            toolbar.Children.Add(Label("دفتر باسکول مستقل از فاکتور و پرداخت است. تاریخ و ساعت برای کلید یکتای ردیف لازم‌اند؛ فیلدهای دیگر می‌توانند خالی بمانند و بعداً تکمیل شوند. کامل‌بودن به‌تنهایی مجوز فاکتور نیست: فقط ردیف کاملِ صریحاً تأییدشده قابل پیوند است. هر ویرایش، تأیید قبلی را باطل می‌کند."));
            var actions=new WrapPanel {Margin=new Thickness(0,3,0,4)};
            var add=new Button {Content="＋ افزودن ردیف",MinWidth=130,Margin=new Thickness(3),Padding=new Thickness(10,6,10,6),ToolTip="یک ردیف آمادهٔ ورود در بالای دفتر اضافه میکند."};
            var transport=new Button {Content="هزینهٔ حمل…",MinWidth=120,Margin=new Thickness(3),Padding=new Thickness(10,6,10,6),ToolTip="هزینهٔ حمل ردیف انتخاب‌شده را در پنجرهٔ جداگانه وارد کنید."};
            var refresh=new Button {Content="بارگذاری مجدد",MinWidth=112,Margin=new Thickness(3),Padding=new Thickness(10,6,10,6)};
            actions.Children.Add(add);actions.Children.Add(transport);actions.Children.Add(refresh);toolbar.Children.Add(actions);
            var message=Label("پس از تکمیل ردیف، اقدام «تأیید» آن را برای فاکتور قابل انتخاب می‌کند. ردیف ناقص را ویرایش کنید؛ هیچ ردیفی صرفاً به‌دلیل کامل‌بودن تأیید نمی‌شود.");
            toolbar.Children.Add(message);
            DockPanel.SetDock(toolbar,Dock.Top);root.Children.Add(toolbar);

            var ledgerRows=new ObservableCollection<WeighbridgeLedgerUiRow>();
            var unresolvedRows=new ObservableCollection<WeighbridgeLedgerUiRow>();
            var unresolvedHeader=new TextBlock {FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(Color.FromRgb(122,82,34))};
            var unresolvedGrid=new DataGrid
            {
                AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false,
                HeadersVisibility=DataGridHeadersVisibility.Column,RowHeight=34,MaxHeight=190,MinHeight=70,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                FlowDirection=FlowDirection.RightToLeft,ItemsSource=unresolvedRows
            };
            var unresolvedExpander=new Expander {Header=unresolvedHeader,Content=unresolvedGrid,IsExpanded=false,Margin=new Thickness(2,3,2,6),Padding=new Thickness(5),Visibility=Visibility.Collapsed};
            void RefreshUnresolvedRows()
            {
                List<WeighbridgeLedgerUiRow> pending=ledgerRows.Where(row=>row.NeedsResolution).ToList();
                unresolvedRows.Clear();foreach(WeighbridgeLedgerUiRow row in pending)unresolvedRows.Add(row);
                unresolvedHeader.Text="موارد تعیین‌تکلیف‌نشده · "+PersianText.Digits(pending.Count.ToString(CultureInfo.InvariantCulture));
                unresolvedExpander.Visibility=pending.Count==0?Visibility.Collapsed:Visibility.Visible;
            }
            var grid=new DataGrid
            {
                AutoGenerateColumns=false,IsReadOnly=false,CanUserAddRows=false,CanUserDeleteRows=false,
                CanUserSortColumns=false,CanUserReorderColumns=false,SelectionUnit=DataGridSelectionUnit.FullRow,
                HeadersVisibility=DataGridHeadersVisibility.Column,RowHeight=38,ColumnHeaderHeight=42,MinHeight=300,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                FlowDirection=FlowDirection.RightToLeft,ItemsSource=ledgerRows
            };
            grid.Columns.Add(LedgerTextColumn("تاریخ","EventDateFA",112));
            grid.Columns.Add(LedgerTextColumn("ساعت","EventTime",82));
            var operationColumn=new DataGridComboBoxColumn
            {
                Header="نوع عملیات",ItemsSource=new[]{"","خرید","فروش"},SelectedItemBinding=new Binding("OperationDisplay"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},MinWidth=100
            };
            grid.Columns.Add(operationColumn);
            var accountColumn=new DataGridComboBoxColumn
            {
                Header="طرف حساب",DisplayMemberPath="Name",SelectedValuePath="Code",SelectedValueBinding=new Binding("AccountCode"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},MinWidth=145
            };
            grid.Columns.Add(accountColumn);
            grid.Columns.Add(LedgerTextColumn("نام حساب (اختیاری)","AccountDisplay",145,false));
            var groupColumn=new DataGridComboBoxColumn
            {
                Header="گروه",SelectedItemBinding=new Binding("ProductGroupDisplay"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},MinWidth=110
            };
            grid.Columns.Add(groupColumn);
            grid.Columns.Add(LedgerTextColumn("زیرگروه","ProductSubgroupDisplay",108,false));
            var productColumn=new DataGridComboBoxColumn
            {
                Header="محصول",DisplayMemberPath="Name",SelectedValuePath="Name",SelectedValueBinding=new Binding("ProductDisplay"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},MinWidth=125
            };
            grid.Columns.Add(productColumn);
            grid.Columns.Add(LedgerTextColumn("تعداد سبد","BasketCount",86));
            grid.Columns.Add(LedgerTextColumn("وزن باسکول (kg)","GrossWeight",120));
            grid.Columns.Add(LedgerTextColumn("پلاک ایرانی","VehiclePlate",126));
            var transportColumn=LedgerTextColumn("هزینهٔ حمل","TransportCost",112,true,BindingMode.OneWay);transportColumn.IsReadOnly=true;grid.Columns.Add(transportColumn);
            var cumulativeColumn=LedgerTextColumn("وزن تجمعی خروجی","CumulativeOutboundWeight",135,true,BindingMode.OneWay);cumulativeColumn.IsReadOnly=true;grid.Columns.Add(cumulativeColumn);
            grid.Columns.Add(LedgerTextColumn("توضیحات","Description",150,false));
            var statusColumn=LedgerTextColumn("وضعیت گردش‌کار","StatusDisplay",150,false,BindingMode.OneWay);statusColumn.IsReadOnly=true;grid.Columns.Add(statusColumn);
            var completionColumn=LedgerTextColumn("وضعیت تکمیل","CompletionLabel",220,false,BindingMode.OneWay);completionColumn.IsReadOnly=true;
            var completionStyle=new Style(typeof(TextBlock));
            var incompleteCompletion=new DataTrigger {Binding=new Binding("IsComplete"),Value=false};
            incompleteCompletion.Setters.Add(new Setter(TextBlock.ForegroundProperty,new SolidColorBrush(Color.FromRgb(176,42,55))));
            incompleteCompletion.Setters.Add(new Setter(TextBlock.BackgroundProperty,new SolidColorBrush(Color.FromRgb(255,239,239))));
            incompleteCompletion.Setters.Add(new Setter(TextBlock.FontWeightProperty,FontWeights.SemiBold));completionStyle.Triggers.Add(incompleteCompletion);
            completionColumn.ElementStyle=completionStyle;grid.Columns.Add(completionColumn);
            Action<WeighbridgeLedgerUiRow> reloadPreservingDrafts=null;
            Action<WeighbridgeLedgerUiRow> loadRowsPreservingDrafts=null;
            List<Customer> accountChoices=new List<Customer>();
            List<CatalogProduct> productChoices=new List<CatalogProduct>();
            List<string> groupChoices=new List<string>();
            WeighbridgeLedgerUiRow popupTarget=null;bool saving=false;
            DataGridTemplateColumn confirmColumn=null;
            var actionTemplate=new DataTemplate();
            var actionPanel=new FrameworkElementFactory(typeof(StackPanel));actionPanel.SetValue(StackPanel.OrientationProperty,Orientation.Horizontal);
            var editButton=new FrameworkElementFactory(typeof(Button));editButton.Name="WeighbridgeEditButton";
            editButton.SetValue(Button.ContentProperty,"✎");editButton.SetValue(Button.ToolTipProperty,"ویرایش ردیف ذخیره‌شده");
            editButton.SetValue(Button.WidthProperty,28d);editButton.SetValue(Button.HeightProperty,26d);editButton.SetValue(Button.MinWidthProperty,24d);editButton.SetValue(Button.MinHeightProperty,24d);editButton.SetValue(Button.PaddingProperty,new Thickness(1));editButton.SetValue(Button.MarginProperty,new Thickness(1));
            editButton.SetBinding(FrameworkElement.TagProperty,new Binding());editButton.SetBinding(UIElement.IsEnabledProperty,new Binding("CanEdit"));
            editButton.AddHandler(Button.ClickEvent,new RoutedEventHandler((sender,args)=>
            {
                var row=(sender as Button)?.Tag as WeighbridgeLedgerUiRow;
                if(row==null||!row.CanEdit)return;
                row.IsEditing=true;grid.SelectedItem=row;
                DataGridColumn first=grid.Columns.FirstOrDefault(column=>!column.IsReadOnly&&column!=transportColumn&&column!=cumulativeColumn&&column!=statusColumn&&column!=completionColumn&&column!=confirmColumn);
                if(first!=null){grid.CurrentCell=new DataGridCellInfo(row,first);Dispatcher.BeginInvoke(new Action(()=>{grid.Focus();grid.BeginEdit();}),System.Windows.Threading.DispatcherPriority.Input);}
            }));
            var saveRowButton=new FrameworkElementFactory(typeof(Button));saveRowButton.Name="WeighbridgeSaveRowButton";
            saveRowButton.SetValue(Button.ContentProperty,"✓");saveRowButton.SetValue(Button.ToolTipProperty,"اعتبارسنجی و ثبت ردیف");
            saveRowButton.SetValue(Button.WidthProperty,28d);saveRowButton.SetValue(Button.HeightProperty,26d);saveRowButton.SetValue(Button.MinWidthProperty,24d);saveRowButton.SetValue(Button.MinHeightProperty,24d);saveRowButton.SetValue(Button.PaddingProperty,new Thickness(1));saveRowButton.SetValue(Button.MarginProperty,new Thickness(1));
            saveRowButton.SetValue(Button.ForegroundProperty,Brushes.ForestGreen);saveRowButton.SetValue(Button.FontWeightProperty,FontWeights.Bold);
            saveRowButton.SetBinding(FrameworkElement.TagProperty,new Binding());saveRowButton.SetBinding(UIElement.IsEnabledProperty,new Binding("CanSave"));
            saveRowButton.AddHandler(Button.ClickEvent,new RoutedEventHandler((sender,args)=>
            {
                var row=(sender as Button)?.Tag as WeighbridgeLedgerUiRow;
                if(row!=null)_=saveRowAsync(row);
            }));
            var approveButton=new FrameworkElementFactory(typeof(Button));approveButton.Name="WeighbridgeApproveButton";
            approveButton.SetValue(Button.ContentProperty,"✓ تأیید");approveButton.SetValue(Button.ToolTipProperty,"تأیید صریح این ردیف کامل برای انتخاب در فاکتور");
            approveButton.SetValue(Button.MinWidthProperty,64d);approveButton.SetValue(Button.HeightProperty,26d);approveButton.SetValue(Button.PaddingProperty,new Thickness(3,1,3,1));approveButton.SetValue(Button.MarginProperty,new Thickness(1));
            approveButton.SetValue(Control.ForegroundProperty,new SolidColorBrush(Color.FromRgb(25,103,72)));approveButton.SetValue(Control.FontWeightProperty,FontWeights.SemiBold);
            approveButton.SetBinding(FrameworkElement.TagProperty,new Binding());approveButton.SetBinding(UIElement.IsEnabledProperty,new Binding("CanApprove"));
            approveButton.AddHandler(Button.ClickEvent,new RoutedEventHandler((sender,args)=>
            {
                var row=(sender as Button)?.Tag as WeighbridgeLedgerUiRow;
                if(row!=null)_=approveRowAsync(row);
            }));
            var cancelEditButton=new FrameworkElementFactory(typeof(Button));cancelEditButton.Name="WeighbridgeCancelEditButton";
            cancelEditButton.SetValue(Button.ContentProperty,"↶");cancelEditButton.SetValue(Button.ToolTipProperty,"لغو و بارگذاری مجدد ردیف");
            cancelEditButton.SetValue(Button.WidthProperty,28d);cancelEditButton.SetValue(Button.HeightProperty,26d);cancelEditButton.SetValue(Button.MinWidthProperty,24d);cancelEditButton.SetValue(Button.MinHeightProperty,24d);cancelEditButton.SetValue(Button.PaddingProperty,new Thickness(1));cancelEditButton.SetValue(Button.MarginProperty,new Thickness(1));
            cancelEditButton.SetBinding(FrameworkElement.TagProperty,new Binding());
            cancelEditButton.AddHandler(Button.ClickEvent,new RoutedEventHandler((sender,args)=>
            {
                var row=(sender as Button)?.Tag as WeighbridgeLedgerUiRow;
                if(row==null)return;
                row.IsEditing=false;
                if(reloadPreservingDrafts!=null)reloadPreservingDrafts(row);
                message.Text="ویرایش لغو شد؛ ردیف ذخیره‌شده دوباره بارگذاری شد.";
            }));
            actionPanel.AppendChild(editButton);actionPanel.AppendChild(saveRowButton);actionPanel.AppendChild(cancelEditButton);actionPanel.AppendChild(approveButton);
            actionTemplate.VisualTree=actionPanel;
            var editingTrigger=new DataTrigger {Binding=new Binding("IsEditing"),Value=true};
            editingTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Collapsed,"WeighbridgeEditButton"));
            actionTemplate.Triggers.Add(editingTrigger);
            var draftEditTrigger=new DataTrigger {Binding=new Binding("IsDraft"),Value=true};
            draftEditTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Collapsed,"WeighbridgeEditButton"));
            actionTemplate.Triggers.Add(draftEditTrigger);
            var cancelVisibilityTrigger=new DataTrigger {Binding=new Binding("IsEditing"),Value=false};
            cancelVisibilityTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Collapsed,"WeighbridgeCancelEditButton"));
            actionTemplate.Triggers.Add(cancelVisibilityTrigger);
            var hideSavedRowSaveTrigger=new MultiDataTrigger();
            hideSavedRowSaveTrigger.Conditions.Add(new Condition(new Binding("IsEditing"),false));
            hideSavedRowSaveTrigger.Conditions.Add(new Condition(new Binding("IsDraft"),false));
            hideSavedRowSaveTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Collapsed,"WeighbridgeSaveRowButton"));
            actionTemplate.Triggers.Add(hideSavedRowSaveTrigger);
            var hideIneligibleApproval=new DataTrigger {Binding=new Binding("CanApprove"),Value=false};
            hideIneligibleApproval.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Collapsed,"WeighbridgeApproveButton"));
            actionTemplate.Triggers.Add(hideIneligibleApproval);
            confirmColumn=new DataGridTemplateColumn {Header="اقدام ردیف",CellTemplate=actionTemplate,IsReadOnly=true,Width=new DataGridLength(178),MinWidth=168};
            grid.Columns.Add(confirmColumn);
            unresolvedGrid.Columns.Add(LedgerTextColumn("تاریخ","EventDateFA",100,false,BindingMode.OneWay));
            unresolvedGrid.Columns.Add(LedgerTextColumn("ساعت","EventTime",78,true,BindingMode.OneWay));
            unresolvedGrid.Columns.Add(LedgerTextColumn("عملیات","OperationDisplay",86,false,BindingMode.OneWay));
            unresolvedGrid.Columns.Add(LedgerTextColumn("طرف حساب","AccountDisplay",135,false,BindingMode.OneWay));
            unresolvedGrid.Columns.Add(LedgerTextColumn("محصول","ProductDisplay",130,false,BindingMode.OneWay));
            unresolvedGrid.Columns.Add(LedgerTextColumn("وضعیت","StatusDisplay",160,false,BindingMode.OneWay));
            unresolvedGrid.Columns.Add(LedgerTextColumn("فیلدهای ناقص","CompletionLabel",210,false,BindingMode.OneWay));
            unresolvedGrid.Columns.Add(new DataGridTemplateColumn {Header="اقدام",CellTemplate=actionTemplate,IsReadOnly=true,Width=new DataGridLength(178),MinWidth=168});
            var settlementTemplate=new DataTemplate();
            var settlementButton=new FrameworkElementFactory(typeof(Button));
            settlementButton.SetBinding(ContentControl.ContentProperty,new Binding("SettlementEvidenceLabel"));
            settlementButton.SetBinding(FrameworkElement.TagProperty,new Binding());
            settlementButton.SetBinding(UIElement.IsEnabledProperty,new Binding("CanManageSettlement"));
            settlementButton.SetValue(Control.PaddingProperty,new Thickness(4,2,4,2));
            settlementButton.AddHandler(Button.ClickEvent,new RoutedEventHandler((sender,args)=>
            {
                var row=(sender as Button)?.Tag as WeighbridgeLedgerUiRow;
                if(row!=null)OpenWeighbridgeSettlementEditor(row.RecordId);
            }));
            settlementTemplate.VisualTree=settlementButton;
            grid.Columns.Add(new DataGridTemplateColumn {Header="صافی / تصویر",CellTemplate=settlementTemplate,Width=110,MinWidth=95});
            grid.BeginningEdit+=(sender,args)=>
            {
                var row=args.Row.Item as WeighbridgeLedgerUiRow;
                if(row==null||(!row.IsDraft&&(!row.IsEditing||!row.CanEdit))||args.Column==transportColumn||args.Column==cumulativeColumn||
                    args.Column==statusColumn||args.Column==completionColumn||args.Column==confirmColumn)
                    args.Cancel=true;
            };

            var costEditor=Edit("",36);costEditor.FlowDirection=FlowDirection.LeftToRight;costEditor.MinWidth=190;
            var costHelp=Label("مبلغ را به ریال وارد کنید. این مقدار فقط در ردیف باسکول ذخیره میشود و هیچ سند مالی نمیسازد.");
            var popupButtons=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Left};
            var costSave=new Button {Content="تأیید هزینه",MinWidth=100,Margin=new Thickness(3)};
            var costCancel=new Button {Content="انصراف",MinWidth=84,Margin=new Thickness(3)};
            popupButtons.Children.Add(costSave);popupButtons.Children.Add(costCancel);
            var popupBody=new StackPanel {Margin=new Thickness(12),MinWidth=250};
            popupBody.Children.Add(Label("هزینهٔ حمل · ریال"));popupBody.Children.Add(costEditor);popupBody.Children.Add(costHelp);popupBody.Children.Add(popupButtons);
            costPopup=new Popup {Placement=PlacementMode.Bottom,StaysOpen=false,AllowsTransparency=true,Child=new Border
            {
                Background=Brushes.White,BorderBrush=new SolidColorBrush(Color.FromRgb(190,205,215)),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Child=popupBody
            }};
            DockPanel.SetDock(costPopup,Dock.Top);root.Children.Add(costPopup);
            DockPanel.SetDock(unresolvedExpander,Dock.Top);root.Children.Add(unresolvedExpander);
            root.Children.Add(grid);
            root.RegisterName("WeighbridgeLedgerGrid",grid);root.RegisterName("WeighbridgeUnresolvedExpander",unresolvedExpander);root.RegisterName("WeighbridgeUnresolvedGrid",unresolvedGrid);root.RegisterName("WeighbridgeLedgerAddButton",add);
            root.RegisterName("WeighbridgeLedgerTransportCostButton",transport);root.RegisterName("WeighbridgeLedgerRefreshButton",refresh);
            root.RegisterName("WeighbridgeLedgerMessage",message);root.RegisterName("WeighbridgeTransportCostPopup",costPopup);
            root.RegisterName("WeighbridgeTransportCostTextBox",costEditor);root.RegisterName("WeighbridgeTransportCostSaveButton",costSave);

            Action loadRows=()=>
            {
                List<WeighbridgeLedgerRecord> records=WeighbridgeLedgerService.LoadRows();
                accountChoices=customers.ToList();
                foreach(WeighbridgeLedgerRecord record in records)
                    if(!accountChoices.Any(account=>string.Equals(account.Code,record.AccountCode,StringComparison.Ordinal)))
                        accountChoices.Add(new Customer {Code=record.AccountCode,Name=record.AccountDisplay});
                productChoices=Catalog.Products().GroupBy(product=>product.Name,StringComparer.Ordinal).Select(group=>group.First()).ToList();
                foreach(WeighbridgeLedgerRecord record in records)
                    if(!string.IsNullOrWhiteSpace(record.ProductDisplay)&&!productChoices.Any(product=>string.Equals(product.Name,record.ProductDisplay,StringComparison.Ordinal)))
                        productChoices.Add(new CatalogProduct {Name=record.ProductDisplay,CargoName=record.ProductGroupDisplay});
                groupChoices=Catalog.Loads().Select(cargo=>cargo.Name).Distinct(StringComparer.Ordinal).ToList();
                foreach(WeighbridgeLedgerRecord record in records)
                    if(!string.IsNullOrWhiteSpace(record.ProductGroupDisplay)&&!groupChoices.Contains(record.ProductGroupDisplay,StringComparer.Ordinal))groupChoices.Add(record.ProductGroupDisplay);
                accountColumn.ItemsSource=accountChoices;productColumn.ItemsSource=productChoices;groupColumn.ItemsSource=groupChoices;
                ledgerRows.Clear();
                var firstDraft=new WeighbridgeLedgerUiRow
                {
                    IsDraft=true,EventDateFA=Core.JalaliDate.Format(DateTime.Today),EventTime=DateTime.Now.ToString("HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture),
                    OperationDisplay="",WorkflowStatus="آماده ورود"
                };
                firstDraft.MarkClean();ledgerRows.Add(firstDraft);
                foreach(WeighbridgeLedgerRecord record in records)
                    ledgerRows.Add(new WeighbridgeLedgerUiRow
                    {
                        RecordId=record.RecordId,IsDraft=false,EventDateFA=record.EventDateFA,EventTime=record.EventTime,OperationDisplay=record.OperationDisplay,
                        AccountCode=record.AccountCode,AccountDisplay=record.AccountDisplay,ProductGroupDisplay=record.ProductGroupDisplay,
                        ProductSubgroupDisplay=record.ProductSubgroupDisplay,ProductDisplay=record.ProductDisplay,BasketCount=record.BasketCount,
                        GrossWeight=record.GrossWeight,VehiclePlate=record.VehiclePlate,TransportCost=record.TransportCost,
                        CumulativeOutboundWeight=record.CumulativeOutboundWeight,Description=record.Description,WorkflowStatus=record.WorkflowStatus,
                        InvoiceUid=record.InvoiceUid,PayloadHash=record.PayloadHash,HasSettlementImage=record.HasSettlementImage
                    });
                RefreshUnresolvedRows();
                grid.SelectedItem=ledgerRows.FirstOrDefault();grid.Items.Refresh();
            };
            loadRowsPreservingDrafts=excluded=>
            {
                var selected=grid.SelectedItem as WeighbridgeLedgerUiRow;
                string selectedId=selected?.RecordId??"";
                bool selectedWasDraft=selected?.IsDraft==true;
                List<WeighbridgeLedgerUiRow> pending=ledgerRows.Where(row=>
                    !ReferenceEquals(row,excluded)&&((row.IsDraft&&row.IsDirty)||(row.IsEditing&&row.IsDirty))).ToList();
                loadRows();
                for(int index=0;index<pending.Count;index++)ledgerRows.Insert(index+1,pending[index]);
                if(!selectedWasDraft&&!string.IsNullOrWhiteSpace(selectedId))
                    grid.SelectedItem=ledgerRows.FirstOrDefault(row=>!row.IsDraft&&row.RecordId==selectedId);
                else if(excluded!=null&&!excluded.IsDraft&&!string.IsNullOrWhiteSpace(excluded.RecordId))
                    grid.SelectedItem=ledgerRows.FirstOrDefault(row=>!row.IsDraft&&row.RecordId==excluded.RecordId);
            };
            reloadPreservingDrafts=loadRowsPreservingDrafts;
            root.Tag=(Action)(()=>
            {
                if(costPopup.IsOpen)return;
                try{LoadCustomers();ReloadCatalog();loadRowsPreservingDrafts(null);}catch(Exception ex){message.Text="بارگذاری دفتر انجام نشد: "+ex.Message;}
            });
            add.Click+=(sender,args)=>
            {
                var draft=new WeighbridgeLedgerUiRow
                {
                    IsDraft=true,EventDateFA=Core.JalaliDate.Format(DateTime.Today),EventTime=DateTime.Now.ToString("HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture),
                    OperationDisplay="",WorkflowStatus="آماده ورود"
                };
                draft.MarkClean();ledgerRows.Insert(0,draft);grid.SelectedItem=draft;grid.ScrollIntoView(draft);grid.Focus();
            };
            refresh.Click+=(sender,args)=>
            {
                try{LoadCustomers();ReloadCatalog();loadRowsPreservingDrafts(null);message.Text="دفتر و فهرستهای مرجع دوباره بارگذاری شدند؛ ردیف‌های ویرایش‌نشده حفظ شدند.";}
                catch(Exception ex){message.Text="بارگذاری دفتر انجام نشد: "+ex.Message;}
            };
            transport.Click+=(sender,args)=>
            {
                var selected=grid.SelectedItem as WeighbridgeLedgerUiRow;
                if(selected==null||(!selected.IsDraft&&(!selected.IsEditing||!selected.CanEdit))){message.Text="برای واردکردن هزینه، یک ردیف آماده یا ردیف ذخیره‌شدهٔ در حال ویرایش را انتخاب کنید.";return;}
                popupTarget=selected;costEditor.Text=selected.TransportCost??"";costPopup.PlacementTarget=transport;costPopup.IsOpen=true;costEditor.Focus();
            };
            costSave.Click+=(sender,args)=>
            {
                if(popupTarget==null||(!popupTarget.IsDraft&&(!popupTarget.IsEditing||!popupTarget.CanEdit))){costPopup.IsOpen=false;return;}
                string value=costEditor.Text.Trim();
                decimal amount=0m;
                if(value.Length>0&&(!Core.LocalizedNumberParser.TryParseDecimal(value,out amount)||amount<0m))
                {message.Text="هزینهٔ حمل را به شکل عددیِ صفر یا مثبت وارد کنید.";return;}
                popupTarget.TransportCost=value.Length==0?"":amount.ToString("0.############################",System.Globalization.CultureInfo.InvariantCulture);
                popupTarget=null;costPopup.IsOpen=false;grid.Items.Refresh();
            };
            costCancel.Click+=(sender,args)=>{popupTarget=null;costPopup.IsOpen=false;};
            grid.SelectionChanged+=(sender,args)=>
            {
                var selected=grid.SelectedItem as WeighbridgeLedgerUiRow;
                transport.IsEnabled=selected!=null&&(selected.IsDraft||(selected.IsEditing&&selected.CanEdit));
            };
            async System.Threading.Tasks.Task saveRowAsync(WeighbridgeLedgerUiRow row)
            {
                if(saving||row==null||!row.CanSave)return;
                if(!grid.CommitEdit(DataGridEditingUnit.Cell,true)||!grid.CommitEdit(DataGridEditingUnit.Row,true))
                {message.Text="مقدار ویرایشی معتبر نیست؛ سلول را اصلاح کنید.";return;}
                Customer selectedAccount=accountChoices.FirstOrDefault(account=>string.Equals(account.Code,row.AccountCode,StringComparison.Ordinal));
                var entry=new WeighbridgeLedgerEntry
                {
                    EventDateFA=row.EventDateFA,EventTime=row.EventTime,OperationDisplay=row.OperationDisplay,
                    AccountCode=selectedAccount?.Code??row.AccountCode,AccountDisplay=selectedAccount?.Name??row.AccountDisplay,
                    ProductGroupDisplay=row.ProductGroupDisplay,ProductSubgroupDisplay=row.ProductSubgroupDisplay,
                    ProductDisplay=row.ProductDisplay,BasketCount=row.BasketCount,GrossWeight=row.GrossWeight,VehiclePlate=row.VehiclePlate,
                    TransportCost=row.TransportCost,Description=row.Description
                };
                bool isNew=row.IsDraft;string recordId=row.RecordId,payloadHash=row.PayloadHash,workflowStatus=row.WorkflowStatus,invoiceUid=row.InvoiceUid;
                saving=true;root.IsEnabled=false;
                try
                {
                    string backup=await System.Threading.Tasks.Task.Run(()=>isNew
                        ?WeighbridgeLedgerService.SaveManual(entry)
                        :WeighbridgeImportService.UpdateManualEntry(recordId,payloadHash,workflowStatus,invoiceUid,entry));
                    string operation=isNew?"ثبت":"ویرایش";
                    row.IsEditing=false;popupTarget=null;costPopup.IsOpen=false;
                    loadRowsPreservingDrafts(row);
                    message.Text="ردیف باسکول «"+operation+"» شد. "+(row.CompletionLabel.StartsWith("کامل",StringComparison.Ordinal)?"وضعیت: کامل.":"وضعیت: ناقص برای تکمیل بعدی. ")+"پشتیبان: "+backup;
                }
                catch(Exception ex){message.Text=ex.Message;}
                finally{saving=false;root.IsEnabled=true;}
            }
            async System.Threading.Tasks.Task approveRowAsync(WeighbridgeLedgerUiRow row)
            {
                if(saving||row==null||!row.CanApprove)return;
                string confirmation="این ردیف کامل است و برای انتخاب در فاکتور تأیید شود؟\n"+row.EventDateFA+" · "+row.EventTime+" · "+row.OperationDisplay+" · "+row.AccountDisplay+" · "+row.ProductDisplay+" · "+row.GrossWeight+" کیلوگرم";
                if(UiNotice.Show(confirmation,"تأیید صریح باسکول",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                string recordId=row.RecordId,payloadHash=row.PayloadHash,workflowStatus=row.WorkflowStatus,invoiceUid=row.InvoiceUid;
                saving=true;root.IsEnabled=false;
                try
                {
                    string backup=await System.Threading.Tasks.Task.Run(()=>WeighbridgeApprovalService.ApproveForInvoice(recordId,payloadHash,workflowStatus,invoiceUid));
                    row.IsEditing=false;loadRowsPreservingDrafts(row);
                    message.Text="ردیف کامل باسکول صریحاً برای فاکتور تأیید شد؛ هر ویرایش بعدی نیازمند تأیید دوباره است. پشتیبان: "+backup;
                }
                catch(Exception ex){message.Text="تأیید باسکول انجام نشد: "+ex.Message;}
                finally{saving=false;root.IsEnabled=true;}
            }
            loadRows();
            transport.IsEnabled=true;
            return root;
        }
        private static DataGridTextColumn LedgerTextColumn(string header,string property,double width,bool leftToRight=true,BindingMode mode=BindingMode.TwoWay)
        {
            FlowDirection direction=leftToRight?FlowDirection.LeftToRight:FlowDirection.RightToLeft;
            var binding=new Binding(property){Mode=mode,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged};
            var column=new DataGridTextColumn {Header=header,Binding=binding,Width=new DataGridLength(width),MinWidth=Math.Max(62,width-24)};
            var displayStyle=new Style(typeof(TextBlock));displayStyle.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty,direction));column.ElementStyle=displayStyle;
            var editStyle=new Style(typeof(TextBox));editStyle.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty,direction));column.EditingElementStyle=editStyle;
            return column;
        }
        private FrameworkElement WeighbridgeContractEditor()
        {
            var root=new StackPanel {Margin=new Thickness(8)};
            root.Children.Add(Label("قرارداد ستونها و قالب نمونهٔ خالی باسکول. این بخش کاتالوگ را نمایش میدهد و قالب را با نام/نشانی/تماس فعلی صادرکننده پر میکند؛ دادهٔ عملیاتی وارد نمیشود."));
            var actions=new WrapPanel();
            var template=new Button {Name="WeighbridgeTemplateButton",Content="دریافت قالب نمونه باسکول و رویدادها",MinWidth=280};
            actions.Children.Add(template);root.Children.Add(actions);
            var message=Label("");root.Children.Add(message);
            var grid=new DataGrid {Name="WeighbridgeColumnCatalogGrid",AutoGenerateColumns=true,IsReadOnly=true,Height=260,CanUserAddRows=false,ItemsSource=WeighbridgeColumnCatalog.Definitions};
            grid.AutoGeneratingColumn+=ReadableTableColumn;root.Children.Add(grid);
            template.Click+=(sender,args)=>
            {
                var dialog=new SaveFileDialog {Filter="قالب Excel|*.xlsx",FileName="Mazan-Weighbridge-Template.xlsx"};
                if(dialog.ShowDialog(this)!=true)return;
                try{WeighbridgeTemplate.Export(dialog.FileName,CurrentWeighbridgeCompanyProfile());message.Text="قالب ۵ شیته با اطلاعات فعلی صادرکننده ذخیره شد؛ مقدارهای شیت «شرکت عامل» در نسخهٔ فایل قابل تغییرند.";}
                catch(Exception ex){message.Text=ex.Message;}
            };
            root.Children.Add(Label("شناسه یکتای هر ردیف پنهان است؛ تکرار بر اساس تاریخ + ساعت پیدا میشود و اختلاف عملیات/حساب/محصول/وزن برای تصمیم صریح ادغام، جایگزینی یا رد نمایش داده میشود. ستون ناشناخته بهعنوان فیلد اضافی حفظ میشود، نه حذف."));
            return root;
        }
        private static IReadOnlyList<WeighbridgeCompanyField> CurrentWeighbridgeCompanyProfile()
        {
            var values=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["CO05"]=Database.GetSetting("IssuerName","شرکت سورتینگ و بسته بندی مرکبات مازندشت"),
                ["CO06"]=Database.GetSetting("IssuerName","مازندشت"),
                ["CO08"]=Database.GetSetting("IssuerAddress",""),
                ["CO09"]=Database.GetSetting("IssuerPhone",""),
                ["CO13"]=Database.GetSetting("CurrencyUnit","ریال"),
                ["CO14"]=Database.GetSetting("IssuerDetails","")
            };
            return WeighbridgeColumnCatalog.CompanyFields.Select(field=>new WeighbridgeCompanyField
            {
                Code=field.Code,Title=field.Title,Value=values.ContainsKey(field.Code)?values[field.Code]:field.Value,Note=field.Note
            }).ToArray();
        }
        private sealed class WeighbridgeImportTarget
        {
            public string Key {get;set;}
            public string Title {get;set;}
            public override string ToString()=>Title;
        }
        private FrameworkElement WeighbridgeImportEditor()
        {
            var root=new DockPanel {Margin=new Thickness(8)};
            var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
            top.Children.Add(Label("هر ردیف باسکول یک رکورد مستقل است و به‌طور خودکار فاکتور یا پرداخت نمی‌سازد. فایل/شیت دلخواه را انتخاب و نگاشت را بازبینی کنید؛ پس از اعتبارسنجی، هر شیت را جداگانه به صف بیفزایید. کل صف با یک پشتیبان و تراکنش ثبت می‌شود. تکرار تاریخ + ساعت بین شیت‌ها خودکار گروه‌بندی نمی‌شود و برای بررسی جداگانه گزارش خواهد شد."));
            var fileBar=new WrapPanel();
            var open=new Button {Name="WeighbridgeImportOpenButton",Content="۱ · انتخاب فایل / شیت",MinWidth=170,Margin=new Thickness(3),ToolTip="هر شیت و هر عنوان ستونی قابل انتخاب و نگاشت دستی است."};
            var sheet=new ComboBox {Name="WeighbridgeImportSheet",Visibility=Visibility.Collapsed,MinWidth=180,ToolTip="شیت یا جدول مبدأ",Margin=new Thickness(3)};
            fileBar.Children.Add(open);fileBar.Children.Add(sheet);top.Children.Add(fileBar);
            var options=new WrapPanel();
            var encoding=Choice(new[]{"UTF-8 / Unicode","Windows-1256"});
            var delimiter=Choice(new[]{"ویرگول ,","نقطه‌ویرگول ;","Tab"});
            var header=Check("ردیف اول عنوان ستون است",true);
            var skip=new TextBox {Text="0",Width=55,ToolTip="تعداد ردیف‌های ابتدایی که نادیده گرفته می‌شوند",FlowDirection=FlowDirection.LeftToRight,Margin=new Thickness(3)};
            options.Children.Add(encoding);options.Children.Add(delimiter);options.Children.Add(header);
            options.Children.Add(new TextBlock {Text="حذف ردیف آغازین:",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,3,2,3)});options.Children.Add(skip);top.Children.Add(options);
            var mapping=new WrapPanel {Name="WeighbridgeImportMapping"};
            var mappingScroll=new ScrollViewer {Content=mapping,MaxHeight=155,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
            top.Children.Add(mappingScroll);
            var actions=new WrapPanel();
            var build=new Button {Name="WeighbridgeImportPreviewButton",Content="۲ · ساخت پیشنمایش شیت",MinWidth=190,Margin=new Thickness(3)};
            var validate=new Button {Name="WeighbridgeImportValidateButton",Content="۳ · اعتبارسنجی پس از اصلاح",MinWidth=190,IsEnabled=false,Margin=new Thickness(3)};
            var stage=new Button {Name="WeighbridgeImportStageSheetButton",Content="۴ · افزودن شیت معتبر به صف",MinWidth=190,IsEnabled=false,Margin=new Thickness(3)};
            var commit=new Button {Name="WeighbridgeImportCommitButton",Content="۵ · ثبت کل صف با پشتیبان",IsEnabled=false,ToolTip="ثبت همه شیت‌های صف در یک تراکنش؛ هیچ فاکتور یا پرداختی ساخته نمیشود.",Margin=new Thickness(3)};
            actions.Children.Add(build);actions.Children.Add(validate);actions.Children.Add(stage);actions.Children.Add(commit);top.Children.Add(actions);
            var stagedPlans=new List<WeighbridgeImportPlan>();
            var stagedLabels=new ObservableCollection<string>();
            var stagedList=new ListBox {Name="WeighbridgeImportStagedSheets",ItemsSource=stagedLabels,MinHeight=30,MaxHeight=72,Margin=new Thickness(3),ToolTip="هر شیت پس از اعتبارسنجی مستقل در این صف ثبت می‌شود."};
            top.Children.Add(stagedList);
            var stagedActions=new WrapPanel();
            var removeStaged=new Button {Content="حذف شیت منتخب از صف",IsEnabled=false,Margin=new Thickness(3)};
            var clearStaged=new Button {Content="پاک‌کردن صف",IsEnabled=false,Margin=new Thickness(3)};
            stagedActions.Children.Add(removeStaged);stagedActions.Children.Add(clearStaged);top.Children.Add(stagedActions);
            stagedList.SelectionChanged+=(sender,args)=>removeStaged.IsEnabled=stagedList.SelectedIndex>=0;
            var message=Label("فایل انتخاب نشده است.");message.TextWrapping=TextWrapping.Wrap;top.Children.Add(message);
            var preview=new DataGrid {Name="WeighbridgeImportPreviewGrid",AutoGenerateColumns=true,IsReadOnly=false,CanUserAddRows=false,CanUserDeleteRows=false,Height=340,MinHeight=240,RowHeight=34,HeadersVisibility=DataGridHeadersVisibility.Column,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            preview.AutoGeneratingColumn+=WeighbridgeImportPreviewColumn;root.Children.Add(preview);

            var maps=new Dictionary<string,ComboBox>(StringComparer.Ordinal);DataTable source=null;WeighbridgeImportPlan plan=null;string file=null;bool reading=false;bool previewNeedsValidation=true;
            Action invalidate=()=>{plan=null;preview.Tag=null;preview.ItemsSource=null;validate.IsEnabled=false;stage.IsEnabled=false;commit.IsEnabled=stagedPlans.Count>0;previewNeedsValidation=true;};
            Action map=()=>
            {
                invalidate();mapping.Children.Clear();maps.Clear();if(source==null)return;
                var suggested=WeighbridgeImportWizard.SuggestMapping(source);
                var choices=new List<WeighbridgeImportTarget>
                {
                    new WeighbridgeImportTarget {Key="",Title="نادیده گرفتن"}
                };
                choices.AddRange(WeighbridgeColumnCatalog.Definitions.Where(definition=>!definition.Hidden&&definition.Key!=WeighbridgeImportWizard.ExtraFieldKey)
                    .Select(definition=>new WeighbridgeImportTarget {Key=definition.Key,Title=definition.Title+(definition.Computed?" · محاسباتی":"")}));
                choices.Add(new WeighbridgeImportTarget {Key=WeighbridgeImportWizard.ExtraFieldKey,Title="حفظ بهعنوان فیلد اضافی"});
                foreach(DataColumn column in source.Columns)
                {
                    var line=new StackPanel {Width=245,Margin=new Thickness(4)};
                    line.Children.Add(new TextBlock {Text=column.ColumnName,TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=column.ColumnName});
                    var box=new ComboBox {ItemsSource=choices,SelectedValuePath="Key",MinWidth=225};
                    box.SelectedValue=suggested.ContainsKey(column.ColumnName)?suggested[column.ColumnName]:"";
                    box.SelectionChanged+=(sender,args)=>{if(source!=null)invalidate();};
                    line.Children.Add(box);mapping.Children.Add(line);maps[column.ColumnName]=box;
                }
                message.Text="ستونهای شناختهشده بهطور خودکار نگاشت شدند؛ موارد ناشناخته جداگانه بهعنوان فیلد اضافه حفظ میشوند. نگاشت را پیش از ساخت پیشنمایش بازبینی کنید.";
            };
            Func<Dictionary<string,string>> currentMapping=()=>
            {
                var result=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach(var item in maps)result[item.Key]=item.Value.SelectedValue==null?"":Convert.ToString(item.Value.SelectedValue);
                return result;
            };
            Func<Task> read=async()=>
            {
                if(file==null||reading)return;reading=true;root.IsEnabled=false;invalidate();message.Text="در حال خواندن جدول…";
                string selectedSheet=Convert.ToString(sheet.SelectedItem);char sep=delimiter.SelectedIndex==1?';':delimiter.SelectedIndex==2?'\t':',';bool hasHeader=header.IsChecked==true;string enc=encoding.SelectedIndex==1?"windows-1256":"utf-8";
                try
                {
                    if(!int.TryParse(skip.Text,out int skipped)||skipped<0)throw new FormatException("تعداد ردیف ابتدایی باید عدد صحیح نامنفی باشد.");
                    source=await Task.Run(()=>CatalogTransfer.Read(file,string.IsNullOrWhiteSpace(selectedSheet)?null:selectedSheet,sep,enc,hasHeader,skipped));
                    if(source.Rows.Count==0)throw new FormatException("شیت/جدول انتخاب‌شده ردیف داده ندارد.");
                    map();message.Text=source.Rows.Count+" ردیف خوانده شد. "+message.Text;
                }
                catch(Exception ex){source=null;mapping.Children.Clear();maps.Clear();message.Text=ex.Message;}
                finally{reading=false;root.IsEnabled=true;}
            };
            Func<string,Task> selectFile=async path=>
            {
                invalidate();source=null;mapping.Children.Clear();maps.Clear();file=path;
                try
                {
                    reading=true;root.IsEnabled=false;message.Text="در حال خواندن نام شیت‌ها…";
                    // Enumerate workbook metadata on the UI dispatcher, then parse its table in the background.
                    string[] sheets=CatalogTransfer.Worksheets(file);
                    sheet.ItemsSource=sheets;sheet.SelectedIndex=sheets.Length>0?0:-1;sheet.Visibility=sheets.Length>0?Visibility.Visible:Visibility.Collapsed;
                    reading=false;root.IsEnabled=true;await read();
                }
                catch(Exception ex){reading=false;root.IsEnabled=true;source=null;message.Text=ex.Message;}
            };
            root.Tag=selectFile;
            open.Click+=async(sender,args)=>
            {
                var dialog=new OpenFileDialog {Filter="فایل Excel (.xlsx; .xlsm)، CSV و HTML|*.xlsx;*.xlsm;*.csv;*.html;*.htm"};
                if(dialog.ShowDialog(this)==true)await selectFile(dialog.FileName);
            };
            sheet.SelectionChanged+=async(sender,args)=>{if(!reading)await read();};
            delimiter.SelectionChanged+=async(sender,args)=>await read();encoding.SelectionChanged+=async(sender,args)=>await read();
            header.Checked+=async(sender,args)=>await read();header.Unchecked+=async(sender,args)=>await read();
            skip.LostFocus+=async(sender,args)=>await read();skip.TextChanged+=(sender,args)=>{source=null;invalidate();};
            preview.CellEditEnding+=(sender,args)=>{previewNeedsValidation=true;stage.IsEnabled=false;commit.IsEnabled=stagedPlans.Count>0;};
            build.Click+=async(sender,args)=>
            {
                try
                {
                    if(source==null)throw new InvalidOperationException("ابتدا یک فایل معتبر بخوانید.");
                    Dictionary<string,string> selected=currentMapping();DataTable sourceSnapshot=source;string sourceFileName=Path.GetFileName(file);string sourceSheet=Convert.ToString(sheet.SelectedItem);
                    invalidate();root.IsEnabled=false;message.Text="در حال ساخت پیش‌نمایش و تطبیق تاریخ + ساعت…";
                    plan=await Task.Run(() =>
                    {
                        WeighbridgeImportPlan currentPlan=WeighbridgeImportWizard.BuildPreview(CatalogWorkbook.MappedData(sourceSnapshot,selected),selected);
                        currentPlan.SourceFileName=sourceFileName;currentPlan.SourceSheet=sourceSheet;
                        return WeighbridgeImportService.Analyze(currentPlan);
                    });
                    preview.ItemsSource=plan.Preview.DefaultView;preview.Tag=plan;validate.IsEnabled=true;
                    previewNeedsValidation=false;stage.IsEnabled=plan.CanCommit;commit.IsEnabled=stagedPlans.Count>0;
                    message.Text=WeighbridgeImportSummary(plan);
                }
                catch(Exception ex){invalidate();message.Text=ex.Message;}
                finally{root.IsEnabled=true;}
            };
            validate.Click+=async(sender,args)=>
            {
                try
                {
                    if(plan==null)throw new InvalidOperationException("پیشنمایش را ابتدا بسازید.");
                    preview.CommitEdit(DataGridEditingUnit.Cell,true);preview.CommitEdit(DataGridEditingUnit.Row,true);
                    DataTable currentPreview=plan.Preview;string sourceFileName=plan.SourceFileName,sourceSheet=plan.SourceSheet;preview.ItemsSource=null;root.IsEnabled=false;previewNeedsValidation=true;stage.IsEnabled=false;
                    plan=await Task.Run(() =>
                    {
                        WeighbridgeImportPlan validated=WeighbridgeImportWizard.Validate(currentPreview);
                        validated.SourceFileName=sourceFileName;validated.SourceSheet=sourceSheet;
                        return WeighbridgeImportService.Analyze(validated);
                    });
                    preview.ItemsSource=plan.Preview.DefaultView;preview.Tag=plan;previewNeedsValidation=false;stage.IsEnabled=plan.CanCommit;commit.IsEnabled=stagedPlans.Count>0;
                    message.Text=WeighbridgeImportSummary(plan);
                }
                catch(Exception ex){previewNeedsValidation=true;stage.IsEnabled=false;message.Text=ex.Message;commit.IsEnabled=stagedPlans.Count>0;}
                finally
                {
                    if(plan!=null&&preview.ItemsSource==null)preview.ItemsSource=plan.Preview.DefaultView;
                    root.IsEnabled=true;
                }
            };
            stage.Click+=(sender,args)=>
            {
                if(plan==null||previewNeedsValidation||!plan.CanCommit)
                {
                    stage.IsEnabled=false;message.Text="برای افزودن شیت به صف، پیش‌نمایش را اصلاح و دوباره اعتبارسنجی کنید.";return;
                }
                string identity=(plan.SourceFileName??"")+"\u001f"+(plan.SourceSheet??"");
                if(stagedPlans.Any(item=>string.Equals((item.SourceFileName??"")+"\u001f"+(item.SourceSheet??""),identity,StringComparison.Ordinal)))
                {
                    message.Text="این فایل و شیت از پیش در صف است؛ برای جلوگیری از ورود دوباره، مورد قبلی را حذف کنید.";return;
                }
                WeighbridgeImportPlan staged=plan;
                stagedPlans.Add(staged);
                stagedLabels.Add(staged.SourceLabel+" · "+staged.DatabaseAddedRows+" ردیف جدید؛ "+staged.IncompleteRows+" ناقص");
                plan=null;preview.Tag=null;preview.ItemsSource=null;validate.IsEnabled=false;stage.IsEnabled=false;previewNeedsValidation=true;
                removeStaged.IsEnabled=false;clearStaged.IsEnabled=stagedPlans.Count>0;commit.IsEnabled=stagedPlans.Count>0;
                message.Text="شیت معتبر به صف اضافه شد. شیت دیگری را انتخاب و جداگانه بررسی کنید؛ ثبت کل صف یکجا و تراکنشی انجام می‌شود.";
            };
            removeStaged.Click+=(sender,args)=>
            {
                int index=stagedList.SelectedIndex;if(index<0||index>=stagedPlans.Count)return;
                stagedPlans.RemoveAt(index);stagedLabels.RemoveAt(index);removeStaged.IsEnabled=false;
                clearStaged.IsEnabled=stagedPlans.Count>0;commit.IsEnabled=stagedPlans.Count>0;
                message.Text="شیت منتخب از صف حذف شد؛ شیت‌های باقی‌مانده همچنان به‌صورت یک تراکنش ثبت می‌شوند.";
            };
            clearStaged.Click+=(sender,args)=>
            {
                stagedPlans.Clear();stagedLabels.Clear();removeStaged.IsEnabled=false;clearStaged.IsEnabled=false;commit.IsEnabled=false;
                message.Text="صف شیت‌ها پاک شد؛ هیچ تغییری در دفتر انجام نشد.";
            };
            commit.Click+=async(sender,args)=>
            {
                if(stagedPlans.Count==0)
                {
                    commit.IsEnabled=false;message.Text="ابتدا یک شیت معتبر را به صف بیفزایید.";return;
                }
                try
                {
                    var batch=stagedPlans.ToList();int sheetCount=batch.Count;int rowCount=batch.Sum(item=>item.DatabaseAddedRows);
                    root.IsEnabled=false;commit.IsEnabled=false;
                    string backup=await Task.Run(()=>WeighbridgeImportService.CommitBatch(batch));
                    stagedPlans.Clear();stagedLabels.Clear();plan=null;preview.Tag=null;preview.ItemsSource=null;validate.IsEnabled=false;stage.IsEnabled=false;
                    removeStaged.IsEnabled=false;clearStaged.IsEnabled=false;
                    message.Text="ثبت همه شیت‌ها در یک تراکنش کامل شد؛ "+sheetCount+" شیت و "+rowCount+" ردیف مستقل ثبت شدند. هیچ فاکتور یا پرداختی ساخته نشد. پشتیبان: "+Path.GetFileName(backup);
                }
                catch(Exception ex){message.Text="صف باسکول ثبت نشد؛ تراکنش کامل بازگردانده شد. "+ex.Message;}
                finally{commit.IsEnabled=stagedPlans.Count>0;root.IsEnabled=true;}
            };
            root.Tag=selectFile;
            return root;
        }
        private static string WeighbridgeImportSummary(WeighbridgeImportPlan plan)
        {
            if(plan==null)return "";
            int errors=plan.ErrorRows+plan.DatabaseErrorRows;
            string summary="ردیف‌های نگه‌داشته‌شده: "+plan.ValidRows+" | ناقص برای تکمیل: "+plan.IncompleteRows+" | تکرار در فایل: "+plan.DuplicateRows+" (ادغام: "+plan.MergedRows+"، جایگزینی: "+plan.ReplacedRows+"، رد: "+plan.RejectedRows+")"+
                " | تکرار در دیتابیس (تاریخ + ساعت): "+plan.DatabaseDuplicateRows+" | ثبت جدید: "+plan.DatabaseAddedRows+" | ادغام دیتابیس: "+plan.DatabaseMergedRows+" | جایگزینی دیتابیس: "+plan.DatabaseReplacedRows+
                " | رد تکرار دیتابیس: "+plan.DatabaseRejectedRows+" | بدون تغییر: "+plan.DatabaseNoChangeRows+" | ردیف خطادار: "+errors;
            if(plan.GlobalErrors.Count>0)summary+=" — "+string.Join("؛ ",plan.GlobalErrors);
            if(plan.HasErrors)summary+=" — خانههای مشخصشده را اصلاح یا برای هر تکرار اقدام صریح انتخاب و دوباره اعتبارسنجی کنید.";
            else if(!plan.CanCommit)summary+=" — عملیات جدیدی برای ثبت وجود ندارد.";
            else summary+=plan.IncompleteRows>0
                ?" — ردیف‌های ناقص هم با وضعیت «در حال بررسی» ذخیره می‌شوند؛ تاریخ و ساعت برای کلید یکتا باید معتبر باشند. ثبت نهایی پشتیبان و رویداد ممیزی دارد."
                :" — پیش‌نمایش معتبر است؛ با ثبت نهایی، پشتیبان و رویداد عملیات در همان تراکنش ذخیره می‌شوند.";
            return summary;
        }
        private static void WeighbridgeImportPreviewColumn(object sender,DataGridAutoGeneratingColumnEventArgs e)
        {
            if(e.PropertyName==WeighbridgeImportWizard.NaturalKeyColumn){e.Cancel=true;return;}
            if(e.PropertyName==WeighbridgeImportWizard.DuplicateActionColumn)
            {
                e.Column=new DataGridComboBoxColumn
                {
                    Header="اقدام تکرار (فایل / دیتابیس)",
                    ItemsSource=WeighbridgeImportWizard.DuplicateActions,
                    SelectedItemBinding=new System.Windows.Data.Binding(WeighbridgeImportWizard.DuplicateActionColumn){UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged},
                    MinWidth=200
                };
                return;
            }

            DataColumn source=null;
            if(sender is DataGrid grid&&grid.ItemsSource is DataView view&&view.Table.Columns.Contains(e.PropertyName))
                source=view.Table.Columns[e.PropertyName];
            if(source!=null&&!string.IsNullOrWhiteSpace(source.Caption))e.Column.Header=source.Caption;

            WeighbridgeColumnDefinition definition=source==null?null:WeighbridgeColumnCatalog.Find(WeighbridgeImportWizard.CanonicalKey(source));
            if(definition==null)
                definition=WeighbridgeColumnCatalog.Definitions.FirstOrDefault(item=>WeighbridgeImportWizard.PreviewColumnName(item.Key)==e.PropertyName);
            if(definition!=null)
            {
                e.Column.Header=definition.Title;
                e.Column.IsReadOnly=!definition.Editable||definition.Hidden;
            }
            else if(e.PropertyName==WeighbridgeImportWizard.SourceRowColumn||
                e.PropertyName==WeighbridgeImportWizard.StatusColumn||
                e.PropertyName==WeighbridgeImportWizard.IssuesColumn||
                e.PropertyName==WeighbridgeImportWizard.DatabaseMatchColumn)
                e.Column.IsReadOnly=true;
            else if(source!=null&&source.ExtendedProperties["ExtraField"] is bool extra&&extra)
                e.Column.IsReadOnly=false;

            if(e.Column is DataGridTextColumn textColumn)
            {
                textColumn.MinWidth=e.PropertyName==WeighbridgeImportWizard.IssuesColumn?220:90;
                textColumn.Width=e.PropertyName==WeighbridgeImportWizard.IssuesColumn?new DataGridLength(2,DataGridLengthUnitType.Star):
                    e.PropertyName==WeighbridgeImportWizard.DatabaseMatchColumn?new DataGridLength(360):new DataGridLength(150);
                ReadableTableColumn(sender,e);
                if(e.PropertyName==WeighbridgeImportWizard.DatabaseMatchColumn)
                    textColumn.ElementStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty,new System.Windows.Data.Binding(e.PropertyName)));
            }
        }
        private FrameworkElement TransferTableEditor(bool financial)
        {
            var root=new StackPanel {Margin=new Thickness(8)};
            root.Children.Add(Label(financial?"فقط با انتخاب صریح مقصد «فاکتور خرید/فروش» و نگاشت شماره فاکتور، هر ردیف یک پیش‌نویس مستقل و تک‌قلم می‌سازد؛ ردیف‌های هم‌شماره هرگز گروه‌بندی نمی‌شوند و خطا می‌گیرند. برای مقصدهای مستقل دفتر باسکول/بانک، از واردسازی چندشیتی دفاتر استفاده کنید. پرداخت به شماره فاکتور و شناسه یکتای مبدأ نیاز دارد.":"فایل، شیت یا جدول را آزادانه انتخاب کنید؛ نام و ترتیب شیت و ستون‌ها ثابت نیست. ستون‌ها را دستی به مقصد نسبت دهید و به صف بیفزایید؛ سپس پیش‌نمایش همه ردیف‌ها را بررسی و ادغام کنید."));
            var group=new ComboBox {Name=financial?"FinancialImportGroup":"CatalogImportGroup",ItemsSource=financial?FinancialImport.Schemas:CatalogTransfer.Schemas,SelectedIndex=0};root.Children.Add(group);
            var policy=Choice(new[]{"ادغام فیلدهای پُر","جایگزینی فیلدهای انتخاب‌شده","فقط افزودن جدید"});policy.Visibility=financial?Visibility.Collapsed:Visibility.Visible;root.Children.Add(policy);
            var currency=Choice(new[]{"تومان","ریال"});currency.Visibility=financial?Visibility.Visible:Visibility.Collapsed;root.Children.Add(currency);
            var options=new WrapPanel();var encoding=Choice(new[]{"UTF-8 / Unicode","Windows-1256"});var delimiter=Choice(new[]{"ویرگول ,","نقطه‌ویرگول ;","Tab"});var header=Check("ردیف اول پس از حذف، عنوان ستون است",true);var skip=new TextBox {Text="0",Width=65,ToolTip="تعداد ردیف‌های ابتدایی که خوانده نمی‌شوند",FlowDirection=FlowDirection.LeftToRight};
            options.Children.Add(encoding);options.Children.Add(delimiter);options.Children.Add(header);options.Children.Add(new TextBlock{Text="حذف ردیف ابتدایی:",VerticalAlignment=VerticalAlignment.Center});options.Children.Add(skip);root.Children.Add(options);
            var bar=new WrapPanel();var open=new Button {Content="۱ · انتخاب فایل و شیت",ToolTip="هر فایل و هر شیت را انتخاب کنید؛ سپس سرستون‌ها را دستی نگاشت کنید."};var package=new Button {Content="ورود بستهٔ قالب استاندارد",ToolTip="میانبر فایل‌های خروجی قالب مازندشت؛ برای شیت‌ها یا ستون‌های دلخواه از «انتخاب فایل و شیت» استفاده کنید.",Visibility=financial?Visibility.Collapsed:Visibility.Visible};var template=new Button {Content="دریافت قالب Excel"};var export=new Button {Content="خروجی گروه انتخابی",Visibility=financial?Visibility.Collapsed:Visibility.Visible};var all=new Button {Content="خروجی همه اطلاعات پایه",Visibility=financial?Visibility.Collapsed:Visibility.Visible};foreach(var button in new[]{open,package,template,export,all})bar.Children.Add(button);root.Children.Add(bar);
            var sheet=new ComboBox {Name=financial?"FinancialImportSheet":"CatalogImportSheet",Visibility=Visibility.Collapsed,ToolTip="شیت یا جدول مبدأ"};root.Children.Add(sheet);
            var mapping=new WrapPanel();var mappingScroll=new ScrollViewer{Content=mapping,MaxHeight=220,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};root.Children.Add(mappingScroll);
            var raw=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,Height=150,CanUserAddRows=false,Visibility=Visibility.Collapsed};raw.AutoGeneratingColumn+=ReadableTableColumn;root.Children.Add(raw);
            var stage=new Button {Name=financial?"StageFinancialImportButton":"StageCatalogImportButton",Content="۲ · افزودن نگاشت فعلی به صف"};var remove=new Button {Content="حذف مورد انتخابی از صف"};var clear=new Button {Content="پاک‌کردن صف"};var stageBar=new WrapPanel();stageBar.Children.Add(stage);stageBar.Children.Add(remove);stageBar.Children.Add(clear);root.Children.Add(stageBar);
            var queue=new System.Collections.ObjectModel.ObservableCollection<StagedImport>();var queued=new ListBox {Name=financial?"FinancialImportQueue":"CatalogImportQueue",ItemsSource=queue,MinHeight=48,MaxHeight=140};root.Children.Add(queued);
            var run=new Button {Name=financial?"FinancialImportPreview":"CatalogImportPreview",Content="۳ · بررسی و پیش‌نمایش کل صف"};var apply=new Button {Name=financial?"FinancialImportCommit":"CatalogImportCommit",Content="۴ · ادغام و ثبت نهایی",IsEnabled=false};var row=new WrapPanel();row.Children.Add(run);row.Children.Add(apply);root.Children.Add(row);
            var message=Label("");root.Children.Add(message);var result=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,Height=220,CanUserAddRows=false};result.AutoGeneratingColumn+=ReadableTableColumn;root.Children.Add(result);
            var maps=new Dictionary<string,ComboBox>();DataTable source=null;ImportPlan plan=null;FinancialImportPlan financialPlan=null;string file=null;bool reading=false;
            Func<string> mode=()=>policy.SelectedIndex==1?"replace":policy.SelectedIndex==2?"new":"merge";
            Action invalidate=()=>{plan=null;financialPlan=null;apply.IsEnabled=false;result.ItemsSource=null;};
            Action map=()=>
            {
                invalidate();mapping.Children.Clear();maps.Clear();if(source==null)return;var schema=(CatalogSchema)group.SelectedItem;
                foreach(DataColumn col in source.Columns)
                {
                    var line=new StackPanel {Width=240,Margin=new Thickness(4)};line.Children.Add(new TextBlock {Text=col.ColumnName,TextTrimming=TextTrimming.CharacterEllipsis});
                    var choices=new List<CatalogField>{new CatalogField("","— نادیده گرفتن —")};choices.AddRange(schema.Fields);
                    var box=new ComboBox {ItemsSource=choices,SelectedIndex=0};
                    var match=schema.Fields.FirstOrDefault(f=>CatalogImportNames.Matches(col.ColumnName,f.Key,f.Title)) ?? (financial?null:schema.Fields.FirstOrDefault(f=>f.Key==CatalogImportNames.Field(schema.Key,col.ColumnName)));
                    if(match!=null)box.SelectedItem=match;box.SelectionChanged+=(sender,args)=>invalidate();line.Children.Add(box);mapping.Children.Add(line);maps[col.ColumnName]=box;
                }
                raw.ItemsSource=source.DefaultView;raw.Visibility=Visibility.Visible;
                message.Text="ستون‌های الزامی: "+string.Join("، ",schema.Fields.Where(f=>f.Required).Select(f=>f.Title));
            };
            Func<ImportRequest> current=()=>
            {
                if(source==null)throw new InvalidOperationException("ابتدا فایل را بخوانید.");
                var schema=(CatalogSchema)group.SelectedItem;var request=new ImportRequest {Entity=schema.Key,Policy=mode()};
                foreach(var m in maps)if(m.Value.SelectedItem is CatalogField field && field.Key.Length>0)request.Mapping[m.Key]=field.Key;
                if(request.Mapping.Values.Distinct().Count()!=request.Mapping.Count)throw new FormatException("هر ستون مقصد فقط یک‌بار نگاشت شود.");
                foreach(var f in schema.Fields.Where(f=>f.Required))if(!request.Mapping.Values.Contains(f.Key))throw new FormatException("ستون الزامی نگاشت نشده: "+f.Title);
                request.Data=CatalogWorkbook.MappedData(source,request.Mapping);return request;
            };
            Func<Task> read=async()=>
            {
                if(file==null || reading)return;reading=true;root.IsEnabled=false;invalidate();message.Text="در حال خواندن جدول…";
                string selectedSheet=Convert.ToString(sheet.SelectedItem);char sep=delimiter.SelectedIndex==1?';':delimiter.SelectedIndex==2?'\t':',';bool hasHeader=header.IsChecked==true;string enc=encoding.SelectedIndex==1?"windows-1256":"utf-8";
                try
                {
                    if(!int.TryParse(skip.Text,out int skipped)||skipped<0)throw new FormatException("تعداد ردیف ابتدایی باید عدد صحیح نامنفی باشد.");
                    source=await Task.Run(()=>CatalogTransfer.Read(file,string.IsNullOrWhiteSpace(selectedSheet)?null:selectedSheet,sep,enc,hasHeader,skipped));map();
                    message.Text=source.Rows.Count+" ردیف خوانده شد. "+message.Text;
                }
                catch(Exception ex){source=null;raw.ItemsSource=null;mapping.Children.Clear();maps.Clear();message.Text=ex.Message;}
                finally{reading=false;root.IsEnabled=true;}
            };
            Func<string,Task> selectFile=async path=>
            {
                invalidate();source=null;raw.ItemsSource=null;raw.Visibility=Visibility.Collapsed;mapping.Children.Clear();maps.Clear();file=path;
                try{reading=true;var sheets=CatalogTransfer.Worksheets(file);sheet.ItemsSource=sheets;sheet.SelectedIndex=sheets.Length>0?0:-1;sheet.Visibility=sheets.Length>0?Visibility.Visible:Visibility.Collapsed;reading=false;await read();}
                catch(Exception ex){reading=false;message.Text=ex.Message;}
            };
            root.Tag=selectFile;
            open.Click+=async(sender,args)=>
            {
                var dialog=new OpenFileDialog {Filter="جدول داده|*.xlsx;*.xlsm;*.csv;*.html;*.htm"};if(dialog.ShowDialog(this)==true)await selectFile(dialog.FileName);
            };
            delimiter.SelectionChanged+=async(sender,args)=>await read();encoding.SelectionChanged+=async(sender,args)=>await read();header.Checked+=async(sender,args)=>await read();header.Unchecked+=async(sender,args)=>await read();skip.LostFocus+=async(sender,args)=>await read();skip.TextChanged+=(sender,args)=>{source=null;invalidate();};
            sheet.SelectionChanged+=async(sender,args)=>{if(!reading)await read();};group.SelectionChanged+=(sender,args)=>map();policy.SelectionChanged+=(sender,args)=>invalidate();currency.SelectionChanged+=(sender,args)=>invalidate();
            stage.Click+=(sender,args)=>
            {
                try{var request=current();string identity=StagedImport.Identity(file,Convert.ToString(sheet.SelectedItem),request);if(queue.Any(q=>q.Fingerprint==identity))throw new InvalidOperationException("همین شیت و نگاشت در صف وجود دارد؛ برای اصلاح، مورد قبلی را حذف کنید.");queue.Add(new StagedImport {Fingerprint=identity,Request=request,Description=Path.GetFileName(file)+" / "+Convert.ToString(sheet.SelectedItem)+" → "+((CatalogSchema)group.SelectedItem).Title+" · "+request.Data.Rows.Count+" ردیف"});invalidate();message.Text="به صف افزوده شد؛ برای نگاشت شیت دیگر، شیت یا فایل بعدی را انتخاب کنید.";}
                catch(Exception ex){message.Text=ex.Message;}
            };
            remove.Click+=(sender,args)=>{if(queued.SelectedItem is StagedImport item)queue.Remove(item);invalidate();};clear.Click+=(sender,args)=>{queue.Clear();invalidate();};
            run.Click+=async(sender,args)=>
            {
                root.IsEnabled=false;invalidate();
                try
                {
                    var batch=queue.Select(q=>q.Request).ToList();if(batch.Count==0)throw new InvalidOperationException("ابتدا نگاشت را به صف اضافه کنید.");
                    if(financial){string unit=Convert.ToString(currency.SelectedItem);financialPlan=await Task.Run(()=>FinancialImport.Prepare(batch,unit));result.ItemsSource=financialPlan.Preview.DefaultView;message.Text=financialPlan.HasErrors?"خطاهای صف را اصلاح کنید؛ هیچ موردی قابل ثبت نیست.":financialPlan.Keys.Count+" ثبت جدید؛ هر ردیف نگاشت‌شدهٔ فاکتور یک پیش‌نویس مستقل است. شماره‌های تکراری خودکار گروه‌بندی نمی‌شوند. پرداخت‌های تأییدشده بر مانده اثر می‌گذارند.";apply.IsEnabled=!financialPlan.HasErrors&&financialPlan.Keys.Count>0;}
                    else{plan=await Task.Run(()=>CatalogTransfer.Prepare(batch));result.ItemsSource=plan.Preview.DefaultView;message.Text=Summary(plan);apply.IsEnabled=!plan.HasErrors&&plan.Changes.Count>0;}
                }
                catch(Exception ex){message.Text=ex.Message;}
                finally{root.IsEnabled=true;}
            };
            apply.Click+=async(sender,args)=>
            {
                root.IsEnabled=false;apply.IsEnabled=false;
                try
                {
                    var snapshot=plan;var finance=financialPlan;
                    string backup=await Task.Run(()=>financial?FinancialImport.Commit(finance):CatalogTransfer.Commit(snapshot));
                    invalidate();queue.Clear();source=null;raw.ItemsSource=null;raw.Visibility=Visibility.Collapsed;mapping.Children.Clear();maps.Clear();
                    message.Text="ثبت کامل شد. پشتیبان پیش از ورود: "+backup;LoadCustomers();ReloadCatalog();
                }
                catch(Exception ex){invalidate();message.Text=ex.Message;}
                finally{root.IsEnabled=true;}
            };
            package.Click+=async(sender,args)=>
            {
                var dialog=new OpenFileDialog {Filter="بسته اطلاعات پایه|*.xlsx;*.xlsm"};if(dialog.ShowDialog(this)!=true)return;invalidate();root.IsEnabled=false;
                try{string path=dialog.FileName,selectedPolicy=mode();var batch=await Task.Run(()=>CatalogTransfer.ReadPackage(path,selectedPolicy));foreach(var request in batch)queue.Add(new StagedImport{Request=request,Description=Path.GetFileName(path)+" → "+CatalogTransfer.Schema(request.Entity).Title+" · "+request.Data.Rows.Count+" ردیف"});message.Text="شیت‌های بسته به صف اضافه شدند؛ پیش‌نمایش را بسازید.";}
                catch(Exception ex){message.Text=ex.Message;}finally{root.IsEnabled=true;}
            };
            template.Click+=(sender,args)=>
            {
                var dialog=new SaveFileDialog {Filter="قالب Excel|*.xlsx",FileName=financial?"Mazan-Financial-Template.xlsx":"Mazan-Import-Template.xlsx"};if(dialog.ShowDialog(this)!=true)return;
                try{if(financial)FinancialImport.ExportTemplate(dialog.FileName);else CatalogTransfer.ExportTemplate(dialog.FileName);message.Text="قالب ذخیره شد؛ پس از تکمیل، هر شیت را نگاشت و به صف اضافه کنید.";}catch(Exception ex){message.Text=ex.Message;}
            };
            export.Click+=(sender,args)=>{var dialog=new SaveFileDialog {Filter="Excel|*.xlsx|CSV UTF-8|*.csv|HTML|*.html",FileName=((CatalogSchema)group.SelectedItem).Key};if(dialog.ShowDialog(this)!=true)return;try{CatalogTransfer.Export(dialog.FileName,((CatalogSchema)group.SelectedItem).Key);message.Text="خروجی ذخیره شد.";}catch(Exception ex){message.Text=ex.Message;}};
            all.Click+=(sender,args)=>{var dialog=new SaveFileDialog {Filter="Excel|*.xlsx",FileName="Mazan-Catalogs.xlsx"};if(dialog.ShowDialog(this)!=true)return;try{CatalogTransfer.Export(dialog.FileName);message.Text="بسته همه اطلاعات پایه ذخیره شد.";}catch(Exception ex){message.Text=ex.Message;}};
            root.Children.Add(Label(financial?"اطلاعات پایه را پیش از اسناد مالی وارد کنید. انتخاب شیت فاکتور و نگاشت شماره آن به‌معنای درخواست صریح ساخت فاکتور است؛ هر ردیف یک فاکتور مستقل می‌سازد و شماره‌های تکراری خطا می‌گیرند. ورود دوبارهٔ شناسه و محتوای یکسان ثبت جدید ایجاد نمی‌کند؛ تغییر محتوای شناسه قبلی رد می‌شود. پرداخت‌های در انتظار در مانده منظور نمی‌شوند.":"وزن سبد را با واحد کیلوگرم نگاشت کنید. ستون‌های انتخاب‌نشده وارد نمی‌شوند. هر مورد صف، نسخه ثابت نگاشت و سیاست ادغام زمان افزودن را نگه می‌دارد. ثبت کل صف با پشتیبان و در یک تراکنش است."));return root;
        }
        private sealed class WeighbridgeLedgerUiRow : INotifyPropertyChanged
        {
            private string eventDateFA="",eventTime="",operationDisplay="",accountCode="",accountDisplay="",productGroupDisplay="",productSubgroupDisplay="",productDisplay="",basketCount="",grossWeight="",vehiclePlate="",transportCost="",cumulativeOutboundWeight="",description="",workflowStatus="",invoiceUid="",payloadHash="";
            private bool isEditing;
            public event PropertyChangedEventHandler PropertyChanged;
            public string RecordId {get;set;}
            public string InvoiceUid {get=>invoiceUid;set=>invoiceUid=value??"";}
            public string PayloadHash {get=>payloadHash;set=>payloadHash=value??"";}
            public bool IsDraft {get;set;}
            public bool IsDirty {get;private set;}
            public bool IsEditing
            {
                get=>isEditing;
                set{if(isEditing==value)return;isEditing=value;Changed(nameof(IsEditing));Changed(nameof(CanSave));Changed(nameof(CanApprove));}
            }
            public bool CanEdit=>!IsDraft&&string.IsNullOrWhiteSpace(InvoiceUid)&&
                (WorkflowStatus=="محاسبه نشده"||WorkflowStatus=="در حال بررسی"||WorkflowStatus==WeighbridgeApprovalService.ApprovedWorkflowStatus);
            public bool CanSave=>IsDraft||(IsEditing&&CanEdit);
            public bool CanApprove=>!IsDraft&&!IsEditing&&string.IsNullOrWhiteSpace(InvoiceUid)&&
                !string.IsNullOrWhiteSpace(AccountCode)&&IsComplete&&
                (WorkflowStatus=="محاسبه نشده"||WorkflowStatus=="در حال بررسی");
            public bool NeedsResolution=>!IsDraft&&(!IsComplete||
                (WorkflowStatus!=WeighbridgeApprovalService.ApprovedWorkflowStatus&&WorkflowStatus!=WeighbridgeInvoiceLinkService.InvoicedWorkflowStatus));
            public bool HasSettlementImage {get;set;}
            public bool CanManageSettlement=>!IsDraft&&OperationDisplay=="فروش";
            public string SettlementEvidenceLabel=>HasSettlementImage?"صافی + عکس":"صافی";
            public bool IsComplete=>MissingFields.Length==0;
            public string[] MissingFields
            {
                get=>WeighbridgeCompletionCriteria.MissingFields(CompletionPayload());
            }
            public string CompletionLabel=>MissingFields.Length==0?"کامل":"ناقص · "+string.Join("، ",MissingFields);
            public string StatusDisplay
            {
                get
                {
                    if(IsDraft)return "آمادهٔ ورود";
                    if(!IsComplete)return "ناقص · نیازمند تکمیل";
                    if(WorkflowStatus==WeighbridgeInvoiceLinkService.InvoicedWorkflowStatus)return WorkflowStatus;
                    if(string.IsNullOrWhiteSpace(AccountCode))return "کامل · کد طرف حساب برای تأیید لازم";
                    if(WorkflowStatus==WeighbridgeApprovalService.ApprovedWorkflowStatus)return "تأییدشده برای فاکتور";
                    if(!string.IsNullOrWhiteSpace(InvoiceUid))return "ویرایش‌شده · لغو پیوند و تأیید لازم";
                    if(WorkflowStatus=="در حال بررسی")return "کامل · نیازمند تأیید";
                    if(WorkflowStatus=="محاسبه نشده")return "کامل · در انتظار تأیید";
                    return WorkflowStatus;
                }
            }
            internal void MarkClean()=>IsDirty=false;
            public string WorkflowStatus
            {
                get=>workflowStatus;
                set
                {
                    if(workflowStatus==value)return;
                    workflowStatus=value??"";
                    if(IsDraft||IsEditing)IsDirty=true;
                    Changed(nameof(WorkflowStatus));Changed(nameof(StatusDisplay));Changed(nameof(IsDirty));Changed(nameof(CanEdit));Changed(nameof(CanSave));Changed(nameof(CanApprove));Changed(nameof(NeedsResolution));
                }
            }
            public string EventDateFA {get=>eventDateFA;set=>Set(ref eventDateFA,value,nameof(EventDateFA));}
            public string EventTime {get=>eventTime;set=>Set(ref eventTime,value,nameof(EventTime));}
            public string OperationDisplay {get=>operationDisplay;set=>Set(ref operationDisplay,value,nameof(OperationDisplay));}
            public string AccountCode {get=>accountCode;set=>Set(ref accountCode,value,nameof(AccountCode));}
            public string AccountDisplay {get=>accountDisplay;set=>Set(ref accountDisplay,value,nameof(AccountDisplay));}
            public string ProductGroupDisplay {get=>productGroupDisplay;set=>Set(ref productGroupDisplay,value,nameof(ProductGroupDisplay));}
            public string ProductSubgroupDisplay {get=>productSubgroupDisplay;set=>Set(ref productSubgroupDisplay,value,nameof(ProductSubgroupDisplay));}
            public string ProductDisplay {get=>productDisplay;set=>Set(ref productDisplay,value,nameof(ProductDisplay));}
            public string BasketCount {get=>basketCount;set=>Set(ref basketCount,value,nameof(BasketCount));}
            public string GrossWeight {get=>grossWeight;set=>Set(ref grossWeight,value,nameof(GrossWeight));}
            public string VehiclePlate {get=>vehiclePlate;set=>Set(ref vehiclePlate,value,nameof(VehiclePlate));}
            public string TransportCost {get=>transportCost;set=>Set(ref transportCost,value,nameof(TransportCost));}
            public string CumulativeOutboundWeight {get=>cumulativeOutboundWeight;set=>Set(ref cumulativeOutboundWeight,value,nameof(CumulativeOutboundWeight));}
            public string Description {get=>description;set=>Set(ref description,value,nameof(Description));}
            private Dictionary<string,string> CompletionPayload()=>new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["WEIGH.EVENT_DATE"]=EventDateFA,["WEIGH.EVENT_TIME"]=EventTime,["WEIGH.OPERATION_DISPLAY"]=OperationDisplay,
                ["WEIGH.ACCOUNT_CODE"]=AccountCode,["WEIGH.ACCOUNT_DISPLAY"]=AccountDisplay,
                ["WEIGH.PRODUCT_DISPLAY"]=ProductDisplay,["WEIGH.BASKET_COUNT"]=BasketCount,["WEIGH.GROSS_WEIGHT_KG"]=GrossWeight
            };
            private void Set(ref string field,string value,string property)
            {
                value=value??"";if(field==value)return;field=value;if(IsDraft||IsEditing)IsDirty=true;
                Changed(property);Changed(nameof(IsDirty));Changed(nameof(IsComplete));Changed(nameof(MissingFields));
                Changed(nameof(CompletionLabel));Changed(nameof(StatusDisplay));Changed(nameof(CanSave));Changed(nameof(CanApprove));Changed(nameof(NeedsResolution));
            }
            private void Changed(string property)=>PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(property));
        }
        private sealed class StagedImport
        {
            internal ImportRequest Request;internal string Description,Fingerprint;
            internal static string Identity(string path,string sheet,ImportRequest request)
            {
                var text=new System.Text.StringBuilder();
                Action<string> add=value=>text.Append((value??"").Length).Append(':').Append(value);
                add(path);add(sheet);add(request.Entity);
                foreach(var pair in request.Mapping.OrderBy(p=>p.Key,StringComparer.Ordinal)){add(pair.Key);add(pair.Value);}
                foreach(DataRow row in request.Data.Rows)foreach(DataColumn col in request.Data.Columns)add(Convert.ToString(row[col],System.Globalization.CultureInfo.InvariantCulture));
                using(var hash=System.Security.Cryptography.SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text.ToString())));
            }
            public override string ToString()=>Description;
        }
    }
}

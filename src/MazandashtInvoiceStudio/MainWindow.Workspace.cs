using System;
using MazandashtInvoiceStudio.Core;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private bool fullScreen;private WindowState previousState;private ResizeMode previousResize;private WindowStyle previousStyle;
        private static readonly TimeSpan RailAnimationDuration=TimeSpan.FromMilliseconds(210);
        private void NavigationRail_MouseEnter(object sender,MouseEventArgs e)=>SetNavigationExpanded(true);
        private void NavigationRail_MouseLeave(object sender,MouseEventArgs e)
        {if(!NavigationRail.IsKeyboardFocusWithin)SetNavigationExpanded(false);}
        private void NavigationRail_GotKeyboardFocus(object sender,KeyboardFocusChangedEventArgs e)=>SetNavigationExpanded(true);
        private void NavigationRail_LostKeyboardFocus(object sender,KeyboardFocusChangedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(()=>{if(!NavigationRail.IsMouseOver && !NavigationRail.IsKeyboardFocusWithin)SetNavigationExpanded(false);}),DispatcherPriority.Input);
        }
        private void SetNavigationExpanded(bool expanded)
        {
            if(NavigationRail==null)return;
            var width=new DoubleAnimation
            {
                From=NavigationRail.ActualWidth>0?NavigationRail.ActualWidth:NavigationRail.Width,
                To=expanded?228:72,
                Duration=RailAnimationDuration,
                EasingFunction=new CubicEase {EasingMode=EasingMode.EaseOut}
            };
            NavigationRail.BeginAnimation(FrameworkElement.WidthProperty,width);
            var dock=NavigationRail.Child as DockPanel;
            if(dock!=null)
            {
                foreach(var stack in dock.Children.OfType<StackPanel>())
                    foreach(var button in stack.Children.OfType<Button>())
                        if(button.Content is Grid content && content.RenderTransform is TranslateTransform shift)
                            shift.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation
                            {
                                To=expanded?-4:0,Duration=RailAnimationDuration,
                                EasingFunction=new CubicEase {EasingMode=EasingMode.EaseOut}
                            });
            }
            double target=expanded?1:0;
            TimeSpan delay=expanded?TimeSpan.FromMilliseconds(65):TimeSpan.Zero;
            foreach(var label in new UIElement[]{RailBrandName,RailTagline,RailFooterText,InvoiceNavLabel,NewInvoiceNavLabel,ArchiveNavLabel,SettingsNavLabel,ImportNavLabel,AboutNavLabel,FullScreenNavLabel})
            {
                label.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation
                {
                    From=label.Opacity,To=target,BeginTime=delay,
                    Duration=TimeSpan.FromMilliseconds(expanded?150:95),
                    EasingFunction=new QuadraticEase {EasingMode=EasingMode.EaseOut}
                });
            }
        }
        private void FullScreen_Click(object sender,RoutedEventArgs e)
        {
            string description;
            if(!fullScreen)
            {
                previousState=WindowState;previousResize=ResizeMode;previousStyle=WindowStyle;
                WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;WindowState=WindowState.Maximized;fullScreen=true;
                description="بازگشت از تمام‌صفحه";
            }
            else
            {
                WindowState=WindowState.Normal;WindowStyle=previousStyle;ResizeMode=previousResize;WindowState=previousState;fullScreen=false;
                description="تمام‌صفحه · F11";
            }
            FullScreenNavLabel.Text=description;FullScreenButton.ToolTip=description;
            System.Windows.Automation.AutomationProperties.SetName(FullScreenButton,description);
        }
        private void InvoiceWorkspace_Click(object sender,RoutedEventArgs e)=>InlineClose_Click(sender,e);
        private static TabItem Tab(string title,object content)=>new TabItem {Header=title,Content=content,Padding=new Thickness(12,9,12,9)};
        private void ShowSettingsHub(int selected=0,int catalog=0)
        {
            var tabs=new TabControl();var definitions=new TabControl();foreach(var schema in CatalogTransfer.Schemas)definitions.Items.Add(Tab(schema.Title,DefinitionEditor(schema)));definitions.SelectedIndex=catalog;
            definitions.SelectionChanged+=(sender,args)=>
            {
                if(args.Source==definitions && definitions.SelectedItem is TabItem selectedTab && selectedTab.Content is FrameworkElement editor && editor.Tag is Action reload)reload();
            };
            tabs.Items.Add(Tab("اطلاعات پایه",definitions));tabs.Items.Add(Tab("الگوی ثابت محاسبات",FinanceEditor(true)));var company=new SettingsWindow();company.Closed+=(s,e)=>InlineClose_Click(s,new RoutedEventArgs());tabs.Items.Add(Tab("سربرگ، چاپ و پشتیبان",company));tabs.Items.Add(Tab("ظاهر و نمایش",AppearanceEditor()));tabs.Items.Add(Tab("ورود و خروج گروهی",TransferEditor()));tabs.SelectedIndex=selected;ShowInline(tabs,"تنظیمات و تعریف اطلاعات پایه");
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
            var root=new StackPanel {Margin=new Thickness(8)};
            root.Children.Add(Label("ورود اطلاعات پایه از Excel (.xlsx)، CSV و HTML؛ برای هر جدول، گروه مقصد و نگاشت ستون‌ها را تعیین کنید. می‌توانید چند منبع را در یک بسته صف کنید، پیش‌نمایش یکپارچه بگیرید و همه را با یک نسخه پشتیبان و تراکنش ثبت کنید."));
            var scope=Label("محدوده فعلی: طرف‌حساب‌ها، انواع مرکبات، سبدها، محصولات، بانک‌ها و روش‌های پرداخت. در ساختار فعلی، پرداخت به شناسه فاکتور وابسته است و دفتر روزنامه مستقل یا ورود تاریخچه فاکتور/پرداخت در این ابزار پیاده‌سازی نشده؛ تا زمان تعیین کلید تطبیق و قواعد ثبت، داده مالی وارد نمی‌شود.");
            scope.FontWeight=FontWeights.SemiBold;root.Children.Add(scope);

            var group=new ComboBox {ItemsSource=CatalogTransfer.Schemas,SelectedIndex=0};
            root.Children.Add(Label("گروه مقصد این جدول"));root.Children.Add(group);
            var policy=Choice(new[]{"ادغام فیلدهای پُر","جایگزینی فیلدهای انتخاب‌شده","فقط افزودن جدید"});
            root.Children.Add(Label("روش برخورد با رکورد موجود"));root.Children.Add(policy);
            var options=new WrapPanel();
            var encoding=Choice(new[]{"UTF-8 / Unicode","Windows-1256"});
            var delimiter=Choice(new[]{"ویرگول ,","نقطه‌ویرگول ;","Tab"});
            var header=Check("ردیف اول عنوان ستون است",true);
            options.Children.Add(encoding);options.Children.Add(delimiter);options.Children.Add(header);root.Children.Add(options);

            var bar=new WrapPanel();
            var open=new Button {Content="انتخاب فایل ورودی"};
            var addCurrent=new Button {Content="افزودن جدول فعلی به بسته",IsEnabled=false,Background=(Brush)new BrushConverter().ConvertFromString("#E7F1EE")};
            var package=new Button {Content="بارگذاری بسته Excel چندشیتی"};
            var template=new Button {Content="دریافت قالب Excel"};
            var export=new Button {Content="خروجی گروه انتخابی"};
            var all=new Button {Content="خروجی همه اطلاعات پایه (Excel)"};
            foreach(var button in new[]{open,addCurrent,package,template,export,all})bar.Children.Add(button);
            root.Children.Add(bar);

            var sheet=new ComboBox {Visibility=Visibility.Collapsed,MinWidth=180};root.Children.Add(sheet);
            var sourceInfo=Label("فایلی انتخاب نشده است.");root.Children.Add(sourceInfo);
            var mapping=new StackPanel();root.Children.Add(mapping);
            var raw=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,Height=150,CanUserSortColumns=false,Margin=new Thickness(0,5,0,8)};root.Children.Add(raw);

            var queueTable=new DataTable();queueTable.Columns.Add("گروه");queueTable.Columns.Add("ردیف‌ها",typeof(int));queueTable.Columns.Add("منبع");
            var queueGrid=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false,CanUserSortColumns=false,CanUserReorderColumns=false,Height=116,ItemsSource=queueTable.DefaultView,Margin=new Thickness(0,4,0,8)};
            var queue=new List<ImportRequest>();
            var queueBar=new WrapPanel();var removeQueued=new Button {Content="حذف ردیف انتخاب‌شده از بسته"};var clearQueued=new Button {Content="پاک‌کردن بسته"};
            queueBar.Children.Add(removeQueued);queueBar.Children.Add(clearQueued);
            root.Children.Add(Label("جداولی که قرار است با هم ثبت شوند"));root.Children.Add(queueGrid);root.Children.Add(queueBar);

            var run=new Button {Content="ساخت پیش‌نمایش همه جداول"};
            var apply=new Button {Content="ثبت بسته با پشتیبان",IsEnabled=false,Background=(Brush)new BrushConverter().ConvertFromString("#176B5B"),Foreground=System.Windows.Media.Brushes.White};
            var actionRow=new WrapPanel();actionRow.Children.Add(run);actionRow.Children.Add(apply);root.Children.Add(actionRow);
            var message=Label("");root.Children.Add(message);
            var result=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,CanUserSortColumns=false,Height=220,Margin=new Thickness(0,5,0,8)};root.Children.Add(result);

            var maps=new Dictionary<string,ComboBox>();
            DataTable source=null;ImportPlan plan=null;string file=null,sourceName="";bool reading=false;
            Func<string> mode=()=>policy.SelectedIndex==1?"replace":policy.SelectedIndex==2?"new":"merge";
            Action invalidate=()=>{plan=null;apply.IsEnabled=false;result.ItemsSource=null;};
            Action map=()=>
            {
                invalidate();mapping.Children.Clear();maps.Clear();
                if(source==null){addCurrent.IsEnabled=false;return;}
                if(!(group.SelectedItem is CatalogSchema schema)){addCurrent.IsEnabled=false;return;}
                foreach(DataColumn column in source.Columns)
                {
                    var line=new DockPanel {LastChildFill=true};
                    line.Children.Add(new TextBlock {Text=column.ColumnName,Width=220,Margin=new Thickness(5),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
                    var choices=new List<CatalogField>{new CatalogField("","نادیده گرفتن")};choices.AddRange(schema.Fields);
                    var box=new ComboBox {ItemsSource=choices,SelectedIndex=0,MinWidth=190};
                    var match=schema.Fields.FirstOrDefault(field=>CatalogImportNames.Matches(column.ColumnName,field.Key,field.Title) || field.Key==CatalogImportNames.Field(schema.Key,column.ColumnName));
                    if(match!=null)box.SelectedItem=match;
                    box.SelectionChanged+=(sender,args)=>invalidate();line.Children.Add(box);mapping.Children.Add(line);maps[column.ColumnName]=box;
                }
                raw.ItemsSource=source.DefaultView;addCurrent.IsEnabled=source.Rows.Count>0;
            };
            Func<ImportRequest> currentRequest=()=>
            {
                if(source==null)throw new InvalidOperationException("ابتدا یک فایل/شیت را بخوانید.");
                if(!(group.SelectedItem is CatalogSchema schema))throw new InvalidOperationException("گروه مقصد را انتخاب کنید.");
                var request=new ImportRequest {Entity=schema.Key,Data=source,Policy=mode()};
                foreach(var mappingChoice in maps)if(mappingChoice.Value.SelectedItem is CatalogField field && field.Key.Length>0)request.Mapping[mappingChoice.Key]=field.Key;
                return request;
            };
            Func<Task> read=async()=>
            {
                if(string.IsNullOrWhiteSpace(file) || reading)return;
                reading=true;root.IsEnabled=false;invalidate();message.Text="در حال خواندن جدول...";
                string selectedSheet=Convert.ToString(sheet.SelectedItem);
                char separator=delimiter.SelectedIndex==1?';':delimiter.SelectedIndex==2?'\t':',';
                bool hasHeader=header.IsChecked==true;string selectedEncoding=encoding.SelectedIndex==1?"windows-1256":"utf-8";string selectedFile=file;
                try
                {
                    source=await Task.Run(()=>CatalogTransfer.Read(selectedFile,string.IsNullOrWhiteSpace(selectedSheet)?null:selectedSheet,separator,selectedEncoding,hasHeader));
                    sourceName=Path.GetFileName(selectedFile)+(string.IsNullOrWhiteSpace(selectedSheet)?"":" · "+selectedSheet);
                    map();sourceInfo.Text=sourceName+" — "+source.Rows.Count+" ردیف خوانده شد؛ نگاشت را بازبینی کنید.";
                    message.Text="هر ستون را به یک فیلد مقصد وصل کنید؛ ستون‌های نامرتبط را روی «نادیده گرفتن» بگذارید.";
                }
                catch(Exception ex){source=null;sourceName="";raw.ItemsSource=null;mapping.Children.Clear();maps.Clear();addCurrent.IsEnabled=false;sourceInfo.Text="خواندن فایل انجام نشد.";message.Text=ex.Message;}
                finally{reading=false;root.IsEnabled=true;}
            };

            addCurrent.Click+=(sender,args)=>
            {
                try
                {
                    var request=currentRequest();
                    request.Policy=mode();queue.Add(request);queueTable.Rows.Add(CatalogTransfer.Schema(request.Entity).Title,request.Data.Rows.Count,sourceName);
                    string addedName=sourceName;source=null;sourceName="";file=null;sheet.ItemsSource=null;sheet.Visibility=Visibility.Collapsed;mapping.Children.Clear();maps.Clear();raw.ItemsSource=null;addCurrent.IsEnabled=false;sourceInfo.Text="جدول «"+addedName+"» به بسته افزوده شد؛ فایل بعدی را انتخاب کنید.";
                    invalidate();message.Text="تا اینجا "+queue.Count+" جدول برای ثبت یکجا آماده است؛ پس از تکمیل صف، پیش‌نمایش را بسازید.";
                }
                catch(Exception ex){message.Text=ex.Message;}
            };
            open.Click+=async(sender,args)=>
            {
                var dialog=new OpenFileDialog {Filter="جدول داده|*.xlsx;*.csv;*.html;*.htm"};if(dialog.ShowDialog(this)!=true)return;
                if(source!=null && UiNotice.Show("جدول فعلی هنوز به بسته افزوده نشده و با انتخاب فایل جدید کنار گذاشته می‌شود. ادامه می‌دهید؟","جایگزینی جدول فعلی",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                file=dialog.FileName;source=null;sourceName="";raw.ItemsSource=null;mapping.Children.Clear();maps.Clear();addCurrent.IsEnabled=false;invalidate();
                try
                {
                    reading=true;
                    if(Path.GetExtension(file).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))
                    {
                        string selectedFile=file;sheet.ItemsSource=await Task.Run(()=>CatalogTransfer.Worksheets(selectedFile));sheet.Visibility=Visibility.Visible;sheet.SelectedIndex=sheet.Items.Count>0?0:-1;
                    }
                    else{sheet.ItemsSource=null;sheet.Visibility=Visibility.Collapsed;}
                    reading=false;await read();
                }
                catch(Exception ex){reading=false;source=null;root.IsEnabled=true;sourceInfo.Text="خواندن فایل انجام نشد.";message.Text=ex.Message;}
            };
            sheet.SelectionChanged+=async(sender,args)=>{if(!reading)await read();};
            delimiter.SelectionChanged+=async(sender,args)=>{if(!reading)await read();};
            encoding.SelectionChanged+=async(sender,args)=>{if(!reading)await read();};
            header.Checked+=async(sender,args)=>{if(!reading)await read();};header.Unchecked+=async(sender,args)=>{if(!reading)await read();};
            group.SelectionChanged+=(sender,args)=>{if(source!=null)map();};
            policy.SelectionChanged+=(sender,args)=>invalidate();

            run.Click+=async(sender,args)=>
            {
                root.IsEnabled=false;run.IsEnabled=false;apply.IsEnabled=false;
                try
                {
                    var requests=queue.ToList();if(source!=null)requests.Add(currentRequest());
                    if(requests.Count==0)throw new InvalidOperationException("ابتدا یک یا چند جدول را به بسته اضافه کنید یا فایل فعلی را پیش‌نمایش بگیرید.");
                    foreach(var request in requests)request.Policy=mode();
                    plan=await Task.Run(()=>CatalogTransfer.Prepare(requests));result.ItemsSource=plan.Preview.DefaultView;message.Text=Summary(plan);apply.IsEnabled=!plan.HasErrors && plan.Changes.Count>0;
                }
                catch(Exception ex){message.Text=ex.Message;}
                finally{run.IsEnabled=true;root.IsEnabled=true;}
            };
            apply.Click+=async(sender,args)=>
            {
                if(plan==null)return;var snapshot=plan;root.IsEnabled=false;apply.IsEnabled=false;run.IsEnabled=false;
                try
                {
                    string backup=await Task.Run(()=>CatalogTransfer.Commit(snapshot));
                    queue.Clear();queueTable.Rows.Clear();source=null;file=null;sourceName="";sheet.ItemsSource=null;sheet.Visibility=Visibility.Collapsed;mapping.Children.Clear();maps.Clear();raw.ItemsSource=null;addCurrent.IsEnabled=false;sourceInfo.Text="ورود گروهی انجام شد.";
                    invalidate();LoadCustomers();ReloadCatalog();message.Text="ورود گروهی کامل شد. پشتیبان پیش از ورود: "+backup;
                }
                catch(Exception ex){message.Text=ex.Message;}
                finally{run.IsEnabled=true;root.IsEnabled=true;}
            };
            removeQueued.Click+=(sender,args)=>
            {
                int index=queueGrid.SelectedIndex;if(index<0 || index>=queue.Count){message.Text="برای حذف، یک جدول از بسته را انتخاب کنید.";return;}
                queue.RemoveAt(index);queueTable.Rows.RemoveAt(index);invalidate();message.Text="جدول انتخاب‌شده حذف شد؛ برای ثبت، پیش‌نمایش جدید بسازید.";
            };
            clearQueued.Click+=(sender,args)=>{queue.Clear();queueTable.Rows.Clear();invalidate();message.Text="صف بسته پاک شد.";};
            package.Click+=async(sender,args)=>
            {
                if((queue.Count>0 || source!=null) && UiNotice.Show("بسته Excel چندشیتی جای جدول‌های صف‌شده و جدول فعلی را می‌گیرد. ادامه می‌دهید؟","جایگزینی صف ورود",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                var dialog=new OpenFileDialog {Filter="بسته اطلاعات پایه|*.xlsx"};if(dialog.ShowDialog(this)!=true)return;
                invalidate();root.IsEnabled=false;
                try
                {
                    string selected=dialog.FileName,selectedPolicy=mode();var loaded=await Task.Run(()=>CatalogTransfer.ReadPackage(selected,selectedPolicy));
                    queue.Clear();queueTable.Rows.Clear();source=null;file=null;sourceName="";sheet.ItemsSource=null;sheet.Visibility=Visibility.Collapsed;mapping.Children.Clear();maps.Clear();raw.ItemsSource=null;addCurrent.IsEnabled=false;
                    foreach(var request in loaded){queue.Add(request);queueTable.Rows.Add(CatalogTransfer.Schema(request.Entity).Title,request.Data.Rows.Count,Path.GetFileName(selected));}
                    sourceInfo.Text="بسته چندشیتی خوانده شد؛ صف را بازبینی کنید.";message.Text=string.Join(" | ",loaded.Select(request=>CatalogTransfer.Schema(request.Entity).Title+": "+request.Data.Rows.Count+" ردیف"))+"؛ پیش‌نمایش را بسازید.";
                }
                catch(Exception ex){message.Text=ex.Message;}
                finally{root.IsEnabled=true;}
            };
            template.Click+=(sender,args)=>{var dialog=new SaveFileDialog {Filter="قالب Excel|*.xlsx",FileName="Mazan-Import-Template.xlsx"};if(dialog.ShowDialog(this)!=true)return;try{CatalogTransfer.ExportTemplate(dialog.FileName);message.Text="قالب خالی شش‌گروهی و راهنمای فارسی ذخیره شد.";}catch(Exception ex){message.Text=ex.Message;}};
            export.Click+=(sender,args)=>{var dialog=new SaveFileDialog {Filter="Excel|*.xlsx|CSV UTF-8|*.csv|HTML|*.html",FileName=((CatalogSchema)group.SelectedItem).Key};if(dialog.ShowDialog(this)!=true)return;try{CatalogTransfer.Export(dialog.FileName,((CatalogSchema)group.SelectedItem).Key);message.Text="خروجی ذخیره شد: "+dialog.FileName;}catch(Exception ex){message.Text=ex.Message;}};
            all.Click+=(sender,args)=>{var dialog=new SaveFileDialog {Filter="Excel|*.xlsx",FileName="Mazan-Catalogs.xlsx"};if(dialog.ShowDialog(this)!=true)return;try{CatalogTransfer.Export(dialog.FileName);message.Text="بسته همه اطلاعات پایه ذخیره شد.";}catch(Exception ex){message.Text=ex.Message;}};
            root.Children.Add(Label("خروجی و بازیابی کامل فاکتورها، تنظیمات و اطلاعات پایه از سربرگ «سربرگ، چاپ و پشتیبان» انجام می‌شود. ورود گروهی این بخش برای اطلاعات پایه است و جای نسخه پشتیبان کامل را نمی‌گیرد."));
            return root;
        }
        private void About_Click(object sender,RoutedEventArgs e)
        {
            var p=new StackPanel {Margin=new Thickness(28),MaxWidth=900};p.Children.Add(new TextBlock {Text="مازندشت | میز کار حرفه‌ای صورتحساب",FontSize=30,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap});
            p.Children.Add(Label("ثبت دقیق، حساب روشن، گزارش قابل اتکا"));
            p.Children.Add(Label("مازندشت برای پیوند دادن ثبت بار، محاسبه وزن، صدور صورتحساب و گزارش‌گیری طراحی شده است؛ میزی یکپارچه برای کار روزانه که اطلاعات پایه، سیاست‌های مالی و اسناد را در یک مسیر روشن کنار هم قرار می‌دهد."));
            p.Children.Add(Label("از خرید و فروش نقدی تا فروش امانی، این نرم‌افزار به اپراتور امکان می‌دهد روش محاسبه را آگاهانه انتخاب کند، اثر تخفیف و مالیات و هزینه‌ها را ببیند و اطلاعات هر سند را با شناسه پایدار نگه دارد. ورود گروهی، پیش‌نمایش ادغام، پشتیبان و خروجی‌های ساختاریافته، مسیر انتقال و بازبینی اطلاعات را منظم می‌کنند."));
            p.Children.Add(Label("هویت این محصول بر خوانایی، شفافیت حساب و کنترل کاربر بنا شده است. گزارش‌گیری و چاپ، ادامه همان داده ثبت‌شده‌اند؛ تنظیمات عمومی و استثناهای هر فاکتور نیز به‌صورت جدا نگهداری می‌شوند تا تصمیم‌های امروز، سابقه دیروز را تغییر ندهند."));
            p.Children.Add(Label("در نسخه ۰٫۷، تعریف مستقل انواع مرکبات، سبدهای رنگ‌بندی‌شده و ترکیب محصول، همراه با ثبت گروهی و پیش‌نمایش، به میز کار افزوده شده است."));
            p.Children.Add(new TextBlock {Text="طراح و توسعه‌دهنده: مجید عیسی پور",FontSize=22,FontWeight=FontWeights.Bold,Margin=new Thickness(4,24,4,12)});
            p.Children.Add(Label("تماس و شبکه‌های اجتماعی"));
            p.Children.Add(new TextBlock {Text="09112265584   |   @majideisapour",FlowDirection=FlowDirection.LeftToRight,HorizontalAlignment=HorizontalAlignment.Right,FontSize=16,Margin=new Thickness(4,6,4,6)});
            p.Children.Add(Label("نسخه ۰٫۷٫۰ — مازندشت"));
            var copy=new Button {Content="کپی اطلاعات تماس",HorizontalAlignment=HorizontalAlignment.Right};copy.Click+=(s,a)=>Clipboard.SetText("مجید عیسی پور\n09112265584\n@majideisapour");p.Children.Add(copy);ShowInline(p,"درباره نرم‌افزار و توسعه‌دهنده");
        }
    }
}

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
using Microsoft.Win32;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private bool fullScreen;private WindowState previousState;private ResizeMode previousResize;private WindowStyle previousStyle;
        private int AnimationLevel
        {
            get
            {
                if(!int.TryParse(Database.GetSetting("AnimationLevel","1"),out int level))return 1;
                return Math.Max(0,Math.Min(2,level));
            }
        }
        private static TimeSpan AnimationDuration(int level)=>TimeSpan.FromMilliseconds(level==1?130:230);
        private void AnimateInlinePanel()
        {
            int level=AnimationLevel;
            InlinePanel.BeginAnimation(UIElement.OpacityProperty,null);
            InlinePanel.RenderTransform=Transform.Identity;
            InlinePanel.Opacity=1;
            if(level==0)return;
            var easing=new CubicEase {EasingMode=EasingMode.EaseOut};
            InlinePanel.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0d,1d,AnimationDuration(level)){EasingFunction=easing});
            if(level==2)
            {
                var slide=new TranslateTransform(0,0);InlinePanel.RenderTransform=slide;
                slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(14d,0d,AnimationDuration(level)){EasingFunction=easing});
            }
        }
        private void NavigationButton_MouseEnter(object sender,MouseEventArgs e)=>OpenNavigation(sender as Button);
        private void NavigationButton_MouseLeave(object sender,MouseEventArgs e)=>QueueNavigationClose();
        private void FullScreen_Click(object sender,RoutedEventArgs e)
        {
            CloseNavigation();
            if(!fullScreen){previousState=WindowState;previousResize=ResizeMode;previousStyle=WindowStyle;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;WindowState=WindowState.Maximized;fullScreen=true;FullScreenButton.ToolTip="بازگشت از تمام‌صفحه · F11";}
            else{WindowState=WindowState.Normal;WindowStyle=previousStyle;ResizeMode=previousResize;WindowState=previousState;fullScreen=false;FullScreenButton.ToolTip="تمام‌صفحه · F11";}
        }
        private void InvoiceWorkspace_Click(object sender,RoutedEventArgs e)=>InlineClose_Click(sender,e);
        private static TabItem Tab(string title,object content)=>new TabItem {Header=title,Content=content,Padding=new Thickness(12,9,12,9)};
        private void ShowSettingsHub(int selected=0,int catalog=0)
        {
            var tabs=new TabControl();var definitions=new TabControl();foreach(var schema in CatalogTransfer.Schemas)definitions.Items.Add(Tab(schema.Title,schema.Key=="Accounts" ? AccountEditor() : DefinitionEditor(schema)));definitions.SelectedIndex=catalog;
            definitions.SelectionChanged+=(sender,args)=>
            {
                if(args.Source==definitions && definitions.SelectedItem is TabItem selectedTab && selectedTab.Content is FrameworkElement editor && editor.Tag is Action reload)reload();
            };
            tabs.Items.Add(Tab("اطلاعات پایه",definitions));tabs.Items.Add(Tab("الگوی ثابت محاسبات",FinanceEditor(true)));var company=new SettingsWindow();company.Closed+=(s,e)=>InlineClose_Click(s,new RoutedEventArgs());tabs.Items.Add(Tab("سربرگ، چاپ و پشتیبان",company));tabs.Items.Add(Tab("ظاهر و نمایش",AppearanceEditor()));tabs.Items.Add(Tab("ورود و خروج گروهی",TransferEditor()));tabs.SelectedIndex=selected;ShowInline(tabs,"تنظیمات و تعریف اطلاعات پایه");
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
            return tabs;
        }
        private FrameworkElement TransferTableEditor(bool financial)
        {
            var root=new StackPanel {Margin=new Thickness(8)};
            root.Children.Add(Label(financial?"فاکتورها به‌صورت پیش‌نویس وارد می‌شوند. هر سطر فایل یک قلم فاکتور است؛ اطلاعات سربرگ در سطرهای همان شماره یکسان باشد. پرداخت به شماره فاکتور و شناسه یکتای مبدأ نیاز دارد. مبلغ‌ها به واحد پول انتخابی هستند.":"۱. فایل و شیت یا جدول را انتخاب کنید. ۲. ستون‌ها را به مقصد نسبت دهید و به صف بیفزایید. ۳. پیش‌نمایش همه ردیف‌ها را بررسی و ادغام کنید."));
            var group=new ComboBox {Name=financial?"FinancialImportGroup":"CatalogImportGroup",ItemsSource=financial?FinancialImport.Schemas:CatalogTransfer.Schemas,SelectedIndex=0};root.Children.Add(group);
            var policy=Choice(new[]{"ادغام فیلدهای پُر","جایگزینی فیلدهای انتخاب‌شده","فقط افزودن جدید"});policy.Visibility=financial?Visibility.Collapsed:Visibility.Visible;root.Children.Add(policy);
            var currency=Choice(new[]{"تومان","ریال"});currency.Visibility=financial?Visibility.Visible:Visibility.Collapsed;root.Children.Add(currency);
            var options=new WrapPanel();var encoding=Choice(new[]{"UTF-8 / Unicode","Windows-1256"});var delimiter=Choice(new[]{"ویرگول ,","نقطه‌ویرگول ;","Tab"});var header=Check("ردیف اول پس از حذف، عنوان ستون است",true);var skip=new TextBox {Text="0",Width=65,ToolTip="تعداد ردیف‌های ابتدایی که خوانده نمی‌شوند",FlowDirection=FlowDirection.LeftToRight};
            options.Children.Add(encoding);options.Children.Add(delimiter);options.Children.Add(header);options.Children.Add(new TextBlock{Text="حذف ردیف ابتدایی:",VerticalAlignment=VerticalAlignment.Center});options.Children.Add(skip);root.Children.Add(options);
            var bar=new WrapPanel();var open=new Button {Content="۱ · انتخاب فایل"};var package=new Button {Content="افزودن بسته استاندارد چندشیتی",Visibility=financial?Visibility.Collapsed:Visibility.Visible};var template=new Button {Content="دریافت قالب Excel"};var export=new Button {Content="خروجی گروه انتخابی",Visibility=financial?Visibility.Collapsed:Visibility.Visible};var all=new Button {Content="خروجی همه اطلاعات پایه",Visibility=financial?Visibility.Collapsed:Visibility.Visible};foreach(var button in new[]{open,package,template,export,all})bar.Children.Add(button);root.Children.Add(bar);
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
                var dialog=new OpenFileDialog {Filter="جدول داده|*.xlsx;*.csv;*.html;*.htm"};if(dialog.ShowDialog(this)==true)await selectFile(dialog.FileName);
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
                    if(financial){string unit=Convert.ToString(currency.SelectedItem);financialPlan=await Task.Run(()=>FinancialImport.Prepare(batch,unit));result.ItemsSource=financialPlan.Preview.DefaultView;message.Text=financialPlan.HasErrors?"خطاهای صف را اصلاح کنید؛ هیچ موردی قابل ثبت نیست.":financialPlan.Keys.Count+" ثبت جدید؛ فاکتورها پیش‌نویس هستند. پرداخت‌های تأییدشده بر مانده اثر می‌گذارند.";apply.IsEnabled=!financialPlan.HasErrors&&financialPlan.Keys.Count>0;}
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
                var dialog=new OpenFileDialog {Filter="بسته اطلاعات پایه|*.xlsx"};if(dialog.ShowDialog(this)!=true)return;invalidate();root.IsEnabled=false;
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
            root.Children.Add(Label(financial?"اطلاعات پایه را پیش از اسناد مالی وارد کنید. ورود دوباره شناسه و محتوای یکسان، ثبت جدید ایجاد نمی‌کند؛ تغییر محتوای شناسه قبلی رد می‌شود. پرداخت‌های در انتظار در مانده حساب منظور نمی‌شوند. پیش‌نویس‌های واردشده را در آرشیو کنترل و سپس صادر کنید.":"وزن سبد را با واحد کیلوگرم نگاشت کنید. ستون‌های انتخاب‌نشده وارد نمی‌شوند. هر مورد صف، نسخه ثابت نگاشت و سیاست ادغام زمان افزودن را نگه می‌دارد. ثبت کل صف با پشتیبان و در یک تراکنش است."));return root;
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
        private void About_Click(object sender,RoutedEventArgs e)
        {
            var p=new StackPanel {Margin=new Thickness(28),MaxWidth=900};p.Children.Add(new TextBlock {Text="مازندشت | میز کار حرفه‌ای صورتحساب",FontSize=30,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap});
            p.Children.Add(Label("ثبت دقیق، حساب روشن، گزارش قابل اتکا"));
            p.Children.Add(Label("مازندشت برای پیوند دادن ثبت بار، محاسبه وزن، صدور صورتحساب و گزارش‌گیری طراحی شده است؛ میزی یکپارچه برای کار روزانه که اطلاعات پایه، سیاست‌های مالی و اسناد را در یک مسیر روشن کنار هم قرار می‌دهد."));
            p.Children.Add(Label("از خرید و فروش نقدی تا فروش امانی، این نرم‌افزار به اپراتور امکان می‌دهد روش محاسبه را آگاهانه انتخاب کند، اثر تخفیف و مالیات و هزینه‌ها را ببیند و اطلاعات هر سند را با شناسه پایدار نگه دارد. ورود گروهی، پیش‌نمایش ادغام، پشتیبان و خروجی‌های ساختاریافته، مسیر انتقال و بازبینی اطلاعات را منظم می‌کنند."));
            p.Children.Add(Label("هویت این محصول بر خوانایی، شفافیت حساب و کنترل کاربر بنا شده است. گزارش‌گیری و چاپ، ادامه همان داده ثبت‌شده‌اند؛ تنظیمات عمومی و استثناهای هر فاکتور نیز به‌صورت جدا نگهداری می‌شوند تا تصمیم‌های امروز، سابقه دیروز را تغییر ندهند."));
            p.Children.Add(Label("در نسخه ۱٫۱، فاکتور تازه به‌صورت پیش‌فرض خرید است؛ فاکتور فروش نیز با سربرگ و تنظیمات چاپ جداگانه در دسترس می‌ماند. نوار باریک با عنوان‌های متحرک، دفتر روزنامه و ورود نگاشت‌شده فاکتور و پرداخت در دسترس است."));
            p.Children.Add(new TextBlock {Text="طراح و توسعه‌دهنده: مجید عیسی پور",FontSize=22,FontWeight=FontWeights.Bold,Margin=new Thickness(4,24,4,12)});
            p.Children.Add(Label("تماس و شبکه‌های اجتماعی"));
            p.Children.Add(new TextBlock {Text="09112265584   |   @majideisapour",FlowDirection=FlowDirection.LeftToRight,HorizontalAlignment=HorizontalAlignment.Right,FontSize=16,Margin=new Thickness(4,6,4,6)});
            p.Children.Add(Label("نسخه ۱٫۱٫۰ — مازندشت"));
            var copy=new Button {Content="کپی اطلاعات تماس",HorizontalAlignment=HorizontalAlignment.Right};copy.Click+=(s,a)=>Clipboard.SetText("مجید عیسی پور\n09112265584\n@majideisapour");p.Children.Add(copy);ShowInline(p,"درباره نرم‌افزار و توسعه‌دهنده");
        }
    }
}

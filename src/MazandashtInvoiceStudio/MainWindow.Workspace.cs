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
        private void NavigationButton_MouseEnter(object sender,MouseEventArgs e)=>AnimateNavigationIcon(sender as Button,true);
        private void NavigationButton_MouseLeave(object sender,MouseEventArgs e)=>AnimateNavigationIcon(sender as Button,false);
        private void AnimateNavigationIcon(Button button,bool hovered)
        {
            var plate=button?.Content as Border;
            var icon=plate?.Child as Image;
            if(icon==null)return;
            var scale=icon.RenderTransform as ScaleTransform;
            if(scale==null){scale=new ScaleTransform(1,1);icon.RenderTransform=scale;}
            int level=AnimationLevel;
            double target=hovered?(level==1?1.06:1.14):1;
            if(level==0)
            {
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
                scale.ScaleX=1;scale.ScaleY=1;return;
            }
            var easing=new CubicEase {EasingMode=EasingMode.EaseOut};
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(target,AnimationDuration(level)){EasingFunction=easing});
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(target,AnimationDuration(level)){EasingFunction=easing});
        }
        private void FullScreen_Click(object sender,RoutedEventArgs e)
        {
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
            var root=new StackPanel {Margin=new Thickness(8)};root.Children.Add(Label("ورود جدول Excel (.xlsx)، CSV و HTML؛ ابتدا گروه مقصد، سپس ستون‌ها را نسبت دهید. گزینه ادغام فقط سلول‌های پُر را به‌روز می‌کند؛ جایگزینی می‌تواند مقادیر خالی را نیز اعمال کند. هیچ رکوردی حذف نمی‌شود."));
            var group=new ComboBox {ItemsSource=CatalogTransfer.Schemas,SelectedIndex=0};root.Children.Add(group);var policy=Choice(new[]{"ادغام فیلدهای پُر","جایگزینی فیلدهای انتخاب‌شده","فقط افزودن جدید"});root.Children.Add(policy);
            var options=new WrapPanel();var encoding=Choice(new[]{"UTF-8 / Unicode","Windows-1256"});var delimiter=Choice(new[]{"ویرگول ,","نقطه‌ویرگول ;","Tab"});var header=Check("ردیف اول عنوان ستون است",true);options.Children.Add(encoding);options.Children.Add(delimiter);options.Children.Add(header);root.Children.Add(options);
            var bar=new WrapPanel();var open=new Button {Content="انتخاب فایل ورودی"};var package=new Button {Content="ورود یکجای فایل Excel چندشیتی"};var template=new Button {Content="دریافت قالب Excel"};var export=new Button {Content="خروجی گروه انتخابی"};var all=new Button {Content="خروجی همه اطلاعات پایه (Excel)"};foreach(var b in new[]{open,package,template,export,all})bar.Children.Add(b);root.Children.Add(bar);
            var sheet=new ComboBox {Visibility=Visibility.Collapsed};root.Children.Add(sheet);var mapping=new StackPanel();root.Children.Add(mapping);var raw=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,Height=150};root.Children.Add(raw);
            var run=new Button {Content="ساخت پیش‌نمایش ادغام"};var apply=new Button {Content="ثبت ورود گروهی",IsEnabled=false};var row=new WrapPanel();row.Children.Add(run);row.Children.Add(apply);root.Children.Add(row);
            var message=Label("");root.Children.Add(message);var result=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,Height=220};root.Children.Add(result);
            var maps=new Dictionary<string,ComboBox>();DataTable source=null;ImportPlan plan=null;List<ImportRequest> batch=null;string file=null;bool reading=false;
            Func<string> mode=()=>policy.SelectedIndex==1?"replace":policy.SelectedIndex==2?"new":"merge";
            Action invalidate=()=>{plan=null;apply.IsEnabled=false;result.ItemsSource=null;};
            Action map=()=>{invalidate();mapping.Children.Clear();maps.Clear();if(source==null)return;var schema=(CatalogSchema)group.SelectedItem;foreach(DataColumn col in source.Columns){var line=new DockPanel();var label=new TextBlock {Text=col.ColumnName,Width=220,Margin=new Thickness(5)};line.Children.Add(label);var choices=new List<CatalogField>{new CatalogField("","نادیده گرفتن")};choices.AddRange(schema.Fields);var box=new ComboBox {ItemsSource=choices,SelectedIndex=0};var match=schema.Fields.FirstOrDefault(f=>CatalogImportNames.Matches(col.ColumnName,f.Key,f.Title) || f.Key==CatalogImportNames.Field(schema.Key,col.ColumnName));if(match!=null)box.SelectedItem=match;box.SelectionChanged+=(s,e)=>invalidate();line.Children.Add(box);mapping.Children.Add(line);maps[col.ColumnName]=box;}raw.ItemsSource=source.DefaultView;};
            Func<Task> read=async()=>{if(file==null || reading)return;reading=true;root.IsEnabled=false;invalidate();message.Text="در حال خواندن جدول...";string selectedSheet=Convert.ToString(sheet.SelectedItem);char sep=delimiter.SelectedIndex==1?';':delimiter.SelectedIndex==2?'\t':',';bool hasHeader=header.IsChecked==true;string enc=encoding.SelectedIndex==1?"windows-1256":"utf-8";try{source=await Task.Run(()=>CatalogTransfer.Read(file,string.IsNullOrWhiteSpace(selectedSheet)?null:selectedSheet,sep,enc,hasHeader));batch=null;map();message.Text=source.Rows.Count+" ردیف خوانده شد؛ تطبیق ستون‌ها را بررسی کنید.";}catch(Exception ex){source=null;batch=null;raw.ItemsSource=null;mapping.Children.Clear();maps.Clear();message.Text=ex.Message;}finally{reading=false;root.IsEnabled=true;}};
            open.Click+=async(s,e)=>{var dialog=new OpenFileDialog {Filter="جدول داده|*.xlsx;*.csv;*.html;*.htm"};if(dialog.ShowDialog(this)!=true)return;invalidate();source=null;batch=null;raw.ItemsSource=null;mapping.Children.Clear();maps.Clear();file=dialog.FileName;try{if(Path.GetExtension(file).Equals(".xlsx",StringComparison.OrdinalIgnoreCase)){reading=true;sheet.ItemsSource=CatalogTransfer.Worksheets(file);sheet.SelectedIndex=0;sheet.Visibility=Visibility.Visible;reading=false;}else{sheet.Visibility=Visibility.Collapsed;sheet.ItemsSource=null;}await read();}catch(Exception ex){reading=false;message.Text=ex.Message;}};
            delimiter.SelectionChanged+=async(s,e)=>await read();encoding.SelectionChanged+=async(s,e)=>await read();header.Checked+=async(s,e)=>await read();header.Unchecked+=async(s,e)=>await read();
            sheet.SelectionChanged+=async(s,e)=>{if(!reading)await read();};group.SelectionChanged+=(s,e)=>{batch=null;map();};policy.SelectionChanged+=(s,e)=>invalidate();
            run.Click+=async(s,e)=>{root.IsEnabled=false;run.IsEnabled=false;apply.IsEnabled=false;try{if(batch==null){if(source==null)throw new InvalidOperationException("ابتدا فایل را بخوانید.");var request=new ImportRequest {Entity=((CatalogSchema)group.SelectedItem).Key,Data=source,Policy=mode()};foreach(var m in maps)if(m.Value.SelectedItem is CatalogField field && field.Key.Length>0)request.Mapping[m.Key]=field.Key;plan=await Task.Run(()=>CatalogTransfer.Prepare(new[]{request}));}else{foreach(var b in batch)b.Policy=mode();plan=await Task.Run(()=>CatalogTransfer.Prepare(batch));}result.ItemsSource=plan.Preview.DefaultView;message.Text=Summary(plan);apply.IsEnabled=!plan.HasErrors && plan.Changes.Count>0;}catch(Exception ex){message.Text=ex.Message;}finally{run.IsEnabled=true;root.IsEnabled=true;}};
            apply.Click+=async(s,e)=>{if(plan==null)return;var snapshot=plan;root.IsEnabled=false;apply.IsEnabled=false;run.IsEnabled=false;try{string backup=await Task.Run(()=>CatalogTransfer.Commit(snapshot));message.Text="ورود گروهی کامل شد. پشتیبان پیش از ورود: "+backup;invalidate();LoadCustomers();ReloadCatalog();}catch(Exception ex){message.Text=ex.Message;}finally{run.IsEnabled=true;root.IsEnabled=true;}};
            package.Click+=async(s,e)=>{var dialog=new OpenFileDialog {Filter="بسته اطلاعات پایه|*.xlsx"};if(dialog.ShowDialog(this)!=true)return;invalidate();batch=null;file=null;source=null;mapping.Children.Clear();maps.Clear();raw.ItemsSource=null;root.IsEnabled=false;try{string selected=dialog.FileName,selectedPolicy=mode();batch=await Task.Run(()=>CatalogTransfer.ReadPackage(selected,selectedPolicy));message.Text=string.Join(" | ",batch.Select(b=>CatalogTransfer.Schema(b.Entity).Title+": "+b.Data.Rows.Count+" ردیف"))+"؛ پیش‌نمایش را بسازید.";}catch(Exception ex){message.Text=ex.Message;}finally{root.IsEnabled=true;}};
            template.Click+=(s,e)=>{var dialog=new SaveFileDialog {Filter="قالب Excel|*.xlsx",FileName="Mazan-Import-Template.xlsx"};if(dialog.ShowDialog(this)!=true)return;try{CatalogTransfer.ExportTemplate(dialog.FileName);message.Text="قالب خالی شش‌گروهی و راهنمای فارسی ذخیره شد؛ پس از تکمیل از ورود یکجا استفاده کنید.";}catch(Exception ex){message.Text=ex.Message;}};
            export.Click+=(s,e)=>{var dialog=new SaveFileDialog {Filter="Excel|*.xlsx|CSV UTF-8|*.csv|HTML|*.html",FileName=((CatalogSchema)group.SelectedItem).Key};if(dialog.ShowDialog(this)!=true)return;try{CatalogTransfer.Export(dialog.FileName,((CatalogSchema)group.SelectedItem).Key);message.Text="خروجی ذخیره شد: "+dialog.FileName;}catch(Exception ex){message.Text=ex.Message;}};
            all.Click+=(s,e)=>{var dialog=new SaveFileDialog {Filter="Excel|*.xlsx",FileName="Mazan-Catalogs.xlsx"};if(dialog.ShowDialog(this)!=true)return;try{CatalogTransfer.Export(dialog.FileName);message.Text="بسته همه اطلاعات پایه ذخیره شد.";}catch(Exception ex){message.Text=ex.Message;}};
            root.Children.Add(Label("خروجی و بازیابی کامل فاکتورها، تنظیمات و اطلاعات پایه از سربرگ «سربرگ، چاپ و پشتیبان» انجام می‌شود. بسته Excel بالا برای ادغام اطلاعات پایه است و جای نسخه پشتیبان کامل را نمی‌گیرد."));return root;
        }
        private void About_Click(object sender,RoutedEventArgs e)
        {
            var p=new StackPanel {Margin=new Thickness(28),MaxWidth=900};p.Children.Add(new TextBlock {Text="مازندشت | میز کار حرفه‌ای صورتحساب",FontSize=30,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap});
            p.Children.Add(Label("ثبت دقیق، حساب روشن، گزارش قابل اتکا"));
            p.Children.Add(Label("مازندشت برای پیوند دادن ثبت بار، محاسبه وزن، صدور صورتحساب و گزارش‌گیری طراحی شده است؛ میزی یکپارچه برای کار روزانه که اطلاعات پایه، سیاست‌های مالی و اسناد را در یک مسیر روشن کنار هم قرار می‌دهد."));
            p.Children.Add(Label("از خرید و فروش نقدی تا فروش امانی، این نرم‌افزار به اپراتور امکان می‌دهد روش محاسبه را آگاهانه انتخاب کند، اثر تخفیف و مالیات و هزینه‌ها را ببیند و اطلاعات هر سند را با شناسه پایدار نگه دارد. ورود گروهی، پیش‌نمایش ادغام، پشتیبان و خروجی‌های ساختاریافته، مسیر انتقال و بازبینی اطلاعات را منظم می‌کنند."));
            p.Children.Add(Label("هویت این محصول بر خوانایی، شفافیت حساب و کنترل کاربر بنا شده است. گزارش‌گیری و چاپ، ادامه همان داده ثبت‌شده‌اند؛ تنظیمات عمومی و استثناهای هر فاکتور نیز به‌صورت جدا نگهداری می‌شوند تا تصمیم‌های امروز، سابقه دیروز را تغییر ندهند."));
            p.Children.Add(Label("در نسخه ۱٫۰، فاکتور تازه به‌صورت پیش‌فرض خرید است؛ فاکتور فروش نیز با سربرگ و تنظیمات چاپ جداگانه در دسترس می‌ماند. نوار آیکونی ثابت است و سطح انیمیشن رابط از تنظیمات انتخاب می‌شود."));
            p.Children.Add(new TextBlock {Text="طراح و توسعه‌دهنده: مجید عیسی پور",FontSize=22,FontWeight=FontWeights.Bold,Margin=new Thickness(4,24,4,12)});
            p.Children.Add(Label("تماس و شبکه‌های اجتماعی"));
            p.Children.Add(new TextBlock {Text="09112265584   |   @majideisapour",FlowDirection=FlowDirection.LeftToRight,HorizontalAlignment=HorizontalAlignment.Right,FontSize=16,Margin=new Thickness(4,6,4,6)});
            p.Children.Add(Label("نسخه ۱٫۰٫۰ — مازندشت"));
            var copy=new Button {Content="کپی اطلاعات تماس",HorizontalAlignment=HorizontalAlignment.Right};copy.Click+=(s,a)=>Clipboard.SetText("مجید عیسی پور\n09112265584\n@majideisapour");p.Children.Add(copy);ShowInline(p,"درباره نرم‌افزار و توسعه‌دهنده");
        }
    }
}

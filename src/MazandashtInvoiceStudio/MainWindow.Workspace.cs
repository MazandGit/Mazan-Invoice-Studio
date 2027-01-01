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
using System.Windows.Threading;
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
        private void FullScreen_Click(object sender,RoutedEventArgs e)
        {
            WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.NoResize;
            WindowState=WindowState.Maximized;
        }
        private void InvoiceWorkspace_Click(object sender,RoutedEventArgs e)=>ShowDashboard();
        private static TabItem Tab(string title,object content)=>Tab(title,content,TabIdentity(title));
        private static TabItem Tab(string title,object content,string identity)=>new TabItem {Header=title,Content=content,Tag=identity,Padding=new Thickness(12,9,12,9)};
        private static string TabIdentity(string title)
        {
            string value=title??"";
            if(TabTitleContains(value,"باسکول"))return "weighbridge";
            if(TabTitleContains(value,"راهنما","معرفی","تبلیغات","نرم‌افزار","طراح"))return "help";
            if(TabTitleContains(value,"تحلیل","گزارش","روند","ماهانه"))return "reports";
            if(TabTitleContains(value,"واردسازی","وارد","ورود","نگاشت","پیش‌نمایش","فایل","گروهی"))return "imports";
            if(TabTitleContains(value,"بانک","مالی","پرداخت","روزنامه","مانده"))return "finance";
            if(TabTitleContains(value,"گردش سبد","خرید"))return "purchase";
            if(TabTitleContains(value,"فروش","فاکتور"))return "sales";
            if(TabTitleContains(value,"کارکن","کاربر","تماس","اشخاص"))return "people";
            if(TabTitleContains(value,"تنظیم","اطلاعات پایه","محصول","سبد","نوع بار","سربرگ","چاپ","ظاهر","محاسبات","ارتباط","شرکت","کاتالوگ","داده"))return "settings";
            return "operations";
        }
        private static bool TabTitleContains(string title,params string[] terms)=>terms.Any(term=>title.IndexOf(term,StringComparison.Ordinal)>=0);
        private void ShowSettingsHub(int selected=0,int catalog=0)
        {
            var tabs=new TabControl();var definitions=new TabControl();foreach(var schema in CatalogTransfer.Schemas)definitions.Items.Add(Tab(schema.Title,schema.Key=="Accounts" ? AccountEditor() : DefinitionEditor(schema)));definitions.SelectedIndex=catalog;
            definitions.SelectionChanged+=(sender,args)=>
            {
                if(args.Source==definitions && definitions.SelectedItem is TabItem selectedTab && selectedTab.Content is FrameworkElement editor && editor.Tag is Action reload)reload();
            };
            tabs.Items.Add(Tab("اطلاعات پایه، محصولات و زیرمجموعه‌ها",definitions));tabs.Items.Add(Tab("الگوی ثابت محاسبات",FinanceEditor(true)));var company=new SettingsWindow();company.Closed+=(s,e)=>InlineClose_Click(s,new RoutedEventArgs());tabs.Items.Add(Tab("سربرگ، چاپ و پشتیبان",company));tabs.Items.Add(Tab("ظاهر و نمایش",AppearanceEditor()));tabs.Items.Add(Tab("ورود و خروج گروهی",TransferEditor()));tabs.Items.Add(Tab("ارتباطات و ارسال",CommunicationSettingsPanel()));tabs.Items.Add(Tab("دفترچه تماس",new ContactBookView()));if(UserSecurityService.HasPermission(AppPermission.ManageUsers))tabs.Items.Add(Tab("کاربران و مجوزها",new MazandashtInvoiceStudio.Views.UserManagementWindow()));tabs.SelectedIndex=selected>=0 && selected<tabs.Items.Count?selected:0;ShowInline(tabs,"دفتر تنظیمات · محصولات، داده‌های پایه و امنیت");
        }
        private FrameworkElement AccountEditor()
        {
            var editor=new CustomerManagerWindow();editor.Closed+=(s,e)=>InlineClose_Click(s,new RoutedEventArgs());return editor;
        }
        private FrameworkElement DefinitionEditor(CatalogSchema schema)
        {
            var panel = new DockPanel { Margin = new Thickness(8) };
            var top = new StackPanel();
            string guidance=schema.Key=="CargoBaskets"
                ? "تعریف کامل محصول از ترکیب نوع بار و سبد ساخته می‌شود. وزن خالی و رنگ از برگهٔ «سبدها»، افت و فی پیش‌فرض از برگهٔ «انواع مرکبات / نوع بار» و نام نمایشی از همین برگه تنظیم می‌شود؛ همهٔ این موارد در بخش تعریف اطلاعات پایه قابل مدیریت‌اند. ردیف تازه همیشه در ابتدای جدول قرار می‌گیرد."
                : "ردیف تازه در ابتدای جدول قرار می‌گیرد. برای هر تعریف، «افزودن ردیف» را بزنید؛ پس از تکمیل چند ردیف، «بررسی و پیش‌نمایش» و سپس «ثبت اطلاعات» را انتخاب کنید. ثبت نهایی با نسخه پشتیبان و در یک تراکنش انجام می‌شود.";
            top.Children.Add(Label(guidance));
            var bar = new WrapPanel();
            var add = new Button { Name = "AddDefinitionRowButton", Content = "＋ افزودن ردیف", ToolTip = "ردیف تازه را در ابتدای جدول قرار می‌دهد", MinWidth = 118, Margin = new Thickness(3), Padding = new Thickness(12, 7, 12, 7) };
            var preview = new Button { Content = "بررسی و پیش‌نمایش", MinWidth = 132, Margin = new Thickness(3), Padding = new Thickness(12, 7, 12, 7) };
            var commit = new Button { Name = "DefinitionCommitButton", Content = "ثبت اطلاعات", MinWidth = 112, Margin = new Thickness(3), Padding = new Thickness(12, 7, 12, 7), IsEnabled = false };
            var refresh = new Button { Content = "بارگذاری مجدد", MinWidth = 112, Margin = new Thickness(3), Padding = new Thickness(12, 7, 12, 7) };
            bar.Children.Add(add); bar.Children.Add(preview); bar.Children.Add(commit); bar.Children.Add(refresh);
            top.Children.Add(bar);
            var message = Label("پس از ثبت، اطلاعات در فاکتورهای جدید قابل انتخاب هستند. حذف ردیف از این جدول، رکورد قبلی را از دیتابیس پاک نمی‌کند؛ برای توقف انتخاب‌های جدید، وضعیت را غیرفعال کنید.");
            top.Children.Add(message);
            TextBox productSampleBasketsBox = null;
            TextBox productSampleGrossBox = null;
            TextBlock productAnalysisText = null;
            if (schema.Key == "CargoBaskets")
            {
                var analysis = new Border { Background = new SolidColorBrush(Color.FromRgb(239, 247, 243)), BorderBrush = new SolidColorBrush(Color.FromRgb(193, 216, 203)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(10), Margin = new Thickness(2, 4, 2, 7) };
                var analysisPanel = new StackPanel();
                analysisPanel.Children.Add(new TextBlock { Text = "تحلیل مشخصات محصول منتخب", FontWeight = FontWeights.Bold, FontSize = 14, Foreground = new SolidColorBrush(Color.FromRgb(23, 75, 61)), Margin = new Thickness(2, 0, 2, 4) });
                var sampleInputs = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                productSampleBasketsBox = new TextBox { Name = "ProductAnalysisBasketCountBox", Text = "1", Width = 72, FlowDirection = FlowDirection.LeftToRight, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(3), ToolTip = "تعداد سبد در نمونهٔ محاسبه" };
                NumericSpinner.Configure(productSampleBasketsBox, 1m, 0m);
                productSampleGrossBox = new TextBox { Name = "ProductAnalysisGrossBox", Text = "100", Width = 92, FlowDirection = FlowDirection.LeftToRight, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(3), ToolTip = "وزن باسکول نمونه به کیلوگرم" };
                NumericSpinner.Configure(productSampleGrossBox, 0.1m, 0m);
                sampleInputs.Children.Add(new TextBlock { Text = "نمونهٔ تحلیل · تعداد سبد:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3) });
                sampleInputs.Children.Add(productSampleBasketsBox);
                sampleInputs.Children.Add(new TextBlock { Text = "وزن باسکول (کیلوگرم):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 3, 3, 3) });
                sampleInputs.Children.Add(productSampleGrossBox);
                analysisPanel.Children.Add(sampleInputs);
                productAnalysisText = new TextBlock { Name = "ProductAnalysisText", Text = "یک محصول را از جدول انتخاب کنید؛ وزن خالی، درصد افت و افت وزنی نمونه در اینجا محاسبه می‌شود.", TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(47, 81, 65)), Margin = new Thickness(4, 5, 4, 1) };
                analysisPanel.Children.Add(productAnalysisText);
                analysis.Child = analysisPanel;
                top.Children.Add(analysis);
            }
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

            if (schema.Key == "CargoBaskets")
            {
                Action updateProductAnalysis = () =>
                {
                    DataRowView selected = grid.SelectedItem as DataRowView;
                    if (selected == null || selected.Row.RowState == DataRowState.Deleted)
                    {
                        productAnalysisText.Text = "یک محصول را از جدول انتخاب کنید؛ وزن خالی، درصد افت و افت وزنی نمونه در اینجا محاسبه می‌شود.";
                        return;
                    }
                    if (!LocalizedNumberParser.TryParseDecimal(productSampleBasketsBox.Text, out decimal basketCountValue) || basketCountValue < 0m ||
                        basketCountValue != decimal.Truncate(basketCountValue) || basketCountValue > int.MaxValue ||
                        !LocalizedNumberParser.TryParseDecimal(productSampleGrossBox.Text, out decimal grossWeight) || grossWeight < 0m)
                    {
                        productAnalysisText.Text = "تعداد سبد باید عدد صحیح نامنفی و وزن باسکول باید عدد نامنفی باشد.";
                        return;
                    }
                    string cargoName = Convert.ToString(selected["CargoName"], CultureInfo.InvariantCulture);
                    string basketName = Convert.ToString(selected["BasketName"], CultureInfo.InvariantCulture);
                    string productName = Convert.ToString(selected["ProductName"], CultureInfo.InvariantCulture);
                    if (!decimal.TryParse(Convert.ToString(selected["TareExact"], CultureInfo.InvariantCulture), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal tare)) tare = 0m;
                    var cargo = Catalog.LoadsForManagement().FirstOrDefault(item => item.Name == cargoName);
                    if (cargo == null)
                    {
                        productAnalysisText.Text = "نوع بار محصول پیدا نشد؛ ابتدا تعریف بار را بررسی کنید.";
                        return;
                    }
                    decimal tareTotal = checked((int)basketCountValue * tare);
                    decimal beforeLoss = Math.Max(0m, grossWeight - tareTotal);
                    decimal lossWeight = beforeLoss * cargo.LossPercent / 100m;
                    decimal afterLoss = beforeLoss - lossWeight;
                    Func<decimal, string> show = value => PersianText.Digits(value.ToString("#,0.############################", CultureInfo.InvariantCulture).Replace('.', '٫'));
                    productAnalysisText.Text = "محصول: " + productName + " · بار: " + cargoName + " · سبد: " + basketName +
                        " · وزن خالی هر سبد: " + show(tare) + " کیلوگرم · وزن خالی کل: " + show(tareTotal) + " کیلوگرم" +
                        " · افت: " + show(cargo.LossPercent) + "٪ · وزن قبل از افت: " + show(beforeLoss) + " کیلوگرم" +
                        " · افت وزنی نمونه: " + show(lossWeight) + " کیلوگرم · خالص پس از افت: " + show(afterLoss) + " کیلوگرم" +
                        " · فی پیش‌فرض هر کیلو: " + show(cargo.Price);
                };
                grid.SelectionChanged += (sender, args) => updateProductAnalysis();
                productSampleBasketsBox.TextChanged += (sender, args) => updateProductAnalysis();
                productSampleGrossBox.TextChanged += (sender, args) => updateProductAnalysis();
            }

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
                table.DefaultView.Sort = string.Empty;
                table.Rows.InsertAt(row, 0);
                var view = table.DefaultView[0];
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

        private static string Summary(ImportPlan p)
        {
            string summary="جدید: "+p.Added+" | ادغام: "+p.Updated+" | بدون تغییر: "+p.Unchanged+
                (p.HasErrors?" — خطا در "+PersianText.Digits(p.ErrorRows.ToString(CultureInfo.InvariantCulture))+" ردیف؛ پیش از ثبت فایل را اصلاح کنید.":" — آماده ثبت با نسخه پشتیبان.");
            if(p.ErrorExamples.Count>0)
                summary+=" نمونه خطاها: "+string.Join(" | ",p.ErrorExamples);
            if(p.ErrorExamplesBeyondPreview.Count>0)
            {
                string[] additionalExamples=p.ErrorExamplesBeyondPreview.Except(p.ErrorExamples,StringComparer.Ordinal).ToArray();
                summary+=" | خطا پس از محدودهٔ پیش‌نمایش نیز وجود دارد"+
                    (additionalExamples.Length>0?": "+string.Join(" | ",additionalExamples):".");
            }
            if(p.ErrorRows>p.ErrorExamples.Count)
                summary+=" | برای مشاهدهٔ خطاهای بیشتر، فایل مبدأ را اصلاح و دوباره پیش‌نمایش کنید.";
            return summary;
        }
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
            destination.Name="LedgerImportDestinationChoice";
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
            var open=new Button {Name="OpenBankLedgerImportButton",Content="۱ · انتخاب فایل گردش بانکی",MinWidth=210,Margin=new Thickness(3),ToolTip="فایل Excel، CSV یا HTML را انتخاب کنید؛ در پنل بعد شیت‌های لازم را به یک صف واردسازی می‌افزایید."};
            var message=Label("فایل انتخاب نشده است.");
            message.TextWrapping=TextWrapping.Wrap;
            root.Children.Add(open);
            root.Children.Add(message);
            open.Click+=(sender,args)=>
            {
                var dialog=new OpenFileDialog {Title="انتخاب فایل صورت‌حساب بانکی",Filter="فایل‌های Excel، CSV و HTML|*.xlsx;*.csv;*.html;*.htm|Excel Workbook (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv|HTML table (*.html;*.htm)|*.html;*.htm",CheckFileExists=true,Multiselect=false};
                if(dialog.ShowDialog(this)!=true)return;
                try
                {
                    var importWindow=new BankTransactionImportWindow(dialog.FileName);
                    importWindow.ImportCompleted+=result=>
                    {
                        message.Text="گزارش دفتر بانکی: "+PersianText.Digits(result.InsertedRows.ToString(CultureInfo.InvariantCulture))+" ردیف جدید؛ "+
                            PersianText.Digits(result.IncompleteRows.ToString(CultureInfo.InvariantCulture))+" ناقص؛ "+
                            PersianText.Digits(result.AlreadyImportedRows.ToString(CultureInfo.InvariantCulture))+" تکراری؛ "+
                            PersianText.Digits(result.ConflictingRows.ToString(CultureInfo.InvariantCulture))+" تعارض. منابع: "+result.SourceSummary+
                            " پشتیبان: "+(string.IsNullOrWhiteSpace(result.BackupPath)?"لازم نبود":Path.GetFileName(result.BackupPath));
                    };
                    FrameworkElement importContent=importWindow.Content as FrameworkElement;importWindow.Content=null;
                    if(!ShowInlineSubpage(importContent,importWindow.Caption))importWindow.Content=importContent;
                }
                catch(Exception ex){message.Text="واردسازی انجام نشد: "+ex.Message;}
            };
            return root;
        }
        private FrameworkElement WeighbridgeTemplateEditor(string selectedRecordId = null)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ViewWeighbridgeLedger))
            {
                var denied = new StackPanel { Margin = new Thickness(18) };
                denied.Children.Add(Label("این حساب اجازهٔ مشاهدهٔ دفتر باسکول را ندارد."));
                return denied;
            }
            bool canEdit = UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger);
            var tabs=new TabControl();
            tabs.Items.Add(Tab("قالب و ستونها",WeighbridgeContractEditor(),"weighbridge"));
            FrameworkElement ledger=WeighbridgeLedgerEditor(selectedRecordId, canEdit);
            tabs.Items.Add(Tab("دفتر عملیاتی",ledger,"weighbridge"));
            tabs.SelectionChanged+=(sender,args)=>
            {
                if(args.Source==tabs&&tabs.SelectedIndex==1&&ledger.Tag is Action reload)reload();
            };
            tabs.SelectedIndex=1;
            return tabs;
        }
        private FrameworkElement WeighbridgeLedgerEditor(string selectedRecordId, bool canEdit)
        {
            WeighbridgeColumnCatalog.SetConfiguredOperationTypes(OperationalRegisterOperationSettings.Load(OperationalRegisterOperationSettings.WeighbridgeRegister));
            var root=new DockPanel {Margin=new Thickness(8),LastChildFill=true};
            Popup costPopup=null;
            NameScope.SetNameScope(root,new NameScope());
            var toolbar=new StackPanel();
            toolbar.Children.Add(Label("دفتر باسکول منبع مستقل داده است؛ ردیف روزنامه و فاکتور فقط به رکورد همین دفتر پیوند می‌خورند. در ردیف خرید، سبدِ کنار میوه فقط وسیلهٔ حمل است: نوع سبد/تاره برای کسر وزن به کار می‌رود و هیچ محصول یا تراکنش دفتر سبد نمی‌سازد. تاریخ و ساعت مبدأ حفظ می‌شوند؛ مبلغ فقط برای درآمد و انعام مجاز است."));
            var actions=new WrapPanel {Margin=new Thickness(0,3,0,4)};
            var add=new Button {Content="＋ افزودن ردیف",MinWidth=130,Margin=new Thickness(3),Padding=new Thickness(10,6,10,6),ToolTip="یک ردیف آمادهٔ ورود در بالای دفتر اضافه میکند.",Visibility=canEdit?Visibility.Visible:Visibility.Collapsed};
            var transport=new Button {Content="هزینهٔ حمل…",MinWidth=120,Margin=new Thickness(3),Padding=new Thickness(10,6,10,6),ToolTip="هزینهٔ حمل ردیف انتخاب‌شده را در پنجرهٔ جداگانه وارد کنید.",Visibility=canEdit?Visibility.Visible:Visibility.Collapsed};
            var refresh=new Button {Content="بارگذاری مجدد",MinWidth=112,Margin=new Thickness(3)};
            actions.Children.Add(add);actions.Children.Add(transport);actions.Children.Add(refresh);toolbar.Children.Add(actions);
            var message=Label(canEdit?"برای ثبت، ردیف را کامل و تیک سبز را بزنید. پلاک در چهار بخش گرافیکی پلاک سواری ایران وارد و اعتبارسنجی می‌شود؛ ردیف مستقل ابتدا بدون پیوند فاکتور در وضعیت اولیه می‌ماند.":"این حساب دفتر باسکول را فقط برای مشاهده باز کرده است؛ امکان ثبت یا تغییر داده وجود ندارد.");
            toolbar.Children.Add(message);
            DockPanel.SetDock(toolbar,Dock.Top);root.Children.Add(toolbar);

            var ledgerRows=new ObservableCollection<WeighbridgeLedgerUiRow>();
            var basketChoices=new ObservableCollection<string>();
            var grid=new DataGrid
            {
                AutoGenerateColumns=false,IsReadOnly=!canEdit,CanUserAddRows=false,CanUserDeleteRows=false,
                CanUserSortColumns=false,CanUserReorderColumns=false,SelectionUnit=DataGridSelectionUnit.FullRow,
                HeadersVisibility=DataGridHeadersVisibility.Column,RowHeight=38,ColumnHeaderHeight=42,MinHeight=300,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                FlowDirection=FlowDirection.RightToLeft,ItemsSource=ledgerRows
            };
            var pillCellStyle = new Style(typeof(DataGridCell));
            pillCellStyle.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(2, 2, 2, 2)));
            pillCellStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 3, 6, 3)));
            pillCellStyle.Setters.Add(new Setter(Control.BorderBrushProperty, new SolidColorBrush(Color.FromRgb(218, 231, 222))));
            pillCellStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            var pillCellTemplate = new ControlTemplate(typeof(DataGridCell));
            var pillBorder = new FrameworkElementFactory(typeof(Border));
            pillBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            pillBorder.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            pillBorder.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            pillBorder.SetBinding(Border.BorderThicknessProperty, new Binding("BorderThickness") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            var pillContent = new FrameworkElementFactory(typeof(ContentPresenter));
            pillContent.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            pillContent.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            pillContent.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            pillBorder.AppendChild(pillContent);
            pillCellTemplate.VisualTree = pillBorder;
            pillCellStyle.Setters.Add(new Setter(Control.TemplateProperty, pillCellTemplate));
            grid.CellStyle = pillCellStyle;

            var quickAddContext=new WeighbridgeQuickAddContext {Status=message};
            grid.Columns.Add(LedgerTextColumn("تاریخ","EventDateFA",112));
            grid.Columns.Add(LedgerTextColumn("ساعت","EventTime",82));
            var operationColumn=new DataGridComboBoxColumn
            {
                Header="نوع عملیات",ItemsSource=OperationalRegisterOperationSettings.Load(OperationalRegisterOperationSettings.WeighbridgeRegister),SelectedItemBinding=new Binding("OperationDisplay"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},MinWidth=100
            };
            grid.Columns.Add(operationColumn);
            var accountColumn=new DataGridComboBoxColumn
            {
                Header="طرف حساب",DisplayMemberPath="Name",SelectedValuePath="Code",SelectedValueBinding=new Binding("AccountCode"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},MinWidth=145
            };
            quickAddContext.AccountColumn=accountColumn;
            accountColumn.EditingElementStyle=QuickAddWeighbridgeStyle(quickAddContext,WeighbridgeAccountQuickAdd_SelectionChanged);
            grid.Columns.Add(accountColumn);
            var basketCountColumn=LedgerTextColumn("تعداد سبد","BasketCount",86);
            grid.Columns.Add(basketCountColumn);
            var grossWeightColumn=LedgerTextColumn("وزن باسکول (kg)","GrossWeight",120);
            grid.Columns.Add(grossWeightColumn);
            var amountColumn=LedgerTextColumn("مبلغ (ریال)","Amount",128);
            var amountCellStyle=new Style(typeof(DataGridCell),pillCellStyle);
            amountCellStyle.Setters.Add(new Setter(Control.ToolTipProperty,"مبلغ فقط برای عملیات «درآمد» و «انعام» قابل ثبت است."));
            var amountDisabled=new DataTrigger {Binding=new Binding(nameof(WeighbridgeLedgerUiRow.CanEnterAmount)),Value=false};
            amountDisabled.Setters.Add(new Setter(Control.BackgroundProperty,new SolidColorBrush(Color.FromRgb(242,245,243))));
            amountDisabled.Setters.Add(new Setter(UIElement.OpacityProperty,0.62));
            amountCellStyle.Triggers.Add(amountDisabled);
            amountColumn.CellStyle=amountCellStyle;
            grid.Columns.Add(amountColumn);
            var groupColumn=new DataGridComboBoxColumn
            {
                Header="گروه",SelectedItemBinding=new Binding("ProductGroupDisplay"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},MinWidth=110
            };
            quickAddContext.GroupColumn=groupColumn;
            groupColumn.EditingElementStyle=QuickAddWeighbridgeStyle(quickAddContext,WeighbridgeGroupQuickAdd_SelectionChanged);
            grid.Columns.Add(groupColumn);
            var subgroupColumn=LedgerTextColumn("زیرگروه","ProductSubgroupDisplay",108,false);
            grid.Columns.Add(subgroupColumn);
            var productColumn=new DataGridComboBoxColumn
            {
                Header="محصول",DisplayMemberPath="Name",SelectedValuePath="Name",SelectedValueBinding=new Binding("ProductDisplay"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},MinWidth=125
            };
            quickAddContext.ProductColumn=productColumn;
            productColumn.EditingElementStyle=QuickAddWeighbridgeStyle(quickAddContext,WeighbridgeProductQuickAdd_SelectionChanged);
            grid.Columns.Add(productColumn);
            var basketTypeColumn=new DataGridComboBoxColumn
            {
                Header="نوع سبد حمل",ItemsSource=basketChoices,SelectedItemBinding=new Binding("BasketTypeDisplay"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},MinWidth=130
            };
            grid.Columns.Add(basketTypeColumn);
            var manualTareColumn=LedgerTextColumn("تارهٔ دستی هر سبد (kg)","ManualTareKg",135);
            grid.Columns.Add(manualTareColumn);
            DataTemplate plateDisplayTemplate=new DataTemplate();
            var plateDisplayFactory=new FrameworkElementFactory(typeof(IranianPlateControl));
            plateDisplayFactory.SetValue(IranianPlateControl.IsReadOnlyProperty,true);
            plateDisplayFactory.SetBinding(IranianPlateControl.PlateProperty,new Binding("VehiclePlate"){Mode=BindingMode.OneWay});
            plateDisplayTemplate.VisualTree=plateDisplayFactory;
            DataTemplate plateEditTemplate=new DataTemplate();
            var plateEditFactory=new FrameworkElementFactory(typeof(IranianPlateControl));
            plateEditFactory.SetBinding(IranianPlateControl.PlateProperty,new Binding("VehiclePlate"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
            plateEditTemplate.VisualTree=plateEditFactory;
            var vehiclePlateColumn=new DataGridTemplateColumn
            {
                Header="پلاک ایرانی",CellTemplate=plateDisplayTemplate,CellEditingTemplate=plateEditTemplate,
                Width=new DataGridLength(192),MinWidth=186
            };
            grid.Columns.Add(vehiclePlateColumn);
            var driverNameColumn=LedgerTextColumn("نام راننده","DriverName",145);
            grid.Columns.Add(driverNameColumn);
            var driverPhoneColumn=LedgerTextColumn("موبایل راننده","DriverPhone",130);
            grid.Columns.Add(driverPhoneColumn);
            var destinationCityColumn=LedgerTextColumn("شهر مقصد","DestinationCity",118);
            grid.Columns.Add(destinationCityColumn);
            var invoiceDisplayColumn=LedgerTextColumn("شماره فاکتور","InvoiceDisplay",120,false,BindingMode.OneWay);
            invoiceDisplayColumn.IsReadOnly=true;grid.Columns.Add(invoiceDisplayColumn);
            var transportColumn=LedgerTextColumn("هزینهٔ حمل","TransportCost",112,true,BindingMode.OneWay);transportColumn.IsReadOnly=true;grid.Columns.Add(transportColumn);
            var cumulativeColumn=LedgerTextColumn("وزن تجمعی خروجی","CumulativeOutboundWeight",135,true,BindingMode.OneWay);cumulativeColumn.IsReadOnly=true;grid.Columns.Add(cumulativeColumn);
            var descriptionColumn=LedgerTextColumn("توضیحات","Description",150,false);
            grid.Columns.Add(descriptionColumn);
            var statusColumn=LedgerTextColumn("وضعیت","StatusDisplay",112,false,BindingMode.OneWay);statusColumn.IsReadOnly=true;grid.Columns.Add(statusColumn);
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

            DataGridTemplateColumn extraFieldActionColumn=null;
            var extraFieldIdsByTitle=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            var extraFieldTitlesById=new Dictionary<string,string>(StringComparer.Ordinal);
            var extraFieldActionTemplate=new DataTemplate();
            var extraFieldButton=new FrameworkElementFactory(typeof(Button));
            extraFieldButton.SetValue(Button.ContentProperty,"+");
            extraFieldButton.SetValue(Button.ToolTipProperty,"افزودن یا تعریف ستون اختصاصی همین ردیف");
            extraFieldButton.SetValue(Button.WidthProperty,27d);extraFieldButton.SetValue(Button.HeightProperty,25d);
            extraFieldButton.SetValue(Button.MinWidthProperty,27d);extraFieldButton.SetValue(Button.PaddingProperty,new Thickness(1));
            extraFieldButton.SetValue(Button.MarginProperty,new Thickness(3,1,8,1));
            extraFieldButton.SetValue(Control.ForegroundProperty,BookBrush("#176B5B"));
            extraFieldButton.SetValue(Control.FontWeightProperty,FontWeights.Bold);
            extraFieldButton.SetBinding(FrameworkElement.TagProperty,new Binding());
            extraFieldButton.SetBinding(UIElement.IsEnabledProperty,new Binding("CanAddCustomFields"));
            extraFieldButton.AddHandler(Button.ClickEvent,new RoutedEventHandler((sender,args)=>
            {
                var row=(sender as Button)?.Tag as WeighbridgeLedgerUiRow;
                if(row==null||!row.IsDraft||!canEdit)return;
                if(string.IsNullOrWhiteSpace(row.OperationDisplay)){message.Text="ابتدا نوع عملیات را انتخاب کنید؛ سپس ستون اختصاصی همان ردیف را تعریف کنید.";return;}
                if(!ShowWeighbridgeExtraFieldDialog(row,out string title,out string value))return;
                if(!extraFieldIdsByTitle.TryGetValue(title,out string fieldId))
                {
                    fieldId="CUSTOM_"+Guid.NewGuid().ToString("N");
                    extraFieldIdsByTitle[title]=fieldId;
                    extraFieldTitlesById[fieldId]=title;
                }
                row.SetExtraField(fieldId,title,value);
                EnsureWeighbridgeExtraFieldColumn(grid,extraFieldActionColumn,title,fieldId,pillCellStyle);
                grid.Items.Refresh();
                message.Text="ستون «"+title+"» به این ردیف افزوده شد؛ مقدار هنگام ثبت در payload همان رکورد ذخیره می‌شود.";
            }));
            extraFieldActionTemplate.VisualTree=extraFieldButton;
            extraFieldActionColumn=new DataGridTemplateColumn
            {
                Header="+ ستون",CellTemplate=extraFieldActionTemplate,Width=new DataGridLength(44),MinWidth=44,
                Visibility=canEdit?Visibility.Visible:Visibility.Collapsed
            };
            grid.Columns.Add(extraFieldActionColumn);

            var actionTemplate=new DataTemplate();
            var actionButton=new FrameworkElementFactory(typeof(Button));
            actionButton.SetValue(Button.ContentProperty,"✓");actionButton.SetValue(Button.ToolTipProperty,"بررسی و ثبت این ردیف");
            actionButton.SetValue(Button.MinWidthProperty,24d);actionButton.SetValue(Button.WidthProperty,26d);actionButton.SetValue(Button.HeightProperty,25d);
            actionButton.SetValue(Button.PaddingProperty,new Thickness(1));actionButton.SetValue(Button.MarginProperty,new Thickness(3,1,3,1));
            actionButton.SetValue(Button.ForegroundProperty,Brushes.ForestGreen);actionButton.SetValue(Button.FontWeightProperty,FontWeights.Bold);
            actionButton.SetBinding(FrameworkElement.TagProperty,new Binding());actionButton.SetBinding(UIElement.IsEnabledProperty,new Binding("IsDraft"));
            DataGridTemplateColumn confirmColumn=new DataGridTemplateColumn {Header="ثبت",CellTemplate=actionTemplate,Width=new DataGridLength(48),MinWidth=48,Visibility=canEdit?Visibility.Visible:Visibility.Collapsed};
            actionTemplate.VisualTree=actionButton;
            grid.Columns.Add(confirmColumn);
            Action updateOperationColumns=()=>
            {
                var selected=grid.SelectedItem as WeighbridgeLedgerUiRow;
                bool hasOperation=selected!=null&&!string.IsNullOrWhiteSpace(selected.OperationDisplay);
                bool cargo=selected!=null&&WeighbridgeColumnCatalog.IsCargoOperation(selected.OperationDisplay);
                bool financial=selected!=null&&WeighbridgeColumnCatalog.AllowsAmountForOperation(selected.OperationDisplay);
                Visibility cargoVisibility=cargo?Visibility.Visible:Visibility.Collapsed;
                productColumn.Visibility=cargoVisibility;groupColumn.Visibility=cargoVisibility;subgroupColumn.Visibility=cargoVisibility;
                basketCountColumn.Visibility=cargoVisibility;grossWeightColumn.Visibility=cargoVisibility;basketTypeColumn.Visibility=cargoVisibility;
                manualTareColumn.Visibility=cargoVisibility;vehiclePlateColumn.Visibility=cargoVisibility;
                driverNameColumn.Visibility=cargoVisibility;driverPhoneColumn.Visibility=cargoVisibility;
                destinationCityColumn.Visibility=cargoVisibility;transportColumn.Visibility=cargoVisibility;cumulativeColumn.Visibility=cargoVisibility;
                amountColumn.Visibility=financial?Visibility.Visible:Visibility.Collapsed;
                descriptionColumn.Visibility=hasOperation?Visibility.Visible:Visibility.Collapsed;
            };
            Action<WeighbridgeLedgerUiRow> watchOperation=row=>row.PropertyChanged+=(sender,args)=>
            {
                if(args.PropertyName==nameof(WeighbridgeLedgerUiRow.OperationDisplay))
                    Dispatcher.BeginInvoke(new Action(updateOperationColumns));
            };
            var driverAutoFill=new Dictionary<WeighbridgeLedgerUiRow,Tuple<string,string,string>>();
            var driverLookupWrites=new HashSet<WeighbridgeLedgerUiRow>();
            var manuallyEditedDriverRows=new HashSet<WeighbridgeLedgerUiRow>();
            Action<WeighbridgeLedgerUiRow> watchVehicleDriver=row=>row.PropertyChanged+=(sender,args)=>
            {
                if(args.PropertyName==nameof(WeighbridgeLedgerUiRow.DriverName)||args.PropertyName==nameof(WeighbridgeLedgerUiRow.DriverPhone))
                {
                    if(!driverLookupWrites.Contains(row))manuallyEditedDriverRows.Add(row);
                    return;
                }
                if(args.PropertyName!=nameof(WeighbridgeLedgerUiRow.VehiclePlate))return;
                string normalizedPlate;
                try{normalizedPlate=WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(row.VehiclePlate);}
                catch(FormatException){return;}
                if(driverAutoFill.TryGetValue(row,out Tuple<string,string,string> previous)&&
                    string.Equals(previous.Item1,normalizedPlate,StringComparison.Ordinal))return;
                if(previous!=null)
                {
                    if(!manuallyEditedDriverRows.Contains(row)&&
                        string.Equals(row.DriverName,previous.Item2,StringComparison.Ordinal)&&
                        string.Equals(row.DriverPhone,previous.Item3,StringComparison.Ordinal))
                    {
                        driverLookupWrites.Add(row);row.DriverName="";row.DriverPhone="";driverLookupWrites.Remove(row);
                    }
                    driverAutoFill.Remove(row);
                }
                if(normalizedPlate.Length==0)return;
                if(manuallyEditedDriverRows.Contains(row))
                {
                    if(!string.IsNullOrWhiteSpace(row.DriverName)||!string.IsNullOrWhiteSpace(row.DriverPhone))return;
                    manuallyEditedDriverRows.Remove(row);
                }
                if(!string.IsNullOrWhiteSpace(row.DriverName)||!string.IsNullOrWhiteSpace(row.DriverPhone))return;
                VehicleDriverRecord savedDriver;
                try{savedDriver=VehicleDriverService.Find(normalizedPlate);}
                catch(FormatException){return;}
                if(savedDriver==null)return;
                driverLookupWrites.Add(row);
                row.DriverName=savedDriver.DriverName??"";row.DriverPhone=savedDriver.DriverPhone??"";
                driverLookupWrites.Remove(row);
                driverAutoFill[row]=Tuple.Create(normalizedPlate,row.DriverName,row.DriverPhone);
            };
            grid.BeginningEdit+=(sender,args)=>
            {
                if(!canEdit){args.Cancel=true;return;}
                var row=args.Row.Item as WeighbridgeLedgerUiRow;
                if(row==null){args.Cancel=true;return;}
                if(row.IsDraft&&string.IsNullOrWhiteSpace(row.OperationDisplay))
                {
                    var textColumn=args.Column as DataGridTextColumn;
                    string path=(textColumn?.Binding as Binding)?.Path?.Path??"";
                    bool baseInput=args.Column==operationColumn||args.Column==accountColumn||path=="EventDateFA"||path=="EventTime";
                    if(!baseInput)
                    {
                        args.Cancel=true;
                        message.Text="ابتدا تاریخ، ساعت، نوع عملیات و طرف حساب را تکمیل کنید؛ ستون‌های متناسب پس از انتخاب عملیات فعال می‌شوند.";
                        return;
                    }
                }
                if(args.Column==amountColumn&&!WeighbridgeColumnCatalog.AllowsAmountForOperation(row.OperationDisplay))
                {
                    args.Cancel=true;
                    message.Text="ثبت مبلغ فقط برای عملیات «درآمد» و «انعام» مجاز است.";
                    return;
                }
                if(!row.IsDraft||args.Column==transportColumn||args.Column==cumulativeColumn||args.Column==statusColumn||args.Column==confirmColumn)
                    args.Cancel=true;
            };

            var costEditor=Edit("",36);costEditor.FlowDirection=FlowDirection.LeftToRight;costEditor.MinWidth=190;
            NumericSpinner.Configure(costEditor,1m,0m);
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
            DockPanel.SetDock(costPopup,Dock.Top);root.Children.Add(costPopup);root.Children.Add(grid);
            root.RegisterName("WeighbridgeLedgerGrid",grid);root.RegisterName("WeighbridgeLedgerAddButton",add);
            root.RegisterName("WeighbridgeLedgerTransportCostButton",transport);root.RegisterName("WeighbridgeLedgerRefreshButton",refresh);
            root.RegisterName("WeighbridgeLedgerMessage",message);root.RegisterName("WeighbridgeTransportCostPopup",costPopup);
            root.RegisterName("WeighbridgeTransportCostTextBox",costEditor);root.RegisterName("WeighbridgeTransportCostSaveButton",costSave);

            List<Customer> accountChoices=new List<Customer>();
            List<CatalogProduct> productChoices=new List<CatalogProduct>();
            List<string> groupChoices=new List<string>();
            quickAddContext.AccountChoices=accountChoices;quickAddContext.ProductChoices=productChoices;
            quickAddContext.BasketChoices=basketChoices;quickAddContext.GroupChoices=groupChoices;
            WeighbridgeLedgerUiRow popupTarget=null;bool saving=false;
            Action loadRows=()=>
            {
                IReadOnlyList<string> configuredOperations=OperationalRegisterOperationSettings.Load(OperationalRegisterOperationSettings.WeighbridgeRegister);
                WeighbridgeColumnCatalog.SetConfiguredOperationTypes(configuredOperations);
                operationColumn.ItemsSource=configuredOperations;
                List<WeighbridgeLedgerRecord> records=WeighbridgeLedgerService.LoadRows();
                accountChoices.Clear();accountChoices.AddRange(customers);
                foreach(WeighbridgeLedgerRecord record in records)
                    if(!accountChoices.Any(account=>string.Equals(account.Code,record.AccountCode,StringComparison.Ordinal)))
                        accountChoices.Add(new Customer {Code=record.AccountCode,Name=record.AccountDisplay});
                productChoices.Clear();productChoices.AddRange(Catalog.Products().GroupBy(product=>product.Name,StringComparer.Ordinal).Select(group=>group.First()));
                foreach(WeighbridgeLedgerRecord record in records)
                    if(!productChoices.Any(product=>string.Equals(product.Name,record.ProductDisplay,StringComparison.Ordinal)))
                        productChoices.Add(new CatalogProduct {Name=record.ProductDisplay,CargoName=record.ProductGroupDisplay});
                basketChoices.Clear();
                foreach(string basketName in Catalog.Baskets().Select(basket=>basket.Name).Where(name=>!string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.Ordinal).OrderBy(name=>name,StringComparer.CurrentCulture))
                    basketChoices.Add(basketName);
                foreach(WeighbridgeLedgerRecord record in records)
                    if(!string.IsNullOrWhiteSpace(record.BasketTypeDisplay)&&!basketChoices.Contains(record.BasketTypeDisplay))basketChoices.Add(record.BasketTypeDisplay);
                groupChoices.Clear();groupChoices.AddRange(Catalog.Loads().Select(cargo=>cargo.Name).Distinct(StringComparer.Ordinal));
                foreach(WeighbridgeLedgerRecord record in records)
                    if(!string.IsNullOrWhiteSpace(record.ProductGroupDisplay)&&!groupChoices.Contains(record.ProductGroupDisplay,StringComparer.Ordinal))groupChoices.Add(record.ProductGroupDisplay);
                accountColumn.ItemsSource=QuickAddItems.WithOption(accountChoices,QuickAddItems.CanAdd(QuickAddEntity.Account));
                productColumn.ItemsSource=QuickAddItems.WithOption(productChoices,QuickAddItems.CanAdd(QuickAddEntity.Product));
                groupColumn.ItemsSource=QuickAddItems.WithOption(groupChoices,QuickAddItems.CanAdd(QuickAddEntity.Cargo));
                ledgerRows.Clear();
                if(canEdit)
                {
                    var firstDraft=new WeighbridgeLedgerUiRow
                    {
                        IsDraft=true,CanEdit=true,EventDateFA=Core.JalaliDate.Format(DateTime.Today),EventTime=DateTime.Now.ToString("HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture),
                        OperationDisplay="",WorkflowStatus="آماده ورود"
                    };
                    firstDraft.MarkClean();watchOperation(firstDraft);watchVehicleDriver(firstDraft);ledgerRows.Add(firstDraft);
                }
                foreach(WeighbridgeLedgerRecord record in records)
                {
                    var displayRow=new WeighbridgeLedgerUiRow
                    {
                        RecordId=record.RecordId,IsDraft=false,CanEdit=canEdit,EventDateFA=record.EventDateFA,EventTime=record.EventTime,OperationDisplay=record.OperationDisplay,
                        AccountCode=record.AccountCode,AccountDisplay=record.AccountDisplay,ProductGroupDisplay=record.ProductGroupDisplay,
                        ProductSubgroupDisplay=record.ProductSubgroupDisplay,ProductDisplay=record.ProductDisplay,BasketTypeDisplay=record.BasketTypeDisplay,
                        BasketCount=record.BasketCount,ManualTareKg=record.ManualTareKg,GrossWeight=record.GrossWeight,Amount=record.Amount,
                        VehiclePlate=record.VehiclePlate,DriverName=record.DriverName,DriverPhone=record.DriverPhone,
                        DestinationCity=record.DestinationCity,TransportCost=record.TransportCost,
                        InvoiceDisplay=string.IsNullOrWhiteSpace(record.InvoiceUid)?"بدون پیوند":
                            string.IsNullOrWhiteSpace(record.InvoiceNumber)?"پیوند ثبت‌شده":record.InvoiceNumber,
                        CumulativeOutboundWeight=record.CumulativeOutboundWeight,Description=record.Description,WorkflowStatus=record.WorkflowStatus,
                        HasSettlementImage=record.HasSettlementImage
                    };
                    foreach(KeyValuePair<string,string> field in record.ExtraFields??new Dictionary<string,string>())
                    {
                        if(!extraFieldIdsByTitle.TryGetValue(field.Key,out string fieldId))
                        {
                            fieldId="CUSTOM_"+Guid.NewGuid().ToString("N");
                            extraFieldIdsByTitle[field.Key]=fieldId;
                            extraFieldTitlesById[fieldId]=field.Key;
                        }
                        displayRow.SetExtraField(fieldId,field.Key,field.Value);
                        EnsureWeighbridgeExtraFieldColumn(grid,extraFieldActionColumn,field.Key,fieldId,pillCellStyle);
                    }
                    watchOperation(displayRow);ledgerRows.Add(displayRow);
                }
                WeighbridgeLedgerUiRow requested=string.IsNullOrWhiteSpace(selectedRecordId)?null:
                    ledgerRows.FirstOrDefault(row=>!row.IsDraft&&string.Equals(row.RecordId,selectedRecordId,StringComparison.Ordinal));
                grid.SelectedItem=requested??ledgerRows.FirstOrDefault();grid.Items.Refresh();updateOperationColumns();
                if(requested!=null)grid.Dispatcher.BeginInvoke(new Action(()=>grid.ScrollIntoView(requested)),System.Windows.Threading.DispatcherPriority.Loaded);
            };
            Action<WeighbridgeLedgerUiRow> loadRowsPreservingDrafts=excluded=>
            {
                List<WeighbridgeLedgerUiRow> pending=ledgerRows.Where(row=>row.IsDraft&&row.IsDirty&&!ReferenceEquals(row,excluded)).ToList();
                loadRows();
                for(int index=0;index<pending.Count;index++)ledgerRows.Insert(index+1,pending[index]);
            };
            root.Tag=(Action)(()=>
            {
                if(costPopup.IsOpen||ledgerRows.Any(row=>row.IsDraft&&row.IsDirty))return;
                try{LoadCustomers();ReloadCatalog();loadRows();}catch(Exception ex){message.Text="بارگذاری دفتر انجام نشد: "+ex.Message;}
            });
            add.Click+=(sender,args)=>
            {
                if(!canEdit)return;
                var draft=new WeighbridgeLedgerUiRow
                {
                    IsDraft=true,CanEdit=true,EventDateFA=Core.JalaliDate.Format(DateTime.Today),EventTime=DateTime.Now.ToString("HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture),
                    OperationDisplay="",WorkflowStatus="آماده ورود"
                };
                draft.MarkClean();watchOperation(draft);watchVehicleDriver(draft);ledgerRows.Insert(0,draft);grid.SelectedItem=draft;grid.ScrollIntoView(draft);grid.Focus();updateOperationColumns();
            };
            refresh.Click+=(sender,args)=>
            {
                try{LoadCustomers();ReloadCatalog();loadRowsPreservingDrafts(null);message.Text="دفتر و فهرستهای مرجع دوباره بارگذاری شدند؛ ردیف‌های ویرایش‌نشده حفظ شدند.";}
                catch(Exception ex){message.Text="بارگذاری دفتر انجام نشد: "+ex.Message;}
            };
            transport.Click+=(sender,args)=>
            {
                if(!canEdit)return;
                var selected=grid.SelectedItem as WeighbridgeLedgerUiRow;
                if(selected==null||!selected.IsDraft){message.Text="برای واردکردن هزینه، ابتدا یک ردیف آمادهٔ ورود را انتخاب کنید.";return;}
                popupTarget=selected;costEditor.Text=selected.TransportCost??"";costPopup.PlacementTarget=transport;costPopup.IsOpen=true;costEditor.Focus();
            };
            costSave.Click+=(sender,args)=>
            {
                if(popupTarget==null||!popupTarget.IsDraft){costPopup.IsOpen=false;return;}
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
                transport.IsEnabled=canEdit&&selected!=null&&selected.IsDraft;
                updateOperationColumns();
            };
            async System.Threading.Tasks.Task saveRowAsync(WeighbridgeLedgerUiRow row)
            {
                if(!canEdit||saving||row==null||!row.IsDraft)return;
                grid.CommitEdit(DataGridEditingUnit.Cell,true);grid.CommitEdit(DataGridEditingUnit.Row,true);
                if(string.IsNullOrWhiteSpace(row.EventDateFA)||string.IsNullOrWhiteSpace(row.EventTime))
                {message.Text="تاریخ و ساعت برای همهٔ عملیات الزامی است.";return;}
                if(string.IsNullOrWhiteSpace(row.OperationDisplay))
                {message.Text="نوع عملیات دفتر را انتخاب کنید.";return;}
                Customer selectedAccount=accountChoices.FirstOrDefault(account=>string.Equals(account.Code,row.AccountCode,StringComparison.Ordinal));
                if(selectedAccount==null){message.Text="طرف حساب را از فهرست حسابهای موجود انتخاب کنید.";return;}
                if(WeighbridgeColumnCatalog.IsCargoOperation(row.OperationDisplay)&&
                    (string.IsNullOrWhiteSpace(row.ProductDisplay)||string.IsNullOrWhiteSpace(row.BasketCount)||string.IsNullOrWhiteSpace(row.GrossWeight)))
                {message.Text="برای خرید و فروش، محصول، تعداد سبد و وزن باسکول الزامی‌اند؛ پلاک و راننده اختیاری هستند.";return;}
                if(WeighbridgeColumnCatalog.AllowsAmountForOperation(row.OperationDisplay)&&string.IsNullOrWhiteSpace(row.Amount))
                {message.Text="برای درآمد و انعام، مبلغ ریالی را وارد کنید.";return;}
                saving=true;root.IsEnabled=false;
                try
                {
                    string backup=await System.Threading.Tasks.Task.Run(()=>WeighbridgeLedgerService.SaveManual(new WeighbridgeLedgerEntry
                    {
                        EventDateFA=row.EventDateFA,EventTime=row.EventTime,OperationDisplay=row.OperationDisplay,AccountCode=selectedAccount.Code,
                        AccountDisplay=selectedAccount.Name,ProductGroupDisplay=row.ProductGroupDisplay,ProductSubgroupDisplay=row.ProductSubgroupDisplay,
                        ProductDisplay=row.ProductDisplay,BasketTypeDisplay=row.BasketTypeDisplay,BasketCount=row.BasketCount,
                        ManualTareKg=row.ManualTareKg,GrossWeight=row.GrossWeight,Amount=row.Amount,VehiclePlate=row.VehiclePlate,
                        DriverName=row.DriverName,DriverPhone=row.DriverPhone,
                        DestinationCity=row.DestinationCity,TransportCost=row.TransportCost,Description=row.Description,
                        ExtraFields=row.ExtraFieldValues.ToDictionary(pair=>
                            row.ExtraFieldTitles.TryGetValue(pair.Key,out string title)?title:
                            extraFieldTitlesById.TryGetValue(pair.Key,out string registeredTitle)?registeredTitle:pair.Key,
                            pair=>pair.Value,StringComparer.OrdinalIgnoreCase)
                    }));
                    popupTarget=null;costPopup.IsOpen=false;loadRowsPreservingDrafts(row);message.Text="ردیف باسکول ثبت شد. پشتیبان پیش از ثبت: "+backup;
                }
                catch(Exception ex){message.Text=ex.Message;}
                finally{saving=false;root.IsEnabled=true;}
            }
            actionButton.AddHandler(Button.ClickEvent,new RoutedEventHandler((sender,args)=>
            {
                var row=(sender as Button)?.Tag as WeighbridgeLedgerUiRow;
                if(row!=null)_=saveRowAsync(row);
            }));

            WeighbridgeLedgerUiRow contextTarget=null;
            var registerContextItem=new MenuItem {Header="بررسی و ثبت این ردیف"};
            var transportContextItem=new MenuItem {Header="ثبت هزینهٔ حمل برای ردیف آماده"};
            var settlementContextItem=new MenuItem {Header="بازکردن صافی / تصویر فروش"};
            var addContextItem=new MenuItem {Header="افزودن ردیف مستقل"};
            var refreshContextItem=new MenuItem {Header="بارگذاری مجدد دفتر"};
            registerContextItem.Click+=(sender,args)=>{if(contextTarget!=null)_=saveRowAsync(contextTarget);};
            transportContextItem.Click+=(sender,args)=>transport.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            settlementContextItem.Click+=(sender,args)=>
            {
                if(contextTarget!=null&&contextTarget.CanManageSettlement)OpenWeighbridgeSettlementEditor(contextTarget.RecordId);
            };
            addContextItem.Click+=(sender,args)=>add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            refreshContextItem.Click+=(sender,args)=>refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var ledgerContextMenu=new ContextMenu();
            ledgerContextMenu.Items.Add(registerContextItem);
            ledgerContextMenu.Items.Add(transportContextItem);
            ledgerContextMenu.Items.Add(settlementContextItem);
            ledgerContextMenu.Items.Add(new Separator());
            ledgerContextMenu.Items.Add(addContextItem);
            ledgerContextMenu.Items.Add(refreshContextItem);
            registerContextItem.IsEnabled=false;
            transportContextItem.IsEnabled=false;
            settlementContextItem.IsEnabled=false;
            addContextItem.IsEnabled=canEdit;
            grid.ContextMenu=ledgerContextMenu;
            grid.ContextMenuOpening+=(sender,args)=>
            {
                DataGridRow rowContainer=Ancestor<DataGridRow>(args.OriginalSource as DependencyObject);
                contextTarget=rowContainer?.Item as WeighbridgeLedgerUiRow;
                if(contextTarget!=null)
                {
                    grid.SelectedItem=contextTarget;
                    grid.ScrollIntoView(contextTarget);
                }
                registerContextItem.IsEnabled=canEdit&&contextTarget!=null&&contextTarget.IsDraft;
                transportContextItem.IsEnabled=canEdit&&contextTarget!=null&&contextTarget.IsDraft;
                settlementContextItem.IsEnabled=contextTarget!=null&&contextTarget.CanManageSettlement;
                addContextItem.IsEnabled=canEdit;
                refreshContextItem.IsEnabled=true;
            };
            root.RegisterName("WeighbridgeLedgerContextMenu",ledgerContextMenu);
            root.RegisterName("WeighbridgeLedgerRegisterContextItem",registerContextItem);
            root.RegisterName("WeighbridgeLedgerSettlementContextItem",settlementContextItem);
            loadRows();
            transport.IsEnabled=canEdit;
            return root;
        }

        private static Style CustomFieldFreeTextEditingStyle()
        {
            var baseTextBoxStyle = Application.Current?.TryFindResource(typeof(TextBox)) as Style;
            var style = new Style(typeof(TextBox), baseTextBoxStyle);
            style.Setters.Add(new Setter(FrameworkElement.TagProperty, "CustomFieldFreeText"));
            return style;
        }

        private void EnsureWeighbridgeExtraFieldColumn(DataGrid grid, DataGridTemplateColumn insertionPoint, string title, string fieldId, Style cellStyle)
        {
            string path = "ExtraFieldValues[" + fieldId + "]";
            if (grid.Columns.OfType<DataGridTextColumn>().Any(column => column.Binding is Binding existing &&
                string.Equals(existing.Path?.Path, path, StringComparison.Ordinal))) return;
            var column = new DataGridTextColumn
            {
                Header = title,
                Binding = new Binding(path) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
                Width = new DataGridLength(150), MinWidth = 96, CellStyle = cellStyle,
                EditingElementStyle = CustomFieldFreeTextEditingStyle()
            };
            int index = insertionPoint == null ? -1 : grid.Columns.IndexOf(insertionPoint);
            grid.Columns.Insert(index < 0 ? grid.Columns.Count : index, column);
        }

        private bool ShowWeighbridgeExtraFieldDialog(WeighbridgeLedgerUiRow row, out string title, out string value)
        {
            title = "";
            value = "";
            var nameBox = new TextBox { MaxLength = 60, MinHeight = 32, Padding = new Thickness(7, 4, 7, 4) };
            var valueBox = new TextBox
            {
                Name = "WeighbridgeCustomFieldFreeText",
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
                Text = "ستون در کنار ردیف ثبت می‌شود؛ نام یکسان در ردیف‌های دیگر، ستون مشترک می‌سازد.",
                TextWrapping = TextWrapping.Wrap, Foreground = BookBrush("#61756A"), Margin = new Thickness(1, 8, 1, 2)
            });
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
            var save = new Button { Content = "افزودن ستون", MinWidth = 112, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(3), IsDefault = true };
            var cancel = new Button { Content = "انصراف", MinWidth = 82, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(3), IsCancel = true };
            buttons.Children.Add(save); buttons.Children.Add(cancel); body.Children.Add(buttons);
            var window = new Window
            {
                Title = "ستون اختصاصی ردیف باسکول", Owner = Window.GetWindow(this), Width = 400, MinWidth = 360,
                SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false, FlowDirection = FlowDirection.RightToLeft, Background = Brushes.White, Content = body
            };
            string savedTitle = null, savedValue = null;
            save.Click += (sender, args) =>
            {
                string candidate = (nameBox.Text ?? "").Trim();
                if (candidate.Length == 0 || candidate.Length > 60 || candidate.IndexOfAny(new[] { '\r', '\n', '|', '[', ']' }) >= 0)
                {
                    UiNotice.Show("نام ستون باید ۱ تا ۶۰ نویسه و در یک سطر باشد.", "نام ستون نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
                    nameBox.Focus();
                    return;
                }
                if (WeighbridgeColumnCatalog.Definitions.Any(definition => string.Equals(definition.Title, candidate, StringComparison.OrdinalIgnoreCase)))
                {
                    UiNotice.Show("این نام متعلق به یکی از ستون‌های ثابت دفتر است؛ نام دیگری انتخاب کنید.", "نام ستون تکراری", MessageBoxButton.OK, MessageBoxImage.Warning);
                    nameBox.Focus();
                    return;
                }
                savedTitle = candidate;
                savedValue = valueBox.Text ?? "";
                window.DialogResult = true;
            };
            window.Loaded += (sender, args) => nameBox.Focus();
            bool accepted = window.ShowDialog() == true;
            if (accepted) { title = savedTitle; value = savedValue; }
            return accepted;
        }

        private static Style QuickAddWeighbridgeStyle(WeighbridgeQuickAddContext context,SelectionChangedEventHandler handler)
        {
            var style=new Style(typeof(ComboBox));
            style.Setters.Add(new Setter(FrameworkElement.TagProperty,context));
            style.Setters.Add(new EventSetter(ComboBox.SelectionChangedEvent,handler));
            return style;
        }

        private void WeighbridgeAccountQuickAdd_SelectionChanged(object sender,SelectionChangedEventArgs args)
        {
            var combo=sender as ComboBox;
            var context=combo?.Tag as WeighbridgeQuickAddContext;
            if(context==null||context.Handling||!QuickAddItems.IsChoice(combo.SelectedItem))return;
            var row=combo.DataContext as WeighbridgeLedgerUiRow;
            if(row==null)return;
            string previousCode=args.RemovedItems.Cast<object>().OfType<Customer>().FirstOrDefault()?.Code??row.AccountCode??"";
            context.Handling=true;
            try
            {
                QuickAddResult result=QuickAddItems.Show(this,QuickAddEntity.Account);
                var created=result?.Item as Customer;
                if(created==null)
                {
                    combo.SelectedValue=previousCode;row.AccountCode=previousCode;
                    return;
                }
                LoadCustomers();
                context.AccountChoices.Clear();context.AccountChoices.AddRange(customers);
                foreach(WeighbridgeLedgerRecord record in WeighbridgeLedgerService.LoadRows())
                    if(!context.AccountChoices.Any(account=>string.Equals(account.Code,record.AccountCode,StringComparison.Ordinal)))
                        context.AccountChoices.Add(new Customer {Code=record.AccountCode,Name=record.AccountDisplay});
                context.AccountColumn.ItemsSource=QuickAddItems.WithOption(context.AccountChoices,QuickAddItems.CanAdd(QuickAddEntity.Account));
                combo.ItemsSource=context.AccountColumn.ItemsSource;
                combo.SelectedValue=created.Code;
                row.AccountCode=created.Code;row.AccountDisplay=created.Name;
                context.Status.Text="طرف حساب افزوده و در ردیف باسکول انتخاب شد: "+created.Name;
            }
            catch(Exception ex)
            {
                combo.SelectedValue=previousCode;row.AccountCode=previousCode;
                context.Status.Text="افزودن طرف حساب انجام نشد: "+ex.Message;
            }
            finally {context.Handling=false;}
        }

        private void WeighbridgeProductQuickAdd_SelectionChanged(object sender,SelectionChangedEventArgs args)
        {
            var combo=sender as ComboBox;
            var context=combo?.Tag as WeighbridgeQuickAddContext;
            if(context==null||context.Handling||!QuickAddItems.IsChoice(combo.SelectedItem))return;
            var row=combo.DataContext as WeighbridgeLedgerUiRow;
            if(row==null)return;
            CatalogProduct previous=args.RemovedItems.Cast<object>().OfType<CatalogProduct>().FirstOrDefault();
            string previousName=previous?.Name??row.ProductDisplay??"";
            if(string.Equals(previousName,QuickAddChoice.Instance.Name,StringComparison.Ordinal))previousName="";
            context.Handling=true;
            try
            {
                QuickAddResult result=QuickAddItems.Show(this,QuickAddEntity.Product);
                var created=result?.Item as CatalogProduct;
                if(created==null)
                {
                    combo.SelectedValue=previousName;row.ProductDisplay=previousName;
                    return;
                }
                List<CatalogProduct> refreshedProducts=Catalog.Products().GroupBy(product=>product.Name,StringComparer.Ordinal).Select(group=>group.First()).ToList();
                foreach(CatalogProduct existing in context.ProductChoices)
                    if(!refreshedProducts.Any(product=>product.CargoId==existing.CargoId&&product.BasketId==existing.BasketId))
                        refreshedProducts.Add(existing);
                context.ProductChoices.Clear();context.ProductChoices.AddRange(refreshedProducts);
                List<string> refreshedGroups=Catalog.Loads().Select(cargo=>cargo.Name).Distinct(StringComparer.Ordinal).ToList();
                foreach(string existing in context.GroupChoices)
                    if(!refreshedGroups.Contains(existing,StringComparer.Ordinal))refreshedGroups.Add(existing);
                if(!string.IsNullOrWhiteSpace(created.CargoName)&&!refreshedGroups.Contains(created.CargoName,StringComparer.Ordinal))
                    refreshedGroups.Add(created.CargoName);
                context.GroupChoices.Clear();context.GroupChoices.AddRange(refreshedGroups);
                context.ProductColumn.ItemsSource=QuickAddItems.WithOption(context.ProductChoices,QuickAddItems.CanAdd(QuickAddEntity.Product));
                context.GroupColumn.ItemsSource=QuickAddItems.WithOption(context.GroupChoices,QuickAddItems.CanAdd(QuickAddEntity.Cargo));
                combo.ItemsSource=context.ProductColumn.ItemsSource;
                combo.SelectedValue=created.Name;
                row.ProductDisplay=created.Name;
                row.BasketTypeDisplay=created.BasketName??"";
                if(!string.IsNullOrWhiteSpace(row.BasketTypeDisplay)&&!context.BasketChoices.Contains(row.BasketTypeDisplay))
                    context.BasketChoices.Add(row.BasketTypeDisplay);
                if(!string.IsNullOrWhiteSpace(created.CargoName))row.ProductGroupDisplay=created.CargoName;
                context.Status.Text="محصول و نوع سبد حمل از کاتالوگ انتخاب شدند: "+created.Name+" · "+(created.BasketName??"ثبت‌نشده");
            }
            catch(Exception ex)
            {
                combo.SelectedValue=previousName;row.ProductDisplay=previousName;
                context.Status.Text="افزودن محصول انجام نشد: "+ex.Message;
            }
            finally {context.Handling=false;}
        }

        private void WeighbridgeGroupQuickAdd_SelectionChanged(object sender,SelectionChangedEventArgs args)
        {
            var combo=sender as ComboBox;
            var context=combo?.Tag as WeighbridgeQuickAddContext;
            if(context==null||context.Handling||!QuickAddItems.IsChoice(combo.SelectedItem))return;
            var row=combo.DataContext as WeighbridgeLedgerUiRow;
            if(row==null)return;
            string previous=args.RemovedItems.Cast<object>().OfType<string>().FirstOrDefault()??row.ProductGroupDisplay??"";
            if(string.Equals(previous,QuickAddChoice.Instance.Name,StringComparison.Ordinal))previous="";
            context.Handling=true;
            try
            {
                QuickAddResult result=QuickAddItems.Show(this,QuickAddEntity.Cargo);
                var created=result?.Item as CargoType;
                if(created==null)
                {
                    combo.SelectedItem=previous;row.ProductGroupDisplay=previous;
                    return;
                }
                if(!context.GroupChoices.Contains(created.Name,StringComparer.Ordinal))context.GroupChoices.Add(created.Name);
                context.GroupColumn.ItemsSource=QuickAddItems.WithOption(context.GroupChoices,QuickAddItems.CanAdd(QuickAddEntity.Cargo));
                combo.ItemsSource=context.GroupColumn.ItemsSource;
                combo.SelectedItem=created.Name;row.ProductGroupDisplay=created.Name;
                context.Status.Text="نوع مرکبات افزوده و به‌عنوان گروه این ردیف انتخاب شد: "+created.Name;
            }
            catch(Exception ex)
            {
                combo.SelectedItem=previous;row.ProductGroupDisplay=previous;
                context.Status.Text="افزودن نوع مرکبات انجام نشد: "+ex.Message;
            }
            finally {context.Handling=false;}
        }

        private static DataGridTextColumn LedgerTextColumn(string header,string property,double width,bool leftToRight=true,BindingMode mode=BindingMode.TwoWay)
        {
            FlowDirection direction=leftToRight?FlowDirection.LeftToRight:FlowDirection.RightToLeft;
            var binding=new Binding(property){Mode=mode,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged};
            var column=new DataGridTextColumn {Header=header,Binding=binding,Width=new DataGridLength(width),MinWidth=Math.Max(62,width-24)};
            var displayStyle=new Style(typeof(TextBlock));displayStyle.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty,direction));column.ElementStyle=displayStyle;
            var textBoxBaseStyle=Application.Current?.TryFindResource(typeof(TextBox)) as Style;
            var editStyle=new Style(typeof(TextBox),textBoxBaseStyle);
            editStyle.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty,direction));
            column.EditingElementStyle=editStyle;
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
            WeighbridgeColumnCatalog.SetConfiguredOperationTypes(OperationalRegisterOperationSettings.Load(OperationalRegisterOperationSettings.WeighbridgeRegister));
            if (!UserSecurityService.HasPermission(AppPermission.ImportWeighbridgeLedger))
            {
                var denied = new StackPanel { Margin = new Thickness(18) };
                denied.Children.Add(Label("این حساب اجازهٔ واردسازی دفتر باسکول را ندارد."));
                return denied;
            }
            var root=new DockPanel {Margin=new Thickness(8)};
            var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
            top.Children.Add(Label("هر ردیف باسکول یک رکورد مستقل است و به‌طور خودکار فاکتور یا پرداخت نمی‌سازد. فیلدهای مقصد دفتر ثابت‌اند؛ ستون مبدأ را برای هر فیلد از فهرست انتخاب کنید تا پیش‌نمایش فوراً بازسازی شود. محاسبهٔ فرمول Excel و نگهداری یا نادیده‌گرفتن ستون‌های بدون نگاشت نیز قابل‌کنترل است. کل صف با یک پشتیبان و تراکنش ثبت می‌شود."));
            var fileBar=new WrapPanel();
            var open=new Button {Name="WeighbridgeImportOpenButton",Content="۱ · انتخاب فایل / شیت",MinWidth=170,Margin=new Thickness(3),ToolTip="هر شیت و هر عنوان ستونی قابل انتخاب و نگاشت دستی است."};
            var sheet=new ComboBox {Name="WeighbridgeImportSheet",Visibility=Visibility.Collapsed,MinWidth=180,ToolTip="شیت یا جدول مبدأ",Margin=new Thickness(3)};
            fileBar.Children.Add(open);fileBar.Children.Add(sheet);top.Children.Add(fileBar);
            var options=new WrapPanel();
            var encoding=Choice(new[]{"UTF-8 / Unicode","Windows-1256"});
            var delimiter=Choice(new[]{"ویرگول ,","نقطه‌ویرگول ;","Tab"});
            var header=Check("ردیف اول عنوان ستون است",true);
            var skip=new TextBox {Text="0",Width=55,ToolTip="تعداد ردیف‌های ابتدایی که نادیده گرفته می‌شوند",FlowDirection=FlowDirection.LeftToRight,Margin=new Thickness(3)};
            NumericSpinner.Configure(skip,1m,0m,int.MaxValue);
            var evaluateFormulas=new CheckBox {Content="محاسبهٔ فرمول Excel",IsChecked=true,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5),ToolTip="فرمول‌های قابل‌محاسبه به مقدار تبدیل و در پیش‌نمایش نشان داده می‌شوند."};
            var preserveUnmapped=new CheckBox {Content="حفظ ستون‌های بدون نگاشت",IsChecked=true,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5),ToolTip="ستون‌هایی که در هیچ فیلد ثابت انتخاب نشده‌اند، به‌صورت فیلد اضافی نگهداری شوند."};
            options.Children.Add(encoding);options.Children.Add(delimiter);options.Children.Add(header);
            options.Children.Add(new TextBlock {Text="حذف ردیف آغازین:",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,3,2,3)});options.Children.Add(skip);
            options.Children.Add(evaluateFormulas);options.Children.Add(preserveUnmapped);top.Children.Add(options);
            var mapping=new WrapPanel {Name="WeighbridgeImportMapping"};
            var mappingScroll=new ScrollViewer {Content=mapping,MaxHeight=220,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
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
            var preview=new DataGrid {Name="WeighbridgeImportPreviewGrid",AutoGenerateColumns=true,IsReadOnly=false,CanUserAddRows=false,CanUserDeleteRows=false,EnableRowVirtualization=true,EnableColumnVirtualization=true,Height=340,MinHeight=240,RowHeight=34,HeadersVisibility=DataGridHeadersVisibility.Column,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            preview.AutoGeneratingColumn+=WeighbridgeImportPreviewColumn;root.Children.Add(preview);

            var maps=new Dictionary<string,ComboBox>(StringComparer.Ordinal);DataTable source=null;WeighbridgeImportPlan plan=null;string file=null;string mappingSignature="";bool reading=false;bool previewNeedsValidation=true;bool previewQueued=false;
            Action invalidate=()=>{plan=null;preview.Tag=null;preview.ItemsSource=null;validate.IsEnabled=false;stage.IsEnabled=false;commit.IsEnabled=stagedPlans.Count>0;previewNeedsValidation=true;};
            Action schedulePreview=()=>
            {
                if(source==null||reading)return;
                invalidate();
                if(previewQueued)return;
                previewQueued=true;
                Dispatcher.BeginInvoke(new Action(()=>
                {
                    previewQueued=false;
                    if(source!=null&&!reading)build.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }));
            };
            Action map=()=>
            {
                invalidate();
                var previousSelections=maps.ToDictionary(item=>item.Key,item=>item.Value.SelectedValue==null?"":Convert.ToString(item.Value.SelectedValue),StringComparer.Ordinal);
                mapping.Children.Clear();maps.Clear();if(source==null){mappingSignature="";return;}
                string signature=(file??"")+"|"+Convert.ToString(sheet.SelectedItem)+"|"+header.IsChecked+"|"+skip.Text+"|"+string.Join("|",source.Columns.Cast<DataColumn>().Select(column=>column.ColumnName));
                var destinations=WeighbridgeColumnCatalog.Definitions.Where(definition=>!definition.Hidden&&definition.Key!=WeighbridgeImportWizard.ExtraFieldKey)
                    .Select(definition=>new KeyValuePair<string,string>(definition.Key,definition.Title+(definition.Computed?" · محاسباتی":""))).ToArray();
                bool preserveSelections=string.Equals(signature,mappingSignature,StringComparison.Ordinal)&&previousSelections.Count==destinations.Length;
                var suggested=WeighbridgeImportWizard.SuggestMapping(source);
                var fixedSelections=FixedImportColumnMapping.SuggestDestinations(destinations,suggested,WeighbridgeImportWizard.ExtraFieldKey);
                var sourceChoices=new List<WeighbridgeImportTarget>{new WeighbridgeImportTarget{Key="",Title="— بدون نگاشت —"}};
                sourceChoices.AddRange(source.Columns.Cast<DataColumn>().Select(column=>new WeighbridgeImportTarget{Key=column.ColumnName,Title=column.ColumnName}));
                foreach(var destination in destinations)
                {
                    var box=new ComboBox {ItemsSource=sourceChoices,SelectedValuePath="Key",MinWidth=290,ToolTip="ستون مبدأ برای فیلد ثابت «"+destination.Value+"»"};
                    box.SelectedValue=preserveSelections&&previousSelections.ContainsKey(destination.Key)?previousSelections[destination.Key]:fixedSelections[destination.Key];
                    box.SelectionChanged+=(sender,args)=>schedulePreview();
                    mapping.Children.Add(ImportMappingCardUi.Create(destination.Value,box,315));maps[destination.Key]=box;
                }
                mappingSignature=signature;
                message.Text="ساختار مقصد ثابت است؛ ستون‌های شناخته‌شده به‌طور پیشنهادی انتخاب شدند. هر نگاشت را می‌توانید با فهرست کشویی عوض کنید و نتیجه فوراً در پیش‌نمایش دیده می‌شود.";
            };
            Func<Dictionary<string,string>> currentMapping=()=>
            {
                var destinationSelections=maps.ToDictionary(item=>item.Key,item=>item.Value.SelectedValue==null?"":Convert.ToString(item.Value.SelectedValue),StringComparer.Ordinal);
                return FixedImportColumnMapping.ToSourceDestinations(source,destinationSelections,
                    preserveUnmapped.IsChecked==true?WeighbridgeImportWizard.ExtraFieldKey:"");
            };
            Func<Task> read=async()=>
            {
                if(file==null||reading)return;reading=true;root.IsHitTestVisible=false;invalidate();message.Tag=null;message.Text="در حال خواندن جدول…";
                string selectedSheet=Convert.ToString(sheet.SelectedItem);char sep=delimiter.SelectedIndex==1?';':delimiter.SelectedIndex==2?'\t':',';bool hasHeader=header.IsChecked==true;bool formulas=evaluateFormulas.IsChecked==true;string enc=encoding.SelectedIndex==1?"windows-1256":"utf-8";
                try
                {
                    if(!int.TryParse(skip.Text,out int skipped)||skipped<0)throw new FormatException("تعداد ردیف ابتدایی باید عدد صحیح نامنفی باشد.");
                    source=await Task.Run(()=>CatalogTransfer.Read(file,string.IsNullOrWhiteSpace(selectedSheet)?null:selectedSheet,sep,enc,hasHeader,skipped,formulas));
                    if(source.Rows.Count==0)throw new FormatException("شیت/جدول انتخاب‌شده ردیف داده ندارد.");
                    map();message.Text=source.Rows.Count+" ردیف خوانده شد. "+message.Text;
                }
                catch(Exception ex){source=null;mapping.Children.Clear();maps.Clear();message.Tag=ex.ToString();message.Text=ex.Message;}
                finally{reading=false;root.IsHitTestVisible=true;if(source!=null)schedulePreview();}
            };
            Func<string,Task> selectFile=async path=>
            {
                invalidate();source=null;mapping.Children.Clear();maps.Clear();file=path;
                try
                {
                    reading=true;root.IsHitTestVisible=false;message.Text="در حال خواندن نام شیت‌ها…";
                    // Workbook metadata parsing can be expensive for large XLSX/HTML files; keep it off the UI dispatcher.
                    string[] sheets=await Task.Run(()=>CatalogTransfer.Worksheets(file));
                    sheet.ItemsSource=sheets;sheet.SelectedIndex=sheets.Length>0?0:-1;sheet.Visibility=sheets.Length>0?Visibility.Visible:Visibility.Collapsed;
                    reading=false;root.IsHitTestVisible=true;await read();
                }
                catch(Exception ex){reading=false;root.IsHitTestVisible=true;source=null;message.Tag=ex.ToString();message.Text=ex.Message;}
            };
            root.Tag=selectFile;
            open.Click+=async(sender,args)=>
            {
                var dialog=new OpenFileDialog {Filter="فایل اکسل، CSV یا HTML|*.xlsx;*.csv;*.html;*.htm"};
                if(dialog.ShowDialog(this)==true)await selectFile(dialog.FileName);
            };
            sheet.SelectionChanged+=async(sender,args)=>{if(!reading)await read();};
            delimiter.SelectionChanged+=async(sender,args)=>await read();encoding.SelectionChanged+=async(sender,args)=>await read();
            header.Checked+=async(sender,args)=>await read();header.Unchecked+=async(sender,args)=>await read();
            evaluateFormulas.Checked+=async(sender,args)=>await read();evaluateFormulas.Unchecked+=async(sender,args)=>await read();
            preserveUnmapped.Checked+=(sender,args)=>schedulePreview();preserveUnmapped.Unchecked+=(sender,args)=>schedulePreview();
            skip.LostFocus+=async(sender,args)=>await read();skip.TextChanged+=(sender,args)=>{source=null;invalidate();};
            preview.CellEditEnding+=(sender,args)=>{previewNeedsValidation=true;stage.IsEnabled=false;commit.IsEnabled=stagedPlans.Count>0;};
            build.Click+=async(sender,args)=>
            {
                try
                {
                    if(source==null)throw new InvalidOperationException("ابتدا یک فایل معتبر بخوانید.");
                    Dictionary<string,string> selected=currentMapping();DataTable sourceSnapshot=source;string sourceFileName=Path.GetFileName(file);string sourceSheet=Convert.ToString(sheet.SelectedItem);
                    invalidate();root.IsHitTestVisible=false;message.Text="در حال ساخت پیش‌نمایش و تطبیق تاریخ + ساعت…";
                    plan=await Task.Run(() =>
                    {
                        WeighbridgeImportPlan currentPlan=WeighbridgeImportWizard.BuildPreview(sourceSnapshot,selected);
                        currentPlan.SourceFileName=sourceFileName;currentPlan.SourceSheet=sourceSheet;
                        return WeighbridgeImportService.Analyze(currentPlan);
                    });
                    preview.ItemsSource=plan.Preview.DefaultView;preview.Tag=plan;validate.IsEnabled=true;
                    previewNeedsValidation=false;stage.IsEnabled=plan.CanCommit;commit.IsEnabled=stagedPlans.Count>0;
                    message.Text=WeighbridgeImportSummary(plan);
                }
                catch(Exception ex){invalidate();message.Text=ex.Message;}
                finally{root.IsHitTestVisible=true;}
            };
            validate.Click+=async(sender,args)=>
            {
                try
                {
                    if(plan==null)throw new InvalidOperationException("پیشنمایش را ابتدا بسازید.");
                    preview.CommitEdit(DataGridEditingUnit.Cell,true);preview.CommitEdit(DataGridEditingUnit.Row,true);
                    DataTable currentPreview=plan.Preview;string sourceFileName=plan.SourceFileName,sourceSheet=plan.SourceSheet;preview.ItemsSource=null;root.IsHitTestVisible=false;previewNeedsValidation=true;stage.IsEnabled=false;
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
                    root.IsHitTestVisible=true;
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
                stagedLabels.Add(staged.SourceLabel+" · "+staged.DatabaseAddedRows+" ردیف جدید آماده");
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
            string summary="ردیف یکتا در فایل: "+plan.ValidRows+" | تکرار در فایل: "+plan.DuplicateRows+" (ادغام: "+plan.MergedRows+"، جایگزینی: "+plan.ReplacedRows+"، رد: "+plan.RejectedRows+")"+
                " | تکرار در دیتابیس (تاریخ + ساعت): "+plan.DatabaseDuplicateRows+" | ثبت جدید: "+plan.DatabaseAddedRows+" | ادغام دیتابیس: "+plan.DatabaseMergedRows+" | جایگزینی دیتابیس: "+plan.DatabaseReplacedRows+
                " | رد تکرار دیتابیس: "+plan.DatabaseRejectedRows+" | بدون تغییر: "+plan.DatabaseNoChangeRows+" | ردیف خطادار: "+errors;
            if(plan.GlobalErrors.Count>0)summary+=" — "+string.Join("؛ ",plan.GlobalErrors);
            if(plan.HasErrors)summary+=" — خانههای مشخصشده را اصلاح یا برای هر تکرار اقدام صریح انتخاب و دوباره اعتبارسنجی کنید.";
            else if(!plan.CanCommit)summary+=" — عملیات جدیدی برای ثبت وجود ندارد.";
            else summary+=" — پیشنمایش معتبر است؛ با ثبت نهایی، پشتیبان و رویداد عملیات در همان تراکنش ذخیره میشوند.";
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
            bool freeTextExtraField=source!=null&&object.Equals(source.ExtendedProperties["ExtraField"],true);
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
            else if(freeTextExtraField)
                e.Column.IsReadOnly=false;

            if(definition!=null&&definition.Key=="WEIGH.VEHICLE_PLATE")
            {
                var displayTemplate=new DataTemplate();
                var displayPlate=new FrameworkElementFactory(typeof(IranianPlateControl));
                displayPlate.SetValue(IranianPlateControl.IsReadOnlyProperty,true);
                displayPlate.SetBinding(IranianPlateControl.PlateProperty,new Binding(e.PropertyName){Mode=BindingMode.OneWay});
                displayTemplate.VisualTree=displayPlate;
                var editTemplate=new DataTemplate();
                var editPlate=new FrameworkElementFactory(typeof(IranianPlateControl));
                editPlate.SetBinding(IranianPlateControl.PlateProperty,new Binding(e.PropertyName){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
                editTemplate.VisualTree=editPlate;
                e.Column=new DataGridTemplateColumn
                {
                    Header=definition.Title,CellTemplate=displayTemplate,CellEditingTemplate=editTemplate,
                    IsReadOnly=!definition.Editable,Width=new DataGridLength(195),MinWidth=190
                };
                return;
            }

            if(e.Column is DataGridTextColumn textColumn)
            {
                textColumn.MinWidth=e.PropertyName==WeighbridgeImportWizard.IssuesColumn?220:90;
                textColumn.Width=e.PropertyName==WeighbridgeImportWizard.IssuesColumn?new DataGridLength(2,DataGridLengthUnitType.Star):
                    e.PropertyName==WeighbridgeImportWizard.DatabaseMatchColumn?new DataGridLength(360):new DataGridLength(150);
                ReadableTableColumn(sender,e);
                if(freeTextExtraField)textColumn.EditingElementStyle=CustomFieldFreeTextEditingStyle();
                if(e.PropertyName==WeighbridgeImportWizard.DatabaseMatchColumn)
                    textColumn.ElementStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty,new System.Windows.Data.Binding(e.PropertyName)));
            }
        }
        private FrameworkElement TransferTableEditor(bool financial)
        {
            var root=new StackPanel {Margin=new Thickness(8)};
            root.Children.Add(Label(financial?"فیلدهای مقصد ثابت‌اند؛ برای هر فیلد ستون مبدأ را از فهرست انتخاب کنید و پیش‌نمایش نگاشت فوراً تازه می‌شود. فقط با انتخاب صریح مقصد «فاکتور خرید/فروش» و نگاشت شماره فاکتور، هر ردیف یک پیش‌نویس مستقل و تک‌قلم می‌سازد؛ ردیف‌های هم‌شماره خطا می‌گیرند.":"فیلدهای مقصد گروه انتخابی ثابت‌اند؛ ستون مبدأ را برای هر فیلد از فهرست انتخاب کنید و پیش‌نمایش نگاشت همان لحظه به‌روز می‌شود. فایل و شیت دلخواه را می‌توان به صف امن افزود؛ ستون‌های بدون نگاشت وارد نمی‌شوند."));
            var group=new ComboBox {Name=financial?"FinancialImportGroup":"CatalogImportGroup",ItemsSource=financial?FinancialImport.Schemas:CatalogTransfer.Schemas,SelectedIndex=0};root.Children.Add(group);
            var policy=Choice(new[]{"ادغام فیلدهای پُر","جایگزینی فیلدهای انتخاب‌شده","فقط افزودن جدید"});policy.Visibility=financial?Visibility.Collapsed:Visibility.Visible;root.Children.Add(policy);
            var currency=Choice(new[]{"تومان","ریال"});currency.Visibility=financial?Visibility.Visible:Visibility.Collapsed;root.Children.Add(currency);
            var options=new WrapPanel();var encoding=Choice(new[]{"UTF-8 / Unicode","Windows-1256"});var delimiter=Choice(new[]{"ویرگول ,","نقطه‌ویرگول ;","Tab"});var header=Check("ردیف اول پس از حذف، عنوان ستون است",true);var skip=new TextBox {Text="0",Width=65,ToolTip="تعداد ردیف‌های ابتدایی که خوانده نمی‌شوند",FlowDirection=FlowDirection.LeftToRight};
            NumericSpinner.Configure(skip,1m,0m,int.MaxValue);
            var evaluateFormulas=new CheckBox {Content="محاسبهٔ فرمول Excel",IsChecked=true,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5),ToolTip="در حالت فعال، نتیجهٔ فرمول‌های قابل‌محاسبه در پیش‌نمایش وارد می‌شود."};
            options.Children.Add(encoding);options.Children.Add(delimiter);options.Children.Add(header);options.Children.Add(new TextBlock{Text="حذف ردیف ابتدایی:",VerticalAlignment=VerticalAlignment.Center});options.Children.Add(skip);options.Children.Add(evaluateFormulas);root.Children.Add(options);
            var bar=new WrapPanel();var open=new Button {Content="۱ · انتخاب فایل و شیت",ToolTip="هر فایل و هر شیت را انتخاب کنید؛ سپس سرستون‌ها را دستی نگاشت کنید."};var package=new Button {Content="ورود بستهٔ قالب استاندارد",ToolTip="میانبر فایل‌های خروجی قالب مازندشت؛ برای شیت‌ها یا ستون‌های دلخواه از «انتخاب فایل و شیت» استفاده کنید.",Visibility=financial?Visibility.Collapsed:Visibility.Visible};var template=new Button {Content="دریافت قالب Excel"};var export=new Button {Content="خروجی گروه انتخابی",Visibility=financial?Visibility.Collapsed:Visibility.Visible};var all=new Button {Content="خروجی همه اطلاعات پایه",Visibility=financial?Visibility.Collapsed:Visibility.Visible};foreach(var button in new[]{open,package,template,export,all})bar.Children.Add(button);root.Children.Add(bar);
            var sheet=new ComboBox {Name=financial?"FinancialImportSheet":"CatalogImportSheet",Visibility=Visibility.Collapsed,ToolTip="شیت یا جدول مبدأ"};root.Children.Add(sheet);
            var mapping=new WrapPanel();var mappingScroll=new ScrollViewer{Content=mapping,MaxHeight=220,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};root.Children.Add(mappingScroll);
            var raw=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,EnableRowVirtualization=true,EnableColumnVirtualization=true,Height=150,CanUserAddRows=false,Visibility=Visibility.Collapsed};raw.AutoGeneratingColumn+=ImportPreviewColumn;root.Children.Add(raw);
            var stage=new Button {Name=financial?"StageFinancialImportButton":"StageCatalogImportButton",Content="۲ · افزودن نگاشت فعلی به صف",IsEnabled=false};var remove=new Button {Content="حذف مورد انتخابی از صف"};var clear=new Button {Content="پاک‌کردن صف"};var stageBar=new WrapPanel();stageBar.Children.Add(stage);stageBar.Children.Add(remove);stageBar.Children.Add(clear);root.Children.Add(stageBar);
            var queue=new System.Collections.ObjectModel.ObservableCollection<StagedImport>();var queued=new ListBox {Name=financial?"FinancialImportQueue":"CatalogImportQueue",ItemsSource=queue,MinHeight=48,MaxHeight=140};root.Children.Add(queued);
            var run=new Button {Name=financial?"FinancialImportPreview":"CatalogImportPreview",Content="۳ · بررسی و پیش‌نمایش کل صف"};var apply=new Button {Name=financial?"FinancialImportCommit":"CatalogImportCommit",Content="۴ · ادغام و ثبت نهایی",IsEnabled=false};var row=new WrapPanel();row.Children.Add(run);row.Children.Add(apply);root.Children.Add(row);
            var message=Label("");root.Children.Add(message);var result=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,EnableRowVirtualization=true,EnableColumnVirtualization=true,Height=220,CanUserAddRows=false};result.AutoGeneratingColumn+=ImportPreviewColumn;root.Children.Add(result);
            var maps=new Dictionary<string,ComboBox>();DataTable source=null;ImportPlan plan=null;FinancialImportPlan financialPlan=null;string file=null;string mappingSignature="";bool reading=false;int previewGeneration=0;
            var mappedPreviewTimer=new DispatcherTimer(DispatcherPriority.Background,Dispatcher.CurrentDispatcher) {Interval=TimeSpan.FromMilliseconds(250)};
            Task mappedPreviewWork=Task.CompletedTask;
            Func<int,string> previewLimitNotice=totalRows=>totalRows>ImportPreviewRows.MaximumDisplayedRows
                ?" · برای روان‌ماندن صفحه، فقط "+PersianText.Digits(ImportPreviewRows.MaximumDisplayedRows.ToString(CultureInfo.InvariantCulture))+" ردیف نخست نمایش داده می‌شود؛ پردازش و ثبت شامل همهٔ "+PersianText.Digits(totalRows.ToString(CultureInfo.InvariantCulture))+" ردیف است."
                :"";
            Func<string> mode=()=>policy.SelectedIndex==1?"replace":policy.SelectedIndex==2?"new":"merge";
            Action invalidate=()=>{previewGeneration++;mappedPreviewTimer.Stop();plan=null;financialPlan=null;apply.IsEnabled=false;stage.IsEnabled=false;result.ItemsSource=null;};
            Action scheduleMappedPreview=()=>
            {
                invalidate();
                if(source==null)return;
                mappedPreviewTimer.Stop();
                mappedPreviewTimer.Start();
            };
            Func<Task> updateMappedPreview=async()=>
            {
                if(source==null)return;
                int request=previewGeneration;
                DataTable sourceSnapshot=source;
                try
                {
                    var schema=(CatalogSchema)group.SelectedItem;
                    var destinationSelections=maps.ToDictionary(item=>item.Key,item=>item.Value.SelectedValue==null?"":Convert.ToString(item.Value.SelectedValue),StringComparer.Ordinal);
                    FixedImportColumnMapping.ToSourceDestinations(sourceSnapshot,destinationSelections,"");
                    DataTable mappedPreview=await Task.Run(() =>
                    {
                        var resultTable=new DataTable("CurrentMappingPreview");
                        foreach(var field in schema.Fields)resultTable.Columns.Add(field.Title,typeof(string));
                        int previewRows=Math.Min(sourceSnapshot.Rows.Count,ImportPreviewRows.MaximumDisplayedRows);
                        for(int rowIndex=0;rowIndex<previewRows;rowIndex++)
                        {
                            DataRow sourceRow=sourceSnapshot.Rows[rowIndex];
                            DataRow previewRow=resultTable.NewRow();
                            foreach(var field in schema.Fields)
                            {
                                string sourceHeader=destinationSelections[field.Key];
                                previewRow[field.Title]=sourceHeader.Length==0?"":Convert.ToString(sourceRow[sourceHeader],CultureInfo.InvariantCulture);
                            }
                            resultTable.Rows.Add(previewRow);
                        }
                        return resultTable;
                    });
                    if(request!=previewGeneration||!ReferenceEquals(sourceSnapshot,source))return;
                    result.ItemsSource=mappedPreview.DefaultView;
                    stage.IsEnabled=true;
                    string displayNote=previewLimitNotice(sourceSnapshot.Rows.Count);
                    message.Text="پیش‌نمایش نگاشت به‌روز شد: "+mappedPreview.Rows.Count+" ردیف. "+displayNote+" فیلدهای الزامی: "+
                        string.Join("، ",schema.Fields.Where(f=>f.Required).Select(f=>f.Title));
                }
                catch(Exception ex)
                {
                    if(request!=previewGeneration)return;
                    result.ItemsSource=null;message.Text=ex.Message;
                }
            };
            mappedPreviewTimer.Tick+=async(sender,args)=>
            {
                mappedPreviewTimer.Stop();
                if(mappedPreviewWork!=null&&!mappedPreviewWork.IsCompleted)
                {
                    mappedPreviewTimer.Start();
                    return;
                }
                mappedPreviewWork=updateMappedPreview();
                await mappedPreviewWork;
            };
            Action map=()=>
            {
                invalidate();
                var previousSelections=maps.ToDictionary(item=>item.Key,item=>item.Value.SelectedValue==null?"":Convert.ToString(item.Value.SelectedValue),StringComparer.Ordinal);
                mapping.Children.Clear();maps.Clear();if(source==null){mappingSignature="";return;}var schema=(CatalogSchema)group.SelectedItem;
                string signature=(file??"")+"|"+Convert.ToString(sheet.SelectedItem)+"|"+schema.Key+"|"+header.IsChecked+"|"+skip.Text+"|"+string.Join("|",source.Columns.Cast<DataColumn>().Select(column=>column.ColumnName));
                bool preserveSelections=string.Equals(signature,mappingSignature,StringComparison.Ordinal)&&previousSelections.Count==schema.Fields.Length;
                var destinations=schema.Fields.Select(field=>new KeyValuePair<string,string>(field.Key,field.Title)).ToArray();
                var suggestedMapping=new Dictionary<string,string>(StringComparer.Ordinal);var suggestedTargets=new HashSet<string>(StringComparer.Ordinal);
                foreach(DataColumn column in source.Columns)
                {
                    CatalogField match=schema.Fields.FirstOrDefault(field=>CatalogImportNames.Matches(column.ColumnName,field.Key,field.Title)) ??
                        (financial?null:schema.Fields.FirstOrDefault(field=>field.Key==CatalogImportNames.Field(schema.Key,column.ColumnName)));
                    if(match!=null&&suggestedTargets.Add(match.Key))suggestedMapping[column.ColumnName]=match.Key;
                }
                Dictionary<string,string> fixedSelections=FixedImportColumnMapping.SuggestDestinations(destinations,suggestedMapping,"");
                var sourceChoices=new List<CatalogField>{new CatalogField("","— بدون نگاشت —")};
                sourceChoices.AddRange(source.Columns.Cast<DataColumn>().Select(column=>new CatalogField(column.ColumnName,column.ColumnName)));
                foreach(CatalogField field in schema.Fields)
                {
                    string targetTitle=field.Title+(field.Required?" · الزامی":"");
                    string selectedSource=preserveSelections&&previousSelections.ContainsKey(field.Key)?previousSelections[field.Key]:fixedSelections[field.Key];
                    var box=new ComboBox {ItemsSource=sourceChoices,DisplayMemberPath=nameof(CatalogField.Title),SelectedValuePath=nameof(CatalogField.Key),SelectedValue=selectedSource,MinWidth=235};
                    box.SelectionChanged+=(sender,args)=>{if(source!=null)scheduleMappedPreview();};
                    mapping.Children.Add(ImportMappingCardUi.Create(targetTitle,box,260));maps[field.Key]=box;
                }
                mappingSignature=signature;
                raw.ItemsSource=ImportPreviewRows.FirstRows(source).DefaultView;raw.Visibility=Visibility.Visible;
                mappedPreviewTimer.Stop();
                mappedPreviewTimer.Start();
            };
            Func<Task<ImportRequest>> current=()=>
            {
                if(source==null)throw new InvalidOperationException("ابتدا فایل را بخوانید.");
                DataTable sourceSnapshot=source;
                var schema=(CatalogSchema)group.SelectedItem;var request=new ImportRequest {Entity=schema.Key,Policy=mode()};
                var destinationSelections=maps.ToDictionary(item=>item.Key,item=>item.Value.SelectedValue==null?"":Convert.ToString(item.Value.SelectedValue),StringComparer.Ordinal);
                Dictionary<string,string> sourceMapping=FixedImportColumnMapping.ToSourceDestinations(sourceSnapshot,destinationSelections,"");
                foreach(var field in sourceMapping.Where(pair=>pair.Value.Length>0))request.Mapping[field.Key]=field.Value;
                foreach(var f in schema.Fields.Where(f=>f.Required))if(!request.Mapping.Values.Contains(f.Key))throw new FormatException("ستون الزامی نگاشت نشده: "+f.Title);
                // Keep the original source table in the queue. The import services read exact
                // mapped numeric cells from RawNumbers when available instead of copying every cell.
                request.Data=sourceSnapshot;
                return Task.FromResult(request);
            };
            Func<Task> read=async()=>
            {
                if(file==null || reading)return;reading=true;root.IsHitTestVisible=false;invalidate();message.Text="در حال خواندن جدول…";
                string selectedSheet=Convert.ToString(sheet.SelectedItem);char sep=delimiter.SelectedIndex==1?';':delimiter.SelectedIndex==2?'\t':',';bool hasHeader=header.IsChecked==true;bool formulas=evaluateFormulas.IsChecked==true;string enc=encoding.SelectedIndex==1?"windows-1256":"utf-8";
                try
                {
                    if(!int.TryParse(skip.Text,out int skipped)||skipped<0)throw new FormatException("تعداد ردیف ابتدایی باید عدد صحیح نامنفی باشد.");
                    source=await Task.Run(()=>CatalogTransfer.Read(file,string.IsNullOrWhiteSpace(selectedSheet)?null:selectedSheet,sep,enc,hasHeader,skipped,formulas));map();
                    message.Text=source.Rows.Count+" ردیف خوانده شد. "+message.Text;
                }
                catch(Exception ex){source=null;raw.ItemsSource=null;mapping.Children.Clear();maps.Clear();message.Text=ex.Message;}
                finally{reading=false;root.IsHitTestVisible=true;}
            };
            Func<string,Task> selectFile=async path=>
            {
                invalidate();source=null;raw.ItemsSource=null;raw.Visibility=Visibility.Collapsed;mapping.Children.Clear();maps.Clear();file=path;
                try
                {
                    reading=true;root.IsHitTestVisible=false;message.Text="در حال خواندن ساختار فایل…";
                    var sheets=await Task.Run(()=>CatalogTransfer.Worksheets(file));
                    sheet.ItemsSource=sheets;sheet.SelectedIndex=sheets.Length>0?0:-1;sheet.Visibility=sheets.Length>0?Visibility.Visible:Visibility.Collapsed;
                    reading=false;root.IsHitTestVisible=true;await read();
                }
                catch(Exception ex){reading=false;root.IsHitTestVisible=true;message.Text=ex.Message;}
            };
            root.Tag=selectFile;
            open.Click+=async(sender,args)=>
            {
                var dialog=new OpenFileDialog {Filter="جدول داده|*.xlsx;*.csv;*.html;*.htm"};if(dialog.ShowDialog(this)==true)await selectFile(dialog.FileName);
            };
            delimiter.SelectionChanged+=async(sender,args)=>await read();encoding.SelectionChanged+=async(sender,args)=>await read();header.Checked+=async(sender,args)=>await read();header.Unchecked+=async(sender,args)=>await read();
            evaluateFormulas.Checked+=async(sender,args)=>await read();evaluateFormulas.Unchecked+=async(sender,args)=>await read();skip.LostFocus+=async(sender,args)=>await read();skip.TextChanged+=(sender,args)=>{source=null;invalidate();};
            sheet.SelectionChanged+=async(sender,args)=>{if(!reading)await read();};group.SelectionChanged+=(sender,args)=>map();
            policy.SelectionChanged+=(sender,args)=>scheduleMappedPreview();currency.SelectionChanged+=(sender,args)=>scheduleMappedPreview();
            stage.Click+=async(sender,args)=>
            {
                if(reading)return;
                root.IsHitTestVisible=false;
                message.Text="در حال آماده‌سازی داده‌های نگاشت‌شده برای صف…";
                try
                {
                    var request=await current();
                    string identity=StagedImport.Identity(file,Convert.ToString(sheet.SelectedItem),request);
                    if(queue.Any(q=>q.Fingerprint==identity))throw new InvalidOperationException("همین شیت و نگاشت در صف وجود دارد؛ برای اصلاح، مورد قبلی را حذف کنید.");
                    queue.Add(new StagedImport {Fingerprint=identity,Request=request,Description=Path.GetFileName(file)+" / "+Convert.ToString(sheet.SelectedItem)+" → "+((CatalogSchema)group.SelectedItem).Title+" · "+request.Data.Rows.Count+" ردیف"});
                    invalidate();message.Text="به صف افزوده شد؛ برای نگاشت شیت دیگر، شیت یا فایل بعدی را انتخاب کنید.";
                }
                catch(Exception ex){message.Text=ex.Message;}
                finally{root.IsHitTestVisible=true;}
            };
            remove.Click+=(sender,args)=>{if(queued.SelectedItem is StagedImport item)queue.Remove(item);scheduleMappedPreview();};clear.Click+=(sender,args)=>{queue.Clear();scheduleMappedPreview();};
            run.Click+=async(sender,args)=>
            {
                root.IsHitTestVisible=false;invalidate();
                try
                {
                    var batch=queue.Select(q=>q.Request).ToList();if(batch.Count==0)throw new InvalidOperationException("ابتدا نگاشت را به صف اضافه کنید.");
                    if(financial)
                    {
                        string unit=Convert.ToString(currency.SelectedItem);
                        financialPlan=await Task.Run(()=>FinancialImport.Prepare(batch,unit));
                        result.ItemsSource=ImportPreviewRows.FirstRows(financialPlan.Preview).DefaultView;
                        message.Text=(financialPlan.HasErrors
                            ?"خطا در "+PersianText.Digits(financialPlan.ErrorRows.ToString(CultureInfo.InvariantCulture))+" ردیف صف؛ فایل یا نگاشت را اصلاح کنید؛ هیچ موردی قابل ثبت نیست."+
                                (financialPlan.ErrorExamples.Count>0?" نمونه خطاها: "+string.Join(" | ",financialPlan.ErrorExamples):"")+
                                (financialPlan.ErrorExamplesBeyondPreview.Count>0
                                    ?" | خطا پس از محدودهٔ پیش‌نمایش نیز وجود دارد"+
                                        (financialPlan.ErrorExamplesBeyondPreview.Except(financialPlan.ErrorExamples,StringComparer.Ordinal).Any()
                                            ?": "+string.Join(" | ",financialPlan.ErrorExamplesBeyondPreview.Except(financialPlan.ErrorExamples,StringComparer.Ordinal))
                                            :".")
                                    :"")
                            :financialPlan.Keys.Count+" ثبت جدید؛ هر ردیف نگاشت‌شدهٔ فاکتور یک پیش‌نویس مستقل است. شماره‌های تکراری خودکار گروه‌بندی نمی‌شوند. پرداخت‌های تأییدشده بر مانده اثر می‌گذارند.")+previewLimitNotice(financialPlan.PreviewRowCount);
                        apply.IsEnabled=!financialPlan.HasErrors&&financialPlan.Keys.Count>0;
                    }
                    else
                    {
                        plan=await Task.Run(()=>CatalogTransfer.Prepare(batch));
                        result.ItemsSource=ImportPreviewRows.FirstRows(plan.Preview).DefaultView;
                        message.Text=Summary(plan)+previewLimitNotice(plan.PreviewRowCount);
                        apply.IsEnabled=!plan.HasErrors&&plan.Changes.Count>0;
                    }
                }
                catch(Exception ex){message.Text=ex.Message;}
                finally{root.IsHitTestVisible=true;}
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
                var dialog=new OpenFileDialog {Filter="بسته اطلاعات پایه|*.xlsx"};if(dialog.ShowDialog(this)!=true)return;invalidate();root.IsHitTestVisible=false;
                try{string path=dialog.FileName,selectedPolicy=mode();bool formulas=evaluateFormulas.IsChecked==true;var batch=await Task.Run(()=>CatalogTransfer.ReadPackage(path,selectedPolicy,formulas));foreach(var request in batch)queue.Add(new StagedImport{Request=request,Description=Path.GetFileName(path)+" → "+CatalogTransfer.Schema(request.Entity).Title+" · "+request.Data.Rows.Count+" ردیف"});message.Text="شیت‌های بسته به صف اضافه شدند؛ پیش‌نمایش را بسازید.";}
                catch(Exception ex){message.Text=ex.Message;}finally{root.IsHitTestVisible=true;}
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
        private sealed class WeighbridgeQuickAddContext
        {
            internal DataGridComboBoxColumn AccountColumn,ProductColumn,GroupColumn;
            internal List<Customer> AccountChoices;
            internal List<CatalogProduct> ProductChoices;
            internal ObservableCollection<string> BasketChoices;
            internal List<string> GroupChoices;
            internal TextBlock Status;
            internal bool Handling;
        }

        private sealed class WeighbridgeLedgerUiRow : INotifyPropertyChanged
        {
            private string eventDateFA="",eventTime="",operationDisplay="",accountCode="",accountDisplay="",productGroupDisplay="",productSubgroupDisplay="",productDisplay="",basketTypeDisplay="",basketCount="",manualTareKg="",grossWeight="",amount="",vehiclePlate="",driverName="",driverPhone="",destinationCity="",invoiceDisplay="",transportCost="",cumulativeOutboundWeight="",description="",workflowStatus="";
            public event PropertyChangedEventHandler PropertyChanged;
            public string RecordId {get;set;}
            public bool IsDraft {get;set;}
            public bool CanEdit {get;set;}
            public bool IsDirty {get;private set;}
            public bool HasSettlementImage {get;set;}
            public Dictionary<string,string> ExtraFieldValues {get;}=new Dictionary<string,string>(StringComparer.Ordinal);
            public Dictionary<string,string> ExtraFieldTitles {get;}=new Dictionary<string,string>(StringComparer.Ordinal);
            public bool CanEnterAmount=>CanEdit&&IsDraft&&WeighbridgeColumnCatalog.AllowsAmountForOperation(OperationDisplay);
            public bool CanAddCustomFields=>CanEdit&&IsDraft&&!string.IsNullOrWhiteSpace(OperationDisplay);
            public bool CanManageSettlement=>CanEdit&&!IsDraft&&OperationDisplay=="فروش";
            public string SettlementEvidenceLabel=>HasSettlementImage?"صافی + عکس":"صافی";
            public string StatusDisplay=>IsDraft?"آمادهٔ ورود":WorkflowStatus;
            internal void MarkClean()=>IsDirty=false;
            internal void SetExtraField(string fieldId,string title,string value)
            {
                if(string.IsNullOrWhiteSpace(fieldId))return;
                ExtraFieldValues[fieldId]=value??"";
                ExtraFieldTitles[fieldId]=title??fieldId;
                if(IsDraft)IsDirty=true;
                Changed(nameof(ExtraFieldValues));Changed(nameof(IsDirty));
            }
            public string WorkflowStatus
            {
                get=>workflowStatus;
                set{if(workflowStatus==value)return;workflowStatus=value;if(IsDraft)IsDirty=true;Changed(nameof(WorkflowStatus));Changed(nameof(StatusDisplay));}
            }
            public string EventDateFA {get=>eventDateFA;set=>Set(ref eventDateFA,value,nameof(EventDateFA));}
            public string EventTime {get=>eventTime;set=>Set(ref eventTime,value,nameof(EventTime));}
            public string OperationDisplay
            {
                get=>operationDisplay;
                set
                {
                    Set(ref operationDisplay,value,nameof(OperationDisplay));
                    Changed(nameof(CanEnterAmount));
                    Changed(nameof(CanAddCustomFields));
                    if(IsDraft&&!WeighbridgeColumnCatalog.AllowsAmountForOperation(operationDisplay)&&!string.IsNullOrWhiteSpace(amount))Amount="";
                    if(IsDraft&&!WeighbridgeColumnCatalog.IsCargoOperation(operationDisplay))
                    {
                        ProductGroupDisplay="";ProductSubgroupDisplay="";ProductDisplay="";BasketTypeDisplay="";
                        BasketCount="";ManualTareKg="";GrossWeight="";VehiclePlate="";DriverName="";DriverPhone="";
                    }
                }
            }
            public string AccountCode {get=>accountCode;set=>Set(ref accountCode,value,nameof(AccountCode));}
            public string AccountDisplay {get=>accountDisplay;set=>Set(ref accountDisplay,value,nameof(AccountDisplay));}
            public string ProductGroupDisplay {get=>productGroupDisplay;set=>Set(ref productGroupDisplay,value,nameof(ProductGroupDisplay));}
            public string ProductSubgroupDisplay {get=>productSubgroupDisplay;set=>Set(ref productSubgroupDisplay,value,nameof(ProductSubgroupDisplay));}
            public string ProductDisplay {get=>productDisplay;set=>Set(ref productDisplay,value,nameof(ProductDisplay));}
            public string BasketTypeDisplay {get=>basketTypeDisplay;set=>Set(ref basketTypeDisplay,value,nameof(BasketTypeDisplay));}
            public string BasketCount {get=>basketCount;set=>Set(ref basketCount,value,nameof(BasketCount));}
            public string ManualTareKg {get=>manualTareKg;set=>Set(ref manualTareKg,value,nameof(ManualTareKg));}
            public string GrossWeight {get=>grossWeight;set=>Set(ref grossWeight,value,nameof(GrossWeight));}
            public string Amount {get=>amount;set=>Set(ref amount,value,nameof(Amount));}
            public string VehiclePlate {get=>vehiclePlate;set=>Set(ref vehiclePlate,value,nameof(VehiclePlate));}
            public string DriverName {get=>driverName;set=>Set(ref driverName,value,nameof(DriverName));}
            public string DriverPhone {get=>driverPhone;set=>Set(ref driverPhone,value,nameof(DriverPhone));}
            public string DestinationCity {get=>destinationCity;set=>Set(ref destinationCity,value,nameof(DestinationCity));}
            public string InvoiceDisplay {get=>invoiceDisplay;set=>Set(ref invoiceDisplay,value,nameof(InvoiceDisplay));}
            public string TransportCost {get=>transportCost;set=>Set(ref transportCost,value,nameof(TransportCost));}
            public string CumulativeOutboundWeight {get=>cumulativeOutboundWeight;set=>Set(ref cumulativeOutboundWeight,value,nameof(CumulativeOutboundWeight));}
            public string Description {get=>description;set=>Set(ref description,value,nameof(Description));}
            private void Set(ref string field,string value,string property)
            {
                value=value??"";if(field==value)return;field=value;if(IsDraft)IsDirty=true;Changed(property);Changed(nameof(IsDirty));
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

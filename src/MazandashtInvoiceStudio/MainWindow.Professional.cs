using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        public ObservableCollection<CargoType> CargoItems { get; } = new ObservableCollection<CargoType>();
        private string quickMode;
        private int? editingCatalogId;

        private void ReloadCatalog()
        {
            CargoItems.Clear();
            foreach(var c in Catalog.Loads()) CargoItems.Add(c);
            updatingCatalogFilters=true;
            var cargo=Catalog.Loads();cargo.Insert(0,new CargoType {Id=0,Name="همهٔ مرکبات"});CargoFilterChoice.ItemsSource=cargo;CargoFilterChoice.SelectedIndex=0;
            var baskets=Catalog.Baskets();baskets.Insert(0,new Basket {Id=0,Name="همهٔ سبدها"});BasketFilterChoice.ItemsSource=baskets;BasketFilterChoice.SelectedIndex=0;
            updatingCatalogFilters=false;
            ProductCombo.ItemsSource=Catalog.Products();
            QuickBasketChoice.ItemsSource=Catalog.Baskets();
        }
        private void CargoChanged(object sender, SelectionChangedEventArgs e)
        {
            var box=(ComboBox)sender;
            if(!box.IsKeyboardFocusWithin || !(box.DataContext is InvoiceLine line) || !(box.SelectedItem is CargoType cargo))return;
            line.CargoId=cargo.Id; line.ProductName=cargo.Name; line.LossPercent=cargo.LossPercent;line.Price=cargo.Price;
            line.BasketId=null;line.BasketName="";line.TarePerBasket=0;
            line.NotifyCatalogChanged();
            RefreshTotals();
        }
        private void BasketChanged(object sender, SelectionChangedEventArgs e)
        {
            var box=(ComboBox)sender;
            if(!box.IsKeyboardFocusWithin || !(box.DataContext is InvoiceLine line) || !(box.SelectedItem is Basket basket))return;
            if(!line.CargoId.HasValue || !Catalog.IsAllowed(line.CargoId.Value,basket.Id))return;
            line.BasketId=basket.Id;line.BasketName=basket.Name;line.TarePerBasket=basket.TareKg;
            line.ProductName=basket.ProductName;
            RefreshTotals();
        }

        private static T Ancestor<T>(DependencyObject node) where T:DependencyObject
        {
            while(node!=null) { if(node is T found)return found;node=VisualTreeHelper.GetParent(node); } return null;
        }
        private DateTime issueArmedUntil;
        private void ProfessionalKeyDown(object sender,KeyEventArgs e)
        {
            if(e.Key==Key.Escape && navigationFlyout?.IsOpen==true){CloseNavigation();e.Handled=true;return;}
            if(e.Key==Key.F11){FullScreen_Click(this,new RoutedEventArgs());e.Handled=true;return;}
            if(NoticeLayer.Visibility==Visibility.Visible)return;
            var target=Keyboard.FocusedElement as DependencyObject;
            var button=Ancestor<Button>(target);
            var input=Ancestor<TextBox>(target);
            var list=Ancestor<ComboBox>(target);
            if(list!=null && list.IsDropDownOpen && (e.Key==Key.Enter || e.Key==Key.Escape))return;
            if(e.Key!=Key.Enter || button!=IssuePrintButton)issueArmedUntil=DateTime.MinValue;
            if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.None && button!=null)
            {
                e.Handled=true;
                if(e.IsRepeat || !button.IsEnabled)return;
                if(button==IssuePrintButton && DateTime.UtcNow>issueArmedUntil)
                {
                    issueArmedUntil=DateTime.UtcNow.AddSeconds(4);
                    ArchiveStatus.Text="برای صدور قطعی ظرف ۴ ثانیه دوباره Enter بزنید. لغو با Esc";
                    return;
                }
                issueArmedUntil=DateTime.MinValue;
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
                return;
            }
            if(QuickPanel.IsKeyboardFocusWithin && e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.None && input?.AcceptsReturn!=true)
            {
                e.Handled=true;
                if(!e.IsRepeat)QuickSave_Click(this,new RoutedEventArgs());
                return;
            }
            if(QuickPanel.Visibility==Visibility.Visible && Keyboard.Modifiers==ModifierKeys.Control)return;
            if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.Control && InvoiceWorkspace.IsVisible && !InlinePanel.IsVisible)
            {
                e.Handled=true;
                if(!e.IsRepeat && SaveDraftButton.IsEnabled)SaveDraft_Click(this,new RoutedEventArgs());
                return;
            }
            if(invoice==null)return;
            var mods=Keyboard.Modifiers;
            if(mods==ModifierKeys.Control)
            {
                if(e.Key==Key.S && !dashboardActive && InlinePanel.Visibility!=Visibility.Visible) { e.Handled=true;SaveDraft_Click(this,new RoutedEventArgs());return; }
                if(e.Key==Key.P && !dashboardActive && InlinePanel.Visibility!=Visibility.Visible) { e.Handled=true;Preview_Click(this,new RoutedEventArgs());return; }
                if(e.Key==Key.N) { e.Handled=true;NewInvoice_Click(this,new RoutedEventArgs());return; }
            }
            if(e.Key==Key.Escape && QuickPanel.Visibility==Visibility.Visible) { QuickPanel.Visibility=Visibility.Collapsed;e.Handled=true;return; }
            var focused=Keyboard.FocusedElement as DependencyObject;
            var grid=Ancestor<DataGrid>(focused);
            if(grid!=null && grid!=LinesGrid && grid!=PaymentsGrid)return;
            if((grid==LinesGrid || grid==PaymentsGrid) && list==null && mods==ModifierKeys.None &&
               (e.Key==Key.Up || e.Key==Key.Down || e.Key==Key.Left || e.Key==Key.Right))
            {
                bool vertical=e.Key==Key.Up || e.Key==Key.Down;
                if(!vertical && input!=null && input.SelectionLength==0 && input.Text.Length>0)return;
                var column=grid.CurrentColumn;
                int row=grid.Items.IndexOf(grid.CurrentItem);
                if(column==null || row<0)return;
                e.Handled=true;
                if(!CommitGrid(grid))return;
                if(vertical)row+=e.Key==Key.Down?1:-1;
                else
                {
                    var editable=grid.Columns.Where(c=>c.Visibility==Visibility.Visible && !c.IsReadOnly).OrderBy(c=>c.DisplayIndex).ToList();
                    int index=editable.IndexOf(column)+((e.Key==Key.Left)==(grid.FlowDirection==FlowDirection.RightToLeft)?1:-1);
                    if(index<0 || index>=editable.Count)return;
                    column=editable[index];
                }
                if(row<0 || row>=grid.Items.Count)return;
                var item=grid.Items[row];
                grid.SelectedItem=item;grid.CurrentCell=new DataGridCellInfo(item,column);grid.ScrollIntoView(item,column);
                grid.Dispatcher.BeginInvoke(new Action(()=>{grid.Focus();grid.BeginEdit();FocusEditor(grid);}),System.Windows.Threading.DispatcherPriority.Input);
                return;
            }
            if(grid==LinesGrid && e.Key==Key.Insert && mods==ModifierKeys.None)
            { e.Handled=true;if(CommitGrid(LinesGrid)){AddLine_Click(this,new RoutedEventArgs());FocusLine(invoice.Lines.Count-1,2);}return; }
            if(grid==LinesGrid && e.Key==Key.Delete && mods==ModifierKeys.None && Ancestor<TextBox>(focused)==null && Ancestor<ComboBox>(focused)==null)
            { e.Handled=true;RemoveLine_Click(this,new RoutedEventArgs());return; }
            if(e.Key==Key.Decimal && Ancestor<TextBox>(focused) is TextBox numberBox && (grid==LinesGrid || grid==PaymentsGrid || numberBox==PanelPriceBox || numberBox==PanelLossBox || numberBox==DiscountBox || numberBox==TaxRateBox || numberBox==ExtraCostBox || numberBox==QuickTare || numberBox==QuickLoss || numberBox==QuickPrice))
            {int caret=numberBox.SelectionStart;numberBox.SelectedText=".";numberBox.Select(caret+1,0);e.Handled=true;return;}
            if(e.Key==Key.Tab && grid!=null && (mods==ModifierKeys.None || mods==ModifierKeys.Shift))
            {
                if(!CommitGrid(grid))e.Handled=true;
                return;
            }
            if(e.Key!=Key.Enter || (mods!=ModifierKeys.None && mods!=ModifierKeys.Shift))return;
            if(InlinePanel.IsKeyboardFocusWithin && input==null)return;
            var combo=Ancestor<ComboBox>(focused);
            if(combo!=null && combo.IsDropDownOpen) { combo.IsDropDownOpen=false;e.Handled=true;return; }
            var text=Ancestor<TextBox>(focused);
            if(text!=null && text.AcceptsReturn)return;
            e.Handled=true;
            if(grid==LinesGrid || grid==PaymentsGrid)NavigateGrid(grid,mods==ModifierKeys.Shift);
            else (Keyboard.FocusedElement as UIElement)?.MoveFocus(new TraversalRequest(mods==ModifierKeys.Shift?FocusNavigationDirection.Previous:FocusNavigationDirection.Next));
        }
        private void NavigateGrid(DataGrid grid,bool reverse)
        {
                if(!CommitGrid(grid))return;
                var columns=grid.Columns.Where(x=>!x.IsReadOnly && x.Visibility==Visibility.Visible).OrderBy(x=>x.DisplayIndex).ToList();
                if(columns.Count==0)return;
                int row=grid.Items.IndexOf(grid.CurrentItem), col=columns.IndexOf(grid.CurrentColumn);
                int next=col+(reverse?-1:1);
                if(next>=columns.Count) { next=0;row++; }
                if(next<0) { next=columns.Count-1;row--; }
                if(row<0)return;
                if(row>=grid.Items.Count)
                {
                    if(grid==LinesGrid)
                    {
                        var last=invoice.Lines.LastOrDefault();
                        if(last==null || string.IsNullOrWhiteSpace(last.ProductName) || last.GrossWeight<=0 || last.BasketTareTotal>last.GrossWeight || !string.IsNullOrWhiteSpace(last.CalculationError))
                        { ArchiveStatus.Text="ردیف را کامل کنید؛ نوع بار، سبد مجاز و وزن معتبر لازم است.";return; }
                        AddLine_Click(this,new RoutedEventArgs());
                        next=columns.FindIndex(x=>x.SortMemberPath=="BasketCount");if(next<0)next=0;
                    }
                    else { DiscountBox.Focus();return; }
                }
                var item=grid.Items[row];grid.SelectedItem=item;grid.CurrentCell=new DataGridCellInfo(item,columns[next]);grid.ScrollIntoView(item,columns[next]);
                grid.Dispatcher.BeginInvoke(new Action(()=>{grid.Focus();grid.BeginEdit();FocusEditor(grid);}),System.Windows.Threading.DispatcherPriority.Input);
        }
        private static T FindChild<T>(DependencyObject node) where T:DependencyObject
        {
            if(node==null)return null;if(node is T match)return match;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++) {var result=FindChild<T>(VisualTreeHelper.GetChild(node,i));if(result!=null)return result;}return null;
        }
        private static void FocusEditor(DataGrid grid)
        {
            var content=grid.CurrentColumn?.GetCellContent(grid.CurrentItem);
            var combo=FindChild<ComboBox>(content);if(combo!=null){combo.Focus();return;}
            var text=FindChild<TextBox>(content);if(text!=null){text.Focus();text.SelectAll();}
        }
        private bool CommitGrid(DataGrid grid)
        {
            try
            {
                if(grid.CommitEdit(DataGridEditingUnit.Cell,true) && grid.CommitEdit(DataGridEditingUnit.Row,true))return true;
                var invalid=FindValidationError(grid);
                string detail=invalid==null?"":Validation.GetErrors(invalid).FirstOrDefault()?.ErrorContent?.ToString();
                ArchiveStatus.Text=(string.IsNullOrWhiteSpace(detail)?"مقدار واردشده معتبر نیست.":detail)+" اصلاح کنید؛ ثبت یا صدور انجام نشد.";
                if(invalid is TextBox text){text.Focus();text.SelectAll();}
                else if(invalid is UIElement element)element.Focus();
                else FocusEditor(grid);
                return false;
            }
            catch(Exception ex)
            {
                RuntimeDiagnostics.Record("grid-input",ex);
                ArchiveStatus.Text="ورودی جدول ثبت نشد: "+ex.Message+" مقدار را اصلاح کنید و دوباره تلاش کنید.";
                try{FocusEditor(grid);}catch{}
                return false;
            }
        }

        private static DependencyObject FindValidationError(DependencyObject node)
        {
            if(node==null)return null;
            if(Validation.GetHasError(node))return node;
            for(int index=0;index<VisualTreeHelper.GetChildrenCount(node);index++)
            {
                var child=FindValidationError(VisualTreeHelper.GetChild(node,index));
                if(child!=null)return child;
            }
            return null;
        }
        private void FocusLine(int row,int column)
        {
            if(row<0 || row>=LinesGrid.Items.Count)return;
            var item=LinesGrid.Items[row];LinesGrid.SelectedItem=item;LinesGrid.CurrentCell=new DataGridCellInfo(item,LinesGrid.Columns[column]);LinesGrid.ScrollIntoView(item);
            Dispatcher.BeginInvoke(new Action(()=>{LinesGrid.Focus();LinesGrid.BeginEdit();FocusEditor(LinesGrid);}),System.Windows.Threading.DispatcherPriority.Input);
        }
        private void QuickCustomer_Click(object sender,RoutedEventArgs e){if(CanEditInvoice())OpenQuick("customer");}
        private void QuickCargo_Click(object sender,RoutedEventArgs e)=>OpenQuick("cargo");
        private void QuickBasket_Click(object sender,RoutedEventArgs e)=>OpenQuick("basket");
        private void OpenQuick(string mode)
        {
            if(mode!="customer" && mode!="cargo" && mode!="basket")throw new ArgumentOutOfRangeException(nameof(mode));
            QuickRole.SelectedIndex=2;
            QuickLastName.Text="";QuickNational.Text="";QuickNameLabel.Text=mode=="customer"?"نام *":"نام تعریف";
            quickMode=mode;editingCatalogId=null;
            QuickTitle.Text=mode=="customer"?"تعریف سریع طرف حساب":mode=="cargo"?"تعریف سریع نوع مرکبات و محصول":"تعریف سریع سبد";
            QuickName.Text="";QuickCode.Text="";QuickPhone.Text="";QuickTare.Text="0";QuickLoss.Text="0";QuickPrice.Text="0";
            PhoneFields.Visibility=mode=="customer"?Visibility.Visible:Visibility.Collapsed;
            CustomerFields.Visibility=mode=="customer"?Visibility.Visible:Visibility.Collapsed;
            CargoFields.Visibility=mode=="cargo"?Visibility.Visible:Visibility.Collapsed;
            BasketFields.Visibility=mode=="basket"?Visibility.Visible:Visibility.Collapsed;
            CatalogEditChoice.Visibility=mode=="customer"?Visibility.Collapsed:Visibility.Visible;
            CatalogEditChoice.ItemsSource=mode=="cargo"?(System.Collections.IEnumerable)Catalog.LoadsForManagement():Catalog.BasketsForManagement();
            CatalogEditChoice.SelectedIndex=-1;
            QuickBasketChoice.ItemsSource=Catalog.Baskets();
            QuickBasketChoice.SelectedIndex=-1;
            QuickError.Text="";
            QuickPanel.Visibility=Visibility.Visible;
            QuickName.Focus();
        }
        private void EditCatalog_Changed(object sender,SelectionChangedEventArgs e)
        {
            if(CatalogEditChoice.SelectedItem is CargoType c)
            {
                editingCatalogId=c.Id;QuickName.Text=c.Name;
                QuickLoss.Text=c.LossPercent.ToString(System.Globalization.CultureInfo.InvariantCulture);
                QuickPrice.Text=InvoiceDocument.DisplayMoneyValue(invoice,c.Price).ToString(System.Globalization.CultureInfo.InvariantCulture);
                var existing=Catalog.Baskets(c.Id).FirstOrDefault();
                if(existing!=null)QuickBasketChoice.SelectedItem=Catalog.Baskets().FirstOrDefault(item=>item.Id==existing.Id);
            }
            if(CatalogEditChoice.SelectedItem is Basket b)
            {
                editingCatalogId=b.Id;QuickName.Text=b.Name;
                QuickTare.Text=b.TareKg.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        private decimal QuickNumber(TextBox box)
        {
            if(!LocalizedNumberParser.TryParseDecimal(box.Text,out decimal x))throw new ArgumentException("عدد معتبر با ارقام فارسی یا لاتین وارد کنید.");return x;
        }
        private void QuickSave_Click(object sender,RoutedEventArgs e)
        {
            try
            {
                if(string.IsNullOrWhiteSpace(QuickName.Text))throw new ArgumentException("نام الزامی است.");
                if(quickMode=="customer")
                {
                    var code=AccountService.Save(QuickName.Text,QuickLastName.Text,QuickPhone.Text,QuickNational.Text);
                    LoadCustomers();CustomerCombo.SelectedItem=customers.First(x=>x.Code==code);

                }
                else if(quickMode=="basket")Catalog.SaveBasket(QuickName.Text,QuickNumber(QuickTare),editingCatalogId);
                else
                {
                    if(!(QuickBasketChoice.SelectedItem is Basket basket))throw new ArgumentException("سبد مجاز را انتخاب کنید؛ ابتدا سبد را مستقل تعریف کنید.");
                    Catalog.SaveCargoWithBasket(QuickName.Text,QuickNumber(QuickLoss),FinancialLedgerService.ConvertDisplayToRial(QuickNumber(QuickPrice),InvoiceDocument.DisplayCurrencyCode(),DateTime.Today),basket.Id,editingCatalogId);
                }
                ReloadCatalog();QuickPanel.Visibility=Visibility.Collapsed;ArchiveStatus.Text="اطلاعات پایه ذخیره شد؛ snapshot ردیف‌های قبلی تغییر نکرد.";
            }
            catch(Exception ex){QuickError.Text="ذخیره انجام نشد: "+ex.Message;}
        }
        private void QuickClose_Click(object sender,RoutedEventArgs e)=>QuickPanel.Visibility=Visibility.Collapsed;
    }
}


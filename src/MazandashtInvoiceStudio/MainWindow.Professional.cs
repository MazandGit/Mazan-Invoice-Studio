using System;
using System.Collections.Generic;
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
        private List<CatalogProduct> catalogProducts = new List<CatalogProduct>();
        private string quickMode;
        private int? editingCatalogId;
        private Customer matchedQuickAccount;
        private ContactDirectoryRecord matchedQuickDirectoryContact;
        private string matchedQuickLookupName = "";
        private string matchedQuickLookupPhone = "";
        private bool quickAccountContactConflict;
        private bool restoringQuickContact;
        private bool handlingInvoiceBasketQuickAdd;

        private void ReloadCatalog()
        {
            ActiveCatalogSnapshot snapshot = Catalog.ReadActiveSnapshot();
            catalogProducts = snapshot.Products;
            CargoItems.Clear();
            foreach (CargoType cargoItem in snapshot.Loads) CargoItems.Add(cargoItem);

            updatingCatalogFilters = true;
            try
            {
                var cargoChoices = new List<CargoType>(snapshot.Loads);
                cargoChoices.Insert(0, new CargoType { Id = 0, Name = "همهٔ مرکبات" });
                CargoFilterChoice.ItemsSource = cargoChoices;
                CargoFilterChoice.SelectedIndex = 0;

                var basketChoices = new List<Basket>(snapshot.Baskets);
                basketChoices.Insert(0, new Basket { Id = 0, Name = "همهٔ سبدها" });
                BasketFilterChoice.ItemsSource = basketChoices;
                BasketFilterChoice.SelectedIndex = 0;

                QuickBasketChoice.ItemsSource = QuickAddItems.WithOption(snapshot.Baskets, QuickAddItems.CanAdd(QuickAddEntity.Basket));
            }
            finally { updatingCatalogFilters = false; }

            LinesGrid.Tag = QuickAddItems.WithOption(catalogProducts, QuickAddItems.CanAdd(QuickAddEntity.Product));
            SetProductComboItems(catalogProducts);
        }
        private void CargoChanged(object sender, SelectionChangedEventArgs e)
        {
            var box=(ComboBox)sender;
            if(!box.IsKeyboardFocusWithin || !(box.DataContext is InvoiceLine line) || !(box.SelectedItem is CargoType cargo))return;
            if(line.CargoId.HasValue && line.CargoId.Value!=cargo.Id)line.GradeSnapshot="";
            line.CargoId=cargo.Id;line.CargoNameSnapshot=cargo.Name;line.ProductName=cargo.Name;line.LossPercent=cargo.LossPercent;line.Price=cargo.Price;
            line.BasketId=null;line.BasketName="";line.TarePerBasket=0;
            line.NotifyCatalogChanged();
            RefreshTotals();
        }
        private void BasketChanged(object sender, SelectionChangedEventArgs e)
        {
            var box=(ComboBox)sender;
            if(!box.IsKeyboardFocusWithin || !(box.DataContext is InvoiceLine line))return;
            if(QuickAddItems.IsChoice(box.SelectedItem))
            {
                QuickAddBasketForInvoiceLine(box,line,e);
                return;
            }
            if(!(box.SelectedItem is Basket basket) || !line.CargoId.HasValue || !Catalog.IsAllowed(line.CargoId.Value,basket.Id))return;
            line.BasketId=basket.Id;line.BasketName=basket.Name;line.TarePerBasket=basket.TareKg;
            line.ProductName=basket.ProductName;
            RefreshTotals();
        }

        private void QuickAddBasketForInvoiceLine(ComboBox box,InvoiceLine line,SelectionChangedEventArgs e)
        {
            if(handlingInvoiceBasketQuickAdd)return;
            Basket previous=e.RemovedItems.Cast<object>().OfType<Basket>().FirstOrDefault();
            if(!line.CargoId.HasValue)
            {
                RestoreInvoiceBasketChoice(box,line,previous);
                ArchiveStatus.Text="برای افزودن سریع سبد، ابتدا نوع مرکبات ردیف را انتخاب کنید.";
                return;
            }
            handlingInvoiceBasketQuickAdd=true;
            try
            {
                QuickAddResult result=QuickAddItems.Show(this,QuickAddEntity.Basket,linkBasketToCargoId:line.CargoId.Value);
                if(!(result?.Item is Basket created))
                {
                    RestoreInvoiceBasketChoice(box,line,previous);
                    return;
                }
                ReloadCatalog();
                line.NotifyCatalogChanged();
                CatalogProduct product=catalogProducts.FirstOrDefault(item=>item.CargoId==line.CargoId.Value && item.BasketId==created.Id);
                if(product!=null)ApplyCatalogProduct(line,product);
                else
                {
                    line.BasketId=created.Id;line.BasketName=created.Name;line.TarePerBasket=created.TareKg;
                    line.ProductName=created.Name;line.NotifyCatalogChanged();
                }
                box.Dispatcher.BeginInvoke(new Action(() =>
                {
                    Basket selected=box.Items.Cast<object>().OfType<Basket>().FirstOrDefault(item=>item.Id==created.Id);
                    if(selected!=null)box.SelectedItem=selected;
                    RefreshTotals();
                }),System.Windows.Threading.DispatcherPriority.DataBind);
            }
            catch(Exception ex)
            {
                RestoreInvoiceBasketChoice(box,line,previous);
                ArchiveStatus.Text="افزودن سبد انجام نشد: "+ex.Message;
            }
            finally {handlingInvoiceBasketQuickAdd=false;}
        }

        private void RestoreInvoiceBasketChoice(ComboBox box,InvoiceLine line,Basket previous)
        {
            box.SelectedItem=previous;
            if(previous==null)
            {
                line.BasketId=null;line.BasketName="";line.TarePerBasket=0m;
            }
            else
            {
                line.BasketId=previous.Id;line.BasketName=previous.Name;line.TarePerBasket=previous.TareKg;
                if(!string.IsNullOrWhiteSpace(previous.ProductName))line.ProductName=previous.ProductName;
            }
            line.NotifyCatalogChanged();
        }

        private static T Ancestor<T>(DependencyObject node) where T:DependencyObject
        {
            while(node!=null) { if(node is T found)return found;node=VisualTreeHelper.GetParent(node); } return null;
        }
        private void ProfessionalKeyDown(object sender,KeyEventArgs e)
        {
            if(e.Key==Key.Escape && InvoiceControls?.Visibility==Visibility.Visible && !(Keyboard.FocusedElement is ComboBox openCombo && openCombo.IsDropDownOpen))
            {CloseInvoiceTools_Click(this,new RoutedEventArgs());e.Handled=true;return;}
            if(e.Key==Key.F11){FullScreen_Click(this,new RoutedEventArgs());e.Handled=true;return;}
            if(NoticeLayer.Visibility==Visibility.Visible){if(e.Key==Key.Enter)e.Handled=true;return;}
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
            if(grid==LinesGrid && e.Key==Key.Insert && mods==ModifierKeys.None)
            { e.Handled=true;if(CommitGrid(LinesGrid)){AddLine_Click(this,new RoutedEventArgs());FocusLine(invoice.Lines.Count-1,2);}return; }
            if(grid==LinesGrid && e.Key==Key.Delete && mods==ModifierKeys.None && Ancestor<TextBox>(focused)==null && Ancestor<ComboBox>(focused)==null)
            { e.Handled=true;RemoveLine_Click(this,new RoutedEventArgs());return; }
            if(e.Key==Key.Decimal && Ancestor<TextBox>(focused) is TextBox numberBox && (grid==LinesGrid || grid==PaymentsGrid || numberBox==PanelPriceBox || numberBox==PanelLossBox || numberBox==DiscountBox || numberBox==TaxRateBox || numberBox==ExtraCostBox || numberBox==QuickTare || numberBox==QuickLoss || numberBox==QuickPrice))
            {int caret=numberBox.SelectionStart;numberBox.SelectedText=".";numberBox.Select(caret+1,0);e.Handled=true;return;}
            if(e.Key!=Key.Enter || (mods!=ModifierKeys.None && mods!=ModifierKeys.Shift))return;
            var combo=Ancestor<ComboBox>(focused);
            if(combo!=null && combo.IsDropDownOpen) { combo.IsDropDownOpen=false;e.Handled=true;return; }
            var text=Ancestor<TextBox>(focused);
            if(text!=null && text.AcceptsReturn)return;
            e.Handled=true; // No button, including issue/save, is activated by Enter.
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
        private void QuickCustomer_Click(object sender,RoutedEventArgs e)
        {
            if (!CanEditInvoice()) return;
            if (!QuickAddItems.CanAdd(QuickAddEntity.Account)) { UiNotice.Show("برای افزودن طرف حساب مجوز مدیریت حساب‌ها لازم است.", "دسترسی محدود"); return; }
            OpenQuick("customer");
        }
        private void QuickCargo_Click(object sender,RoutedEventArgs e)
        {
            if (!QuickAddItems.CanAdd(QuickAddEntity.Cargo)) { UiNotice.Show("برای افزودن مرکبات مجوز مدیریت اطلاعات پایه لازم است.", "دسترسی محدود"); return; }
            OpenQuick("cargo");
        }
        private void QuickBasket_Click(object sender,RoutedEventArgs e)
        {
            if (!QuickAddItems.CanAdd(QuickAddEntity.Basket)) { UiNotice.Show("برای افزودن سبد مجوز مدیریت اطلاعات پایه لازم است.", "دسترسی محدود"); return; }
            OpenQuick("basket");
        }
        private void OpenQuick(string mode)
        {
            if(mode!="customer" && mode!="cargo" && mode!="basket")throw new ArgumentOutOfRangeException(nameof(mode));
            if(InvoiceControls?.Visibility==Visibility.Visible)CloseInvoiceTools_Click(this,new RoutedEventArgs());
            QuickRole.SelectedIndex=2;
            QuickLastName.Text="";QuickNational.Text="";QuickNameLabel.Text=mode=="customer"?"نام *":"نام تعریف";
            quickMode=mode;editingCatalogId=null;ClearQuickAccountMatch();quickAccountContactConflict=false;
            QuickTitle.Text=mode=="customer"?"تعریف سریع طرف حساب":mode=="cargo"?"تعریف سریع نوع مرکبات و محصول":"تعریف سریع سبد";
            QuickName.Text="";QuickCode.Text="";QuickPhone.Text="";QuickNational.Text="";QuickEmail.Text="";QuickAddress.Text="";QuickDetails.Text="";QuickTare.Text="0";QuickLoss.Text="0";QuickPrice.Text="0";
            PhoneFields.Visibility=mode=="customer"?Visibility.Visible:Visibility.Collapsed;
            CustomerFields.Visibility=mode=="customer"?Visibility.Visible:Visibility.Collapsed;
            CargoFields.Visibility=mode=="cargo"?Visibility.Visible:Visibility.Collapsed;
            BasketFields.Visibility=mode=="basket"?Visibility.Visible:Visibility.Collapsed;
            CatalogEditChoice.Visibility=mode=="customer"?Visibility.Collapsed:Visibility.Visible;
            CatalogEditChoice.ItemsSource=mode=="cargo"?(System.Collections.IEnumerable)Catalog.LoadsForManagement():Catalog.BasketsForManagement();
            CatalogEditChoice.SelectedIndex=-1;
            QuickBasketChoice.ItemsSource=QuickAddItems.WithOption(Catalog.Baskets(),QuickAddItems.CanAdd(QuickAddEntity.Basket));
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
                QuickPrice.Text=c.Price.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var existing=Catalog.Baskets(c.Id).FirstOrDefault();
                if(existing!=null)QuickBasketChoice.SelectedItem=QuickBasketChoice.Items.Cast<object>().OfType<Basket>().FirstOrDefault(item=>item.Id==existing.Id);
            }
            if(CatalogEditChoice.SelectedItem is Basket b)
            {
                editingCatalogId=b.Id;QuickName.Text=b.Name;
                QuickTare.Text=b.TareKg.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        private void QuickBasketChoice_SelectionChanged(object sender,SelectionChangedEventArgs e)
        {
            if (!QuickAddItems.IsChoice(QuickBasketChoice.SelectedItem)) return;
            Basket previous=e.RemovedItems.Cast<object>().OfType<Basket>().FirstOrDefault();
            try
            {
                QuickAddResult result=QuickAddItems.Show(this,QuickAddEntity.Basket);
                QuickBasketChoice.ItemsSource=QuickAddItems.WithOption(Catalog.Baskets(),QuickAddItems.CanAdd(QuickAddEntity.Basket));
                int? selectedId=result?.Id??previous?.Id;
                QuickBasketChoice.SelectedItem=selectedId.HasValue
                    ?QuickBasketChoice.Items.Cast<object>().OfType<Basket>().FirstOrDefault(item=>item.Id==selectedId.Value)
                    :null;
            }
            catch(Exception ex)
            {
                QuickBasketChoice.SelectedItem=previous==null?null:QuickBasketChoice.Items.Cast<object>().OfType<Basket>().FirstOrDefault(item=>item.Id==previous.Id);
                QuickError.Text="افزودن سبد انجام نشد: "+ex.Message;
            }
        }

        private void QuickAccountContact_LostFocus(object sender, RoutedEventArgs e)
        {
            if (quickMode != "customer" || restoringQuickContact) return;
            string fullName = CurrentQuickAccountName();
            string phone = QuickPhone?.Text ?? "";
            if (matchedQuickAccount != null || matchedQuickDirectoryContact != null)
            {
                if (string.Equals(fullName, matchedQuickLookupName, StringComparison.OrdinalIgnoreCase) &&
                    AccountService.PhonesEqual(phone, matchedQuickLookupPhone)) return;
                ClearQuickAccountMatch();
            }
            quickAccountContactConflict = false;
            QuickError.Text = "";
            if (string.IsNullOrWhiteSpace(fullName) && string.IsNullOrWhiteSpace(phone))
            {
                ClearQuickAccountMatch();
                return;
            }

            try
            {
                Customer match = AccountService.FindByPhoneOrName(fullName, phone);
                if (match != null)
                {
                    if (!string.IsNullOrWhiteSpace(fullName) &&
                        !string.Equals(fullName, match.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        quickAccountContactConflict = true;
                        QuickError.Text = "این شماره در دفتر برای «" + match.Name + "» ثبت شده است؛ نام و شماره را با هم بازبینی کنید.";
                        return;
                    }
                    RestoreQuickAccount(match, phone);
                    return;
                }

                ContactDirectoryRecord contact = ContactDirectoryService.FindByPhoneOrName(fullName, phone);
                if (contact == null)
                {
                    ClearQuickAccountMatch();
                    return;
                }
                if (string.Equals(contact.SourceType, "account", StringComparison.Ordinal) ||
                    (!string.IsNullOrWhiteSpace(fullName) &&
                     !string.Equals(fullName, contact.DisplayName, StringComparison.OrdinalIgnoreCase) &&
                     !contact.DisplayName.StartsWith(fullName + " ", StringComparison.OrdinalIgnoreCase)))
                {
                    quickAccountContactConflict = true;
                    QuickError.Text = "این شماره یا نام در دفتر برای «" + contact.DisplayName + "» ثبت شده است؛ نام و شماره را با هم بازبینی کنید.";
                    return;
                }

                restoringQuickContact = true;
                try
                {
                    matchedQuickAccount = null;
                    matchedQuickDirectoryContact = contact;
                    string[] contactParts = (contact.DisplayName ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    QuickName.Text = contactParts.Length > 1
                        ? string.Join(" ", contactParts.Take(contactParts.Length - 1)) : contact.DisplayName ?? "";
                    QuickLastName.Text = contactParts.Length > 1 ? contactParts[contactParts.Length - 1] : "";
                    if (string.IsNullOrWhiteSpace(phone) || AccountService.PhonesEqual(phone, contact.Phone))
                        QuickPhone.Text = contact.Phone ?? "";
                    SetQuickAccountFieldIfBlank(QuickNational, contact.NationalId);
                    SetQuickAccountFieldIfBlank(QuickEmail, contact.Email);
                    SetQuickAccountFieldIfBlank(QuickAddress, contact.Address);
                    SetQuickAccountFieldIfBlank(QuickDetails, contact.Details);
                    QuickCode.Text = "";
                    RememberQuickAccountMatch();
                    QuickError.Text = "اطلاعات تماس «" + contact.DisplayName + "» از دفتر بازیابی شد؛ با ذخیره، حساب خرید/فروش ساخته می‌شود.";
                }
                finally { restoringQuickContact = false; }
            }
            catch (Exception ex)
            {
                ClearQuickAccountMatch();
                quickAccountContactConflict = true;
                QuickError.Text = "بازیابی اطلاعات تماس انجام نشد: " + ex.Message;
            }
        }

        private void RestoreQuickAccount(Customer match, string enteredPhone)
        {
            restoringQuickContact = true;
            try
            {
                matchedQuickAccount = match;
                matchedQuickDirectoryContact = null;
                bool hasStructuredName = !string.IsNullOrWhiteSpace(match.FirstName) || !string.IsNullOrWhiteSpace(match.LastName);
                QuickName.Text = hasStructuredName ? match.FirstName ?? "" : "";
                QuickLastName.Text = hasStructuredName ? match.LastName ?? "" : "";
                if (string.IsNullOrWhiteSpace(enteredPhone) || AccountService.PhonesEqual(enteredPhone, match.Phone))
                    QuickPhone.Text = match.Phone ?? "";
                SetQuickAccountFieldIfBlank(QuickNational, match.NationalId);
                SetQuickAccountFieldIfBlank(QuickEmail, match.Email);
                SetQuickAccountFieldIfBlank(QuickAddress, match.Address);
                SetQuickAccountFieldIfBlank(QuickDetails, match.Details);
                QuickCode.Text = match.Code ?? "";
                string role = match.PartyRole ?? "نامشخص";
                if (QuickRole.Items.Cast<ComboBoxItem>().Any(item => string.Equals(Convert.ToString(item.Content), role, StringComparison.Ordinal)))
                    QuickRole.SelectedItem = QuickRole.Items.Cast<ComboBoxItem>().First(item => string.Equals(Convert.ToString(item.Content), role, StringComparison.Ordinal));
                RememberQuickAccountMatch();
                QuickError.Text = hasStructuredName
                    ? "اطلاعات حساب «" + match.Name + "» بازیابی شد؛ ذخیره، همان حساب را به‌روزرسانی می‌کند."
                    : "اطلاعات حساب «" + match.Name + "» بازیابی شد؛ نام قبلی حفظ می‌شود و مشخصات تکمیلی قابل ویرایش است.";
            }
            finally { restoringQuickContact = false; }
        }

        private string CurrentQuickAccountName() => ((QuickName?.Text ?? "").Trim() + " " +
            (QuickLastName?.Text ?? "").Trim()).Trim();

        private void RememberQuickAccountMatch()
        {
            matchedQuickLookupName = CurrentQuickAccountName();
            matchedQuickLookupPhone = QuickPhone?.Text ?? "";
        }

        private static void SetQuickAccountFieldIfBlank(TextBox box, string value)
        {
            if (box != null && string.IsNullOrWhiteSpace(box.Text)) box.Text = value ?? "";
        }

        private static void ClearQuickAccountFieldIfUnchanged(TextBox box, string previousValue)
        {
            if (box != null && string.Equals(box.Text ?? "", previousValue ?? "", StringComparison.Ordinal)) box.Clear();
        }

        private void ClearQuickAccountMatch()
        {
            Customer oldAccount = matchedQuickAccount;
            ContactDirectoryRecord oldContact = matchedQuickDirectoryContact;
            if (oldAccount != null || oldContact != null)
            {
                ClearQuickAccountFieldIfUnchanged(QuickNational, oldAccount?.NationalId ?? oldContact?.NationalId);
                ClearQuickAccountFieldIfUnchanged(QuickEmail, oldAccount?.Email ?? oldContact?.Email);
                ClearQuickAccountFieldIfUnchanged(QuickAddress, oldAccount?.Address ?? oldContact?.Address);
                ClearQuickAccountFieldIfUnchanged(QuickDetails, oldAccount?.Details ?? oldContact?.Details);
                if (oldAccount != null)
                {
                    ClearQuickAccountFieldIfUnchanged(QuickCode, oldAccount.Code);
                    string oldRole = oldAccount.PartyRole ?? "نامشخص";
                    string currentRole = Convert.ToString((QuickRole?.SelectedItem as ComboBoxItem)?.Content,
                        System.Globalization.CultureInfo.InvariantCulture);
                    if (string.Equals(currentRole, oldRole, StringComparison.Ordinal)) QuickRole.SelectedIndex = 2;
                }
            }
            matchedQuickAccount = null;
            matchedQuickDirectoryContact = null;
            matchedQuickLookupName = "";
            matchedQuickLookupPhone = "";
        }

        private decimal QuickNumber(TextBox box)
        {
            if(!LocalizedNumberParser.TryParseDecimal(box.Text,out decimal x))throw new ArgumentException("عدد معتبر با ارقام فارسی یا لاتین وارد کنید.");return x;
        }
        private void QuickSave_Click(object sender,RoutedEventArgs e)
        {
            try
            {
                if(quickMode!="customer" && string.IsNullOrWhiteSpace(QuickName.Text))throw new ArgumentException("نام الزامی است.");
                if(quickMode=="customer")
                {
                    UserSecurityService.Demand(AppPermission.ManageAccounts);
                    QuickAccountContact_LostFocus(this,new RoutedEventArgs());
                    if(quickAccountContactConflict)throw new ArgumentException(QuickError.Text);
                    bool preservingLegacyName = matchedQuickAccount != null &&
                        string.IsNullOrWhiteSpace(matchedQuickAccount.FirstName) &&
                        string.IsNullOrWhiteSpace(matchedQuickAccount.LastName) &&
                        string.IsNullOrWhiteSpace(QuickName.Text) && string.IsNullOrWhiteSpace(QuickLastName.Text);
                    if(string.IsNullOrWhiteSpace(QuickName.Text) && !preservingLegacyName)
                        throw new ArgumentException("نام الزامی است.");
                    string role=Convert.ToString((QuickRole.SelectedItem as ComboBoxItem)?.Content,System.Globalization.CultureInfo.InvariantCulture)??"هر دو";
                    var code=AccountService.Save(QuickName.Text,QuickLastName.Text,QuickPhone.Text,QuickNational.Text,
                        matchedQuickAccount?.Id ?? 0, role, QuickAddress.Text, QuickDetails.Text,
                        matchedQuickAccount?.Name, QuickEmail.Text);
                    LoadCustomers();CustomerCombo.SelectedItem=customers.First(x=>x.Code==code);

                }
                else if(quickMode=="basket")
                {
                    UserSecurityService.Demand(AppPermission.ManageCatalog);
                    Catalog.SaveBasket(QuickName.Text,QuickNumber(QuickTare),editingCatalogId);
                }
                else
                {
                    UserSecurityService.Demand(AppPermission.ManageCatalog);
                    if(!(QuickBasketChoice.SelectedItem is Basket basket))throw new ArgumentException("سبد مجاز را انتخاب کنید؛ ابتدا سبد را مستقل تعریف کنید.");
                    Catalog.SaveCargoWithBasket(QuickName.Text,QuickNumber(QuickLoss),QuickNumber(QuickPrice),basket.Id,editingCatalogId);
                }
                ReloadCatalog();QuickPanel.Visibility=Visibility.Collapsed;ArchiveStatus.Text="اطلاعات پایه ذخیره شد؛ snapshot ردیف‌های قبلی تغییر نکرد.";
            }
            catch(Exception ex){QuickError.Text="ذخیره انجام نشد: "+ex.Message;}
        }
        private void QuickClose_Click(object sender,RoutedEventArgs e)=>QuickPanel.Visibility=Visibility.Collapsed;
    }
}

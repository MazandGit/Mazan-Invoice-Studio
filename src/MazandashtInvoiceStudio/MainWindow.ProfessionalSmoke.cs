using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        internal void RunProfessionalSmokeTest()
        {
            int b=Catalog.SaveBasket("UI smoke basket",0.5m);
            int c=Catalog.SaveCargo("UI smoke cargo",2m,1000m);
            Catalog.AllowBasket(c,b);
            int alternateBasket=Catalog.SaveBasket("UI smoke alternate basket",0.75m);
            Catalog.AllowBasket(c,alternateBasket);
            Catalog.SaveProductCombination(c,alternateBasket,"UI smoke alternate product");
            ReloadCatalog();
            if(!CargoItems.Any(item=>item.Id==c) || !catalogProducts.Any(item=>item.CargoId==c && item.BasketId==b) ||
                !QuickBasketChoice.Items.Cast<object>().OfType<Basket>().Any(item=>item.Id==b))
                throw new InvalidOperationException("The single active-catalog snapshot did not populate the invoice selectors consistently.");
            var first=invoice.Lines[0];
            var primaryProduct=ProductCombo.Items.Cast<object>().OfType<CatalogProduct>().Single(p=>p.CargoId==c && p.BasketId==b);
            SetProductComboSelection(primaryProduct);
            AddSelectedProduct_Click(this,new RoutedEventArgs());Pump();
            FocusLine(0,0);Pump();
            var rowProductCombo=FindChild<ComboBox>(LinesGrid.Columns[0].GetCellContent(first));
            if(rowProductCombo==null || !rowProductCombo.IsEditable || !rowProductCombo.IsTextSearchEnabled ||
                !rowProductCombo.Items.Cast<object>().OfType<CatalogProduct>().Any(p=>p.CargoId==c && p.BasketId==alternateBasket))
                throw new InvalidOperationException("Invoice row product dropdown is not editable or does not list active catalog combinations.");
            rowProductCombo.SelectedItem=rowProductCombo.Items.Cast<object>().OfType<CatalogProduct>().Single(p=>p.CargoId==c && p.BasketId==alternateBasket);
            Pump();
            if(first.ProductName!="UI smoke alternate product" || first.CargoId!=c || first.BasketId!=alternateBasket ||
                first.BasketName!="UI smoke alternate basket" || first.TarePerBasket!=0.75m)
                throw new InvalidOperationException("Changing the invoice-row product dropdown did not refresh that row's catalog snapshot.");
            if(!CommitGrid(LinesGrid))throw new InvalidOperationException("Invoice row product dropdown did not commit.");
            FocusLine(0,0);Pump();
            rowProductCombo=FindChild<ComboBox>(LinesGrid.Columns[0].GetCellContent(first));
            rowProductCombo.SelectedItem=rowProductCombo.Items.Cast<object>().OfType<CatalogProduct>().Single(p=>p.CargoId==c && p.BasketId==b);
            Pump();
            if(first.ProductName!=primaryProduct.Name || first.BasketId!=b || first.TarePerBasket!=0.5m)
                throw new InvalidOperationException("Changing the invoice-row product dropdown back did not restore its catalog snapshot.");
            var nameEditor=FindChild<TextBox>(rowProductCombo);
            if(nameEditor==null || !nameEditor.IsKeyboardFocusWithin)throw new InvalidOperationException("Editable invoice-row product name did not receive focus.");
            nameEditor.Text="تامسون ممتاز — نام دلخواه کاربر";RaiseKey(Key.Enter);Pump();
            if(first.ProductName!="تامسون ممتاز — نام دلخواه کاربر" || first.CargoId!=c || first.BasketId!=b || first.TarePerBasket!=0.5m)
                throw new InvalidOperationException("User display name changed catalog identity or was not saved.");
            first.BasketCount=10;first.GrossWeight=100;
            FocusLine(0,2);Pump();
            RaiseKey(Key.Enter);Pump();
            if(LinesGrid.CurrentColumn!=LinesGrid.Columns[3])throw new InvalidOperationException("UI Enter did not move from basket count to gross weight.");
            NavigateGrid(LinesGrid,true);Pump();
            if(LinesGrid.CurrentColumn!=LinesGrid.Columns[2])throw new InvalidOperationException("Reverse navigation did not return to basket count.");
            FocusLine(0,7);Pump();RaiseKey(Key.Enter);Pump();
            if(invoice.Lines.Count!=2 || invoice.Lines[1].GrossWeight!=0 || invoice.Lines[1].BasketCount!=0 || invoice.Lines[1].TarePerBasket!=0.5m || invoice.Lines[1].CargoId!=c || invoice.Lines[1].BasketId!=b)
                throw new InvalidOperationException("UI Enter did not create an empty-quantity reference copy.");
            if(invoice.Status!="پیش‌نویس")throw new InvalidOperationException("Enter unexpectedly issued invoice.");
            var copy=invoice.Lines[1];copy.BasketCount=2;copy.GrossWeight=20;
            FocusLine(1,2);Pump();RaiseKey(Key.Insert);Pump();
            if(invoice.Lines.Count!=3 || invoice.Lines[2].GrossWeight!=0 || invoice.Lines[2].BasketCount!=0)throw new InvalidOperationException("Insert reference row failed.");
            invoice.Lines.RemoveAt(2);
            var contextItems = LinesGrid.ContextMenu?.Items.OfType<MenuItem>().ToArray();
            if (contextItems == null || contextItems.Length < 3) throw new InvalidOperationException("Invoice row context menu is missing row actions.");
            first.GradeSnapshot="درجهٔ ممتاز";
            LinesGrid.SelectedItem = first;
            LinesGrid.CurrentCell = new DataGridCellInfo(first, LinesGrid.Columns[0]);
            DuplicateLine_Click(this, new RoutedEventArgs()); Pump();
            if (invoice.Lines.Count != 3 || invoice.Lines[1].ProductName != first.ProductName ||
                invoice.Lines[1].CargoNameSnapshot != first.CargoNameSnapshot || invoice.Lines[1].GradeSnapshot != first.GradeSnapshot)
                throw new InvalidOperationException("Right-click duplicate did not copy the selected row and explicit grade snapshot.");
            ClearLine_Click(this, new RoutedEventArgs()); Pump();
            if (!string.IsNullOrWhiteSpace(invoice.Lines[1].ProductName) || invoice.Lines[1].GrossWeight != 0m ||
                !string.IsNullOrWhiteSpace(invoice.Lines[1].CargoNameSnapshot) || !string.IsNullOrWhiteSpace(invoice.Lines[1].GradeSnapshot))
                throw new InvalidOperationException("Right-click clear did not reset the product-type and grade snapshots.");
            invoice.Lines.RemoveAt(1);
            if (InvoiceRowsCard.FindName("AddProductButton") != null || InvoiceRowsCard.FindName("SimilarButton") != null || InvoiceRowsCard.FindName("RemoveLineButton") != null)
                throw new InvalidOperationException("Row toolbar still exposes add/remove buttons.");
            IssuePrintButton.Focus();Pump();RaiseKey(Key.Enter);Pump();
            if(invoice.Status!="پیش‌نویس")throw new InvalidOperationException("Enter activated issue button.");
            Catalog.SaveBasket("UI smoke basket",0.9m,b);
            if(first.TarePerBasket!=0.5m || copy.TarePerBasket!=0.5m)throw new InvalidOperationException("Catalog edit altered snapshots.");
            Database.SaveInvoice(invoice);
            var stored=Database.LoadInvoiceByUid(invoice.Uid);
            if(stored.Lines[0].BasketId!=b || stored.Lines[0].TarePerBasket!=0.5m || stored.Lines[0].RoundingStep!=0m ||
                stored.Lines[0].CargoNameSnapshot!="UI smoke cargo" || stored.Lines[0].GradeSnapshot!="درجهٔ ممتاز")
                throw new InvalidOperationException("Catalog, grade or rounding snapshot roundtrip failed.");
            string quickContactCode=AccountService.Save("پویان","آزمون فرم اصلی","09121112234","",role:"هر دو",
                address:"نشانی فرم اصلی",details:"جزئیات فرم اصلی",email:"main-quick@example.com");
            OpenQuick("customer");Pump();
            if(QuickPanel.Visibility!=Visibility.Visible || CustomerFields.Visibility!=Visibility.Visible)throw new InvalidOperationException("Inline quick panel not visible.");
            QuickName.Text="پویان";QuickLastName.Text="آزمون فرم اصلی";QuickPhone.Text="۰۹۱۲۱۱۱۲۲۳۴";
            QuickAccountContact_LostFocus(this,new RoutedEventArgs());
            if(matchedQuickAccount?.Code!=quickContactCode || QuickEmail.Text!="main-quick@example.com" ||
                QuickAddress.Text!="نشانی فرم اصلی" || QuickDetails.Text!="جزئیات فرم اصلی")
                throw new InvalidOperationException("The main quick-add form did not restore a matched account's supplemental fields.");
            QuickDetails.Text="جزئیات ویرایش‌شده از فرم اصلی";
            QuickSave_Click(this,new RoutedEventArgs());
            Customer savedQuickAccount=AccountService.FindByPhoneOrName("پویان آزمون فرم اصلی","09121112234");
            if(savedQuickAccount?.Code!=quickContactCode || savedQuickAccount.Details!="جزئیات ویرایش‌شده از فرم اصلی")
                throw new InvalidOperationException("The main quick-add form did not update the same matched account.");
            OpenQuick("customer");
            QuickName.Text="پویان";QuickLastName.Text="آزمون فرم اصلی";QuickPhone.Text="09121112234";
            QuickAccountContact_LostFocus(this,new RoutedEventArgs());
            QuickName.Text="نام تازه";QuickLastName.Text="بدون تطبیق";QuickPhone.Text="09120001112";
            QuickAccountContact_LostFocus(this,new RoutedEventArgs());
            if(matchedQuickAccount!=null || matchedQuickDirectoryContact!=null)
                throw new InvalidOperationException("Changing the main quick-add identity to an unmatched contact retained its prior account id.");
            new MazandashtInvoiceStudio.Views.QuickAddWindow(QuickAddEntity.Account).RunAccountContactSmoke();
            QuickPanel.Visibility=Visibility.Collapsed;
            OpenQuick("basket");Pump();
            if(QuickPanel.Visibility!=Visibility.Visible || BasketFields.Visibility!=Visibility.Visible || PhoneFields.Visibility!=Visibility.Collapsed)
                throw new InvalidOperationException("Inline quick basket definition panel failed.");
            QuickPanel.Visibility=Visibility.Collapsed;
            OpenQuick("cargo");Pump();
            if(QuickPanel.Visibility!=Visibility.Visible || CargoFields.Visibility!=Visibility.Visible || QuickBasketChoice.Items.Count==0)
                throw new InvalidOperationException("Inline quick citrus/product definition panel failed.");
            QuickPanel.Visibility=Visibility.Collapsed;
            int namedBasket=Catalog.SaveBasket("Named quick-add basket",0.625m);
            Catalog.SaveProductCombination(c,namedBasket,"محصول انتخابی آزمون");ReloadCatalog();
            int beforeAdd=invoice.Lines.Count;
            SetProductComboSelection(ProductCombo.Items.Cast<object>().OfType<CatalogProduct>().Single(p=>p.CargoId==c && p.BasketId==namedBasket));
            AddSelectedProduct_Click(this,new RoutedEventArgs());Pump();
            var namedLine=invoice.Lines.Last();
            if(invoice.Lines.Count!=beforeAdd+1 || namedLine.ProductName!="محصول انتخابی آزمون" || namedLine.BasketId!=namedBasket || namedLine.TarePerBasket!=0.625m)
                throw new InvalidOperationException("Quick-add did not preserve the explicitly selected named product and basket.");
            invoice.Lines.Remove(namedLine);
            Products_Click(this,new RoutedEventArgs());Pump();
            var productHub=(TabControl)InlineContent.Content;
            var productTabs=(TabControl)((TabItem)productHub.Items[0]).Content;
            if(productTabs.SelectedIndex!=3)throw new InvalidOperationException("Product management button opened the legacy quick cargo form.");
            InlineClose_Click(this,new RoutedEventArgs());
            RefreshTotals();Pump();
            var bitmap=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render(this);
            using(var stream=File.Create(Path.Combine(Database.DataDirectory,"professional-ui.png"))) {var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));png.Save(stream);}
        }
        private void RaiseKey(Key key)
        {
            var args=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this),Environment.TickCount,key) {RoutedEvent=Keyboard.PreviewKeyDownEvent};
            (Keyboard.FocusedElement as UIElement)?.RaiseEvent(args);
        }
        private static void Pump()
        {
            var dispatcher=Dispatcher.CurrentDispatcher;var frame=new DispatcherFrame();
            var timeout=new DispatcherTimer(DispatcherPriority.Send,dispatcher){Interval=TimeSpan.FromSeconds(1)};
            timeout.Tick+=(sender,args)=>{timeout.Stop();frame.Continue=false;};
            timeout.Start();
            dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(()=>{timeout.Stop();frame.Continue=false;}));
            try{Dispatcher.PushFrame(frame);}
            finally{timeout.Stop();}
        }
    }
}

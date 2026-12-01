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
            Catalog.AllowBasket(c,b);ReloadCatalog();
            var first=invoice.Lines[0];
            FocusLine(0,0);Pump();
            var cargoEditor=FindChild<ComboBox>(LinesGrid.Columns[0].GetCellContent(first));
            if(cargoEditor==null || !cargoEditor.IsKeyboardFocusWithin)throw new InvalidOperationException("Cargo editor did not receive keyboard focus.");
            cargoEditor.SelectedItem=CargoItems.First(x=>x.Id==c);Pump();RaiseKey(Key.Enter);Pump();
            var basketEditor=FindChild<ComboBox>(LinesGrid.Columns[1].GetCellContent(first));
            if(basketEditor==null || !basketEditor.IsKeyboardFocusWithin)throw new InvalidOperationException("Basket editor did not receive keyboard focus.");
            basketEditor.SelectedItem=((System.Collections.Generic.IEnumerable<Basket>)basketEditor.ItemsSource).First(x=>x.Id==b);Pump();RaiseKey(Key.Enter);Pump();
            if(first.CargoId!=c || first.BasketId!=b || first.TarePerBasket!=0.5m || first.LossPercent!=2m || first.Price!=1000m)throw new InvalidOperationException("Keyboard catalog selection did not populate snapshots.");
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
            IssuePrintButton.Focus();Pump();RaiseKey(Key.Enter);Pump();
            if(invoice.Status!="پیش‌نویس")throw new InvalidOperationException("Enter activated issue button.");
            Catalog.SaveBasket("UI smoke basket",0.9m,b);
            if(first.TarePerBasket!=0.5m || copy.TarePerBasket!=0.5m)throw new InvalidOperationException("Catalog edit altered snapshots.");
            Database.SaveInvoice(invoice);
            var stored=Database.LoadInvoiceByUid(invoice.Uid);
            if(stored.Lines[0].BasketId!=b || stored.Lines[0].TarePerBasket!=0.5m || stored.Lines[0].RoundingStep!=0m)
                throw new InvalidOperationException("Snapshot roundtrip failed.");
            OpenQuick("customer");Pump();
            if(QuickPanel.Visibility!=Visibility.Visible || CustomerFields.Visibility!=Visibility.Visible)throw new InvalidOperationException("Inline quick panel not visible.");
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
            ProductCombo.SelectedItem=ProductCombo.Items.Cast<CatalogProduct>().Single(p=>p.CargoId==c && p.BasketId==namedBasket);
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
            var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);
        }
    }
}

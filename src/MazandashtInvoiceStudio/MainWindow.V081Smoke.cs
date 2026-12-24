using System;
using System.Runtime.InteropServices;
using System.Linq;
using MazandashtInvoiceStudio.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        [StructLayout(LayoutKind.Explicit,Size=40)]
        private struct KeyboardInput
        {
            [FieldOffset(0)] public uint Type;
            [FieldOffset(8)] public ushort VirtualKey;
            [FieldOffset(10)] public ushort Scan;
            [FieldOffset(12)] public uint Flags;
        }
        [DllImport("user32.dll",SetLastError=true)] private static extern uint SendInput(uint count,KeyboardInput[] inputs,int size);
        private static void InputCharacter(char value)
        {
            var keys=new[]{new KeyboardInput {Type=1,Scan=value,Flags=4},new KeyboardInput {Type=1,Scan=value,Flags=6}};
            if(SendInput(2,keys,40)!=2)throw new InvalidOperationException("Windows keyboard injection was unavailable.");
            Pump();
        }
        private static void InputDecimalKey()
        {
            var keys=new[]{new KeyboardInput {Type=1,VirtualKey=0x6E},new KeyboardInput {Type=1,VirtualKey=0x6E,Flags=2}};
            if(SendInput(2,keys,40)!=2)throw new InvalidOperationException("Numeric keypad input was unavailable.");Pump();
        }
        internal void RunV081Smoke()
        {
            if(!LinesGrid.EnableRowVirtualization || !VirtualizingPanel.GetIsVirtualizing(LinesGrid) || VirtualizingPanel.GetVirtualizationMode(LinesGrid)!=VirtualizationMode.Recycling)throw new InvalidOperationException("Invoice rows must use WPF recycling virtualization for large invoices.");
            if(!ReferenceEquals(AppTypography.Resolve(),AppTypography.Resolve()))throw new InvalidOperationException("The embedded font family was not reused from the typography cache.");
            OpenQuick("customer");QuickName.Text="ثبت";QuickLastName.Text="سریع آزمون";QuickPhone.Text="۰۹۱۲۷۷۷۶۶۵۵";QuickNational.Text="";
            QuickSave_Click(this,new RoutedEventArgs());Pump();
            if(QuickPanel.Visibility!=Visibility.Collapsed || !(CustomerCombo.SelectedItem is Customer created) || !created.Code.StartsWith("P-") || created.Name!="ثبت سریع آزمون")throw new InvalidOperationException("Quick account registration did not save four-field input with automatic code.");
            ProductCombo.ApplyTemplate();ProductCombo.IsDropDownOpen=true;Pump();
            if(!(ProductCombo.Template.FindName("PART_Popup",ProductCombo) is System.Windows.Controls.Primitives.Popup dropdown) || !dropdown.IsOpen)throw new InvalidOperationException("Styled product dropdown did not open.");
            ProductCombo.IsDropDownOpen=false;Pump();
            invoice=new Invoice {InvoiceNumber="DECIMAL-081",CustomerName="طرف حساب آزمون"};
            var line=new InvoiceLine {ProductName="تامسون ممتاز",GrossWeight=100m,Price=1000m};invoice.Lines.Add(line);LoadDraft(invoice);Activate();
            InvoiceToolsToggle_Click(this,new RoutedEventArgs());Pump();
            if(InvoiceControls.Visibility!=Visibility.Visible || InvoiceToolsToggleButton.Content.ToString().IndexOf("پنهان",StringComparison.Ordinal)<0 ||
                !ClockWidget.IsVisible || string.IsNullOrWhiteSpace(ClockDateText.Text) || string.IsNullOrWhiteSpace(ClockTimeText.Text) ||
                CurrentInvoiceMenuItem.Visibility!=Visibility.Visible || InvoiceOperationsMenu.Visibility!=Visibility.Visible || InvoiceToolsMenuItem.Visibility!=Visibility.Visible)
                throw new InvalidOperationException("Invoice tools did not expand beneath their launcher in the same utility panel with current-document menu routes.");
            FocusLine(0,5);Pump();var invalidNumberEditor=FindChild<TextBox>(LinesGrid.Columns[5].GetCellContent(line));
            invalidNumberEditor.Text="این عدد نیست";
            if(CommitGrid(LinesGrid) || !Validation.GetHasError(invalidNumberEditor) || line.LossPercent!=0m)
                throw new InvalidOperationException("Invalid numeric input escaped validation or mutated the invoice line.");
            invalidNumberEditor.Text="۰";
            if(!CommitGrid(LinesGrid) || Validation.GetHasError(invalidNumberEditor) || line.LossPercent!=0m)
                throw new InvalidOperationException("Correcting an invalid number did not resume grid editing.");
            foreach(var item in new[]{new {Column=5,Start='2',End="75",Value=2.75m},new {Column=3,Start='4',End="125",Value=4.125m},new {Column=7,Start='8',End="50",Value=8.50m}})
            {
                FocusLine(0,item.Column);Pump();
                if(item.Column==5)
                {
                    var visibleRow=LinesGrid.ItemContainerGenerator.ContainerFromIndex(0) as DataGridRow;
                    if(visibleRow==null || Convert.ToString(visibleRow.Header)!="۱")throw new InvalidOperationException("Virtualized invoice row numbering did not retain the visible row header.");
                }
                var editor=FindChild<TextBox>(LinesGrid.Columns[item.Column].GetCellContent(line));
                editor.SelectAll();InputCharacter(item.Start);InputDecimalKey();
                if(!editor.Text.Contains("."))throw new InvalidOperationException("Decimal separator disappeared while typing before commit.");
                foreach(char ch in item.End)InputCharacter(ch);
                RaiseKey(Key.Enter);Pump();
                decimal actual=item.Column==5?line.LossPercent:item.Column==3?line.GrossWeight:line.Price;
                if(actual!=item.Value)throw new InvalidOperationException("Real keystroke decimal input failed for column "+item.Column+": "+actual);
            }
            while(invoice.Lines.Count>1)invoice.Lines.RemoveAt(invoice.Lines.Count-1);
            FocusLine(0,0);Pump();
            PanelPriceBox.Focus();Pump();PanelPriceBox.SelectAll();foreach(char digit in "25000")InputCharacter(digit);InputDecimalKey();foreach(char digit in "75")InputCharacter(digit);
            if(!PanelPriceBox.Text.Contains("."))throw new InvalidOperationException("Pinned panel lost the numeric keypad decimal separator.");
            string typedPrice=PanelPriceBox.Text;
            if(!Core.LocalizedNumberParser.TryParseDecimal(typedPrice,out decimal parsedPrice) || parsedPrice!=25000.75m)
            {SaveWorkspaceImage("v081-input-failure.png");throw new InvalidOperationException("Pinned panel typing value was changed: "+typedPrice);}
            PanelLossBox.Text="۱٫۲۵";ApplyRowControls_Click(this,new RoutedEventArgs());
            if(line.Price!=25000.75m || line.LossPercent!=1.25m){SaveWorkspaceImage("v081-input-failure.png");throw new InvalidOperationException("Pinned controls: price="+line.Price+";loss="+line.LossPercent+";typed="+typedPrice+";error="+PanelErrorText.Text);}
            if(CargoFilterChoice.Items.Count<2 || BasketFilterChoice.Items.Count<2)throw new InvalidOperationException("Citrus/basket lists are not available in the workspace.");
            var controlsOrigin=InvoiceControls.PointToScreen(new Point(0,0));
            var controlsOther=InvoiceControls.PointToScreen(new Point(InvoiceControls.ActualWidth,InvoiceControls.ActualHeight));
            var invoiceOrigin=InvoiceWorkspace.PointToScreen(new Point(0,0));
            var invoiceOther=InvoiceWorkspace.PointToScreen(new Point(InvoiceWorkspace.ActualWidth,0));
            var workspaceOrigin=WorkspaceRoot.PointToScreen(new Point(0,0));
            var workspaceOther=WorkspaceRoot.PointToScreen(new Point(WorkspaceRoot.ActualWidth,WorkspaceRoot.ActualHeight));
            var toggleBottom=InvoiceToolsToggleButton.PointToScreen(new Point(0,InvoiceToolsToggleButton.ActualHeight));
            var utilitiesOrigin=WorkspaceUtilities.PointToScreen(new Point(0,0));
            var utilitiesOther=WorkspaceUtilities.PointToScreen(new Point(WorkspaceUtilities.ActualWidth,WorkspaceUtilities.ActualHeight));
            double controlsLeft=Math.Min(controlsOrigin.X,controlsOther.X);
            double controlsRight=Math.Max(controlsOrigin.X,controlsOther.X);
            double controlsTop=Math.Min(controlsOrigin.Y,controlsOther.Y);
            double controlsBottom=Math.Max(controlsOrigin.Y,controlsOther.Y);
            double workspaceBottom=Math.Max(workspaceOrigin.Y,workspaceOther.Y);
            double utilitiesLeft=Math.Min(utilitiesOrigin.X,utilitiesOther.X);
            double utilitiesRight=Math.Max(utilitiesOrigin.X,utilitiesOther.X);
            double utilitiesTop=Math.Min(utilitiesOrigin.Y,utilitiesOther.Y);
            double utilitiesBottom=Math.Max(utilitiesOrigin.Y,utilitiesOther.Y);
            double controlsCenter=(controlsLeft+controlsRight)/2;
            double invoiceCenter=(Math.Min(invoiceOrigin.X,invoiceOther.X)+Math.Max(invoiceOrigin.X,invoiceOther.X))/2;
            if(controlsLeft<utilitiesLeft-2 || controlsRight>utilitiesRight+2 || controlsTop<utilitiesTop-2 || controlsTop<toggleBottom.Y+2 ||
                controlsBottom>utilitiesBottom+2 || controlsBottom>workspaceBottom+2 || controlsCenter>=invoiceCenter || InvoiceControls.ActualWidth<=0 || InvoiceControls.ActualHeight<=0)
                throw new InvalidOperationException("Invoice tools must expand directly below their button inside the same utility panel, without opening a detached surface.");
            line.GrossWeight=100m;line.BasketCount=0;line.LossPercent=2.75m;
            if(line.LossWeight!=2.75m)throw new InvalidOperationException("Percent-to-loss UI calculation failed.");
            FocusLine(0,9);Pump();var weightEditor=FindChild<TextBox>(LinesGrid.Columns[9].GetCellContent(line));weightEditor.SelectAll();InputCharacter('1');InputDecimalKey();foreach(char digit in "234")InputCharacter(digit);RaiseKey(Key.Enter);Pump();
            if(line.LossWeight!=1.234m || line.LossPercent!=1.2m || line.NetWeight!=98.766m)throw new InvalidOperationException("Real manual loss-weight input did not preserve exact weight and one-decimal percentage.");
            if(Read(PanelLossBox)!=1.2m)throw new InvalidOperationException("Pinned panel did not follow manual loss weight.");
            PanelPriceBox.Focus();Pump();PanelPriceBox.Text="6000.5";ApplyRowControls_Click(this,new RoutedEventArgs());
            if(line.LossWeight!=1.234m || line.Price!=6000.5m)throw new InvalidOperationException("Price-only panel edit changed exact manual loss weight.");
            line.LossPercent=2.75m;
            // Capture a representative business row after the typing assertions (the tiny decimal inputs above are not demo financial data).
            line.BasketCount=24;line.TarePerBasket=.625m;line.GrossWeight=420.5m;line.Price=45000m;line.LossPercent=2.75m;
            line.CargoId=Catalog.Loads().First(c=>c.Name=="پرتقال تامسون").Id;line.BasketId=Catalog.Baskets().First(b=>b.Name=="سبد آبی صادراتی").Id;line.BasketName="سبد آبی صادراتی";line.ProductName="تامسون ممتاز — سفارش مشتری";line.NotifyCatalogChanged();
            LinesGrid.Focus();Pump();CurrentLine_Changed(this,EventArgs.Empty);RefreshTotals();
            InvoiceScroll.ScrollToTop();Pump();SaveWorkspaceImage("v081-workspace.png");
            for(int i=0;i<30;i++){Width=1120+(i%3)*80;Pump();}
            if(!IsVisible)throw new InvalidOperationException("Window closed while resizing the workspace.");
            SaveWorkspaceImage("v081-controls.png");
            CloseInvoiceTools_Click(this,new RoutedEventArgs());Pump();
            if(InvoiceControls.Visibility!=Visibility.Collapsed || InvoiceToolsToggleButton.Visibility!=Visibility.Visible || !ClockWidget.IsVisible)
                throw new InvalidOperationException("Collapsing the invoice tools did not return them below the launcher while retaining the clock widget.");
        }
    }
}

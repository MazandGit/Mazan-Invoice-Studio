using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void Settlement_Click(object sender,RoutedEventArgs args)
        {
            if (invoice == null) return;
            if (!UserSecurityService.HasPermission(AppPermission.ManagePayments))
            {
                UiNotice.Show("مجوز مدیریت پرداخت‌ها برای ثبت یا اصلاح تسویه لازم است.", "دسترسی محدود");
                return;
            }
            if(invoice.Status=="پیش‌نویس")
            {
                if (!CanEditInvoice()) return;
                PaymentsExpander.IsExpanded=true; PaymentsGrid.Focus(); return;
            }
            if (!UserSecurityService.HasPermission(AppPermission.ViewInvoices)) return;
            try
            {
                var session=PaymentSettlementService.Load(invoice.Uid);
                var panel=new StackPanel {Margin=new Thickness(12)};
                panel.Children.Add(Label("ثبت پرداخت، وصول چک و اصلاح وضعیت تسویه؛ اقلام و مبالغ فاکتور صادرشده تغییر نمی‌کنند. تاریخ سررسید تعهد است و تاریخ پرداخت/وصول، تاریخ واقعی انجام آن است."));
                var grid=new DataGrid {ItemsSource=session.Invoice.Payments,AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,MinHeight=240,RowHeight=48,RowStyle=(Style)FindResource("PendingPaymentRowStyle"),CellStyle=(Style)FindResource("PendingPaymentCellStyle")};
                var paymentMethodStyle=new Style(typeof(ComboBox));
                paymentMethodStyle.Setters.Add(new EventSetter(ComboBox.SelectionChangedEvent,new SelectionChangedEventHandler(PaymentMethodQuickAdd_SelectionChanged)));
                grid.Columns.Add(new DataGridComboBoxColumn {Header="روش",ItemsSource=QuickAddItems.WithOption(PaymentMethods.Items,QuickAddItems.CanAdd(QuickAddEntity.PaymentMethod)),EditingElementStyle=paymentMethodStyle,SelectedItemBinding=new Binding("Method"),Width=100});
                var amountBinding=new Binding("Amount") {Converter=new LocalizedNumberConverter(),ValidatesOnExceptions=true};
                amountBinding.ValidationRules.Add(new LocalizedNumberValidationRule());
                grid.Columns.Add(new DataGridTextColumn {Header="مبلغ",Binding=amountBinding,Width=120});
                grid.Columns.Add(new DataGridTextColumn
                {
                    Header="شماره چک", Binding=new Binding("ChequeNumber"), Width=120,
                    ElementStyle=ChequeNumberVisibilityStyle(typeof(TextBlock)),
                    EditingElementStyle=ChequeNumberVisibilityStyle(typeof(TextBox))
                });
                grid.Columns.Add(new DataGridTextColumn {Header="بانک",Binding=new Binding("Bank"),Width=100});
                grid.Columns.Add(DateColumn("سررسید چک","DueDate"));
                grid.Columns.Add(DateColumn("تاریخ پرداخت / وصول","PaymentDate"));
                grid.Columns.Add(new DataGridCheckBoxColumn {Header="تأیید پرداخت / وصول",IsThreeState=true,Binding=new Binding("ConfirmationChoice") {UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},Width=100});
                grid.Columns.Add(new DataGridTextColumn {Header="وضعیت",Binding=new Binding("StateLabel"),IsReadOnly=true,Width=170});
                grid.Columns.Add(new DataGridTextColumn {Header="پیگیری",Binding=new Binding("TrackingCode"),Width=100});
                grid.Columns.Add(new DataGridTextColumn {Header="توضیحات",Binding=new Binding("Notes"),Width=170});
                var receiptTemplate=new DataTemplate();
                var receiptButton=new FrameworkElementFactory(typeof(Button));
                receiptButton.SetBinding(ContentControl.ContentProperty,new Binding("ReceiptEvidenceLabel"));
                receiptButton.SetBinding(FrameworkElement.TagProperty,new Binding());
                receiptButton.SetValue(Control.PaddingProperty,new Thickness(5,3,5,3));
                receiptButton.AddHandler(Button.ClickEvent,new RoutedEventHandler((s,e)=>OpenPaymentEvidenceEditor((s as Button)?.Tag as Payment)));
                receiptTemplate.VisualTree=receiptButton;
                grid.Columns.Add(new DataGridTemplateColumn {Header="تصویر رسید",CellTemplate=receiptTemplate,Width=145});
                var previewReceiptTemplate=new DataTemplate();
                var previewReceiptButton=new FrameworkElementFactory(typeof(Button));
                previewReceiptButton.SetValue(ContentControl.ContentProperty,"پیش‌نمایش");
                previewReceiptButton.SetBinding(FrameworkElement.TagProperty,new Binding());
                previewReceiptButton.SetValue(Control.PaddingProperty,new Thickness(5,3,5,3));
                previewReceiptButton.AddHandler(Button.ClickEvent,new RoutedEventHandler((s,e)=>PreviewPaymentReceipt(session.Invoice,(s as Button)?.Tag as Payment,grid)));
                previewReceiptTemplate.VisualTree=previewReceiptButton;
                grid.Columns.Add(new DataGridTemplateColumn {Header="رسید",CellTemplate=previewReceiptTemplate,Width=100});
                var printReceiptTemplate=new DataTemplate();
                var printReceiptButton=new FrameworkElementFactory(typeof(Button));
                printReceiptButton.SetValue(ContentControl.ContentProperty,"چاپ");
                printReceiptButton.SetBinding(FrameworkElement.TagProperty,new Binding());
                printReceiptButton.SetValue(Control.PaddingProperty,new Thickness(5,3,5,3));
                printReceiptButton.AddHandler(Button.ClickEvent,new RoutedEventHandler((s,e)=>PrintPaymentReceipt(session.Invoice,(s as Button)?.Tag as Payment,grid)));
                printReceiptTemplate.VisualTree=printReceiptButton;
                grid.Columns.Add(new DataGridTemplateColumn {Header="چاپ",CellTemplate=printReceiptTemplate,Width=75});
                panel.Children.Add(grid);
                panel.Children.Add(Label("تخصیص‌های بانکی همین فاکتور · برگهٔ هر ردیف برای تطبیق داخلی قابل چاپ است."));
                var allocationsGrid=new DataGrid {ItemsSource=session.Invoice.BankTransactionAllocations,AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,MinHeight=75,MaxHeight=170,RowHeight=38};
                allocationsGrid.Columns.Add(new DataGridTextColumn {Header="تاریخ",Binding=new Binding("DateLabel"),Width=105});
                allocationsGrid.Columns.Add(new DataGridTextColumn {Header="بانک",Binding=new Binding("Bank"),Width=100});
                allocationsGrid.Columns.Add(new DataGridTextColumn {Header="شناسه / پیگیری",Binding=new Binding("Reference"),Width=140});
                allocationsGrid.Columns.Add(new DataGridTextColumn {Header="شناسه تراکنش",Binding=new Binding("TransactionId"),Width=170});
                allocationsGrid.Columns.Add(new DataGridTextColumn {Header="مبلغ",Binding=new Binding("AmountLabel"),Width=120});
                allocationsGrid.Columns.Add(new DataGridTextColumn {Header="وضعیت",Binding=new Binding("ConfirmationLabel"),Width=120});
                var allocationPreviewTemplate=new DataTemplate();
                var allocationPreviewButton=new FrameworkElementFactory(typeof(Button));
                allocationPreviewButton.SetValue(ContentControl.ContentProperty,"پیش‌نمایش");
                allocationPreviewButton.SetBinding(FrameworkElement.TagProperty,new Binding());
                allocationPreviewButton.SetValue(Control.PaddingProperty,new Thickness(5,3,5,3));
                allocationPreviewButton.AddHandler(Button.ClickEvent,new RoutedEventHandler((s,e)=>PreviewBankAllocationReceipt(session.Invoice,(s as Button)?.Tag as BankTransactionAllocation)));
                allocationPreviewTemplate.VisualTree=allocationPreviewButton;
                allocationsGrid.Columns.Add(new DataGridTemplateColumn {Header="برگه",CellTemplate=allocationPreviewTemplate,Width=100});
                var allocationReceiptTemplate=new DataTemplate();
                var allocationReceiptButton=new FrameworkElementFactory(typeof(Button));
                allocationReceiptButton.SetValue(ContentControl.ContentProperty,"چاپ");
                allocationReceiptButton.SetBinding(FrameworkElement.TagProperty,new Binding());
                allocationReceiptButton.SetValue(Control.PaddingProperty,new Thickness(5,3,5,3));
                allocationReceiptButton.AddHandler(Button.ClickEvent,new RoutedEventHandler((s,e)=>PrintBankAllocationReceipt(session.Invoice,(s as Button)?.Tag as BankTransactionAllocation)));
                allocationReceiptTemplate.VisualTree=allocationReceiptButton;
                allocationsGrid.Columns.Add(new DataGridTemplateColumn {Header="چاپ",CellTemplate=allocationReceiptTemplate,Width=75});
                panel.Children.Add(allocationsGrid);
                var message=Label("");panel.Children.Add(message);
                var actions=new WrapPanel();var add=new Button {Content="افزودن پرداخت / چک"};var save=new Button {Content="ثبت تغییرات تسویه"};actions.Children.Add(add);actions.Children.Add(save);panel.Children.Add(actions);
                add.Click+=(s,e)=>session.Invoice.Payments.Add(new Payment {IsConfirmed=false,PaymentDate=null});
                save.Click+=(s,e)=>
                {
                    try
                    {
                        if(!CommitGrid(grid))throw new ArgumentException("مقادیر نامعتبر جدول را اصلاح کنید.");
                        foreach(var p in session.Invoice.Payments)p.Validate();
                        if(UiNotice.Show("تغییرات پرداخت و وصول ثبت شوند؟ فقط پرداخت‌های تأییدشده در مانده لحاظ می‌شوند. تغییرات همراه با نسخه پشتیبان و سابقه ثبت می‌شوند.","تأیید ثبت تسویه",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                        PaymentSettlementService.Save(session);
                        var saved=Database.LoadInvoiceByUid(invoice.Uid);invoice=saved;LoadDraft(saved);
                        try{ExcelArchive.Upsert(saved);}catch(Exception ex){ArchiveStatus.Text="تسویه ذخیره شد؛ آرشیو Excel: "+ex.Message;}
                        InlineClose_Click(s,e);RefreshTotals();
                    }
                    catch(Exception ex){message.Text=ex.Message;}
                };
                ShowInline(panel,"پرداخت‌ها و وصول چک — "+invoice.InvoiceNumber);
            }
            catch(Exception ex){UiNotice.Show(ex.Message,"پنل تسویه باز نشد");}
        }
        private static Style ChequeNumberVisibilityStyle(Type targetType)
        {
            var style = new Style(targetType);
            style.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed));
            var chequeTrigger = new DataTrigger { Binding = new Binding("IsCheque"), Value = true };
            chequeTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible));
            style.Triggers.Add(chequeTrigger);
            return style;
        }

        private static DataGridTextColumn DateColumn(string title,string property)
        {
            var binding=new Binding(property) {Converter=new JalaliDateConverter(),ValidatesOnExceptions=true};
            binding.ValidationRules.Add(new JalaliDateValidationRule());
            return new DataGridTextColumn {Header=title,Binding=binding,Width=130};
        }
    }
}

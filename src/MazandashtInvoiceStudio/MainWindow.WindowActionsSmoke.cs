using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private const uint NativeCloseMessage = 0x0010;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr windowHandle, uint message, IntPtr wParam, IntPtr lParam);

        internal void RunWindowActionsSmoke()
        {
            var fixture = new Invoice
            {
                InvoiceNumber = "CLOSE-SMOKE-" + Guid.NewGuid().ToString("N").Substring(0, 8),
                CustomerName = "آزمون بستن نرم‌افزار",
                Status = "پیش‌نویس"
            };
            fixture.Options.Kind = "purchase";
            // Zero billable weight keeps the calculated amount unchanged when price alone changes.
            fixture.Lines.Add(new InvoiceLine { ProductName = "محصول آزمون بستن", GrossWeight = 0m, Price = 10m });
            Database.SaveInvoice(fixture);
            App.SetSmokeProgress("UI smoke: window actions: saved draft fixture");

            try
            {
                LoadDraft(Database.LoadInvoiceByUid(fixture.Uid));
                App.SetSmokeProgress("UI smoke: window actions: loaded draft and checking dirty state");
                if(HasPendingInvoiceContent())
                    throw new InvalidOperationException("Loading an unchanged saved draft was incorrectly marked as dirty.");
                string savedCurrency=invoice.Options.Currency;
                invoice.Options.Currency="ریال";
                if(!HasPendingInvoiceContent())
                    throw new InvalidOperationException("An invoice-option-only change was not detected as dirty.");
                invoice.Options.Currency=savedCurrency;
                invoice.Lines[0].GradeSnapshot="درجهٔ آزمون";
                if(!HasPendingInvoiceContent())
                    throw new InvalidOperationException("An independent grade snapshot edit was not detected as dirty.");
                invoice.Lines[0].GradeSnapshot="";
                if(HasPendingInvoiceContent())
                    throw new InvalidOperationException("Restoring the original grade snapshot did not restore the saved-draft baseline.");
                IssueDateBox.Text="۱۴۰۰/۰۱/۰۲";
                if(!HasPendingInvoiceContent())
                    throw new InvalidOperationException("An uncommitted issue-date edit was not detected as dirty.");
                LoadDraft(Database.LoadInvoiceByUid(fixture.Uid));
                decimal amountBeforePriceOnlyEdit = invoice.Lines[0].Amount;
                invoice.Lines[0].Price = 20m;
                RefreshTotals();
                if (invoice.Lines[0].Amount != amountBeforePriceOnlyEdit)
                    throw new InvalidOperationException("The price-only dirty-state smoke did not keep the calculated amount unchanged.");
                if (!HasPendingInvoiceContent())
                    throw new InvalidOperationException("A price-only line edit was not detected as dirty when the calculated amount stayed unchanged.");

                App.SetSmokeProgress("UI smoke: window actions: testing in-app close cancellation");
                QueueCloseDecision(2);
                CloseWindow_Click(this, new RoutedEventArgs());
                if (!IsVisible || !HasPendingInvoiceContent())
                    throw new InvalidOperationException("The in-app close button did not let the user continue editing the draft.");

                App.SetSmokeProgress("UI smoke: window actions: testing native close cancellation");
                IntPtr handle = new WindowInteropHelper(this).Handle;
                if (handle == IntPtr.Zero) throw new InvalidOperationException("The main window has no native handle for the window-close smoke test.");
                QueueCloseDecision(2);
                SendMessage(handle, NativeCloseMessage, IntPtr.Zero, IntPtr.Zero);
                if (!IsVisible || !HasPendingInvoiceContent())
                    throw new InvalidOperationException("The native window-close action did not let the user continue editing the draft.");

                App.SetSmokeProgress("UI smoke: window actions: testing exit without saving");
                QueueCloseDecision(1);
                if (!ConfirmPendingDraftClose())
                    throw new InvalidOperationException("Choosing exit without saving did not allow the close decision.");
                if (Database.LoadInvoiceByUid(fixture.Uid)?.Lines[0].Price != 10m || invoice.Lines[0].Price != 20m)
                    throw new InvalidOperationException("Exit without saving changed the stored draft or discarded the in-memory draft before closing.");

                App.SetSmokeProgress("UI smoke: window actions: testing invalid-date save rejection");
                IssueDateBox.Text = "تاریخ نامعتبر";
                QueueCloseDecision(0);
                QueueNoticeButton(0,1,"ذخیره پیش‌نویس ناموفق بود");
                if (ConfirmPendingDraftClose() || !IsVisible)
                    throw new InvalidOperationException("An invalid draft was allowed to close after the save-and-exit choice.");
                App.SetSmokeProgress("UI smoke: window actions: invalid-date rejection completed");
                if (Database.LoadInvoiceByUid(fixture.Uid)?.Lines[0].Price != 10m)
                    throw new InvalidOperationException("A failed close-time save changed the stored draft.");

                App.SetSmokeProgress("UI smoke: window actions: testing incomplete-draft save");
                LoadDraft(Database.LoadInvoiceByUid(fixture.Uid));
                InvoiceLine incompleteLine=invoice.Lines[0];
                incompleteLine.ProductName="";incompleteLine.BasketName="";incompleteLine.CargoId=null;incompleteLine.BasketId=null;
                incompleteLine.BasketCount=0;incompleteLine.GrossWeight=7m;incompleteLine.TarePerBasket=0m;
                incompleteLine.LossPercent=0m;incompleteLine.Price=0m;
                invoice.CustomerId=0;invoice.CustomerCode="";invoice.CustomerName="";invoice.CustomerPhone="";
                CustomerCombo.SelectedItem=null;CustomerCombo.Text="";
                invoice.Payments.Clear();
                invoice.Payments.Add(new Payment { Method="",Amount=0m,ConfirmationState="pending",PaymentDate=null });
                RefreshTotals();
                QueueCloseDecision(0);
                if(!ConfirmPendingDraftClose())
                    throw new InvalidOperationException("A customer-less draft with an unfinished product/payment row could not be saved from the close prompt.");
                Invoice incompleteSaved=Database.LoadInvoiceByUid(fixture.Uid);
                if(incompleteSaved==null || !string.IsNullOrWhiteSpace(incompleteSaved.CustomerName) || incompleteSaved.Lines.Count!=1 ||
                    !string.IsNullOrWhiteSpace(incompleteSaved.Lines[0].ProductName) || incompleteSaved.Lines[0].GrossWeight!=7m ||
                    incompleteSaved.Payments.Count!=1 || incompleteSaved.Payments[0].Amount!=0m || incompleteSaved.Payments[0].ConfirmationState!="pending")
                    throw new InvalidOperationException("Saving an incomplete draft lost its unfinished line or payment data.");
                if(HasPendingInvoiceContent())
                    throw new InvalidOperationException("A successfully saved incomplete draft was still marked as dirty.");

                App.SetSmokeProgress("UI smoke: window actions: testing valid save-and-exit choice");
                LoadDraft(Database.LoadInvoiceByUid(fixture.Uid));
                invoice.CustomerName="آزمون بستن نرم‌افزار";CustomerCombo.SelectedItem=null;CustomerCombo.Text=invoice.CustomerName;
                invoice.Lines[0].ProductName="محصول آزمون بستن";invoice.Lines[0].GrossWeight=2m;invoice.Lines[0].Price=20m;
                invoice.Payments.Clear();
                RefreshTotals();
                QueueCloseDecision(0);
                if (!ConfirmPendingDraftClose())
                    throw new InvalidOperationException("A valid draft did not save successfully from the close prompt.");
                if (Database.LoadInvoiceByUid(fixture.Uid)?.Lines[0].Price != 20m)
                    throw new InvalidOperationException("Save-and-exit did not persist the latest draft edits.");
            }
            finally
            {
                try
                {
                    if (Database.LoadInvoiceByUid(fixture.Uid) != null) Database.DeleteDraftInvoice(fixture.Uid);
                }
                catch { }
                invoice = null;
                NewInvoice("purchase");
                ShowDashboard();
            }
        }

        private void QueueCloseDecision(int buttonIndex) =>
            QueueNoticeButton(buttonIndex,3,"ذخیرهٔ پیش‌نویس");

        private void QueueNoticeButton(int buttonIndex,int expectedButtonCount,string expectedText)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                App.SetSmokeProgress("UI smoke: window action notice opened: "+expectedText);
                if (NoticeLayer.Visibility != Visibility.Visible || NoticeButtons.Children.Count != expectedButtonCount ||
                    !NoticeText.Text.Contains(expectedText))
                    throw new InvalidOperationException("Expected window-action notice did not appear: "+expectedText+"; button count="+NoticeButtons.Children.Count+"; text="+NoticeText.Text);
                ((Button)NoticeButtons.Children[buttonIndex]).RaiseEvent(
                    new RoutedEventArgs(ButtonBase.ClickEvent));
                App.SetSmokeProgress("UI smoke: window action notice dismissed: "+expectedText);
            }));
        }
    }
}

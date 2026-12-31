using System;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Data;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        internal void RunV011Smoke()
        {
            Database.SetSetting("PrintShowSignatures","True");Database.SetSetting("PrintShowPayments","True");
            invoice=new Invoice {InvoiceNumber="CUSTOMER-011",CustomerName="رضا احمدی",CustomerCode="TEST-011",ManualNetAmount=959.75m};invoice.Options.ShowPayments=true;
            var line=new InvoiceLine {ProductName="تامسون ممتاز",GrossWeight=10m,Price=100m,LossPercent=2.75m};invoice.Lines.Add(line);LoadDraft(invoice);
            if(invoice.RoundingUnit!=0m || invoice.RoundingDirection!="nearest" || SelectedRound()!=0m || SelectedDirection()!="nearest")throw new InvalidOperationException("Loading a fresh draft did not reset the previous invoice's row-rounding controls.");
            DiscountBox.Text="۱۰۰";TaxRateBox.Text="۱۰";ApplyInvoiceTax_Click(this,new RoutedEventArgs());Pump();
            var adjustedFinance=invoice.Financial;
            if(adjustedFinance.Discount!=100m || adjustedFinance.Tax!=87.25m || invoice.Total!=959.75m)
                throw new InvalidOperationException("Visible discount/VAT rows did not calculate after discount: subtotal="+invoice.Subtotal.ToString(System.Globalization.CultureInfo.InvariantCulture)+", discount="+adjustedFinance.Discount.ToString(System.Globalization.CultureInfo.InvariantCulture)+", tax="+adjustedFinance.Tax.ToString(System.Globalization.CultureInfo.InvariantCulture)+", payable="+invoice.Total.ToString(System.Globalization.CultureInfo.InvariantCulture)+", mode="+invoice.Options.DiscountMode+", discountValue="+invoice.Options.DiscountValue.ToString(System.Globalization.CultureInfo.InvariantCulture)+", taxEnabled="+invoice.Options.TaxEnabled+", taxRate="+invoice.Options.TaxPercent.ToString(System.Globalization.CultureInfo.InvariantCulture)+", moneyRoundStep="+invoice.Options.MoneyRoundStep.ToString(System.Globalization.CultureInfo.InvariantCulture)+", calculateDecimals="+invoice.Options.CalculateDecimals+".");
            if(!DiscountAmountText.Text.Contains("۱۰۰") || string.IsNullOrEmpty(TaxAmountText.Text))throw new InvalidOperationException("Visible invoice adjustments have no computed values.");
            TaxRateBox.Text="0";ApplyInvoiceTax_Click(this,new RoutedEventArgs());
            DateTime issueDateBefore=invoice.IssueDate;
            IssueDateBox.Text="۱۴۰۰/۱۲/۳۰";Date_LostFocus(this,new RoutedEventArgs());
            if(invoice.IssueDate!=issueDateBefore || IssueDateError.Visibility!=Visibility.Visible)throw new InvalidOperationException("An invalid invoice date was not kept editable with a visible correction prompt.");
            if(ValidateInvoice() || invoice.IssueDate!=issueDateBefore || IssueDateBox.Text!="۱۴۰۰/۱۲/۳۰")throw new InvalidOperationException("An invalid invoice date was saved or cleared instead of blocking save and preserving the correction field.");
            IssueDateBox.Text=PersianText.Digits(JalaliDate.Format(issueDateBefore));Date_LostFocus(this,new RoutedEventArgs());
            if(IssueDateError.Visibility!=Visibility.Collapsed || invoice.IssueDate!=issueDateBefore)throw new InvalidOperationException("Correcting an invalid invoice date did not clear its validation state.");
            foreach(string kind in new[]{"sale","purchase"})foreach(decimal paid in new[]{500m,1000m,872.5m})
            {
                invoice.Options.Kind=kind;
                if(kind=="sale")invoice.ManualNetAmount=872.5m;
                invoice.Payments.Clear();invoice.Payments.Add(new Payment {Method="نقدی",Amount=paid,PaymentDate=DateTime.Today,IsConfirmed=true});RefreshTotals();
                string expected=paid==872.5m?"تسویه":kind=="purchase"?(paid>872.5m?"بدهکار":"بستانکار"):(paid>872.5m?"بستانکار":"بدهکار");
                bool balanceSummaryMatches=kind=="sale"
                    ? BalanceSummary.Text.Contains("گزارش تجمیعی")
                    : paid!=872.5m || BalanceSummary.Text=="تسویه";
                if(InvoiceDocument.BalanceLabel(invoice)!=expected || !balanceSummaryMatches)throw new InvalidOperationException("Counterparty balance direction or consolidated-sale/settled display is incorrect.");
                var doc=InvoiceDocument.Printable(invoice);string text=new TextRange(doc.ContentStart,doc.ContentEnd).Text;
                if(doc.FlowDirection!=FlowDirection.RightToLeft)throw new InvalidOperationException("Customer print lost its right-to-left direction.");
                string taxDetailLabel=kind=="sale"?"ارزش افزودهٔ محاسباتی":"مالیات بر ارزش افزوده";
                if(text.Contains("وزن افت") || text.Contains("افت ٪") || text.Contains("درصد افت") || !text.Contains("اینجانب رضا احمدی") || !text.Contains("تخفیف") || !text.Contains(taxDetailLabel) || text.Contains("مانده صفر"))throw new InvalidOperationException("Customer print disclosure or named acknowledgement is incorrect.");
                var items=doc.Blocks.OfType<Table>().Skip(2).First();if(items.Columns.Count!=7)throw new InvalidOperationException("Customer print must have seven visible item columns.");
                if(kind=="sale" && !text.Contains("صحیح و سالم تحویل گرفتم") || kind=="purchase" && !text.Contains("کلیهٔ ردیف‌ها و ملاحظات"))throw new InvalidOperationException("Named acknowledgement does not match the invoice kind.");
                var signatureTable=doc.Blocks.OfType<Table>().Last();var signatureRow=signatureTable.RowGroups[0].Rows[0];
                var goodsParagraphs=signatureRow.Cells[0].Blocks.OfType<Paragraph>().ToArray();var financeParagraphs=signatureRow.Cells[1].Blocks.OfType<Paragraph>().ToArray();
                if(goodsParagraphs.Length<3 || financeParagraphs.Length<2 || goodsParagraphs[1].TextAlignment!=TextAlignment.Right || goodsParagraphs[2].TextAlignment!=TextAlignment.Right || financeParagraphs[1].TextAlignment!=TextAlignment.Right)
                    throw new InvalidOperationException("Unrelated receipt paragraphs must retain their right alignment.");
                var commitment=doc.Blocks.OfType<Paragraph>().FirstOrDefault(p=>new TextRange(p.ContentStart,p.ContentEnd).Text.Contains("متعهد به پرداخت"));
                if(kind=="purchase" && paid==1000m && (commitment==null || commitment.TextAlignment!=TextAlignment.Justify))
                    throw new InvalidOperationException("The outstanding-balance commitment paragraph is not justified.");
                var amountWords=doc.Blocks.OfType<Paragraph>().FirstOrDefault(p=>new TextRange(p.ContentStart,p.ContentEnd).Text.Contains("به حروف:"));
                if(amountWords==null || amountWords.TextAlignment!=TextAlignment.Right)
                    throw new InvalidOperationException("Aligning the commitment unexpectedly changed the amount-in-words paragraph.");
            }
            RunMonthlySalesReceiptSmoke();
            RunPaymentPrintBoxSmoke();
            PaymentsExpander.IsExpanded=true;Pump();InvoiceScroll.ScrollToBottom();Pump();
            var paymentToValidate=invoice.Payments.Single();DateTime? originalPaymentDate=paymentToValidate.PaymentDate;
            var paymentDateColumn=PaymentsGrid.Columns[2];PaymentsGrid.SelectedItem=paymentToValidate;PaymentsGrid.CurrentCell=new DataGridCellInfo(paymentToValidate,paymentDateColumn);PaymentsGrid.ScrollIntoView(paymentToValidate,paymentDateColumn);Pump();
            PaymentsGrid.Focus();PaymentsGrid.BeginEdit();Pump();
            var paymentDateEditor=FindChild<TextBox>(paymentDateColumn.GetCellContent(paymentToValidate));
            if(paymentDateEditor==null)throw new InvalidOperationException("Payment date cell did not enter edit mode.");
            paymentDateEditor.Text="۱۴۰۰/۱۲/۳۰";
            if(CommitGrid(PaymentsGrid) || !Validation.GetHasError(paymentDateEditor) || paymentToValidate.PaymentDate!=originalPaymentDate)
                throw new InvalidOperationException("An invalid payment date escaped validation or changed the saved value.");
            paymentDateEditor.Text=PersianText.Digits(JalaliDate.Format(originalPaymentDate.Value));
            if(!CommitGrid(PaymentsGrid) || Validation.GetHasError(paymentDateEditor) || paymentToValidate.PaymentDate!=originalPaymentDate)
                throw new InvalidOperationException("Correcting a payment date did not allow editing to continue.");
            PaymentsExpander.IsExpanded=false;
            invoice.Options.Kind="purchase";invoice.Options.ShowDecimals=false;invoice.Payments.Clear();invoice.Payments.Add(new Payment {Method="نقدی",Amount=872.25m,PaymentDate=DateTime.Today,IsConfirmed=true});RefreshTotals();
            if(!BalanceSummary.Text.Contains("۰٫۲۵"))throw new InvalidOperationException("A fractional unpaid balance was displayed as zero when decimals were hidden.");
            var fractional=InvoiceDocument.Printable(invoice);if(!new TextRange(fractional.ContentStart,fractional.ContentEnd).Text.Contains("۰٫۲۵"))throw new InvalidOperationException("Printed fractional debt was rounded to zero.");
            invoice.Options.ShowDecimals=true;
            invoice.Options.Kind="sale";invoice.Payments.Clear();TaxRateBox.Text="10";ApplyInvoiceTax_Click(this,new RoutedEventArgs());UpdatePolicyLabels();RefreshTotals();
            InvoiceScroll.ScrollToBottom();Pump();SaveWorkspaceImage("v011-visible-adjustments.png");
            if(line.LossPercent!=2.75m || !LinesGrid.Columns.Any(c=>Convert.ToString(c.Header).Contains("وزن افت")))throw new InvalidOperationException("Internal invoice-entry loss details were removed.");
            AuthenticatedUserSession originalEditorPermissionSession=UserSecurityService.CurrentSession;
            invoice.Status="صادرشده";
            UserSecurityService.ActivateSession(new AuthenticatedUserSession {UserId="v011-issued-viewer",Role="operator",IsTestSession=true});
            SetEditorState();
            if(TotalsAdjustments.IsEnabled || SaveDraftButton.IsEnabled || !InvoiceVehiclePlateControl.IsReadOnly ||
                !InvoiceDestinationCityBox.IsReadOnly || QuickInvoiceWeighbridgeRowButton.IsEnabled ||
                !PaymentsGrid.IsReadOnly || AddPaymentButton.IsEnabled || AddInvoicePaymentMenuItem.IsEnabled ||
                SettleInvoiceButton.IsEnabled || SettleInvoiceMenuItem.IsEnabled ||
                ReturnInvoiceToDraftButton.IsEnabled || ReturnInvoiceToDraftMenuItem.IsEnabled)
                throw new InvalidOperationException("An operator without the explicit issued-invoice permission could edit an issued invoice or bypass payment authority.");
            UserSecurityService.ActivateSession(new AuthenticatedUserSession {UserId="v011-issued-editor",Role="administrator",IsTestSession=true});
            SetEditorState();
            if(!TotalsAdjustments.IsEnabled || !SaveDraftButton.IsEnabled || PaymentsGrid.IsReadOnly ||
                !AddPaymentButton.IsEnabled || !AddInvoicePaymentMenuItem.IsEnabled || !SettleInvoiceButton.IsEnabled ||
                !SettleInvoiceMenuItem.IsEnabled || IssuePrintButton.IsEnabled || DeleteInvoiceButton.IsEnabled ||
                !ReturnInvoiceToDraftButton.IsEnabled || !ReturnInvoiceToDraftMenuItem.IsEnabled)
                throw new InvalidOperationException("Issued-invoice permission did not expose the separately guarded pre-print return action while keeping re-issuance and deletion disabled.");
            string settlementSmokeOriginalStatus=invoice.Status;
            string settlementSmokeOriginalKind=invoice.Options.Kind;
            string settlementSmokeOriginalMode=invoice.Options.SaleMode;
            InvoiceLine settlementSmokeLine=invoice.Lines.FirstOrDefault();
            string settlementSmokeOriginalLink=settlementSmokeLine?.WeighbridgeRecordId;
            invoice.Options.Kind="sale";invoice.Options.SaleMode="settlement";
            if(settlementSmokeLine!=null)settlementSmokeLine.WeighbridgeRecordId="V011-SETTLEMENT-SMOKE";
            UserSecurityService.ActivateSession(new AuthenticatedUserSession {UserId="v011-settlement-operator",Role="operator",IsTestSession=true});
            invoice.Status="پیش‌نویس";SetEditorState();
            if(!SaleWithSettlementButton.IsEnabled)
                throw new InvalidOperationException("A permitted draft seller could not start the sale-with-settlement workflow.");
            UserSecurityService.ActivateSession(new AuthenticatedUserSession {UserId="v011-settlement-viewer",Role="viewer",IsTestSession=true});
            SetEditorState();
            if(SaleWithSettlementButton.IsEnabled)
                throw new InvalidOperationException("A read-only user could start the draft sale-with-settlement workflow.");
            invoice.Status="صادرشده";SetEditorState();
            if(SaleWithSettlementButton.IsEnabled)
                throw new InvalidOperationException("A read-only user could open settlement editing on an issued invoice.");
            UserSecurityService.ActivateSession(new AuthenticatedUserSession {UserId="v011-settlement-operator",Role="operator",IsTestSession=true});
            SetEditorState();
            if(!SaleWithSettlementButton.IsEnabled)
                throw new InvalidOperationException("A user with weighbridge-settlement authority could not open the linked issued-sale analysis.");
            invoice.Status=settlementSmokeOriginalStatus;
            invoice.Options.Kind=settlementSmokeOriginalKind;
            invoice.Options.SaleMode=settlementSmokeOriginalMode;
            if(settlementSmokeLine!=null)settlementSmokeLine.WeighbridgeRecordId=settlementSmokeOriginalLink;
            UserSecurityService.ActivateSession(new AuthenticatedUserSession {UserId="v011-issued-editor",Role="administrator",IsTestSession=true});
            UpdatePolicyLabels();SetEditorState();
            invoice.Status="پیش‌نویس";SetEditorState();
            if(originalEditorPermissionSession!=null)UserSecurityService.ActivateSession(originalEditorPermissionSession);else UserSecurityService.ClearSession();
        }

        private void RunMonthlySalesReceiptSmoke()
        {
            DateTime today = DateTime.Today;
            var snapshot = new OperationalSnapshot();
            var sale = new Invoice
            {
                InvoiceNumber = "MONTHLY-SALES-RECEIPT-POLICY",
                IssueDate = today,
                Status = "صادرشده",
                InvoiceAmountSnapshot = 100m,
                Options = new InvoiceOptions { Kind = "sale", Currency = "تومان" }
            };
            sale.Payments.Add(new Payment { Method = "نقدی", Amount = 3m, PaymentDate = today, ConfirmationState = "confirmed" });
            sale.Payments.Add(new Payment { Method = "نقدی", Amount = 10m, PaymentDate = today, ConfirmationState = "legacy" });
            sale.Payments.Add(new Payment { Method = "انتقال بانکی", Amount = 5m, PaymentDate = null, ConfirmationState = "confirmed" });
            sale.Payments.Add(new Payment { Method = "انتقال بانکی", Amount = 7m, PaymentDate = today.AddDays(1), ConfirmationState = "confirmed" });
            sale.Payments.Add(new Payment { Method = "نقدی", Amount = 20m, PaymentDate = null, ConfirmationState = "pending" });
            snapshot.Invoices.Add(sale);

            var purchase = new Invoice
            {
                InvoiceNumber = "MONTHLY-PURCHASE-LEGACY-COMPATIBILITY",
                IssueDate = today,
                Status = "صادرشده",
                Options = new InvoiceOptions { Kind = "purchase", Currency = "تومان" }
            };
            purchase.Lines.Add(new InvoiceLine { ProductName = "خرید تاریخی", GrossWeight = 1m, Price = 50m });
            purchase.Payments.Add(new Payment { Method = "نقدی", Amount = 8m, PaymentDate = today, ConfirmationState = "legacy" });
            snapshot.Invoices.Add(purchase);

            var monthly = BuildMonthlyOperationsTable(snapshot, false, false);
            if (monthly.Rows.Count != 1)
                throw new InvalidOperationException("The monthly invoice summary did not aggregate sales and purchases for one currency/month.");
            var row = monthly.Rows[0];
            if ((decimal)row["مبلغ فروش"] != 100m || (decimal)row["دریافت منظورشده در مانده"] != 3m ||
                (decimal)row["مطالبات"] != 97m || (decimal)row["مبلغ خرید فاکتوری"] != 50m ||
                (decimal)row["پرداخت منظورشده در مانده"] != 8m || (decimal)row["بدهی"] != 42m)
                throw new InvalidOperationException("The monthly summary counted legacy, undated, future-dated or pending sales receipts, or changed historical purchase Legacy balances.");
        }

        private static void RunPaymentPrintBoxSmoke()
        {
            var sample=new Invoice {InvoiceNumber="PAYMENT-BOX",CustomerName="طرف آزمایشی"};
            sample.Options.Kind="purchase";sample.Options.ShowPayments=true;
            sample.Lines.Add(new InvoiceLine {ProductName="کالای آزمایشی",GrossWeight=10m,Price=100m});
            sample.Payments.Add(new Payment {Method="چک",Amount=500m,Bank="ملت",ChequeNumber="C-1",TrackingCode="T-1",DueDate=DateTime.Today.AddDays(7),PaymentDate=null,Notes="نوبت اول",HasReceiptEvidence=true,ConfirmationState="pending"});
            sample.Payments.Add(new Payment {Method="واریز",Amount=250m,ConfirmationState="legacy"});
            var document=InvoiceDocument.Printable(sample);
            string text=new TextRange(document.ContentStart,document.ContentEnd).Text;
            foreach(string expected in new[]{"ریز همهٔ پرداخت‌ها","شمارهٔ چک","کد پیگیری","توضیحات: نوبت اول","در انتظار پرداخت / وصول","ثبت قدیمی؛ نیازمند تطبیق","بانک","تصویر رسید"})
                if(!text.Contains(expected))throw new InvalidOperationException("Printed payment box lost detail: "+expected);
            var frameCell=document.Blocks.OfType<Table>()
                .SelectMany(table=>table.RowGroups.Cast<TableRowGroup>())
                .SelectMany(group=>group.Rows.Cast<TableRow>())
                .SelectMany(row=>row.Cells.Cast<TableCell>())
                .FirstOrDefault(cell=>cell.Blocks.OfType<Paragraph>().Any(paragraph=>new TextRange(paragraph.ContentStart,paragraph.ContentEnd).Text.Contains("ریز همهٔ پرداخت‌ها")));
            if(frameCell==null || frameCell.BorderThickness.Left<1 || frameCell.Blocks.OfType<Table>().Count()!=1)
                throw new InvalidOperationException("All payment rows are not enclosed by one continuous print frame.");
            var table=frameCell.Blocks.OfType<Table>().Single();
            if(table.RowGroups[0].Rows.Count!=3)throw new InvalidOperationException("The print frame did not include every payment row.");
            Color pendingColor=Color.FromRgb(255,241,184);
            foreach(int rowIndex in new[]{1,2})
                if(table.RowGroups[0].Rows[rowIndex].Cells.Cast<TableCell>().Any(cell=>!(cell.Background is SolidColorBrush brush) || brush.Color!=pendingColor))
                    throw new InvalidOperationException("Unresolved/legacy payment rows lost their high-contrast pale-yellow print treatment.");
        }
    }
}

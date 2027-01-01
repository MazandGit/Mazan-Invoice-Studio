using System;
using MazandashtInvoiceStudio.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MazandashtInvoiceStudio.Core.Tests
{
    [TestClass]
    public class SettlementTests
    {
        [DataTestMethod]
        [DataRow("sale", 500, "بدهکار")]
        [DataRow("sale", 1500, "بستانکار")]
        [DataRow("purchase", 500, "بستانکار")]
        [DataRow("purchase", 1500, "بدهکار")]
        [DataRow("sale", 1000, "تسویه")]
        [DataRow("purchase", 1000, "تسویه")]
        public void CounterpartyBalanceUsesInvoiceDirectionAndActualPayments(string kind,int paid,string expected)
        {
            var result=InvoiceFinance.Calculate(new FinanceInput {Subtotal=1000m,Paid=paid});
            Assert.AreEqual(expected,ReceiptWording.BalanceState(kind,result.Balance));
        }

        [TestMethod] public void NewChequeIsPendingAndNotPaidEvenWithDueDate()
        {
            var p=new SettlementPayment {Method="چک",Amount=123.45m,ChequeNumber="001",DueDate=DateTime.Today.AddDays(10)};
            p.Validate();Assert.IsFalse(p.IsConfirmed);Assert.IsNull(p.PaymentDate);Assert.AreEqual(0m,p.EffectiveAmount(true));
        }
        [TestMethod] public void ActualPaymentCanBeBeforeOrAfterDueDate()
        {
            foreach(int offset in new[]{-10,10})
            {
                var p=new SettlementPayment {Method="چک",Amount=123.45m,ChequeNumber="001",DueDate=DateTime.Today.AddDays(offset),PaymentDate=DateTime.Today,IsConfirmed=true};
                p.Validate();Assert.AreEqual(123.45m,p.EffectiveAmount(true));Assert.AreEqual(123m,p.EffectiveAmount(false));
            }
        }
        [TestMethod] public void ConfirmationRequiresActualPaymentDateAndRejectsFutureDate()
        {
            var p=new SettlementPayment {Amount=10m,PaymentDate=null};
            Assert.ThrowsException<ArgumentException>(()=>p.Validate());
            p.PaymentDate=DateTime.Today.AddDays(1);Assert.ThrowsException<ArgumentException>(()=>p.Validate());
        }
        [TestMethod] public void LegacyChequeKeepsHistoricalBalanceWithoutInventingConfirmation()
        {
            var p=new SettlementPayment {Method="چک",Amount=987.65m,ConfirmationState="legacy",PaymentDate=null};
            p.Validate();Assert.IsNull(p.ConfirmationChoice);Assert.AreEqual(987.65m,p.EffectiveAmount(true));StringAssert.Contains(p.StateLabel,"ثبت قدیمی");
            p.IsConfirmed=false;Assert.AreEqual(0m,p.EffectiveAmount(true));
        }
        [TestMethod] public void PendingChequeRequiresNumberAsSoonAsChequeMethodIsSelected()
        {
            var p=new SettlementPayment {Method="چک",Amount=10,DueDate=DateTime.Today};
            var missingNumber=Assert.ThrowsException<ArgumentException>(()=>p.Validate());
            StringAssert.Contains(missingNumber.Message,"شماره");
            p.ChequeNumber="001";p.Validate();
            p.IsConfirmed=true;Assert.ThrowsException<ArgumentException>(()=>p.Validate());
            p.PaymentDate=DateTime.Today;p.Validate();
        }
        [TestMethod] public void HistoricalZeroRowDoesNotBlockReadingOrReprinting()
        {
            var p=new SettlementPayment {Method="",Amount=0m,PaymentDate=null,ConfirmationState="legacy"};
            p.Validate();Assert.AreEqual(0m,p.EffectiveAmount(true));
        }
        [TestMethod] public void EditingHistoricalFinancialFieldsRequiresFreshConfirmation()
        {
            var p=new SettlementPayment {Amount=100m,ConfirmationState="legacy"};p.Amount=200m;
            Assert.IsFalse(p.IsConfirmed);Assert.AreEqual(0m,p.EffectiveAmount(true));
            p.ConfirmationState="legacy";p.Bank="بانک اصلاح‌شده";Assert.IsFalse(p.IsConfirmed);
        }
        [TestMethod] public void SwitchingToChequeClearsAssumedCashDateAndConfirmation()
        {
            var p=new SettlementPayment {Amount=10m,PaymentDate=DateTime.Today,IsConfirmed=true};p.Method="چک مدت‌دار";
            Assert.IsFalse(p.IsConfirmed);Assert.IsNull(p.PaymentDate);
        }
        [TestMethod] public void SignatureWordingUsesAccountNameAndSeparatesPurchaseFromSale()
        {
            StringAssert.Contains(ReceiptWording.Goods("sale","رضا احمدی"),"اینجانب رضا احمدی");
            StringAssert.Contains(ReceiptWording.Goods("sale","رضا احمدی"),"صحیح و سالم تحویل گرفتم");
            StringAssert.Contains(ReceiptWording.Goods("purchase","رضا احمدی"),"کلیهٔ ردیف‌ها و ملاحظات");
            StringAssert.Contains(ReceiptWording.Goods("purchase","رضا احمدی","شرکت نمونه"),"تحویل کالا به «شرکت نمونه»");
            Assert.IsFalse(ReceiptWording.Goods("purchase","رضا احمدی").Contains("وزن افت"));
            StringAssert.Contains(ReceiptWording.Payments,"به‌تنهایی به معنای وصول یا تسویه نیست");
            StringAssert.Contains(ReceiptWording.GoodsCaveat,"به‌تنهایی تأیید دریافت وجه یا تسویه");
            StringAssert.Contains(ReceiptWording.PendingPaymentReceiptCaveat,"پرداخت یا وصول");
            StringAssert.Contains(ReceiptWording.LegacyPaymentReceiptCaveat,"تطبیق با مدرک اولیه لازم است");
            StringAssert.Contains(ReceiptWording.CustomerInvoiceCaveat,"مغایرت یا شرط متفاوت را پیش از امضا");
            StringAssert.Contains(ReceiptWording.ManagementReview,"چک و تعهد تا زمان وصول قطعی تسویه محسوب نمی‌شوند");
        }
        [TestMethod] public void FractionalPersianLossRemainsDecimalInCalculation()
        {
            Assert.IsTrue(LocalizedNumberParser.TryParseDecimal("۲٫۷۵",out decimal loss));Assert.AreEqual(2.75m,loss);
            var result=InvoiceCalculationEngine.Calculate(new InvoiceLineCalculationInput {GrossWeightKg=100m,BasketCount=10,TarePerBasketKg=0.5m,LossPercent=loss,UnitPrice=1000m},0m,WeightRoundingDirection.Nearest);
            Assert.AreEqual(92.3875m,result.RawNetWeightKg);
        }
    }
}

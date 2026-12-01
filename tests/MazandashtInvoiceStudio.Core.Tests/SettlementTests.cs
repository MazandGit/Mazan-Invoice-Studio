using System;
using MazandashtInvoiceStudio.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MazandashtInvoiceStudio.Core.Tests
{
    [TestClass]
    public class SettlementTests
    {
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
        [TestMethod] public void ChequeMustHaveBothNumberAndDueDate()
        {
            var p=new SettlementPayment {Method="چک",Amount=10};Assert.ThrowsException<ArgumentException>(()=>p.Validate());
            p.ChequeNumber="001";Assert.ThrowsException<ArgumentException>(()=>p.Validate());
            p.DueDate=DateTime.Today;p.Validate();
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
        [TestMethod] public void SignatureWordingSeparatesGoodsFromSettlementAndUsesBothRoles()
        {
            StringAssert.Contains(ReceiptWording.Goods("sale"),"خریدار و تحویل‌گیرنده");
            StringAssert.Contains(ReceiptWording.Goods("purchase"),"فروشنده و تحویل‌دهنده");
            StringAssert.Contains(ReceiptWording.Payments,"به‌تنهایی به معنای وصول یا تسویه نیست");
            StringAssert.Contains(ReceiptWording.GoodsCaveat,"به‌تنهایی تأیید دریافت وجه یا تسویه");
        }
        [TestMethod] public void FractionalPersianLossRemainsDecimalInCalculation()
        {
            Assert.IsTrue(LocalizedNumberParser.TryParseDecimal("۲٫۷۵",out decimal loss));Assert.AreEqual(2.75m,loss);
            var result=InvoiceCalculationEngine.Calculate(new InvoiceLineCalculationInput {GrossWeightKg=100m,BasketCount=10,TarePerBasketKg=0.5m,LossPercent=loss,UnitPrice=1000m},0m,WeightRoundingDirection.Nearest);
            Assert.AreEqual(92.3875m,result.RawNetWeightKg);
        }
    }
}

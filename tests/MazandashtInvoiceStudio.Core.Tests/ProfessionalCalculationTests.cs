using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MazandashtInvoiceStudio.Core;
namespace MazandashtInvoiceStudio.Core.Tests
{
    [TestClass]
    public class ProfessionalCalculationTests
    {
        [TestMethod]
        public void OverpaymentRemainsAnExactCredit()
        {
            var line=InvoiceCalculationEngine.Calculate(new InvoiceLineCalculationInput {GrossWeightKg=0.3m,TarePerBasketKg=0.1m,BasketCount=1,UnitPrice=0.1m},0m,WeightRoundingDirection.Nearest);
            var totals=InvoiceCalculationEngine.CalculateTotals(new[]{line},0m,0m,new[]{0.03m});
            Assert.AreEqual(0.02m,totals.Total);Assert.AreEqual(-0.01m,totals.Balance);
            StringAssert.Contains(PersianText.Balance(totals.Balance),"بستانکاری");
            StringAssert.Contains(PersianText.Balance(totals.Balance),"۰.۰۱");
        }
        [TestMethod]
        public void DiscountCannotExceedPayableAndPaymentsCannotBeNegative()
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(()=>InvoiceCalculationEngine.CalculateTotals(null,1m,0m,null));
            Assert.ThrowsException<ArgumentException>(()=>InvoiceCalculationEngine.CalculateTotals(null,0m,0m,new[]{-1m}));
            Assert.ThrowsException<ArgumentOutOfRangeException>(()=>InvoiceCalculationEngine.CalculateTotals(null,0m,-1m,null));
        }
        [TestMethod]
        public void LargeAmountsFailRatherThanWrap()
        {
            Assert.ThrowsException<OverflowException>(()=>InvoiceCalculationEngine.Calculate(new InvoiceLineCalculationInput {GrossWeightKg=decimal.MaxValue,UnitPrice=2m},0m,WeightRoundingDirection.Nearest));
        }
        [TestMethod]
        public void RoundingUsesDecimalIncludingFractionalSteps()
        {
            Assert.AreEqual(1.25m,InvoiceCalculationEngine.ApplyRounding(1.13m,.25m,WeightRoundingDirection.Nearest));
            Assert.AreEqual(1m,InvoiceCalculationEngine.ApplyRounding(1.13m,.25m,WeightRoundingDirection.Down));
            Assert.AreEqual(1.13m,InvoiceCalculationEngine.ApplyRounding(1.13m,0m,WeightRoundingDirection.Up));
        }
        [TestMethod]
        public void PersianPresentationIsExplicitAndReceiptBalanceIsUnambiguous()
        {
            Assert.AreEqual("فاکتور ۱۲۳ / ۴۵۶",PersianText.Digits("فاکتور 123 / ٤٥٦"));
            StringAssert.Contains(PersianText.Balance(0m),"تسویه‌شده");
            StringAssert.Contains(PersianText.Balance(100m),"بدهکار");
        }
    }
}

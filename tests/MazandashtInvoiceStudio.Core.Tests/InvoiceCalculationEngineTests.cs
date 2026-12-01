using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Core.Tests
{
    [TestClass]
    public class InvoiceCalculationEngineTests
    {
        [TestMethod]
        public void ExactManualLossIsNotReconstructedFromRoundedDisplayPercentage()
        {
            var input=new InvoiceLineCalculationInput {GrossWeightKg=103m,BasketCount=6,TarePerBasketKg=.5m,LossPercent=1.2m,AbsoluteLossKg=1.234m,UnitPrice=1000m};
            var result=InvoiceCalculationEngine.Calculate(input,0,WeightRoundingDirection.Nearest);
            Assert.AreEqual(1.234m,result.LossWeightKg);Assert.AreEqual(98.766m,result.RawNetWeightKg);Assert.AreEqual(98766m,result.Amount);
        }
        [TestMethod]
        public void ManualLossRejectsNegativeAndExcessWeight()
        {
            foreach(var value in new[]{-1m,101m})Assert.ThrowsException<ArgumentException>(()=>InvoiceCalculationEngine.Calculate(new InvoiceLineCalculationInput {GrossWeightKg=100m,AbsoluteLossKg=value},0,WeightRoundingDirection.Nearest));
        }
        [TestMethod]
        public void ManualLossHonorsExistingWeightRoundingAndDecimalPolicy()
        {
            var result=InvoiceCalculationEngine.Calculate(new InvoiceLineCalculationInput {GrossWeightKg=100m,AbsoluteLossKg=1.234m,UnitPrice=10m,IncludeDecimals=false},0,WeightRoundingDirection.Nearest);
            Assert.AreEqual(98.766m,result.RawNetWeightKg);Assert.AreEqual(98m,result.BillableNetWeightKg);Assert.AreEqual(980m,result.Amount);
        }

        [TestMethod]
        public void CalculatesBasketTareBeforeLoss()
        {
            var result = InvoiceCalculationEngine.Calculate(
                new InvoiceLineCalculationInput
                {
                    GrossWeightKg = 1000m,
                    BasketCount = 40,
                    TarePerBasketKg = 0.5m,
                    LossPercent = 2m,
                    UnitPrice = 125000m
                },
                0m,
                WeightRoundingDirection.Nearest);

            Assert.AreEqual(20m, result.BasketTareTotalKg);
            Assert.AreEqual(980m, result.WeightBeforeLossKg);
            Assert.AreEqual(19.6m, result.LossWeightKg);
            Assert.AreEqual(960.4m, result.RawNetWeightKg);
            Assert.AreEqual(960.4m, result.BillableNetWeightKg);
            Assert.AreEqual(120050000m, result.Amount);
        }

        [TestMethod]
        public void RoundsByStepAndDirection()
        {
            Assert.AreEqual(960m, InvoiceCalculationEngine.ApplyRounding(960.4m, 1m, WeightRoundingDirection.Nearest));
            Assert.AreEqual(961m, InvoiceCalculationEngine.ApplyRounding(960.4m, 1m, WeightRoundingDirection.Up));
            Assert.AreEqual(960m, InvoiceCalculationEngine.ApplyRounding(960.4m, 1m, WeightRoundingDirection.Down));
            Assert.AreEqual(962m, InvoiceCalculationEngine.ApplyRounding(960.4m, 2m, WeightRoundingDirection.Up));
            Assert.AreEqual(960m, InvoiceCalculationEngine.ApplyRounding(960.4m, 2m, WeightRoundingDirection.Down));
            Assert.AreEqual(965m, InvoiceCalculationEngine.ApplyRounding(960.4m, 5m, WeightRoundingDirection.Up));
            Assert.AreEqual(960m, InvoiceCalculationEngine.ApplyRounding(960.4m, 5m, WeightRoundingDirection.Nearest));
        }

        [TestMethod]
        public void NearestRoundingUsesAwayFromZeroMidpoint()
        {
            Assert.AreEqual(961m, InvoiceCalculationEngine.ApplyRounding(960.5m, 1m, WeightRoundingDirection.Nearest));
        }

        [TestMethod]
        public void NeverProducesNegativeNetWeightWhenTareExceedsGross()
        {
            var result = InvoiceCalculationEngine.Calculate(
                new InvoiceLineCalculationInput
                {
                    GrossWeightKg = 10m,
                    BasketCount = 10,
                    TarePerBasketKg = 2m,
                    LossPercent = 5m,
                    UnitPrice = 100m
                },
                0m,
                WeightRoundingDirection.Nearest);

            Assert.AreEqual(0m, result.WeightBeforeLossKg);
            Assert.AreEqual(0m, result.RawNetWeightKg);
            Assert.AreEqual(0m, result.Amount);
        }

        [TestMethod]
        public void RejectsInvalidLossAndNegativeInputs()
        {
            var invalidLoss = InvoiceCalculationEngine.ValidateLine(
                new InvoiceLineCalculationInput { GrossWeightKg = 100m, LossPercent = 100.01m },
                0m);
            var negativeGross = InvoiceCalculationEngine.ValidateLine(
                new InvoiceLineCalculationInput { GrossWeightKg = -1m, LossPercent = 0m },
                0m);

            Assert.IsTrue(invalidLoss.Count > 0);
            Assert.IsTrue(negativeGross.Count > 0);
            Assert.ThrowsException<ArgumentException>(() =>
                InvoiceCalculationEngine.Calculate(
                    new InvoiceLineCalculationInput { GrossWeightKg = -1m },
                    0m,
                    WeightRoundingDirection.Nearest));
        }

        [TestMethod]
        public void CalculatesInvoiceTotalsAndOutstandingBalance()
        {
            var line = InvoiceCalculationEngine.Calculate(
                new InvoiceLineCalculationInput
                {
                    GrossWeightKg = 100m,
                    BasketCount = 0,
                    TarePerBasketKg = 0m,
                    LossPercent = 0m,
                    UnitPrice = 1000m
                },
                0m,
                WeightRoundingDirection.Nearest);

            var totals = InvoiceCalculationEngine.CalculateTotals(
                new[] { line },
                discountAmount: 5000m,
                extraCost: 2000m,
                paymentAmounts: new[] { 50000m, 10000m });

            Assert.AreEqual(100000m, totals.Subtotal);
            Assert.AreEqual(97000m, totals.Total);
            Assert.AreEqual(60000m, totals.Paid);
            Assert.AreEqual(37000m, totals.Balance);
            Assert.AreEqual(100m, totals.NetWeightKg);
        }

        [TestMethod]
        public void ParsesPersianAndArabicDigitsAndSeparators()
        {
            decimal value;
            Assert.IsTrue(LocalizedNumberParser.TryParseDecimal("۱٬۲۳۴٫۵۶", out value));
            Assert.AreEqual(1234.56m, value);
            Assert.IsTrue(LocalizedNumberParser.TryParseDecimal("١,٢٣٤.٥٦", out value));
            Assert.AreEqual(1234.56m, value);
        }

        [TestMethod]
        public void RejectsMalformedLocalizedNumber()
        {
            decimal value;
            Assert.IsFalse(LocalizedNumberParser.TryParseDecimal("۱۲۳الف", out value));
        }
    }
}

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MazandashtInvoiceStudio.Core;
namespace MazandashtInvoiceStudio.Core.Tests
{
    [TestClass] public class InvoicePolicyTests
    {
        [DataTestMethod]
        [DataRow("0508","1405/05/08")][DataRow("۰۵۰۸","1405/05/08")][DataRow("14050508","1405/05/08")][DataRow("050508","1405/05/08")][DataRow("5/8","1405/05/08")][DataRow("1405/05/08","1405/05/08")][DataRow("08","1405/09/08")]
        public void JalaliShortcuts(string input,string expected)
        {Assert.IsTrue(JalaliDate.TryParse(input,new DateTime(2026,11,29),out DateTime date));Assert.AreEqual(expected,JalaliDate.Format(date));}
        [TestMethod] public void JalaliRejectsInvalidDatesAndChecksLeapYear()
        {Assert.IsFalse(JalaliDate.TryParse("1400/12/30",DateTime.Today,out _));Assert.IsFalse(JalaliDate.TryParse("1399/13/1",DateTime.Today,out _));Assert.IsFalse(JalaliDate.TryParse("123",DateTime.Today,out _));Assert.IsTrue(JalaliDate.TryParse("1399/12/30",DateTime.Today,out _));}
        [TestMethod] public void TaxAfterDiscountAndFinalRoundingAreIndependent()
        {var r=InvoiceFinance.Calculate(new FinanceInput {Subtotal=1000,Discount=100,Extra=20,Freight=30,FreightTreatment="buyer",TaxEnabled=true,TaxPercent=9,RoundStep=100,RoundDirection="up"});Assert.AreEqual(81m,r.Tax);Assert.AreEqual(1031m,r.BeforeRounding);Assert.AreEqual(1100m,r.Payable);Assert.AreEqual(69m,r.RoundingDifference);}
        [TestMethod] public void ChargesCanBeIncludedInTaxBaseExplicitly()
        {var r=InvoiceFinance.Calculate(new FinanceInput {Subtotal=1000,Extra=100,TaxEnabled=true,TaxPercent=10,TaxOnCharges=true});Assert.AreEqual(110m,r.Tax);Assert.AreEqual(1210m,r.Payable);}
        [DataTestMethod][DataRow("buyer",1100,950)][DataRow("owner",1000,850)][DataRow("display",1000,950)]
        public void FreightHasThreeExplicitTreatments(string mode,int buyer,int owner)
        {var r=InvoiceFinance.Calculate(new FinanceInput {Subtotal=1000,Freight=100,FreightTreatment=mode,Consignment=true,CommissionPercent=5});Assert.AreEqual((decimal)buyer,r.Payable);Assert.AreEqual((decimal)owner,r.OwnerSettlement);}
        [TestMethod] public void SaleWithSettlementDeductsGrossCommissionAndCostsFromBuyerInvoice()
        {
            var r=InvoiceFinance.Calculate(new FinanceInput
            {
                Subtotal=10000m,Discount=1000m,Extra=300m,Freight=200m,CommissionPercent=10m,
                SaleWithSettlement=true,CommissionInputMode="percent",TaxEnabled=true,TaxPercent=9m
            });
            Assert.AreEqual(1000m,r.Commission,"Commission must be based on the gross subtotal before discount.");
            Assert.AreEqual(300m,r.Extra);
            Assert.AreEqual(200m,r.FreightCharged);
            Assert.AreEqual(7500m,r.TaxBase);
            Assert.AreEqual(675m,r.Tax);
            Assert.AreEqual(8175m,r.Payable,"The deductions lower the buyer's invoice amount before tax.");
        }
        [TestMethod] public void LegacySaleUsesThePreSettlementFormulaWhenNoIndependentSnapshotExists()
        {
            var input = new FinanceInput
            {
                Subtotal = 10000m, Discount = 1000m, Extra = 300m, Freight = 200m,
                CommissionPercent = 10m, CommissionAmount = 500m, CommissionInputMode = "amount",
                SaleWithSettlement = true, TaxEnabled = true, TaxPercent = 9m
            };
            FinanceResult legacy = InvoiceFinance.CalculateLegacy(input);
            FinanceResult current = InvoiceFinance.Calculate(input);
            Assert.AreEqual(9000m, legacy.TaxBase);
            Assert.AreEqual(810m, legacy.Tax);
            Assert.AreEqual(10110m, legacy.Payable);
            Assert.AreEqual(0m, legacy.Commission);
            Assert.AreEqual(500m, current.Commission);
            Assert.AreEqual(8720m, current.Payable);
            Assert.AreNotEqual(current.Payable, legacy.Payable);
        }
        [TestMethod] public void LegacyConsignmentKeepsTheHistoricalPercentageCommission()
        {
            var legacy = InvoiceFinance.CalculateLegacy(new FinanceInput
            {
                Subtotal = 10000m, Discount = 1000m, Extra = 300m, Freight = 200m,
                ExtraTreatment = "owner", FreightTreatment = "owner", Consignment = true,
                CommissionPercent = 10m, CommissionAmount = 500m, CommissionInputMode = "amount"
            });
            Assert.AreEqual(900m, legacy.Commission);
            Assert.AreEqual(9000m, legacy.Payable);
            Assert.AreEqual(7600m, legacy.OwnerSettlement);
        }
        [TestMethod] public void SaleWithSettlementSupportsAmountAsTheOtherSideOfCommissionInput()
        {
            var r=InvoiceFinance.Calculate(new FinanceInput
            {
                Subtotal=10000m,Discount=1000m,Extra=300m,Freight=200m,CommissionAmount=875m,
                CommissionPercent=8.75m,CommissionInputMode="amount",SaleWithSettlement=true
            });
            Assert.AreEqual(875m,r.Commission);
            Assert.AreEqual(7625m,r.Payable);
        }
        [TestMethod] public void SaleWithSettlementRejectsDeductionsGreaterThanGrossSale()
        {
            Assert.ThrowsException<ArgumentException>(()=>InvoiceFinance.Calculate(new FinanceInput
            {
                Subtotal=100m,Discount=10m,Extra=40m,Freight=30m,CommissionAmount=25m,
                CommissionInputMode="amount",SaleWithSettlement=true
            }));
        }
        [TestMethod] public void ExtraChargeMayBeDisplayOnly()
        {var r=InvoiceFinance.Calculate(new FinanceInput {Subtotal=1000,Extra=100,ExtraTreatment="display"});Assert.AreEqual(1000m,r.Payable);}
        [TestMethod] public void RemovingDecimalsFromCalculationIsExplicit()
        {var exact=InvoiceCalculationEngine.Calculate(new InvoiceLineCalculationInput {GrossWeightKg=10.9m,UnitPrice=2.9m},0,WeightRoundingDirection.Nearest);var truncated=InvoiceCalculationEngine.Calculate(new InvoiceLineCalculationInput {GrossWeightKg=10.9m,UnitPrice=2.9m,IncludeDecimals=false},0,WeightRoundingDirection.Nearest);Assert.AreEqual(31.61m,exact.Amount);Assert.AreEqual(20m,truncated.Amount);var f=InvoiceFinance.Calculate(new FinanceInput {Subtotal=20,TaxEnabled=true,TaxPercent=9,CalculateDecimals=false});Assert.AreEqual(1m,f.Tax);Assert.AreEqual(21m,f.Payable);}
        [TestMethod] public void LegacyDiscountAcrossExtraChargesKeepsOriginalPayable()
        {var f=InvoiceFinance.Calculate(new FinanceInput {Subtotal=100,Discount=150,Extra=100,TaxPercent=9,TaxEnabled=true});Assert.AreEqual(50m,f.Payable);Assert.AreEqual(0m,f.TaxBase);Assert.AreEqual(0m,f.Tax);}
        [TestMethod] public void PercentageDiscountIsSubtractedAndZeroVatIsValid()
        {var f=InvoiceFinance.Calculate(new FinanceInput {Subtotal=1000,DiscountMode="percent",DiscountPercent=10,TaxEnabled=true,TaxPercent=0});Assert.AreEqual(100m,f.Discount);Assert.AreEqual(0m,f.Tax);Assert.AreEqual(900m,f.Payable);}
        [TestMethod] public void InvalidOwnerModeAndTaxCannotSilentlyAffectTotals()
        {Assert.ThrowsException<ArgumentException>(()=>InvoiceFinance.Calculate(new FinanceInput {Subtotal=100,FreightTreatment="owner"}));Assert.ThrowsException<ArgumentException>(()=>InvoiceFinance.Calculate(new FinanceInput {Subtotal=100,TaxPercent=101}));}
        [TestMethod] public void SignedBalanceNamesWhoOwesWhom()
        {
            Assert.AreEqual("تسویه", InvoiceFinance.CounterpartyBalanceLabel("sale", 0m));
            Assert.AreEqual("تسویه", PersianText.Balance(0m));
            Assert.AreEqual("بدهی خریدار به ما", InvoiceFinance.CounterpartyBalanceLabel("sale", 25m));
            Assert.AreEqual("طلب خریدار از ما", InvoiceFinance.CounterpartyBalanceLabel("sale", -25m));
            Assert.AreEqual("بدهی ما به فروشنده", InvoiceFinance.CounterpartyBalanceLabel("purchase", 25m));
            Assert.AreEqual("طلب ما از فروشنده", InvoiceFinance.CounterpartyBalanceLabel("purchase", -25m));
            Assert.AreEqual("بدهی ما به فروشنده Acme", InvoiceFinance.CounterpartyBalanceLabel("purchase", 25m, "ما", "Acme"));
            Assert.AreEqual("بدهی خریدار Acme به فروشنده ما", InvoiceFinance.CounterpartyBalanceLabel("sale", 25m, "ما", "Acme"));
            Assert.AreEqual("طلب خریدار Acme از فروشنده ما", InvoiceFinance.CounterpartyBalanceLabel("sale", -25m, "ما", "Acme"));
            Assert.AreEqual("تسویه", InvoiceFinance.CounterpartyBalanceLabel("purchase", 0m, "ما", "Acme"));
        }
    }
}

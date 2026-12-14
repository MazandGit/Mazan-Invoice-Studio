using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Core.Tests
{
    [TestClass]
    public class SettlementReconciliationTests
    {
        [TestMethod]
        public void LowPriceAssignmentCannotExceedCheaperGradeCapacity()
        {
            var invoice = new[]
            {
                new SettlementWeightLine { Grade = "درجه یک", Packaging = "کارتن", Price = 10m, Quantity = 6m, WeightKg = 60m },
                new SettlementWeightLine { Grade = "درجه دو", Packaging = "سبد", Price = 20m, Quantity = 4m, WeightKg = 40m }
            };
            var settlement = new[]
            {
                new SettlementWeightLine { Grade = "درجه یک", Packaging = "کارتن", Price = 10m, Quantity = 8m, WeightKg = 80m },
                new SettlementWeightLine { Grade = "درجه دو", Packaging = "سبد", Price = 20m, Quantity = 2m, WeightKg = 20m }
            };

            SettlementReconciliationResult result = SettlementReconciliation.Analyze(invoice, settlement);

            Assert.IsTrue(result.HasPriceBoundaryExcess);
            Assert.AreEqual(20m, result.PriceBoundaries.Single(boundary => boundary.Price == 10m).ExcessKg);
            Assert.AreEqual(0m, result.PriceBoundaries.Single(boundary => boundary.Price == 20m).ExcessKg);
            Assert.AreEqual(0m, result.TotalWeightDifferenceKg);
        }

        [TestMethod]
        public void HigherPricedClassificationIsAcceptedWithinTotalCapacity()
        {
            var invoice = new[]
            {
                new SettlementWeightLine { Grade = "ارزان", Packaging = "سبد", Price = 10m, WeightKg = 60m },
                new SettlementWeightLine { Grade = "گران", Packaging = "کارتن", Price = 20m, WeightKg = 40m }
            };
            var settlement = new[]
            {
                new SettlementWeightLine { Grade = "ارزان", Packaging = "سبد", Price = 10m, WeightKg = 30m },
                new SettlementWeightLine { Grade = "گران", Packaging = "کارتن", Price = 20m, WeightKg = 70m }
            };

            SettlementReconciliationResult result = SettlementReconciliation.Analyze(invoice, settlement);

            Assert.IsFalse(result.HasPriceBoundaryExcess);
            Assert.AreEqual(0m, result.PriceBoundaries.Single(boundary => boundary.Price == 10m).ExcessKg);
            Assert.AreEqual(0m, result.PriceBoundaries.Single(boundary => boundary.Price == 20m).ExcessKg);
        }

        [TestMethod]
        public void ComparisonSeparatesGradePackagingAndPriceAndReportsMissingRows()
        {
            var invoice = new[]
            {
                new SettlementWeightLine { Grade = "پرتقال", Packaging = "سبد", Price = 5m, Quantity = 2m, WeightKg = 20m },
                new SettlementWeightLine { Grade = "پرتقال", Packaging = "کارتن", Price = 5m, Quantity = 1m, WeightKg = 10m }
            };
            var settlement = new[]
            {
                new SettlementWeightLine { Grade = "پرتقال", Packaging = "سبد", Price = 6m, Quantity = 3m, WeightKg = 35m }
            };

            SettlementReconciliationResult result = SettlementReconciliation.Analyze(invoice, settlement);

            Assert.AreEqual(3, result.Lines.Count);
            Assert.AreEqual(-20m, result.Lines.Single(line => line.Packaging == "سبد" && line.Price == 5m).WeightDifferenceKg);
            Assert.AreEqual(-10m, result.Lines.Single(line => line.Packaging == "کارتن").WeightDifferenceKg);
            Assert.AreEqual(35m, result.Lines.Single(line => line.Price == 6m).SettlementWeightKg);
            Assert.AreEqual(5m, result.PriceBoundaries.Single(boundary => boundary.Price == 6m).ExcessKg);
            Assert.IsTrue(result.HasPriceBoundaryExcess);
        }

        [TestMethod]
        public void UnlinkedHistoricalRecordCanUseOnlyItsTotalWeighbridgeCapacity()
        {
            var settlement = new[]
            {
                new SettlementWeightLine { Grade = "محصول", Packaging = "سبد", Price = 100m, WeightKg = 105m }
            };

            SettlementReconciliationResult result = SettlementReconciliation.Analyze(null, settlement, 100m);

            Assert.IsFalse(result.HasInvoicePriceCapacity);
            Assert.AreEqual(5m, result.FallbackExcessKg);
            Assert.IsTrue(result.ExceedsFallbackCapacity);
            Assert.AreEqual(0, result.PriceBoundaries.Count);
        }

        [TestMethod]
        public void OcrTextCreatesEditablePersianDigitProposalsWithoutSaving()
        {
            var proposals = SettlementOcrTextParser.Parse("پرتقال ممتاز ۱۰ ۱۲۳٫۵ ۲۵٬۰۰۰\nسرستون قیمت وزن");

            Assert.AreEqual(1, proposals.Count);
            Assert.AreEqual("پرتقال ممتاز", proposals[0].Grade);
            Assert.AreEqual("نامشخص", proposals[0].Packaging);
            Assert.AreEqual(10m, proposals[0].Quantity);
            Assert.AreEqual(123.5m, proposals[0].WeightKg);
            Assert.AreEqual(25000m, proposals[0].Price);
            Assert.AreEqual("پرتقال ممتاز ۱۰ ۱۲۳٫۵ ۲۵٬۰۰۰", proposals[0].RawText);
        }
    }
}

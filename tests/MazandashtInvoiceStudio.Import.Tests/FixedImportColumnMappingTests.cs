using System;
using System.Collections.Generic;
using System.Data;
using MazandashtInvoiceStudio.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MazandashtInvoiceStudio.Import.Tests
{
    [TestClass]
    public class FixedImportColumnMappingTests
    {
        [TestMethod]
        public void FixedDestinationsOfferSourceSuggestionsAndPreserveUnselectedColumns()
        {
            var source = new DataTable();
            source.Columns.Add("تاریخ رویداد");
            source.Columns.Add("مبلغ واریز");
            source.Columns.Add("یادداشت حسابدار");
            var destinations = new[]
            {
                new KeyValuePair<string, string>("DATE", "تاریخ"),
                new KeyValuePair<string, string>("AMOUNT", "مبلغ"),
                new KeyValuePair<string, string>("EXTRA", "فیلد اضافی")
            };
            var suggestions = new Dictionary<string, string>
            {
                ["تاریخ رویداد"] = "DATE",
                ["مبلغ واریز"] = "AMOUNT",
                ["یادداشت حسابدار"] = "EXTRA"
            };

            Dictionary<string, string> fixedRows = FixedImportColumnMapping.SuggestDestinations(destinations, suggestions, "EXTRA");
            Assert.AreEqual("تاریخ رویداد", fixedRows["DATE"]);
            Assert.AreEqual("مبلغ واریز", fixedRows["AMOUNT"]);
            Assert.AreEqual(2, fixedRows.Count, "The extra-field bucket is not a user-selectable fixed destination.");

            Dictionary<string, string> sourceMapping = FixedImportColumnMapping.ToSourceDestinations(source, fixedRows, "EXTRA");
            Assert.AreEqual("DATE", sourceMapping["تاریخ رویداد"]);
            Assert.AreEqual("AMOUNT", sourceMapping["مبلغ واریز"]);
            Assert.AreEqual("EXTRA", sourceMapping["یادداشت حسابدار"]);
        }

        [TestMethod]
        public void MultipleSourceColumnsCanFeedOneDestinationAndOneSourceCanBeReused()
        {
            var source = new DataTable();
            source.Columns.Add("نام کامل");
            source.Columns.Add("نام تکمیلی");
            var selections = new Dictionary<string, IEnumerable<string>>
            {
                ["CUSTOMER_NAME"] = new[] { "نام کامل", "نام تکمیلی" },
                ["DESCRIPTION"] = new[] { "نام کامل" }
            };

            Dictionary<string, List<string>> result = FixedImportColumnMapping.ToMultipleSourceDestinations(source, selections);

            CollectionAssert.AreEqual(new[] { "نام کامل", "نام تکمیلی" }, result["CUSTOMER_NAME"]);
            CollectionAssert.AreEqual(new[] { "نام کامل" }, result["DESCRIPTION"]);
        }

        [TestMethod]
        public void OneSourceColumnCannotBeSelectedForSeveralFixedDestinations()
        {
            var source = new DataTable();
            source.Columns.Add("Amount");
            var destinations = new Dictionary<string, string>
            {
                ["DEPOSIT"] = "Amount",
                ["WITHDRAWAL"] = "Amount"
            };

            FormatException error = Assert.ThrowsException<FormatException>(() =>
                FixedImportColumnMapping.ToSourceDestinations(source, destinations, "EXTRA"));
            StringAssert.Contains(error.Message, "هم‌زمان");
        }

        [TestMethod]
        public void AStaleSourceSelectionIsRejectedInsteadOfSilentlyDropped()
        {
            var source = new DataTable();
            source.Columns.Add("Amount");
            var destinations = new Dictionary<string, string> { ["DEPOSIT"] = "Deleted column" };

            StringAssert.Contains(Assert.ThrowsException<FormatException>(() =>
                FixedImportColumnMapping.ToSourceDestinations(source, destinations, "EXTRA")).Message, "وجود ندارد");
        }
    }
}

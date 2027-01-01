using System.Collections.Generic;
using MazandashtInvoiceStudio.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MazandashtInvoiceStudio.Import.Tests
{
    [TestClass]
    public class InvoiceFooterTemplateTests
    {
        [TestMethod]
        public void ExpandsEnglishAndPersianPlaceholderKeysWithoutChangingUnknownCodes()
        {
            var values = new Dictionary<string, string>
            {
                ["InvoiceNumber"] = "۱۰۲۴",
                ["CustomerName"] = "مشتری آزمایشی",
                ["نام مشتری"] = "مشتری آزمایشی",
                ["Total"] = "۱۲۵٬۰۰۰",
                ["Currency"] = "تومان"
            };

            string result = InvoiceFooterTemplate.Expand(
                "فاکتور {Invoice Number} برای {نام مشتری} به مبلغ {Total} {Currency} · {Unrecognized}", values);

            Assert.AreEqual("فاکتور ۱۰۲۴ برای مشتری آزمایشی به مبلغ ۱۲۵٬۰۰۰ تومان · {Unrecognized}", result);
        }

        [TestMethod]
        public void EmptyValuesBecomeBlankAndMultilineTextIsPreserved()
        {
            var values = new Dictionary<string, string> { ["Phone"] = null };

            string result = InvoiceFooterTemplate.Expand("خط اول\nشماره تماس: {Phone}", values);

            Assert.AreEqual("خط اول\nشماره تماس: ", result);
        }
    }
}

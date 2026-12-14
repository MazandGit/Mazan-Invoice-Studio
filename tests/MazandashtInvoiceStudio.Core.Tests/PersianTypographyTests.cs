using Microsoft.VisualStudio.TestTools.UnitTesting;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Core.Tests
{
    [TestClass]
    public class PersianTypographyTests
    {
        [TestMethod]
        public void Normalize_UsesPersianLettersAndPunctuationWithoutChangingNumberSeparators()
        {
            Assert.AreEqual("کالای تست، شماره ۱,۲۰۰؛ تأیید؟", PersianTypography.Digits("كالاى تست, شماره 1,200; تأييد?"));
        }

        [TestMethod]
        public void ReceiptCopy_SeparatesGoodsDeliveryFromPaymentSettlement()
        {
            Assert.IsTrue(ReceiptWording.GoodsCaveat.Contains("فقط تحویل کالا"));
            Assert.IsTrue(ReceiptWording.Payments.Contains("پرداخت قطعی محسوب نمی‌شود"));
            Assert.IsTrue(ReceiptWording.Goods("purchase", "خریدار", "مازندشت").Contains("«مازندشت»"));
        }
    }
}

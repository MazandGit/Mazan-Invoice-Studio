using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Core.Tests
{
    [TestClass]
    public class PrintColumnLayoutTests
    {
        private static readonly double[] Defaults = {42,180,65,90,90,90,110,58};
        [TestMethod] public void EveryPaperUsesAnIndependentPersistentColumnProfile()
        {
            Assert.AreEqual("PrintColumnWidthsA4", PrintColumnLayout.SettingKey("A4"));
            Assert.AreEqual("PrintColumnWidthsA5", PrintColumnLayout.SettingKey("A5"));
            Assert.AreEqual("PrintColumnWidthsA3", PrintColumnLayout.SettingKey("A3"));
            Assert.AreEqual("PrintColumnWidthsLetter", PrintColumnLayout.SettingKey("Letter"));
            Assert.AreEqual("PrintColumnWidthsCustom", PrintColumnLayout.SettingKey("Custom"));
            Assert.AreEqual("PrintColumnWidthsLetter", PrintColumnLayout.SettingKey(" letter "));
            Assert.AreEqual("PrintColumnWidthsCustom", PrintColumnLayout.SettingKey("custom"));
            Assert.AreEqual("PrintColumnWidthsA4", PrintColumnLayout.SettingKey("unsupported"));
        }
        [TestMethod] public void TypographyAndPageGeometrySettingsHaveIndependentPaperProfiles()
        {
            Assert.AreEqual("PrintFontSizeA4", PrintColumnLayout.PaperProfileSettingKey("PrintFontSize", "A4"));
            Assert.AreEqual("PrintMarginMmA5", PrintColumnLayout.PaperProfileSettingKey("PrintMarginMm", "A5"));
            Assert.AreEqual("PrintOrientationA3", PrintColumnLayout.PaperProfileSettingKey("PrintOrientation", "A3"));
            Assert.AreEqual("PrintFitOnePageLetter", PrintColumnLayout.PaperProfileSettingKey("PrintFitOnePage", "Letter"));
            Assert.AreEqual("PrintRowPaddingCustom", PrintColumnLayout.PaperProfileSettingKey("PrintRowPadding", "Custom"));
        }
        [TestMethod] public void SettingsAndPrintShareTheSamePerPaperDefaults()
        {
            var a4 = new double[] {34,180,58,58,70,75,72,88};
            var a5 = new double[] {18,82,36,32,42,42,38,48};
            CollectionAssert.AreEqual(a4, PrintColumnLayout.DefaultWidths("A4"));
            CollectionAssert.AreEqual(a5, PrintColumnLayout.DefaultWidths("A5"));
            CollectionAssert.AreEqual(a4, PrintColumnLayout.DefaultWidths("A3"));
            CollectionAssert.AreEqual(a4, PrintColumnLayout.DefaultWidths("Letter"));
            CollectionAssert.AreEqual(a4, PrintColumnLayout.DefaultWidths("Custom"));
            Assert.AreEqual("34,180,58,58,70,75,72,88", PrintColumnLayout.DefaultWidthsText("A4"));
            Assert.AreEqual("18,82,36,32,42,42,38,48", PrintColumnLayout.DefaultWidthsText("A5"));
        }
        [TestMethod] public void PaperWidthsKeepTheirLogicalPositionsWhenOptionalColumnsAreHidden()
        {
            var widths = PrintColumnLayout.Parse("18,82,32,42,45,38,48,35", Defaults);
            CollectionAssert.AreEqual(new double[] {18,82,38,35,32}, new[] {-1,0,6,8,11}.SelectWidth(widths));
        }
        [TestMethod] public void LegacySevenWidthProfilesKeepTheirWidthsAndUseTheNewDateDefault()
        {
            var widths = PrintColumnLayout.Parse("18,82,35,42,45,38,48", Defaults);
            CollectionAssert.AreEqual(new double[] {18,82,65,35,42,45,38,48}, widths);
        }
        [TestMethod] public void EventDateColumnUsesItsOwnPaperWidth()
        {
            Assert.AreEqual(2, PrintColumnLayout.PaperIndex(11));
            Assert.AreEqual(3, PrintColumnLayout.PaperIndex(2));
            Assert.AreEqual(4, PrintColumnLayout.PaperIndex(3));
            Assert.AreEqual(5, PrintColumnLayout.PaperIndex(6));
            Assert.AreEqual(6, PrintColumnLayout.PaperIndex(7));
            Assert.AreEqual(7, PrintColumnLayout.PaperIndex(8));
        }
        [DataTestMethod]
        [DataRow("18,82,32")]
        [DataRow("NaN,82,32,42,45,38,48,58")]
        [DataRow("Infinity,82,32,42,45,38,48,58")]
        [DataRow("0,82,32,42,45,38,48,58")]
        [DataRow("18,82,32,42,45,38,48,401")]
        public void InvalidSavedWidthsFallBackToSafeValues(string setting)
        {
            var actual = PrintColumnLayout.Parse(setting, Defaults); CollectionAssert.AreEqual(Defaults, actual);
            actual[0] = 100; Assert.AreEqual(42d, Defaults[0]);
        }
        [TestMethod] public void UnknownColumnCannotShiftWidthsOntoAnotherColumn() =>
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => PrintColumnLayout.PaperIndex(5));
    }
    internal static class LayoutTestExtensions
    {
        internal static double[] SelectWidth(this int[] styles,double[] widths) => Array.ConvertAll(styles, style => widths[PrintColumnLayout.PaperIndex(style)]);
    }
}

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MazandashtInvoiceStudio.Core;
namespace MazandashtInvoiceStudio.Core.Tests
{
    [TestClass] public class WorkspaceTests
    {
        [DataTestMethod][DataRow(0,"صفر تومان")][DataRow(1,"یک تومان")][DataRow(1000,"هزار تومان")][DataRow(1234567,"یک میلیون و دویست و سی و چهار هزار و پانصد و شصت و هفت تومان")]
        public void WholeMoneyWords(int value,string text)=>Assert.AreEqual(text,PersianMoneyWords.Format(value,"تومان"));
        [TestMethod] public void FractionsAndUnitsAndDisplayRoundingMatch()
        {Assert.AreEqual("دوازده و سی و چهار صدم ریال",PersianMoneyWords.Format(12.34m,"ریال"));Assert.AreEqual("سیزده تومان",PersianMoneyWords.Format(12.5m,"تومان",false));StringAssert.StartsWith(PersianMoneyWords.Format(-10,"ریال"),"منفی ده");Assert.IsFalse(string.IsNullOrWhiteSpace(PersianMoneyWords.Format(decimal.MaxValue,"ریال")));}
        [TestMethod] public void CsvPreservesLeadingZerosQuotedDelimitersAndNewlines()
        {var rows=TabularText.Csv("code,name,note\r\n0001,\"رضا، علی\",\"line1\nline2\"\r\n0002,\"a,b\",\"a\"\"b\"");Assert.AreEqual(3,rows.Count);Assert.AreEqual("0001",rows[1][0]);Assert.AreEqual("line1\nline2",rows[1][2]);Assert.AreEqual("a,b",rows[2][1]);Assert.AreEqual("a\"b",rows[2][2]);var again=TabularText.Csv(TabularText.WriteCsv(rows));Assert.AreEqual(rows[1][2],again[1][2]);}
        [TestMethod] public void CsvSupportsTabsAndSemicolonsAndRejectsBrokenQuotes()
        {Assert.AreEqual("b",TabularText.Csv("a;b",';')[0][1]);Assert.AreEqual("b",TabularText.Csv("a\tb",'\t')[0][1]);Assert.ThrowsException<FormatException>(()=>TabularText.Csv("a,\"unclosed"));Assert.ThrowsException<FormatException>(()=>TabularText.Csv("\"a\"x,b"));}
        [TestMethod] public void HtmlReadsOnlyPlainTableText()
        {var rows=TabularText.Html("<html><script>throw 1</script><table><tr><th>کد</th><th>نام</th></tr><tr><td>0001</td><td>الف &amp; ب<br>خط دوم</td></tr></table></html>");Assert.AreEqual("0001",rows[1][0]);Assert.AreEqual("الف & ب\nخط دوم",rows[1][1]);}
        [TestMethod] public void HtmlRejectsAmbiguousTablesAndMergedCells()
        {Assert.ThrowsException<FormatException>(()=>TabularText.Html("<table></table><table></table>"));Assert.ThrowsException<FormatException>(()=>TabularText.Html("<table><tr><td colspan='2'>a</td></tr></table>"));}
        [TestMethod] public void PercentDiscountHasIndependentPerInvoiceEffect()
        {var f=InvoiceFinance.Calculate(new FinanceInput {Subtotal=1000,DiscountMode="percent",DiscountPercent=12.5m,TaxEnabled=true,TaxPercent=10});Assert.AreEqual(125m,f.Discount);Assert.AreEqual(87.5m,f.Tax);Assert.AreEqual(962.5m,f.Payable);Assert.ThrowsException<ArgumentException>(()=>InvoiceFinance.Calculate(new FinanceInput {Subtotal=1000,DiscountMode="percent",DiscountPercent=101}));}
    }
}

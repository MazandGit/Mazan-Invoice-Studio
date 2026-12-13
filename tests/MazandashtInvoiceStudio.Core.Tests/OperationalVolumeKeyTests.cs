using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MazandashtInvoiceStudio.Core;
namespace MazandashtInvoiceStudio.Core.Tests
{
    [TestClass]
    public class OperationalVolumeKeyTests
    {
        private static string LegacyKey(string uid,string product,string basket)=>uid+":"+product.Length+":"+product+basket;

        [TestMethod]
        public void VolumeKeyAvoidsLegacyCollisionWhenIdentifiersContainSeparators()
        {
            Assert.AreEqual(LegacyKey("A","1",":1"),LegacyKey("A:1","1",""),"The regression case must reproduce the old key collision.");
            Assert.AreNotEqual(OperationalVolumeKey.Create("A","1",":1"),OperationalVolumeKey.Create("A:1","1",""));
        }

        [TestMethod]
        public void VolumeKeyKeepsProductAndBasketBoundariesDistinct()
        {
            Assert.AreNotEqual(OperationalVolumeKey.Create("INV","AB","C"),OperationalVolumeKey.Create("INV","A","BC"));
            Assert.AreNotEqual(OperationalVolumeKey.Create("INV","پرتقال","سبد"),OperationalVolumeKey.Create("INV","پرتقالس","بد"));
            Assert.AreNotEqual(OperationalVolumeKey.Create("INV","X","Y"),OperationalVolumeKey.Create("INV-2","X","Y"));
            Assert.AreEqual(OperationalVolumeKey.Create("INV","AB","C"),OperationalVolumeKey.Create("INV","AB","C"));
        }

        [TestMethod]
        public void VolumeKeyIsUnambiguousForSeparatorRichValues()
        {
            var values=new List<Tuple<string,string,string>>
            {
                Tuple.Create("A","1",":1"),Tuple.Create("A:1","1",""),Tuple.Create("A","1:","1"),
                Tuple.Create("A:","1","1"),Tuple.Create("A","","1:1"),Tuple.Create("A",":1","1"),
                Tuple.Create("A","1","1:"),Tuple.Create("A|1","1",""),Tuple.Create("A","1|",""),
                Tuple.Create("A","1","|"),Tuple.Create("1:A","B","C"),Tuple.Create("1","A:B","C")
            };
            var keys=values.Select(v=>OperationalVolumeKey.Create(v.Item1,v.Item2,v.Item3)).ToList();
            Assert.AreEqual(keys.Count,keys.Distinct(StringComparer.Ordinal).Count());
        }

        [TestMethod]
        public void VolumeKeyNormalizesNullToEmpty()
        {
            Assert.AreEqual(OperationalVolumeKey.Create("","",""),OperationalVolumeKey.Create(null,null,null));
        }
    }
}

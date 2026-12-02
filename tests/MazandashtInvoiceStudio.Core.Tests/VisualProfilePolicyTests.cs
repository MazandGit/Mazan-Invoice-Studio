using MazandashtInvoiceStudio.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
namespace MazandashtInvoiceStudio.Core.Tests
{
    [TestClass]
    public class VisualProfilePolicyTests
    {
        private const ulong GiB=1024UL*1024*1024;
        [DataTestMethod]
        [DataRow(4,3,2,0)]
        [DataRow(16,1,2,0)]
        [DataRow(16,8,0,0)]
        [DataRow(8,6,2,1)]
        [DataRow(16,3,2,1)]
        [DataRow(16,8,1,1)]
        [DataRow(16,8,2,2)]
        [DataRow(0,0,2,0)]
        [DataRow(4,8,2,0)]
        public void RecommendationRespectsAvailableRamAndRenderingTier(int total,int free,int tier,int expected)
            =>Assert.AreEqual(expected,VisualProfilePolicy.Recommend((ulong)total*GiB,(ulong)free*GiB,tier));
        [TestMethod]
        public void ProfilesHaveBoundedFrameRatesAndHandleInvalidSettings()
        {
            Assert.AreEqual(0,VisualProfilePolicy.FramesPerSecond(0));Assert.AreEqual(30,VisualProfilePolicy.FramesPerSecond(1));Assert.AreEqual(60,VisualProfilePolicy.FramesPerSecond(2));
            Assert.AreEqual(0,VisualProfilePolicy.Normalize(-1));Assert.AreEqual(2,VisualProfilePolicy.Normalize(99));
        }
    }
}

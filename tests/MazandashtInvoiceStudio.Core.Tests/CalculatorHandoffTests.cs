using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Core.Tests
{
    [TestClass]
    public class CalculatorHandoffTests
    {
        [TestMethod]
        public void CancelWithoutResultLeavesTheSourceWithoutAChange()
        {
            string directory = Path.Combine(Path.GetTempPath(), "MindMazan-Handoff-Test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                CalculatorHandoffRequest request = CalculatorHandoffCodec.CreateRequest("۱۲۵ + ۲۵", "فیلد آزمایشی");
                string requestPath = Path.Combine(directory, request.Id + ".request");
                CalculatorHandoffCodec.WriteRequest(requestPath, request);
                CalculatorHandoffRequest loaded = CalculatorHandoffCodec.ReadRequest(requestPath);
                Assert.AreEqual(request.InitialExpression, loaded.InitialExpression);
                Assert.IsFalse(CalculatorHandoffCodec.TryReadResult(CalculatorHandoffCodec.ResultPathFor(requestPath),
                    request.Id, request.Token, out CalculatorHandoffResponse _));
            }
            finally { try { Directory.Delete(directory, true); } catch { } }
        }

        [TestMethod]
        public void OnlyMatchingExplicitResultCanReturnToItsSourceRequest()
        {
            string directory = Path.Combine(Path.GetTempPath(), "MindMazan-Handoff-Test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                CalculatorHandoffRequest request = CalculatorHandoffCodec.CreateRequest("price * 2", "قیمت");
                string requestPath = Path.Combine(directory, request.Id + ".request");
                string resultPath = CalculatorHandoffCodec.ResultPathFor(requestPath);
                CalculatorHandoffCodec.WriteResult(resultPath, new CalculatorHandoffResponse
                {
                    Id = request.Id, Token = request.Token, Expression = "price * 2", Value = 24.75m
                });

                Assert.IsFalse(CalculatorHandoffCodec.TryReadResult(resultPath, request.Id, "other-token", out CalculatorHandoffResponse _));
                Assert.IsTrue(CalculatorHandoffCodec.TryReadResult(resultPath, request.Id, request.Token, out CalculatorHandoffResponse result));
                Assert.AreEqual(24.75m, result.Value);
                Assert.AreEqual("price * 2", result.Expression);
            }
            finally { try { Directory.Delete(directory, true); } catch { } }
        }

        [TestMethod]
        public void InvalidOrOversizedRequestsAreRejected()
        {
            CalculatorHandoffRequest request = CalculatorHandoffCodec.CreateRequest(new string('x', 513), "test");
            string path = Path.Combine(Path.GetTempPath(), request.Id + ".request");
            Assert.ThrowsException<InvalidOperationException>(() => CalculatorHandoffCodec.WriteRequest(path, request));
            Assert.IsFalse(CalculatorHandoffCodec.TryReadResult(path + ".result", request.Id, request.Token, out CalculatorHandoffResponse _));
        }
    }
}

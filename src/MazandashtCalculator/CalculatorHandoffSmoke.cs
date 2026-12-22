using System;
using System.IO;
using MazandashtInvoiceStudio.Core;

namespace MazandashtCalculator
{
    internal static class CalculatorHandoffSmoke
    {
        internal static void Run()
        {
            string directory = Path.Combine(Path.GetTempPath(), "MindMazan-Calculator-Handoff-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                CalculatorHandoffRequest request = CalculatorHandoffCodec.CreateRequest("2+3", "smoke field");
                string requestPath = Path.Combine(directory, request.Id + ".request");
                CalculatorHandoffCodec.WriteRequest(requestPath, request);
                CalculatorHandoffRequest loaded = CalculatorHandoffCodec.ReadRequest(requestPath);
                Assert(loaded.Id == request.Id && loaded.Token == request.Token && loaded.InitialExpression == "2+3",
                    "Handoff request did not round-trip.");

                string resultPath = CalculatorHandoffCodec.ResultPathFor(requestPath);
                bool applied = false;
                if (CalculatorHandoffCodec.TryReadResult(resultPath, request.Id, request.Token, out CalculatorHandoffResponse cancelled))
                    applied = true;
                Assert(!applied && !File.Exists(resultPath), "Closing/cancelling without an explicit result must leave the source untouched.");

                CalculatorHandoffCodec.WriteResult(resultPath, new CalculatorHandoffResponse
                {
                    Id = request.Id, Token = request.Token, Expression = "2+3", Value = 5m
                });
                Assert(!CalculatorHandoffCodec.TryReadResult(resultPath, request.Id, "different-session-token", out CalculatorHandoffResponse forged),
                    "A result from another session token was accepted.");
                Assert(CalculatorHandoffCodec.TryReadResult(resultPath, request.Id, request.Token, out CalculatorHandoffResponse approved) &&
                    approved.Value == 5m && approved.Expression == "2+3",
                    "An explicitly written result did not return to its matching source request.");
            }
            finally
            {
                try { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
                catch { }
            }
        }

        private static void Assert(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}

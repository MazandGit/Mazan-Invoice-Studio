using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Starts the standalone calculator. For a form handoff, the supplied callback is the source form's
    /// validation-and-apply boundary; it is invoked only when the user explicitly confirms in the calculator.
    /// </summary>
    public static class CalculatorIntegrationService
    {
        public static void OpenIndependent(Window owner)
        {
            Launch(owner, null, null);
        }

        public static void OpenForForm(Window owner, string initialExpression, string callerLabel,
            Action<decimal> validateAndApply)
        {
            if (validateAndApply == null) throw new ArgumentNullException(nameof(validateAndApply));
            Launch(owner, CalculatorHandoffCodec.CreateRequest(initialExpression, callerLabel), validateAndApply);
        }

        private static void Launch(Window owner, CalculatorHandoffRequest request, Action<decimal> validateAndApply)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            string executable = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MazandashtCalculator.exe");
            if (!File.Exists(executable))
                throw new FileNotFoundException("فایل ماشین‌حساب مستقل کنار برنامه پیدا نشد.", executable);

            string requestPath = null;
            string resultPath = null;
            if (request != null)
            {
                string handoffDirectory = Path.Combine(Database.DataDirectory, "CalculatorHandoff");
                Directory.CreateDirectory(handoffDirectory);
                requestPath = Path.Combine(handoffDirectory, request.Id + ".request");
                resultPath = CalculatorHandoffCodec.ResultPathFor(requestPath);
                CalculatorHandoffCodec.WriteRequest(requestPath, request);
            }

            var start = new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = Path.GetDirectoryName(executable),
                UseShellExecute = false,
                CreateNoWindow = false,
                Arguments = requestPath == null ? "" : "--handoff \"" + requestPath.Replace("\"", "\\\"") + "\""
            };
            start.EnvironmentVariables["MAZAN_INVOICE_DATA_DIR"] = Database.DataDirectory;
            AuthenticatedUserSession session = UserSecurityService.CurrentSession;
            start.EnvironmentVariables["MAZAN_CALCULATOR_USER_ID"] = session?.UserId ?? "windows:" + Environment.UserDomainName + "\\" + Environment.UserName;

            var process = new Process { StartInfo = start, EnableRaisingEvents = true };
            process.Exited += (sender, args) =>
            {
                try
                {
                    if (request != null && CalculatorHandoffCodec.TryReadResult(resultPath, request.Id, request.Token,
                        out CalculatorHandoffResponse response) && validateAndApply != null)
                    {
                        owner.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                        {
                            if (!owner.IsVisible) return;
                            try
                            {
                                // The receiving form owns its field-specific validation and the final write.
                                validateAndApply(response.Value);
                            }
                            catch (Exception ex)
                            {
                                UiNotice.Show("فرم مبدأ نتیجهٔ ماشین‌حساب را نپذیرفت؛ هیچ مقدار تأییدنشده‌ای اعمال نشد.\n" + ex.Message,
                                    "اعتبارسنجی نتیجه", MessageBoxButton.OK, MessageBoxImage.Warning);
                            }
                        }));
                    }
                }
                finally
                {
                    DeleteIfExists(requestPath);
                    DeleteIfExists(resultPath);
                    process.Dispose();
                }
            };

            try
            {
                if (!process.Start()) throw new InvalidOperationException("فرایند ماشین‌حساب آغاز نشد.");
            }
            catch
            {
                process.Dispose();
                DeleteIfExists(requestPath);
                DeleteIfExists(resultPath);
                throw;
            }
        }

        private static void DeleteIfExists(string path)
        {
            try { if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) File.Delete(path); }
            catch { /* Handoff files are temporary; a later launch can safely overwrite stale IDs only by a new GUID. */ }
        }
    }
}

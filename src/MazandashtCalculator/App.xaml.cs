using System;
using System.IO;
using System.Linq;
using System.Windows;
using MazandashtInvoiceStudio.Core;

namespace MazandashtCalculator
{
    public partial class App : Application
    {
        internal static CalculatorDataStore DataStore { get; private set; }
        internal static string UserId { get; private set; }
        internal static CalculatorHandoffRequest HandoffRequest { get; private set; }
        internal static string HandoffRequestPath { get; private set; }

        public App()
        {
            AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
                WriteSelfTestDiagnostic("Unhandled process exception", args.ExceptionObject?.ToString());
            DispatcherUnhandledException += (sender, args) =>
                WriteSelfTestDiagnostic("Unhandled WPF dispatcher exception", args.Exception.ToString());
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            bool selfTest = e.Args.Any(argument => string.Equals(argument, "--self-test", StringComparison.OrdinalIgnoreCase));
            if (selfTest)
            {
                string selfTestStage = "Preparing isolated test directory";
                try
                {
                    EnsureIsolatedSelfTestDirectory();
                    selfTestStage = nameof(CalculatorEngineSmoke);
                    CalculatorEngineSmoke.Run();
                    selfTestStage = nameof(CalculatorExpressionEngineSmoke);
                    CalculatorExpressionEngineSmoke.Run();
                    selfTestStage = nameof(CalculatorDataStoreSmoke);
                    CalculatorDataStoreSmoke.Run();
                    selfTestStage = nameof(CalculatorDataStoreMigrationSmoke);
                    CalculatorDataStoreMigrationSmoke.Run();
                    selfTestStage = nameof(CalculatorHandoffSmoke);
                    CalculatorHandoffSmoke.Run();
                    Environment.ExitCode = 0;
                }
                catch (Exception ex)
                {
                    Environment.ExitCode = 1;
                    System.Diagnostics.Trace.WriteLine(ex);
                    try
                    {
                        string failureDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
                        if (!string.IsNullOrWhiteSpace(failureDirectory))
                        {
                            Directory.CreateDirectory(failureDirectory);
                            File.WriteAllText(Path.Combine(failureDirectory, "calculator-self-test-failure.txt"),
                                selfTestStage + Environment.NewLine + ex);
                        }
                    }
                    catch { }
                }
                Shutdown(Environment.ExitCode);
                return;
            }

            try
            {
                string dataDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
                if (string.IsNullOrWhiteSpace(dataDirectory))
                    dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mazandasht", "InvoiceStudio");
                UserId = Environment.GetEnvironmentVariable("MAZAN_CALCULATOR_USER_ID");
                if (string.IsNullOrWhiteSpace(UserId)) UserId = "windows:" + Environment.UserDomainName + "\\" + Environment.UserName;
                DataStore = new CalculatorDataStore(dataDirectory);

                int handoffIndex = Array.FindIndex(e.Args, argument => string.Equals(argument, "--handoff", StringComparison.OrdinalIgnoreCase));
                if (handoffIndex >= 0)
                {
                    if (handoffIndex + 1 >= e.Args.Length) throw new InvalidDataException("مسیر قرارداد انتقال به ماشین‌حساب ارائه نشده است.");
                    HandoffRequestPath = Path.GetFullPath(e.Args[handoffIndex + 1]);
                    HandoffRequest = CalculatorHandoffCodec.ReadRequest(HandoffRequestPath);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("راه‌اندازی ماشین‌حساب یا پایگاه دادهٔ آن ناموفق بود. داده‌های موجود حذف یا بازنویسی نشدند.\n\n" + ex.Message,
                    "خطای ماشین‌حساب MindMazan", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }

            base.OnStartup(e);
            MainWindow = new MainWindow();
            MainWindow.Show();
        }

        private static void WriteSelfTestDiagnostic(string title, string details)
        {
            try
            {
                string directory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
                if (string.IsNullOrWhiteSpace(directory)) return;
                Directory.CreateDirectory(directory);
                File.AppendAllText(Path.Combine(directory, "calculator-self-test-failure.txt"),
                    title + Environment.NewLine + (details ?? "(no exception details)") + Environment.NewLine);
            }
            catch { }
        }

        private static void EnsureIsolatedSelfTestDirectory()
        {
            string configured = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string normal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mazandasht", "InvoiceStudio");
            bool pointsAtNormal = false;
            if (!string.IsNullOrWhiteSpace(configured))
            {
                try
                {
                    pointsAtNormal = string.Equals(Path.GetFullPath(configured).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                        Path.GetFullPath(normal).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
                }
                catch { pointsAtNormal = true; }
            }
            if (string.IsNullOrWhiteSpace(configured) || pointsAtNormal)
            {
                string isolated = Path.Combine(Path.GetTempPath(), "MindMazan-Calculator-Smoke-" + Guid.NewGuid().ToString("N"));
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", isolated);
            }
        }
    }
}

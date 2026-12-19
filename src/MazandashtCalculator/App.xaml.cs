using System;
using System.Windows;

namespace MazandashtCalculator
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            bool selfTest = false;
            foreach (string argument in e.Args)
                if (string.Equals(argument, "--self-test", StringComparison.OrdinalIgnoreCase)) selfTest = true;

            if (selfTest)
            {
                try
                {
                    CalculatorEngineSmoke.Run();
                    Environment.ExitCode = 0;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.WriteLine(ex);
                    Environment.ExitCode = 1;
                }
                Shutdown(Environment.ExitCode);
                return;
            }

            base.OnStartup(e);
        }
    }
}

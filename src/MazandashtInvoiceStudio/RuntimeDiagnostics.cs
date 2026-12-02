using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    internal static class RuntimeDiagnostics
    {
        private static int reporting;
        internal static string DirectoryPath => Path.Combine(Database.DataDirectory,"Diagnostics");
        internal static string Record(string category,Exception error=null)
        {
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                string path=Path.Combine(DirectoryPath,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff")+"-"+category+".log");
                File.WriteAllText(path,"Mazan Invoice Studio "+typeof(App).Assembly.GetName().Version+"\nUTC: "+DateTime.UtcNow.ToString("o")+"\nOS: "+Environment.OSVersion+"\nCLR: "+Environment.Version+"\n"+(error?.ToString()??category),Encoding.UTF8);
                return path;
            }
            catch {return "";}
        }
        internal static void Install(App app,bool testing=false)
        {
            Record("start");
            app.Exit+=(s,e)=>Record("exit-"+e.ApplicationExitCode);
            app.DispatcherUnhandledException+=(s,e)=>
            {
                var error=e.Exception;
                string path=Record("ui-error",error);
                e.Handled=true;
                if(testing)
                {
                    try{File.WriteAllText(Path.Combine(Database.DataDirectory,"self-test-failure.txt"),error.ToString());}catch{}
                    app.Shutdown(1);
                    return;
                }
                if(Interlocked.Exchange(ref reporting,1)!=0)return;
                app.Dispatcher.BeginInvoke(new Action(()=>
                {
                    try
                    {
                        string message="عملیات جاری با خطا متوقف شد؛ نرم‌افزار بسته نمی‌شود. مقدار یا بخش مشخص‌شده را اصلاح کنید و دوباره ادامه دهید.\nاگر خطا پس از ذخیره یا صدور رخ داده، وضعیت سند را در آرشیو بررسی کنید. اطلاعات ذخیره‌شده در پایگاه داده باقی است؛ تغییرات ذخیره‌نشده ممکن است ثبت نشده باشند.\n\nجزئیات خطا:\n"+error.Message+"\nگزارش فنی:\n"+path;
                        if(app.MainWindow!=null && app.MainWindow.IsVisible)MessageBox.Show(app.MainWindow,message,"عملیات انجام نشد",MessageBoxButton.OK,MessageBoxImage.Warning);
                        else MessageBox.Show(message,"عملیات انجام نشد",MessageBoxButton.OK,MessageBoxImage.Warning);
                    }
                    catch { }
                    finally {Interlocked.Exchange(ref reporting,0);}
                }),DispatcherPriority.Normal);
            };
            AppDomain.CurrentDomain.UnhandledException+=(s,e)=>
            {
                string path=Record("fatal-crash",e.ExceptionObject as Exception);
                if(!testing && Interlocked.Exchange(ref reporting,1)==0)
                    MessageBox.Show("خطای غیرمنتظره در برنامه رخ داد. گزارش:\n"+path,"خطای برنامه",MessageBoxButton.OK,MessageBoxImage.Error);
            };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException+=(s,e)=>Record("background-error",e.Exception);
        }
    }
}

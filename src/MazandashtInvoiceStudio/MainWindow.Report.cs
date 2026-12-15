using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private Button webExport;
        private string reportPeriod,reportUnit,reportTime;
        private static string Exact(object value)
        {
            return Convert.ToString(value,CultureInfo.InvariantCulture);
        }
        private static string[][] ReportTable(DataTable table)
        {
            var names=table.Columns.Cast<DataColumn>().Select(c=>c.ColumnName).Where(n=>n!="شناسه").ToArray();
            return new[]{names}.Concat(table.Rows.Cast<DataRow>().Select(row=>names.Select(name=>Exact(row[name])).ToArray())).ToArray();
        }
        private string BuildWebReport(DashboardData d)
        {
            using(var src=typeof(MainWindow).Assembly.GetManifestResourceStream("Mazan.Report"))
            {
                if(src==null)throw new InvalidOperationException("قالب گزارش وب در این ساخت موجود نیست.");
                var data=new[]{
                    new[]{new[]{BrandTitle.Text,reportPeriod,reportUnit,reportTime,
                        Exact(d.Purchases),Exact(d.Sales),Exact(d.Paid),Exact(d.Received),Exact(d.Receivables),
                        Exact(d.Payables),Exact(d.NetPurchased),Exact(d.Baskets)}},
                    ReportTable(d.Recent),ReportTable(d.Drafts),ReportTable(d.Pending),ReportTable(d.Products),
                    new[]{new[]{Exact(AnimationLevel),reportNote}}
                };
                using(var stream=new MemoryStream())
                using(var reader=new StreamReader(src,Encoding.UTF8))
                {
                    new DataContractJsonSerializer(typeof(string[][][])).WriteObject(stream,data);
                    return reader.ReadToEnd().Replace("__MZN_SNAPSHOT__",Convert.ToBase64String(stream.ToArray()));
                }
            }
        }
        private void SaveWebReport(object sender,RoutedEventArgs e)
        {
            if(dashboardData==null||!webExport.IsEnabled)return;
            var snapshot=dashboardData;
            var dialog=new SaveFileDialog {Title="گزارش حاوی نام و مبالغ است؛ محل امن انتخاب کنید",Filter="HTML (*.html)|*.html",FileName="Mazan-"+DateTime.Now.ToString("yyyyMMdd-HHmmss",CultureInfo.InvariantCulture)+".html",OverwritePrompt=true};
            if(dialog.ShowDialog(this)!=true)return;
            try
            {
                if(snapshot!=dashboardData)throw new InvalidOperationException("اطلاعات میزکار تغییر کرده است. گزارش را دوباره ذخیره کنید.");
                if(!string.Equals(Path.GetExtension(dialog.FileName),".html",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("پسوند فایل باید html باشد.");
                File.WriteAllText(dialog.FileName,BuildWebReport(dashboardData),new UTF8Encoding(false));
                UiNotice.Show("گزارش آفلاین ذخیره شد. برای مشاهده، فایل را در مرورگر باز کنید.");
            }
            catch(Exception ex){UiNotice.Show("ذخیرهٔ گزارش انجام نشد. "+ex.Message);}
        }
    }
}

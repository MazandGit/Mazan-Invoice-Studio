using System;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        internal void RunSalesProductReportSmoke()
        {
            var snapshot = new OperationalSnapshot();
            var sale = new Invoice { Uid = "UI-SALES-REPORT", InvoiceNumber = "UI-SALES-REPORT", Status = "صادرشده", IssueDate = new DateTime(2026, 8, 5) };
            sale.Options.Kind = "sale";
            sale.Options.Currency = "تومان";
            snapshot.Invoices.Add(sale);
            snapshot.ProductLines.Add(new OperationalProductLine
            {
                InvoiceUid = sale.Uid, ProductName = "تامسون آزمون", ProductTypeName = "پرتقال",
                GradeSnapshot = "درجه ممتاز", PackagingName = "سبد صادراتی", BasketCount = 4,
                GrossWeightKg = 42m, WeightBeforeLossKg = 42m, LossWeightKg = 2m, NetWeightKg = 40m,
                UnitPrice = 12500m, Amount = 500000m
            });

            FrameworkElement page = BuildSalesProductAnalysis(snapshot);
            if (!(page is DockPanel root)) throw new InvalidOperationException("Sales product report page is not hosted in a dock panel.");
            TabControl reportTabs = root.Children.OfType<TabControl>().SingleOrDefault();
            DataGrid grid = reportTabs?.Items.Cast<TabItem>().Select(item => item.Content).OfType<DataGrid>()
                .SingleOrDefault(item => item.Name == "SalesProductGradePackagingGrid");
            DataGrid basketGrid = reportTabs?.Items.Cast<TabItem>().Select(item => item.Content).OfType<DataGrid>()
                .SingleOrDefault(item => item.Name == "SalesBasketConsumptionByTypeGrid");
            if (reportTabs == null || reportTabs.Items.Count != 2 || grid == null || !(grid.ItemsSource is DataView view) || view.Count != 1 ||
                basketGrid == null || !(basketGrid.ItemsSource is DataView basketView) || basketView.Count != 1)
                throw new InvalidOperationException("The sales report did not render both the detailed sales table and basket-type consumption summary.");
            DataRow basketRow = basketView[0].Row;
            if (Convert.ToString(basketRow["نوع سبد"]) != "سبد صادراتی" ||
                Convert.ToInt64(basketRow["تعداد سبد فروخته‌شده"]) != 4L ||
                Convert.ToDecimal(basketRow["وزن خالص محصول (کیلوگرم)"]) != 40m)
                throw new InvalidOperationException("The UI basket-consumption summary did not preserve the basket type, count and net product weight.");
            StackPanel heading = root.Children.OfType<StackPanel>().SingleOrDefault();
            WrapPanel filters = heading?.Children.OfType<WrapPanel>().SingleOrDefault();
            if (filters == null || filters.Children.OfType<ComboBox>().Count() != 4 ||
                filters.Children.OfType<TextBox>().Count() != 2 ||
                !filters.Children.OfType<Button>().Any(button => Convert.ToString(button.Content).Contains("چاپ مصرف سبد")))
                throw new InvalidOperationException("Sales report date, currency, product type, grade, packaging filters or basket-consumption print action are missing.");
            DataRow row = view[0].Row;
            if (Convert.ToString(row["نوع محصول / بار"]) != "پرتقال" ||
                Convert.ToString(row["گرید / درجه"]) != "درجه ممتاز" ||
                Convert.ToString(row["بسته‌بندی"]) != "سبد صادراتی")
                throw new InvalidOperationException("The sales report table lost its three independent classification dimensions.");
            var printable = SalesBasketConsumptionPrintDocument.Printable(basketGrid.ItemsSource is DataView dataView ? dataView.ToTable() : new DataTable(),
                null, null, "همهٔ واحدها", "همهٔ انواع محصول", "همهٔ گریدها", "همهٔ بسته‌بندی‌ها");
            if (!printable.Blocks.OfType<System.Windows.Documents.Table>().Any())
                throw new InvalidOperationException("The basket-type consumption print document did not contain its summary table.");
        }
    }
}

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
            DataGrid grid = root.Children.OfType<DataGrid>().SingleOrDefault();
            if (grid == null || grid.Name != "SalesProductGradePackagingGrid" || !(grid.ItemsSource is DataView view) || view.Count != 1)
                throw new InvalidOperationException("The sales product report did not render its filtered result table.");
            StackPanel heading = root.Children.OfType<StackPanel>().SingleOrDefault();
            WrapPanel filters = heading?.Children.OfType<WrapPanel>().SingleOrDefault();
            if (filters == null || filters.Children.OfType<ComboBox>().Count() != 4 ||
                filters.Children.OfType<TextBox>().Count() != 2)
                throw new InvalidOperationException("Sales report date, currency, product type, grade or packaging filters are missing.");
            DataRow row = view[0].Row;
            if (Convert.ToString(row["نوع محصول / بار"]) != "پرتقال" ||
                Convert.ToString(row["گرید / درجه"]) != "درجه ممتاز" ||
                Convert.ToString(row["بسته‌بندی"]) != "سبد صادراتی")
                throw new InvalidOperationException("The sales report table lost its three independent classification dimensions.");
        }
    }
}

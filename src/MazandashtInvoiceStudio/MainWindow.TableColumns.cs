using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private static void ReadableTableColumn(object sender,DataGridAutoGeneratingColumnEventArgs e)
        {
            if(!(e.Column is DataGridTextColumn column))return;
            var style=new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty,new Binding("Text"){RelativeSource=new RelativeSource(RelativeSourceMode.Self),Converter=new TableDirectionConverter()}));
            style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty,TextAlignment.Right));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(5,2,5,2)));
            column.ElementStyle=style;
            if(e.PropertyType==typeof(decimal)&&column.Binding is Binding binding)binding.Converter=new LocalizedNumberConverter();
        }
        private static void ImportPreviewColumn(object sender,DataGridAutoGeneratingColumnEventArgs e)
        {
            ReadableTableColumn(sender,e);
            if(!(e.Column is DataGridTextColumn column))return;
            string name=e.PropertyName??"";
            column.MinWidth=90;
            column.Width=new DataGridLength(name.Contains("شرح")||name.Contains("توضیح")||name.Contains("خام")?220:145);
        }
        private sealed class TableDirectionConverter:IValueConverter
        {
            public object Convert(object value,Type type,object parameter,CultureInfo culture)
            {
                foreach(char ch in System.Convert.ToString(value))
                    if(ch>='\u0600'&&ch<='\u08ff'&&char.IsLetter(ch))return FlowDirection.RightToLeft;
                return FlowDirection.LeftToRight;
            }
            public object ConvertBack(object value,Type type,object parameter,CultureInfo culture)=>Binding.DoNothing;
        }
    }
}

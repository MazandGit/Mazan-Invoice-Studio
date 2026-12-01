using System;
using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Xps.Packaging;
namespace MazandashtInvoiceStudio.Services
{
    // Capture the serialized print page rather than an unhosted, mutable FlowDocument visual.
    internal static class PrintEvidence
    {
        internal static void Save(FlowDocument document,string name,int pageIndex=0)
        {
            string temporary=Path.Combine(Database.DataDirectory,"print-evidence-"+Guid.NewGuid().ToString("N")+".xps");
            try
            {
                using(var xps=new XpsDocument(temporary,FileAccess.ReadWrite))
                {
                    var source=((IDocumentPaginatorSource)document).DocumentPaginator;
                    XpsDocument.CreateXpsDocumentWriter(xps).Write(source);
                    var fixedDocument=xps.GetFixedDocumentSequence();
                    var paginator=((IDocumentPaginatorSource)fixedDocument).DocumentPaginator;
                    paginator.ComputePageCount();
                    if(paginator.PageCount!=source.PageCount)throw new InvalidOperationException("Serialized print page count differs from the preview.");
                    var page=paginator.GetPage(pageIndex);
                    if(page.Visual is FrameworkElement element)
                    {
                        element.Measure(page.Size);element.Arrange(new Rect(new Point(),page.Size));element.UpdateLayout();
                    }
                    var image=new RenderTargetBitmap((int)Math.Ceiling(page.Size.Width),(int)Math.Ceiling(page.Size.Height),96,96,PixelFormats.Pbgra32);image.Render(page.Visual);
                    using(var output=File.Create(Path.Combine(Database.DataDirectory,name))){var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));encoder.Save(output);}
                }
                File.Copy(temporary,Path.Combine(Database.DataDirectory,Path.ChangeExtension(name,".xps")),true);
            }
            finally {if(File.Exists(temporary))File.Delete(temporary);}
        }
    }
}

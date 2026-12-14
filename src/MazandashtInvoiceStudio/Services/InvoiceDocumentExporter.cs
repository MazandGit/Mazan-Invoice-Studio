using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Exports the exact WPF print paginator used by the preview. PDF pages are
    /// rasterized so the Persian text, embedded fonts, and layout match WPF.
    /// </summary>
    internal static class InvoiceDocumentExporter
    {
        private const int ExportDpi = 200;

        internal static int SavePngPages(FlowDocument document, string selectedPath)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            if (string.IsNullOrWhiteSpace(selectedPath)) throw new ArgumentException("مسیر ذخیره تصویر معتبر نیست.", nameof(selectedPath));

            IDocumentPaginatorSource source = document;
            DocumentPaginator paginator = source.DocumentPaginator;
            paginator.ComputePageCount();
            if (paginator.PageCount < 1) throw new InvalidOperationException("صفحه‌ای برای خروجی تصویر پیدا نشد.");

            string directory = Path.GetDirectoryName(Path.GetFullPath(selectedPath));
            string baseName = Path.GetFileNameWithoutExtension(selectedPath);
            string extension = Path.GetExtension(selectedPath);
            if (string.IsNullOrWhiteSpace(extension)) extension = ".png";

            int pageCount = paginator.PageCount;
            for (int index = 0; index < pageCount; index++)
            {
                string path = pageCount == 1
                    ? Path.Combine(directory, baseName + extension)
                    : Path.Combine(directory, baseName + "-page-" + (index + 1).ToString("D2", CultureInfo.InvariantCulture) + extension);
                DocumentPage page = paginator.GetPage(index);
                try
                {
                    RenderTargetBitmap bitmap = Render(page, ExportDpi);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                        encoder.Save(stream);
                }
                finally { paginator.ReleasePage(index); }
            }
            return pageCount;
        }

        internal static int SavePdf(FlowDocument document, string path)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("مسیر ذخیره PDF معتبر نیست.", nameof(path));

            IDocumentPaginatorSource source = document;
            DocumentPaginator paginator = source.DocumentPaginator;
            paginator.ComputePageCount();
            int pageCount = paginator.PageCount;
            if (pageCount < 1) throw new InvalidOperationException("صفحه‌ای برای خروجی PDF پیدا نشد.");

            double pageWidthPoints = document.PageWidth * 72.0 / 96.0;
            double pageHeightPoints = document.PageHeight * 72.0 / 96.0;
            if (double.IsNaN(pageWidthPoints) || double.IsInfinity(pageWidthPoints) || pageWidthPoints <= 0 ||
                double.IsNaN(pageHeightPoints) || double.IsInfinity(pageHeightPoints) || pageHeightPoints <= 0)
                throw new InvalidOperationException("ابعاد صفحه برای خروجی PDF معتبر نیست.");

            int objectCount = 2 + pageCount * 3;
            var offsets = new long[objectCount + 1];
            using (var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                WriteAscii(output, "%PDF-1.4\n%");
                byte[] binaryMarker = { 0xE2, 0xE3, 0xCF, 0xD3 };
                output.Write(binaryMarker, 0, binaryMarker.Length);
                WriteAscii(output, "\n");
                WriteObject(output, offsets, 1, "<< /Type /Catalog /Pages 2 0 R >>");
                var kids = string.Join(" ", Enumerable.Range(0, pageCount).Select(i => (3 + i * 3).ToString(CultureInfo.InvariantCulture) + " 0 R"));
                WriteObject(output, offsets, 2, "<< /Type /Pages /Count " + pageCount.ToString(CultureInfo.InvariantCulture) + " /Kids [" + kids + "] >>");

                for (int index = 0; index < pageCount; index++)
                {
                    int pageObject = 3 + index * 3;
                    int imageObject = pageObject + 1;
                    int contentObject = pageObject + 2;
                    string width = PdfNumber(pageWidthPoints);
                    string height = PdfNumber(pageHeightPoints);

                    WriteObject(output, offsets, pageObject,
                        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + width + " " + height + "] " +
                        "/Resources << /XObject << /Im0 " + imageObject.ToString(CultureInfo.InvariantCulture) + " 0 R >> >> " +
                        "/Contents " + contentObject.ToString(CultureInfo.InvariantCulture) + " 0 R >>");

                    DocumentPage page = paginator.GetPage(index);
                    try
                    {
                        RenderTargetBitmap bitmap = Render(page, ExportDpi);
                        byte[] jpeg = EncodeJpeg(bitmap);
                        WriteImageObject(output, offsets, imageObject, bitmap.PixelWidth, bitmap.PixelHeight, jpeg);
                    }
                    finally { paginator.ReleasePage(index); }

                    byte[] content = Encoding.ASCII.GetBytes(
                        "q\n" + width + " 0 0 " + height + " 0 0 cm\n/Im0 Do\nQ\n");
                    WriteStreamObject(output, offsets, contentObject,
                        "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>", content);
                }

                long xrefPosition = output.Position;
                WriteAscii(output, "xref\n0 " + (objectCount + 1).ToString(CultureInfo.InvariantCulture) + "\n");
                WriteAscii(output, "0000000000 65535 f \n");
                for (int id = 1; id <= objectCount; id++)
                    WriteAscii(output, offsets[id].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
                WriteAscii(output,
                    "trailer\n<< /Size " + (objectCount + 1).ToString(CultureInfo.InvariantCulture) + " /Root 1 0 R >>\n" +
                    "startxref\n" + xrefPosition.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");
            }
            return pageCount;
        }

        private static RenderTargetBitmap Render(DocumentPage page, int dpi)
        {
            if (page == null || page.Visual == null) throw new InvalidOperationException("صفحهٔ پیش‌نمایش برای رندر آماده نیست.");
            double width = page.Size.Width;
            double height = page.Size.Height;
            if (double.IsNaN(width) || double.IsInfinity(width) || width <= 0 ||
                double.IsNaN(height) || double.IsInfinity(height) || height <= 0)
                throw new InvalidOperationException("ابعاد صفحهٔ پیش‌نمایش معتبر نیست.");

            int pixelWidth = Math.Max(1, (int)Math.Ceiling(width * dpi / 96.0));
            int pixelHeight = Math.Max(1, (int)Math.Ceiling(height * dpi / 96.0));
            if (pixelWidth > 12000 || pixelHeight > 16000)
                throw new InvalidOperationException("ابعاد خروجی از محدودهٔ امن بیشتر است؛ اندازهٔ کاغذ را بررسی کنید.");

            var pageSurface = new DrawingVisual();
            using (DrawingContext drawing = pageSurface.RenderOpen())
            {
                var bounds = new Rect(0, 0, width, height);
                drawing.DrawRectangle(Brushes.White, null, bounds);
                drawing.DrawRectangle(new VisualBrush(page.Visual) { Stretch = Stretch.Fill }, null, bounds);
            }
            var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, dpi, dpi, PixelFormats.Pbgra32);
            bitmap.Render(pageSurface);
            bitmap.Freeze();
            return bitmap;
        }

        private static byte[] EncodeJpeg(BitmapSource bitmap)
        {
            var encoder = new JpegBitmapEncoder { QualityLevel = 92 };
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var buffer = new MemoryStream())
            {
                encoder.Save(buffer);
                return buffer.ToArray();
            }
        }

        private static void WriteObject(Stream output, long[] offsets, int id, string body)
        {
            offsets[id] = output.Position;
            WriteAscii(output, id.ToString(CultureInfo.InvariantCulture) + " 0 obj\n" + body + "\nendobj\n");
        }

        private static void WriteImageObject(Stream output, long[] offsets, int id, int width, int height, byte[] jpeg)
        {
            offsets[id] = output.Position;
            WriteAscii(output,
                id.ToString(CultureInfo.InvariantCulture) + " 0 obj\n" +
                "<< /Type /XObject /Subtype /Image /Width " + width.ToString(CultureInfo.InvariantCulture) +
                " /Height " + height.ToString(CultureInfo.InvariantCulture) +
                " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length " +
                jpeg.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n");
            output.Write(jpeg, 0, jpeg.Length);
            WriteAscii(output, "\nendstream\nendobj\n");
        }

        private static void WriteStreamObject(Stream output, long[] offsets, int id, string dictionary, byte[] content)
        {
            offsets[id] = output.Position;
            WriteAscii(output, id.ToString(CultureInfo.InvariantCulture) + " 0 obj\n" + dictionary + "\nstream\n");
            output.Write(content, 0, content.Length);
            WriteAscii(output, "endstream\nendobj\n");
        }

        private static void WriteAscii(Stream output, string value)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(value);
            output.Write(bytes, 0, bytes.Length);
        }

        private static string PdfNumber(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    }
}

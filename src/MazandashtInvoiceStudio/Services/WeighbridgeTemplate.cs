using System;
using System.Collections.Generic;
using System.Linq;
using ClosedXML.Excel;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Generates the empty, schema-only sample workbook for weighbridge rows,
    /// operation events and the acting company's identity. No business data is embedded.
    /// </summary>
    public static class WeighbridgeTemplate
    {
        public static readonly string[] SheetNames =
        {
            "راهنما", "شرکت عامل", "دفتر باسکول", "رویدادها و تراکنشها", "نگاشت ستونها"
        };

        public static void Export(string path)
        {
            Export(path, WeighbridgeColumnCatalog.CompanyFields);
        }

        public static void Export(string path, IEnumerable<WeighbridgeCompanyField> companyFields)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("مسیر قالب مشخص نشده است.");
            if (companyFields == null) throw new ArgumentNullException(nameof(companyFields));
            using (var book = new XLWorkbook())
            {
                WriteGuide(book.Worksheets.Add(SheetNames[0]));
                WriteCompanyProfile(book.Worksheets.Add(SheetNames[1]), companyFields);
                WriteWeighbridge(book.Worksheets.Add(SheetNames[2]));
                WriteEvents(book.Worksheets.Add(SheetNames[3]));
                WriteMapping(book.Worksheets.Add(SheetNames[4]));
                book.SaveAs(path);
            }
        }

        private static void StyleHeader(IXLWorksheet sheet, int columnCount)
        {
            sheet.RightToLeft = true;
            sheet.Row(1).Style.Font.Bold = true;
            sheet.Row(1).Style.Font.FontColor = XLColor.White;
            sheet.Row(1).Style.Fill.BackgroundColor = XLColor.FromHtml("#176B5B");
            sheet.Row(1).Height = 30;
            sheet.SheetView.FreezeRows(1);
            for (int column = 1; column <= columnCount; column++)
            {
                sheet.Column(column).Width = 24;
                sheet.Column(column).Style.NumberFormat.Format = "@";
            }
        }

        private static void WriteGuide(IXLWorksheet sheet)
        {
            sheet.RightToLeft = true;
            string[] lines =
            {
                "قالب نمونه باسکول، رویدادها و شرکت عامل — فقط سرستون و مقادیر نمونه هویتی؛ بدون داده عملیاتی.",
                "شیت «شرکت عامل» اطلاعات هویتی قابلتعریف است و به سربرگ فایلها و چاپ تعمیم داده میشود.",
                "شیت «دفتر باسکول» بر اساس سرستونهای مدل Baskol و کاتالوگ FieldCatalog فاز ۱۱ ساخته شده است.",
                "ستون نخست «شناسه یکتای پنهان» است؛ توسط سیستم تولید میشود و نباید در فایل ورودی تغییر کند.",
                "ستونهای محاسباتی فقطخواندنیاند؛ وزن باسکول و تعداد سبد بهصورت decimal و بدون گردکردن خودکار وارد شوند.",
                "پلاک، نام و موبایل راننده برای هر ردیف خرید/فروش اختیاری هستند؛ با واردکردن پلاک، آخرین ترکیب ثبتشدهٔ راننده پیشنهاد میشود.",
                "مبلغ (ریال) فقط برای نوع عملیات درآمد و انعام پذیرفته میشود؛ برای سایر نوعها خالی بماند.",
                "قاعده تطبیق تکرار: تاریخ + ساعت؛ عملیات، حساب، محصول و وزن برای مقایسه و تصمیم کاربر نمایش داده میشوند.",
                "تکرار در فایل یا پایگاه داده بدون انتخاب صریح «ادغام»، «جایگزینی» یا «رد» ثبت نمیشود.",
                "شیت «رویدادها و تراکنشها» تاریخچه ایجاد/ویرایش/حذف/صدور/پرداخت و هشدارها را نگه میدارد.",
                "شیت «نگاشت ستونها» اجازه میدهد هر سرستون دلخواه به یک کلید استاندارد نسبت داده شود یا بهعنوان فیلد اضافی حفظ گردد.",
                "ستون ناشناخته دور ریخته نمیشود؛ ابتدا در پیشنمایش بهصورت «فیلد اضافی» نمایش داده میشود.",
                "تغییر واحد پول، گردکردن یا محاسبات تاریخی بدون تصمیم مالک، طرح مهاجرت و تست رگرسیون انجام نمیشود."
            };
            for (int row = 0; row < lines.Length; row++) sheet.Cell(row + 1, 1).Value = lines[row];
            sheet.Column(1).Width = 115;
            sheet.Column(1).Style.Alignment.WrapText = true;
            sheet.Row(1).Style.Font.Bold = true;
        }

        private static void WriteCompanyProfile(IXLWorksheet sheet, IEnumerable<WeighbridgeCompanyField> companyFields)
        {
            string[] headers = { "کد", "عنوان", "مقدار", "وضعیت", "توضیح" };
            for (int column = 0; column < headers.Length; column++) sheet.Cell(1, column + 1).Value = headers[column];
            StyleHeader(sheet, headers.Length);
            sheet.Cell(1, 1).GetComment().AddText("مقدارهای هویتی از تنظیمات فعلی برنامه تا حد امکان خوانده میشوند و در این نسخهٔ فایل قابل تغییرند.");
            WeighbridgeCompanyField[] fields = (companyFields ?? Enumerable.Empty<WeighbridgeCompanyField>()).ToArray();
            for (int index = 0; index < fields.Length; index++)
            {
                WeighbridgeCompanyField field = fields[index];
                int row = index + 2;
                sheet.Cell(row, 1).Value = field.Code ?? "";
                sheet.Cell(row, 2).Value = field.Title ?? "";
                sheet.Cell(row, 3).Value = field.Value ?? "";
                sheet.Cell(row, 4).Value = "قابل تغییر";
                sheet.Cell(row, 5).Value = field.Note ?? "";
            }
            sheet.Column(2).Width = 30;
            sheet.Column(3).Width = 55;
            sheet.Column(5).Width = 45;
        }

        private static void WriteWeighbridge(IXLWorksheet sheet)
        {
            IReadOnlyList<WeighbridgeColumnDefinition> columns = WeighbridgeColumnCatalog.WeighbridgeSheetColumns;
            StyleHeader(sheet, columns.Count);
            for (int index = 0; index < columns.Count; index++)
            {
                WeighbridgeColumnDefinition definition = columns[index];
                int column = index + 1;
                sheet.Cell(1, column).Value = definition.Title;
                sheet.Cell(1, column).GetComment().AddText(definition.Key + " | " + definition.DataType +
                    (definition.Required ? " | الزامی" : "") + (definition.Computed ? " | محاسباتی" : ""));
                sheet.Column(column).Width = definition.Width;
            }
            sheet.Column(1).Hide();
            sheet.Cell(1, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#5B6B66");
        }

        private static void WriteEvents(IXLWorksheet sheet)
        {
            IReadOnlyList<KeyValuePair<string, string>> columns = WeighbridgeColumnCatalog.EventColumns;
            for (int index = 0; index < columns.Count; index++)
            {
                int column = index + 1;
                sheet.Cell(1, column).Value = columns[index].Value;
                sheet.Cell(1, column).GetComment().AddText(columns[index].Key);
            }
            StyleHeader(sheet, columns.Count);
            sheet.Column(8).Width = 45;
            sheet.Column(11).Width = 35;
        }

        private static void WriteMapping(IXLWorksheet sheet)
        {
            string[] headers = { "سرستون مبدأ", "کلید مقصد", "نوع داده", "اقدام", "نامهای جایگزین / توضیح" };
            for (int column = 0; column < headers.Length; column++) sheet.Cell(1, column + 1).Value = headers[column];
            StyleHeader(sheet, headers.Length);
            IReadOnlyList<WeighbridgeColumnDefinition> definitions = WeighbridgeColumnCatalog.Definitions;
            for (int index = 0; index < definitions.Count; index++)
            {
                WeighbridgeColumnDefinition definition = definitions[index];
                int row = index + 2;
                sheet.Cell(row, 1).Value = definition.Title;
                sheet.Cell(row, 2).Value = definition.Key;
                sheet.Cell(row, 3).Value = definition.DataType;
                sheet.Cell(row, 4).Value = definition.Hidden ? "پنهان / سیستمی" : definition.Computed ? "محاسباتی" : "پذیرش";
                sheet.Cell(row, 5).Value = definition.AliasesDisplay;
            }
            int extraRow = definitions.Count + 2;
            sheet.Cell(extraRow, 1).Value = "هر سرستون ناشناخته";
            sheet.Cell(extraRow, 2).Value = "WEIGH.EXTRA_FIELD";
            sheet.Cell(extraRow, 3).Value = "Text";
            sheet.Cell(extraRow, 4).Value = "فیلد اضافی";
            sheet.Cell(extraRow, 5).Value = "عنوان اصلی ستون حفظ میشود؛ در پیشنمایش قابل نگاشت به کلید استاندارد است.";
            sheet.Column(1).Width = 30;
            sheet.Column(2).Width = 34;
            sheet.Column(5).Width = 70;
        }
    }
}

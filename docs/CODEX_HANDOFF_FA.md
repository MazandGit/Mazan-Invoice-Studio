> **سند تاریخی (خط توسعهٔ نسخه‌های ۰٫۲ و ۰٫۳):** این گزارش، نسخه، وضعیت مخزن و نتیجه‌های CI را در زمان تهیهٔ خودش ثبت می‌کند و منبع وضعیت جاری نیست. برای نسخهٔ هدف ۳٫۰٫۰، وضعیت انتشار و آزمون را در [README ریشه](../README.md) و [دفتر وضعیت نسخهٔ ۳](MAZAN_3_0_STATUS_FA.md) ببینید؛ شناسه‌های commit و run داخل این سند تاریخی‌اند.

# دستور تحویل و شروع کار در Codex

## نقش
به‌عنوان تیم ارشد مهندسی نرم‌افزار، معماری سیستم، QA، امنیت، طراحی محصول و چاپ ویندوز روی محصول MindMazan (پروژهٔ فنی Mazan Invoice Studio) کار کن.

## وضعیت فعلی
- نسخه: 0.3.0
- برنامه: WPF / C# / .NET Framework 4.8 x64
- Core: netstandard2.0
- دیتابیس: SQLite؛ منبع اصلی
- اعشار: ستون‌های exact decimal text در schema v2
- آرشیو: ClosedXML؛ یک ردیف فاکتور و شیت‌های اقلام/پرداخت‌ها
- چاپ: FlowDocument + PrintDialog + Windows Print Spooler
- نصب: Inno Setup 6 x64
- CI آخرین موفق: https://github.com/MazandGit/Mazan-Invoice-Studio/actions/runs/46228778577
- وضعیت کامل: `docs/IMPLEMENTATION_STATUS_FA.md`

## شواهد تأییدشده
- WPF Release Build موفق
- ۸ تست Core موفق
- headless app smoke test موفق
- SQLite save/load و decimal exact round-trip موفق
- backup/restore موفق
- migration نسخه 1 به 2 و backup پیش از migration موفق
- Excel create/rebuild موفق
- FlowDocument pagination موفق
- Setup x64 compile موفق
- silent install/uninstall روی Windows hosted runner موفق

## محدودیت‌های باز
- نصب/اجرا روی Windows 8.1/10/11 مقصد
- چاپ فیزیکی و UAT کامل UI
- امضای دیجیتال Setup
- گردش چاپ مجدد/ابطال/نسخه اصلاحی
- performance آرشیو بزرگ و benchmark

## قواعد غیرقابل مذاکره
1. پیش از تغییر، تاریخچه Git، فایل‌ها، workflow و تست‌ها را بررسی کن.
2. تغییرات قبلی را حفظ کن؛ بازنویسی گسترده بدون تحلیل انجام نده.
3. فرض، واقعیت و نقص داده را از هم جدا کن.
4. هیچ‌گاه ادعای تست یا چاپی را که واقعاً انجام نشده ثبت نکن.
5. داده واقعی مشتری/فاکتور را به Git commit نکن.
6. هر migration باید Backup، transaction و rollback plan داشته باشد.
7. محاسبات مالی و وزن در Core و decimal باشند.
8. هیچ secret در کد قرار نده.
9. قبل از تغییر سیاست گردکردن، واحد پول یا سطح محاسبه، تصمیم مالک را بگیر.
10. مقادیر legacy REAL با CAST backfill شده‌اند؛ قبل از migration بعدی Backup را حفظ کن.

## اولویت بعدی
1. گردش چاپ مجدد/ابطال/نسخه اصلاحی.
2. تست هم‌زمانی شماره‌گذاری و ذخیره.
3. جست‌وجو و فیلتر آرشیو و benchmark داده حجیم.
4. تست فایل Excel قفل‌شده و recovery.
5. UAT روی Windows 8.1/10/11 و چاپگرهای واقعی.
6. تکمیل editor قالب چاپ و تعداد ردیف در صفحه.

## آزمون
`dotnet test tests/MazandashtInvoiceStudio.Core.Tests/MazandashtInvoiceStudio.Core.Tests.csproj -c Release`

Build، smoke test، setup و تست نصب/حذف در GitHub Actions اجرا می‌شوند. هر گزارش باید به run ID و commit دقیق متصل باشد.


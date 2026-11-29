# Mazan Invoice Studio

نرم‌افزار دسکتاپ فارسی و آفلاین‌محور برای ثبت و صدور فاکتور، محاسبه وزن خالص، مدیریت پرداخت، پیش‌نمایش/چاپ ویندوز و آرشیو Excel.

> وضعیت: نسخه توسعه 0.3.0 در شاخه `feature/v0.3-calculation-core`. Build، تست Core و ساخت Setup در CI قبلاً موفق شده‌اند؛ آخرین تغییرات باید پیش از انتشار نهایی مجدداً CI را بگذرانند. اجرای واقعی روی سیستم مقصد و چاپ فیزیکی هنوز تأیید نشده‌اند.

## معماری
- WPF / C# / .NET Framework 4.8 x64
- هسته محاسبات مستقل: .NET Standard 2.0
- SQLite منبع اصلی اطلاعات
- ClosedXML برای آرشیو Excel
- FlowDocument + PrintDialog + Windows Print Spooler
- نصب‌کننده x64 با Inno Setup 6

تغییر فناوری یا بازنویسی معماری بدون بررسی سازگاری Windows 8.1/10/11 و تصمیم مستند انجام نمی‌شود.

## قابلیت‌های پیاده‌سازی‌شده
- ثبت فاکتور و چند ردیف محصول/بار
- انتخاب محصول و به‌ارث‌بردن مشخصات ردیف قبلی
- محاسبه وزن سبد، افت، وزن خام و وزن صورتحسابی
- گردکردن 0/1/2/5 کیلو با جهت معمولی/بالا/پایین
- ورود ارقام فارسی، عربی و لاتین در فیلدهای عددی فرم
- محاسبه فی، تخفیف، هزینه اضافی، پرداخت و مانده
- ثبت چند پرداخت، روش پرداخت، بانک، تاریخ، شماره چک و کد پیگیری
- مدیریت اشخاص، محصولات/سبدها، بانک‌ها و روش‌های پرداخت
- ذخیره فاکتور در SQLite با UID پایدار و رزرو تراکنشی شماره فاکتور
- بازیابی پیش‌نویس و جلوگیری از ویرایش مستقیم فاکتور صادرشده
- چاپ A4/A5 با تنظیم عرض ستون، قلم، اندازه عنوان، حاشیه، فاصله ردیف و نمایش فیلدها
- آرشیو Excel: یک ردیف برای هر فاکتور در شیت «فاکتورها» و شیت‌های «اقلام» و «پرداخت‌ها»
- بازسازی آرشیو Excel از SQLite
- Backup/Restore SQLite با نسخه ایمنی قبل از بازیابی
- CI برای Build، تست Core و ساخت نصب‌کننده

## شروع توسعه
1. Windows 10/11 x64 یا Windows 8.1 Update x64 برای آزمون سازگاری
2. Visual Studio 2019/2022 یا Build Tools دارای .NET desktop build tools
3. .NET Framework 4.8 Developer Pack و .NET 8 SDK
4. باز کردن `src/MazandashtInvoiceStudio/MazandashtInvoiceStudio.sln`
5. Restore NuGet و Build Release
6. اجرای تست‌ها:
   `dotnet test tests/MazandashtInvoiceStudio.Core.Tests/MazandashtInvoiceStudio.Core.Tests.csproj -c Release`

## نصب
نصب‌کننده x64 در GitHub Actions با نام Artifact زیر منتشر می‌شود:
`MazandashtInvoiceStudio-Setup-x64`

پیش‌نیاز سیستم مقصد .NET Framework 4.8 Runtime است. برای Windows 8.1، Windows 8.1 Update (KB2919355) نیز لازم است. Runtime داخل Setup بسته‌بندی نشده است.

## مستندات
- `docs/PROJECT_SPEC_FA.md` — مشخصات محصول و قواعد کسب‌وکار
- `docs/CODEX_HANDOFF_FA.md` — دستورالعمل Codex
- `docs/TECHNICAL_REVIEW_FA.md` — بازبینی فنی
- `docs/RELEASE_ACCEPTANCE_FA.md` — معیارهای پذیرش
- `docs/IMPLEMENTATION_STATUS_FA.md` — وضعیت واقعی پیاده‌سازی و محدودیت‌ها
- `docs/DATA_AND_SETTINGS_FA.md` — فرهنگ داده و تنظیمات
- `docs/CALCULATION_ENGINE_FA.md` — فرمول‌ها و سیاست گردکردن
- `docs/UX_UI_DESIGN_SYSTEM_FA.md` — نظام طراحی
- `docs/ROADMAP_FA.md` — نقشه راه
- `docs/INSTALLATION_AND_RELEASE_FA.md` — نصب و انتشار

## نگهداری داده
SQLite مرجع اصلی است. Excel صرفاً آرشیو و خروجی قابل بازسازی است. دیتابیس، آرشیو، فایل‌های پشتیبان و داده واقعی مشتری نباید وارد Git شوند.

## وضعیت آزمون و محدودیت
- Build Release و تست‌های Core و ساخت Setup در GitHub Actions برای commitهای قبلی موفق بوده‌اند.
- اجرای واقعی UI، نصب تمیز/ارتقا روی Windows 8.1/10/11، چاپ فیزیکی و Backup/Restore end-to-end هنوز نیازمند آزمون روی دستگاه واقعی هستند.
- ذخیره وزن و مبالغ در طرح فعلی SQLite هنوز از ستون‌های REAL استفاده می‌کند؛ بازبینی دقت decimal و migration آن پیش از بهره‌برداری پرتراکنش ضروری است.
- سیاست گردکردن فعلی روی هر ردیف اعمال می‌شود و باید با رویه مالی مالک تطبیق نهایی شود.
- Setup هنوز امضای دیجیتال ناشر ندارد و پنجره نصب فعلی انگلیسی است؛ رابط برنامه فارسی است.

**Build موفق معادل تأیید عملیاتی نیست.** وضعیت دقیق و موانع انتشار در `docs/IMPLEMENTATION_STATUS_FA.md` ثبت می‌شود.

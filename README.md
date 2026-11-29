# Mazan Invoice Studio

نرم‌افزار دسکتاپ فارسی و آفلاین‌محور برای ثبت و صدور فاکتور، محاسبه وزن خالص، مدیریت پرداخت، پیش‌نمایش/چاپ ویندوز و آرشیو Excel.

<badge color="success">v0.3.0 — CI Build و Installer Smoke Test موفق</badge>

## وضعیت آخرین Build
- Commit: `bf9c971605723b2c3cd3384df4cd13a7f9b5069c`
- GitHub Actions: https://github.com/MazandGit/Mazan-Invoice-Studio/actions/runs/46228778577
- WPF Release Build: موفق
- Core unit tests: ۸/۸ موفق
- برنامه headless smoke test: موفق
- SQLite save/load، exact decimal، backup/restore، migration v1→v2، Excel rebuild و print paginator: موفق
- Inno Setup x64: موفق
- نصب و حذف بی‌صدای Setup روی Windows hosted runner: موفق

## Artifactهای انتشار
در صفحه GitHub Actions، بخش Artifacts:
- `MazandashtInvoiceStudio-Setup-x64` — شامل `MazanInvoiceStudio-Setup-x64-0.3.0.exe` و checksum
- `MazandashtInvoiceStudio-build` — خروجی کامپایل‌شده
- `MazandashtInvoiceStudio-test-results` — گزارش تست‌ها

## معماری
- WPF / C# / .NET Framework 4.8 x64
- هسته محاسبات مستقل: .NET Standard 2.0
- SQLite منبع اصلی اطلاعات؛ ستون‌های exact decimal text برای ورودی‌ها و نتایج محاسباتی
- ClosedXML برای آرشیو Excel
- FlowDocument + PrintDialog + Windows Print Spooler
- نصب‌کننده x64 با Inno Setup 6

## قابلیت‌های پیاده‌سازی‌شده
- ثبت فاکتور و چند ردیف محصول/بار
- انتخاب محصول و به‌ارث‌بردن مشخصات ردیف قبلی
- محاسبه وزن سبد، افت، وزن خام و وزن صورتحسابی
- گردکردن 0/1/2/5 کیلو با جهت معمولی/بالا/پایین
- ورود ارقام فارسی، عربی و لاتین در فیلدهای عددی
- محاسبه فی، تخفیف، هزینه اضافی، پرداخت و مانده
- چند روش پرداخت، بانک، تاریخ، چک و کد پیگیری
- مدیریت اشخاص، محصولات/سبدها، بانک‌ها و روش‌های پرداخت
- ذخیره SQLite با UID پایدار و رزرو تراکنشی شماره فاکتور
- بازیابی پیش‌نویس و جلوگیری از ویرایش مستقیم فاکتور صادرشده
- چاپ A4/A5 با تنظیم عرض ستون، قلم، اندازه عنوان، حاشیه، فاصله ردیف و فیلدها
- آرشیو Excel: یک ردیف برای هر فاکتور و شیت‌های «اقلام» و «پرداخت‌ها»
- بازسازی آرشیو Excel از SQLite
- Backup/Restore با نسخه ایمنی
- مهاجرت schema نسخه 2 با پشتیبان‌گیری پیش از تبدیل ستون‌های REAL به exact decimal text

## پیش‌نیاز نصب
- Windows x64
- .NET Framework 4.8 Runtime یا بالاتر
- Windows 8.1 Pro نیازمند Windows 8.1 Update (KB2919355) است.
- چاپگر و درایور آن باید در Windows نصب شده باشد.

Runtime داخل Setup نیست. در محیط آفلاین باید .NET Framework 4.8 Offline Installer رسمی Microsoft پیش از نصب برنامه اجرا شود.

## شروع توسعه
- Visual Studio 2019/2022 یا Build Tools
- .NET Framework 4.8 Developer Pack
- .NET 8 SDK
- باز کردن `src/MazandashtInvoiceStudio/MazandashtInvoiceStudio.sln`
- تست Core:
  `dotnet test tests/MazandashtInvoiceStudio.Core.Tests/MazandashtInvoiceStudio.Core.Tests.csproj -c Release`

## محدودیت‌های تأیید
CI روی Windows hosted runner نصب/حذف Setup را آزمایش کرده است؛ اما Windows 8.1/10/11 به‌صورت ماتریس جداگانه و چاپگر فیزیکی مقصد هنوز آزمایش نشده‌اند. smoke test رابط فعلی headless است، نه UAT کامل. Setup امضای دیجیتال ناشر ندارد و پیام‌های نصب انگلیسی‌اند؛ خود برنامه فارسی است.

**Build و نصب آزمایشی موفق، به‌تنهایی تأیید استفاده مالی واقعی نیست.** جزئیات در `docs/IMPLEMENTATION_STATUS_FA.md`.

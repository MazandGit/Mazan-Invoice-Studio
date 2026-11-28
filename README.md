# Mazandasht Invoice Studio

نرم‌افزار دسکتاپ آفلاین‌محور برای ثبت، صدور، پیش‌نمایش و چاپ فاکتور؛ با آرشیو یک‌ردیفی در Excel برای هر فاکتور و شناسه یکتای پایدار.

> وضعیت: سورس نسخه 0.2 منتقل شده و Build Release روی Windows Server 2025 موفق است. اجرای واقعی و نصب‌کننده نهایی هنوز تأیید نشده‌اند.

## معماری فعلی (خط مبنا)
- WPF / C# / .NET Framework 4.8 (x64)
- SQLite به‌عنوان منبع اصلی داده
- ClosedXML برای آرشیو Excel
- چاپ از مسیر PrintDialog و Windows Print Spooler
- رابط فارسی و راست‌چین

تغییر معماری فقط پس از Build خط مبنا، ثبت محدودیت‌های سازگاری Windows 8.1/10/11 و تصمیم مستند انجام می‌شود.

## قابلیت‌های محصول
- ثبت فاکتور و ردیف‌های بار/محصول
- انتخاب سریع محصول و تکرار مقادیر ردیف قبلی به‌عنوان پیش‌فرض قابل ویرایش
- محاسبه وزن سبد، افت و وزن خالص با ثبت snapshot پارامترها در فاکتور
- تنظیم گام و جهت گردکردن
- محاسبه قیمت، تخفیف، مبلغ نهایی و مانده
- ثبت چند پرداخت با روش، بانک، تاریخ/ساعت و شناسه پیگیری
- چاپ با چاپگرهای نصب‌شده ویندوز و پیش‌نمایش
- آرشیو Excel: یک ردیف در شیت فاکتورها برای هر فاکتور؛ شیت‌های جزئیات برای اقلام و پرداخت‌ها
- تنظیمات قابل ویرایش برای محصولات، وزن سبد، افت، قیمت، روش پرداخت، بانک و قالب چاپ

## شروع توسعه
1. Windows 10/11 یا Windows 8.1 Update x64 برای آزمون سازگاری
2. Visual Studio 2019/2022 یا Build Tools دارای .NET desktop build tools
3. .NET Framework 4.8 Developer Pack
4. باز کردن `src/MazandashtInvoiceStudio/MazandashtInvoiceStudio.sln`
5. Restore NuGet و Build با پیکربندی Release

اسکریپت اولیه در `src/MazandashtInvoiceStudio/build-release.bat` قرار دارد. CI ویندوزی در `.github/workflows/windows-build.yml` تعریف شده است.

## مستندات
- `docs/PROJECT_SPEC_FA.md` — نیازمندی‌ها و قواعد کسب‌وکار
- `docs/CODEX_HANDOFF_FA.md` — دستور شروع کار برای Codex
- `docs/TECHNICAL_REVIEW_FA.md` — بازبینی ایستا و ریسک‌های نسخه 0.2
- `docs/RELEASE_ACCEPTANCE_FA.md` — معیارهای پذیرش انتشار
- `docs/DATA_AND_SETTINGS_FA.md` — داده‌ها و تنظیمات قابل جایگزینی

## نگهداری داده
SQLite مرجع اصلی است. Excel صرفاً آرشیو و خروجی قابل بازسازی است. فایل پایگاه داده، فایل‌های آرشیو، خروجی‌های build و داده‌های واقعی مشتری نباید وارد Git شوند.

## وضعیت آزمون
- Build Release x64 روی Windows Server 2025 در GitHub Actions موفق است.
- Artifact اجرایی `MazandashtInvoiceStudio-build` تولید شده است.
- اجرای برنامه، نصب‌کننده، Windows 8.1/10/11 و چاپ فیزیکی هنوز آزموده نشده‌اند.
- Build موفق را نباید معادل تأیید عملیاتی دانست.


## طراحی، انتشار و وضعیت توسعه
- [نظام طراحی رابط و چاپ](docs/UX_UI_DESIGN_SYSTEM_FA.md)
- [نقشه راه توسعه](docs/ROADMAP_FA.md)
- [تصمیم‌های معماری](docs/DECISIONS_FA.md)
- [راهنمای نصب و انتشار](docs/INSTALLATION_AND_RELEASE_FA.md)
- [تحویل به Codex](docs/CODEX_HANDOFF_FA.md)
- [مرز یکپارچه‌سازی با سامانه موجود مازندشت](docs/EXISTING_MAZANDASHT_SYSTEM_REFERENCE_FA.md)

آخرین Build موفق: [GitHub Actions Run #46182394904](https://github.com/MazandGit/Mazan-Invoice-Studio/actions/runs/46182394904).

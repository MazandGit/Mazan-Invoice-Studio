# فرهنگ داده و تنظیمات

## محل داده محلی
`%LOCALAPPDATA%\Mazandasht\InvoiceStudio\`

| مورد | محل/کلید | توضیح |
|---|---|---|
| دیتابیس اصلی | `invoices.db` | مرجع اصلی و منبع بازیابی |
| آرشیو Excel پیش‌فرض | `InvoiceArchive.xlsx` | خروجی ثانویه و قابل بازسازی |
| پشتیبان‌ها | `Backups\` | نسخه‌های پشتیبان و نسخه ایمنی قبل از Restore |
| مسیر آرشیو | `Settings / ArchivePath` | خالی = مسیر پیش‌فرض |
| شماره بعدی | `Settings / NextInvoiceNo` | رزرو تراکنشی؛ شمارنده سراسری |
| نام صادرکننده | `IssuerName` | سربرگ |
| عنوان سربرگ | `IssuerSubtitle` | زیرعنوان |
| نشانی | `IssuerAddress` | سربرگ |
| تلفن | `IssuerPhone` | سربرگ |
| متن پایین | `FooterText` | پاصفحه |
| کاغذ | `PrintPaper` | A4/A5 |
| اندازه قلم متن | `PrintFontSize` | pt |
| اندازه عنوان | `PrintTitleFontSize` | pt |
| فاصله داخلی ردیف | `PrintRowPadding` | DIP |
| حاشیه | `PrintMarginMm` | میلی‌متر |
| عرض ستون‌های A4 | `PrintColumnWidthsA4` | ۷ مقدار جداشده با کاما، به ترتیب ردیف/محصول/تعداد/باسکول/خالص/فی/مبلغ |
| عرض ستون‌های A5 | `PrintColumnWidthsA5` | همان ترتیب، مستقل از A4 |
| نمایش تعداد سبد | `PrintShowBasketCount` | Boolean |
| نمایش وزن باسکول | `PrintShowGrossWeight` | Boolean |
| نمایش فی | `PrintShowUnitPrice` | Boolean |
| نمایش مبلغ ردیف | `PrintShowAmount` | Boolean |
| نمایش جزئیات پرداخت | `PrintShowPayments` | Boolean |
| نمایش تلفن طرف حساب | `PrintShowCustomerPhone` | Boolean |
| نمایش توضیحات | `PrintShowNotes` | Boolean |
| نمایش محل امضا | `PrintShowSignatures` | Boolean |
| واحد پول | `CurrencyUnit` | تومان/ریال |

## داده‌های مدیریتی
- اشخاص: `Customers`
- محصولات و سبدها: `Products`
- سربرگ فاکتور: `Invoices`
- ردیف‌ها: `InvoiceLines`
- پرداخت‌ها: `Payments`
- تاریخچه: `InvoiceHistory`
- روش‌های پرداخت: `PaymentMethodCatalog`
- بانک‌ها: `Banks`
- تنظیمات: `Settings`
- نسخه‌های ساختار: `SchemaMigrations`

## روش تغییر
تنظیمات چاپ و سربرگ از پنجره تنظیمات؛ اشخاص، محصولات و بانک/روش پرداخت از پنجره‌های مدیریت انجام می‌شود. برای تغییر مستقیم دیتابیس برنامه بسته باشد و قبل از هر تغییر، نسخه پشتیبان بگیرید.

## پشتیبان و بازیابی
از تنظیمات برنامه «ایجاد نسخه پشتیبان» را انتخاب کنید. فایل SQLite در پوشه Backups ذخیره می‌شود. برای Restore، فایل پشتیبان انتخاب و تأیید صریح انجام می‌شود؛ قبل از جایگزینی، برنامه یک نسخه ایمنی از دیتابیس جاری ایجاد می‌کند. پس از Restore، برنامه را ببندید و دوباره اجرا کنید.

## سیاست مالکیت داده
SQLite مرجع اصلی است؛ Excel صرفاً آرشیو و گزارش است. اگر فایل Excel قفل یا خراب شود، اطلاعات اصلی از بین نمی‌روند و از پنجره آرشیو می‌توان همگام‌سازی کامل را اجرا کرد.

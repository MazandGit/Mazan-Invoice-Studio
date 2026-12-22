# اطلس صفحات و آیکن‌های MindMazan

![نقشهٔ هشت مقصد ناوبری و اطلس ۲۸ آیکن برنامه](MindMazan_Pages_and_Icons_FA.png)

این اطلس یک **مرجع طراحی و توسعه** است؛ تصویر واقعی اجرای برنامه، راهنمای کاربر یا فایل منبع آیکن‌ها نیست. تصویر، ۲۸ آیکن اصلی و عمومی را نشان می‌دهد؛ دو آیکن اختصاصی فید داشبورد نیز به‌صورت منابع مکمل XAML مستند شده‌اند. تعریف‌های اجرایی در XAML باقی می‌مانند و این سند باید همراه تغییر ناوبری یا آیکن‌ها بازبینی شود.

## مقصدهای ناوبری اصلی

ترتیب، نام دسترس‌پذیری، رویداد و آیکن زیر از نوار کناری فعلی استخراج شده‌اند. متن روی تصویر برای جاگیری کوتاه‌تر شده است؛ نام‌های دقیق و رفتار معتبر همان مقادیر XAML هستند.

| دکمهٔ XAML | نام دقیق صفحه | رویداد | منبع آیکن |
|---|---|---|---|
| `InvoiceNavButton` | میزکار و داشبورد | `InvoiceWorkspace_Click` | `IconHome` |
| `RegistrationNavButton` | ثبت و ورود داده | `RegistrationHub_Click` | `IconAdd` |
| `InvoiceBookNavButton` | دفتر فاکتور | `InvoiceBook_Click` | `IconInvoice` |
| `FinanceBankBookNavButton` | دفتر مالی و بانک | `FinancialBankBook_Click` | `IconBank` |
| `PurchaseBookNavButton` | دفتر خرید | `PurchaseBook_Click` | `IconBasket` |
| `EmployeeBookNavButton` | دفتر کارکنان و کارکرد | `EmployeeBook_Click` | `IconPeople` |
| `SettingsNavButton` | دفتر تنظیمات و اطلاعات پایه | `Settings_Click` | `IconSettings` |
| `HelpNavButton` | راهنما، معرفی و برندینگ MindMazan | `About_Click` | `IconInfo` |

## کلیدهای آیکن

برنامه ۳۰ منبع `DrawingImage` دارد: ۲۸ آیکن اصلیِ نشان‌داده‌شده در تصویر بالا و دو آیکن مکمل مخصوص فید داشبورد. کلیدها باید دقیقاً با `x:Key` در `App.xaml` مطابقت داشته باشند:

- **ناوبری و دفترها:** `IconHome`، `IconAdd`، `IconInvoice`، `IconBank`، `IconBasket`، `IconPeople`، `IconSettings`، `IconInfo`
- **داده و محیط کار:** `IconArchive`، `IconImport`، `IconProduct`، `IconCitrus`، `IconJournal`
- **عملیات و بازبینی:** `IconSave`، `IconPreview`، `IconReport`، `IconConfirm`، `IconPrint`، `IconSendMessage`، `IconPrintReport`، `IconMoney`، `IconCurrency`، `IconRefresh`، `IconDelete`
- **پنجره و نمایش:** `IconFullscreen`، `IconMonitor`، `IconMinimize`، `IconClose`
- **فیدهای داشبورد (منابع مکمل خارج از تصویر اطلس):** `IconWeather`، `IconNews`

## منبع حقیقت و نگهداری

- شکل، رنگ و کلید آیکن‌ها: [`App.xaml`](../src/MazandashtInvoiceStudio/App.xaml)
- چیدمان نوار کناری، عنوان دسترس‌پذیری و اتصال آیکن‌ها به دکمه‌ها: [`MainWindow.xaml`](../src/MazandashtInvoiceStudio/MainWindow.xaml)
- رفتار باز و بسته‌شدن ناوبری: [`MainWindow.Navigation.cs`](../src/MazandashtInvoiceStudio/MainWindow.Navigation.cs)
- اصول و قواعد توسعهٔ رابط: [`UX_UI_DESIGN_SYSTEM_FA.md`](../docs/UX_UI_DESIGN_SYSTEM_FA.md)

هر تغییر در این فهرست باید در کد و این اطلس هماهنگ شود. بررسی خودکار با `scripts/Verify-UiCatalog.ps1` انجام می‌شود و Windows CI نیز آن را اجرا می‌کند. تصاویر واقعی برنامه و چاپ برای مستندات پذیرش، جداگانه و فقط از گالری smoke همان build تهیه می‌شوند.

#define MyAppName "مازندشت - میز کار صورتحساب"
#define MyAppVersion "1.4.0"
#define MyAppPublisher "مجید عیسی پور | مازندشت"
#define MyAppExeName "MazandashtInvoiceStudio.exe"

[Setup]
AppId={{B93F25E6-6DA0-4D3D-9F4C-3C6F7D0D8B21}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppCopyright=طراحی و توسعه: مجید عیسی پور
AppComments=سامانه تخصصی ثبت، صدور و گزارش‌گیری صورتحساب مازندشت
InfoBeforeFile=ABOUT_FA.txt
DefaultDirName={autopf}\Mazan Invoice Studio
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
MinVersion=6.3.9600
OutputDir=..\artifacts\installer
OutputBaseFilename=MazanInvoiceStudio-Setup-x64-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableWelcomePage=no
WizardImageFile=wizard.bmp
WizardSmallImageFile=mark.bmp
SetupLogging=yes
UninstallDisplayIcon={app}\{#MyAppExeName}
VersionInfoVersion=1.4.0.0
VersionInfoProductName={#MyAppName}
VersionInfoCompany={#MyAppPublisher}

[Languages]
Name: "persian"; MessagesFile: "compiler:Default.isl,Persian.isl"

[Tasks]
Name: "desktopicon"; Description: "ایجاد میانبر روی دسکتاپ"; GroupDescription: "میانبرها:"; Flags: unchecked

[Files]
Source: "..\src\MazandashtInvoiceStudio\bin\Release\net48\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "اجرای {#MyAppName}"; Flags: postinstall nowait skipifsilent

[Code]
function IsNetFramework48Installed: Boolean;
var
  ReleaseValue: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM64,
    'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full',
    'Release', ReleaseValue) and (ReleaseValue >= 528040);
end;

function InitializeSetup(): Boolean;
begin
  Result := IsNetFramework48Installed;
  if not Result then
  begin
    MsgBox(
      'برای نصب این برنامه، .NET Framework 4.8 یا نسخه جدیدتر باید نصب باشد.' + #13#10 +
      'در Windows 8.1، ابتدا Windows 8.1 Update (KB2919355) و سپس .NET Framework 4.8 را نصب کنید.' + #13#10#13#10 +
      'نصب‌کننده این پیش‌نیاز را به‌صورت آفلاین همراه خود ندارد.',
      mbError, MB_OK);
  end;
end;


#define MyAppName "MindMazan - فاکتور و حساب مازندشت"
#define MyAppExePath SourcePath + "\..\src\MazandashtInvoiceStudio\bin\Release\net48\MazandashtInvoiceStudio.exe"
#dim MyAppVersionParts[4]
#define MyAppFileVersion GetVersionComponents(MyAppExePath, MyAppVersionParts[0], MyAppVersionParts[1], MyAppVersionParts[2], MyAppVersionParts[3])
#expr MyAppFileVersion
#define MyAppVersion Str(MyAppVersionParts[0]) + "." + Str(MyAppVersionParts[1]) + "." + Str(MyAppVersionParts[2])
#define MyAppPublisher "مجید عیسی پور | مازندشت"
#define MyAppExeName "MazandashtInvoiceStudio.exe"

[Setup]
AppId={{B93F25E6-6DA0-4D3D-9F4C-3C6F7D0D8B21}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppCopyright=طراحی و توسعه: مجید عیسی پور
AppComments=MindMazan — سامانه ثبت، صدور و گزارش‌گیری صورتحساب مازندشت
InfoBeforeFile=ABOUT_FA.txt
SetupIconFile=..\src\MazandashtInvoiceStudio\Assets\MindMazan.ico
DefaultDirName={autopf}\Mazan Invoice Studio
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
MinVersion=6.3.9600
OutputDir=..\artifacts\installer
OutputBaseFilename=MindMazan-Setup-x64-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
WizardSizePercent=100
WizardResizable=yes
WizardImageFile=assets\WizardSidebar.bmp
WizardSmallImageFile=assets\WizardSmallLogo.bmp
SetupLogging=yes
UninstallDisplayIcon={app}\{#MyAppExeName}
VersionInfoVersion={#MyAppFileVersion}
VersionInfoProductName={#MyAppName}
VersionInfoCompany={#MyAppPublisher}

[Languages]
Name: "farsi"; MessagesFile: "Farsi.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\src\MazandashtInvoiceStudio\bin\Release\net48\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "prerequisites\ndp48-x86-x64-allos-enu.exe"; Flags: dontcopy

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; IconIndex: 0
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; IconIndex: 0; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: postinstall nowait skipifsilent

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
  Result := True;
end;

procedure InitializeWizard();
begin
  WizardForm.WindowState := wsMaximized;
  WizardForm.Caption := 'MindMazan — نصب آفلاین و راه‌اندازی';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  RuntimePath: String;
  ResultCode: Integer;
begin
  Result := '';
  NeedsRestart := False;
  if IsNetFramework48Installed then Exit;

  ExtractTemporaryFile('ndp48-x86-x64-allos-enu.exe');
  RuntimePath := ExpandConstant('{tmp}\ndp48-x86-x64-allos-enu.exe');
  if not Exec(RuntimePath, '/q /norestart', '', SW_SHOW, ewWaitUntilTerminated, ResultCode) then
  begin
    Result := 'اجرای نصب آفلاین .NET Framework 4.8 ممکن نشد. کد خطا: ' + IntToStr(GetLastError) +
      '. فضای دیسک و مجوز مدیر سیستم را بررسی کنید.';
    Exit;
  end;

  if ResultCode = 3010 then
  begin
    NeedsRestart := True;
    Exit;
  end;
  if ResultCode <> 0 then
  begin
    Result := 'نصب .NET Framework 4.8 کامل نشد (کد ' + IntToStr(ResultCode) +
      '). در Windows 8.1 ابتدا Windows 8.1 Update (KB2919355) را نصب کنید.';
    Exit;
  end;
  if not IsNetFramework48Installed then
    Result := 'نصب‌کننده پس از پایان، .NET Framework 4.8 را تأیید نکرد. سیستم را به‌روز و دوباره نصب را اجرا کنید.';
end;


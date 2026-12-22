$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
if (!(Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install .NET SDK 8 before building.' }
if (!(dotnet --list-sdks | Where-Object { $_ -match '^8\.' })) { throw '.NET SDK 8 is required for the test project.' }
dotnet build src/MazandashtInvoiceStudio/MazandashtInvoiceStudio.sln -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'WPF build failed.' }
dotnet test tests/MazandashtInvoiceStudio.Core.Tests/MazandashtInvoiceStudio.Core.Tests.csproj -c Release --logger 'trx;LogFileName=domain-tests.trx'
if ($LASTEXITCODE -ne 0) { throw 'Core tests failed.' }
dotnet test tests/MazandashtInvoiceStudio.Import.Tests/MazandashtInvoiceStudio.Import.Tests.csproj -c Release --logger 'trx;LogFileName=import-tests.trx'
if ($LASTEXITCODE -ne 0) { throw 'Workbook import tests failed.' }
$env:MAZAN_INVOICE_DATA_DIR = Join-Path (Get-Location) ('artifacts\smoke-' + [Guid]::NewGuid().ToString('N'))
$app = Join-Path (Get-Location) 'src\MazandashtInvoiceStudio\bin\Release\net48\MazandashtInvoiceStudio.exe'
[xml]$versionConfig = Get-Content version.props -Raw
$expectedVersion = [string]$versionConfig.Project.PropertyGroup.MazanProductVersion
$guidePath = Join-Path (Get-Location) 'docs/V300_USER_GUIDE_FA.md'
if (!(Test-Path $guidePath)) { throw 'Current Persian guide is missing.' }
$guideText = Get-Content $guidePath -Raw
if (!$guideText.Contains('۳٫۰٫۰')) { throw 'Current Persian guide does not identify the requested 3.0.0 build.' }
$appVersionInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($app)
$appVersion = ($appVersionInfo.ProductVersion -split '\+')[0]
if ([string]::IsNullOrWhiteSpace($expectedVersion) -or $appVersion -ne $expectedVersion -or $appVersionInfo.FileVersion -ne ($expectedVersion + '.0')) { throw 'Built executable version does not match version.props.' }
$calculator = Join-Path (Get-Location) 'src\MazandashtInvoiceStudio\bin\Release\net48\MazandashtCalculator.exe'
if (!(Test-Path $calculator)) { throw 'Standalone calculator was not copied beside the main application.' }
$calculatorVersionInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($calculator)
$calculatorVersion = ($calculatorVersionInfo.ProductVersion -split '\+')[0]
if ($calculatorVersion -ne $expectedVersion -or $calculatorVersionInfo.FileVersion -ne ($expectedVersion + '.0')) { throw 'Calculator version does not match version.props.' }
$calculatorProcess = Start-Process -FilePath $calculator -ArgumentList '--self-test' -WindowStyle Hidden -PassThru
if (!$calculatorProcess.WaitForExit(30000)) { $calculatorProcess.Kill(); throw 'Standalone calculator smoke test timed out.' }
$calculatorProcess.Refresh()
if ($calculatorProcess.ExitCode -ne 0) { throw 'Standalone calculator arithmetic smoke test failed.' }
$calculatorWindow = Start-Process -FilePath $calculator -PassThru
$calculatorClock = [Diagnostics.Stopwatch]::StartNew()
while ($calculatorClock.Elapsed.TotalSeconds -lt 20) {
    $calculatorWindow.Refresh()
    if ($calculatorWindow.HasExited) { throw 'Standalone calculator window exited unexpectedly.' }
    if ($calculatorWindow.MainWindowTitle -like '*MindMazan*') { break }
    Start-Sleep -Milliseconds 500
}
if ($calculatorWindow.MainWindowTitle -notlike '*MindMazan*' -or !$calculatorWindow.Responding) { $calculatorWindow.Kill(); throw 'Standalone calculator window did not appear or respond.' }
if (!$calculatorWindow.CloseMainWindow() -or !$calculatorWindow.WaitForExit(15000)) { $calculatorWindow.Kill(); throw 'Standalone calculator did not close normally.' }
$calculatorWindow.Refresh()
if ($calculatorWindow.ExitCode -ne 0) { throw 'Standalone calculator did not close cleanly.' }
$process = Start-Process -FilePath $app -ArgumentList '--self-test' -WindowStyle Hidden -PassThru
if (!$process.WaitForExit(180000)) { $process.Kill(); throw 'WPF smoke test timed out.' }
$process.Refresh()
if ($process.ExitCode -ne 0) {
    Get-Content (Join-Path $env:MAZAN_INVOICE_DATA_DIR 'self-test-failure.txt') -ErrorAction SilentlyContinue
    throw 'WPF smoke test failed.'
}
& (Join-Path $PSScriptRoot 'Download-NetFramework48Offline.ps1')
$compiler = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
if (!(Test-Path $compiler)) { throw 'Install Inno Setup 6.7.1 before packaging.' }
& $compiler installer/MazanInvoiceStudio.iss
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }
$setupName = "MindMazan-Setup-x64-$appVersion.exe"
if (!(Test-Path (Join-Path 'artifacts/installer' $setupName))) { throw 'Installer version does not match the built executable.' }
if (!(Select-String -Path installer/INSTALL.bat -SimpleMatch 'MindMazan-Setup-x64-*.exe' -Quiet)) { throw 'INSTALL.bat does not discover the versioned installer.' }
Get-ChildItem artifacts/installer -Filter *.exe | ForEach-Object {
    $hash = Get-FileHash $_.FullName -Algorithm SHA256
    "$($hash.Hash)  $($_.Name)" | Set-Content -LiteralPath ($_.FullName + '.sha256') -Encoding ascii
}
Copy-Item installer/INSTALL.bat artifacts/installer/INSTALL.bat -Force
Copy-Item installer/README_FA.md artifacts/installer/README_FA.md -Force
Copy-Item CHANGELOG_FA.md artifacts/installer/CHANGELOG_FA.md -Force
Copy-Item installer/Farsi-LICENSE.txt artifacts/installer/Farsi-LICENSE.txt -Force
$gallery = Join-Path $env:MAZAN_INVOICE_DATA_DIR "Screenshots"
foreach ($required in @('manifest.json', 'guide.html', 'index.html')) {
    if (!(Test-Path (Join-Path $gallery $required))) { throw "Required screenshot package file is missing: $required" }
}
Compress-Archive -Path "$gallery/*" -DestinationPath "artifacts/installer/MazanInvoiceStudio-Screenshots-$appVersion.zip" -Force
$galleryPackage = "artifacts/installer/MazanInvoiceStudio-Screenshots-$appVersion.zip"
$galleryHash = Get-FileHash $galleryPackage -Algorithm SHA256
"$($galleryHash.Hash)  $(Split-Path $galleryPackage -Leaf)" | Set-Content -LiteralPath ($galleryPackage + '.sha256') -Encoding ascii
Copy-Item docs/V300_USER_GUIDE_FA.md artifacts/installer/USER_GUIDE_FA.md -Force
Copy-Item docs/V150_USER_GUIDE_FA.md artifacts/installer/V150_USER_GUIDE_FA.md -Force
Copy-Item docs/V140_USER_GUIDE_FA.md artifacts/installer/V140_USER_GUIDE_FA.md -Force
Copy-Item docs/V120_USER_GUIDE_FA.md artifacts/installer/V120_USER_GUIDE_FA.md -Force
Copy-Item docs/V110_USER_GUIDE_FA.md artifacts/installer/V110_USER_GUIDE_FA.md -Force
Copy-Item docs/V080_USER_GUIDE_FA.md artifacts/installer/SETTLEMENT_GUIDE_FA.md -Force
$commit = git rev-parse HEAD
@{commit=$commit;version=$appVersion;target='net48-x64';kind='local-build'} | ConvertTo-Json | Set-Content artifacts/installer/build-provenance.json

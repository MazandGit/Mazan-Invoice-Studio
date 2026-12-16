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
$appVersionInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($app)
$appVersion = ($appVersionInfo.ProductVersion -split '\+')[0]
if ([string]::IsNullOrWhiteSpace($expectedVersion) -or $appVersion -ne $expectedVersion -or $appVersionInfo.FileVersion -ne ($expectedVersion + '.0')) { throw 'Built executable version does not match version.props.' }
$process = Start-Process -FilePath $app -ArgumentList '--self-test' -WindowStyle Hidden -PassThru
if (!$process.WaitForExit(180000)) { $process.Kill(); throw 'WPF smoke test timed out.' }
$process.Refresh()
if ($process.ExitCode -ne 0) {
    Get-Content (Join-Path $env:MAZAN_INVOICE_DATA_DIR 'self-test-failure.txt') -ErrorAction SilentlyContinue
    throw 'WPF smoke test failed.'
}
$compiler = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
if (!(Test-Path $compiler)) { throw 'Install Inno Setup 6.7.1 before packaging.' }
& $compiler installer/MazanInvoiceStudio.iss
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }
$setupName = "MazanInvoiceStudio-Setup-x64-$appVersion.exe"
if (!(Test-Path (Join-Path 'artifacts/installer' $setupName))) { throw 'Installer version does not match the built executable.' }
if (!(Select-String -Path installer/INSTALL.bat -SimpleMatch 'MazanInvoiceStudio-Setup-x64-*.exe' -Quiet)) { throw 'INSTALL.bat does not discover the versioned installer.' }
Get-ChildItem artifacts/installer -Filter *.exe | ForEach-Object {
    $hash = Get-FileHash $_.FullName -Algorithm SHA256
    "$($hash.Hash)  $($_.Name)" | Set-Content -LiteralPath ($_.FullName + '.sha256') -Encoding ascii
}
Copy-Item installer/INSTALL.bat artifacts/installer/INSTALL.bat -Force
Copy-Item installer/README_FA.md artifacts/installer/README_FA.md -Force
$gallery = Join-Path $env:MAZAN_INVOICE_DATA_DIR "Screenshots"
foreach ($required in @('manifest.json', 'guide.html', 'index.html')) {
    if (!(Test-Path (Join-Path $gallery $required))) { throw "Required screenshot package file is missing: $required" }
}
Compress-Archive -Path "$gallery/*" -DestinationPath "artifacts/installer/MazanInvoiceStudio-Screenshots-$appVersion.zip" -Force
$galleryPackage = "artifacts/installer/MazanInvoiceStudio-Screenshots-$appVersion.zip"
$galleryHash = Get-FileHash $galleryPackage -Algorithm SHA256
"$($galleryHash.Hash)  $(Split-Path $galleryPackage -Leaf)" | Set-Content -LiteralPath ($galleryPackage + '.sha256') -Encoding ascii
Copy-Item docs/V150_USER_GUIDE_FA.md artifacts/installer/USER_GUIDE_FA.md -Force
Copy-Item docs/V140_USER_GUIDE_FA.md artifacts/installer/V140_USER_GUIDE_FA.md -Force
Copy-Item docs/V120_USER_GUIDE_FA.md artifacts/installer/V120_USER_GUIDE_FA.md -Force
Copy-Item docs/V110_USER_GUIDE_FA.md artifacts/installer/V110_USER_GUIDE_FA.md -Force
Copy-Item docs/V080_USER_GUIDE_FA.md artifacts/installer/SETTLEMENT_GUIDE_FA.md -Force
$commit = git rev-parse HEAD
@{commit=$commit;version=$appVersion;target='net48-x64';kind='local-build'} | ConvertTo-Json | Set-Content artifacts/installer/build-provenance.json

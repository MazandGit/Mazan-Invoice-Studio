$ErrorActionPreference = 'Stop'

$installerRoot = Join-Path $PSScriptRoot '..\installer'
$runtimeDirectory = Join-Path $installerRoot 'prerequisites'
$runtimePath = Join-Path $runtimeDirectory 'ndp48-x86-x64-allos-enu.exe'
$downloadPath = Join-Path $runtimeDirectory 'ndp48-x86-x64-allos-enu.download.exe'
$runtimeUri = 'https://go.microsoft.com/fwlink/?linkid=2088631'

function Assert-MicrosoftRuntimeSignature([string]$Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { throw "The .NET Framework 4.8 offline runtime is missing: $Path" }
    $signature = Get-AuthenticodeSignature -FilePath $Path
    if ($signature.Status -ne [System.Management.Automation.SignatureStatus]::Valid -or $null -eq $signature.SignerCertificate) {
        throw "The .NET Framework 4.8 installer does not have a valid Authenticode signature: $($signature.Status) $($signature.StatusMessage)"
    }
    if ($signature.SignerCertificate.Subject -notmatch '(?i)O=Microsoft Corporation(?:,|$)') {
        throw "The offline runtime signer is not Microsoft Corporation: $($signature.SignerCertificate.Subject)"
    }
}

New-Item -ItemType Directory -Path $runtimeDirectory -Force | Out-Null
if (Test-Path -LiteralPath $runtimePath -PathType Leaf) {
    try {
        Assert-MicrosoftRuntimeSignature $runtimePath
        Write-Host 'A valid Microsoft-signed .NET Framework 4.8 offline installer is already staged.'
        return
    } catch {
        Remove-Item -LiteralPath $runtimePath -Force
    }
}

try {
    Write-Host 'Downloading the official .NET Framework 4.8 x86/x64 offline installer from Microsoft...'
    Invoke-WebRequest -Uri $runtimeUri -OutFile $downloadPath -MaximumRedirection 10
    Assert-MicrosoftRuntimeSignature $downloadPath
    Move-Item -LiteralPath $downloadPath -Destination $runtimePath -Force
    Write-Host 'Verified the Microsoft Authenticode signature and staged the offline runtime for embedding.'
} finally {
    if (Test-Path -LiteralPath $downloadPath) { Remove-Item -LiteralPath $downloadPath -Force }
}

$ErrorActionPreference = 'Stop'
trap {
    $detail = ($_.Exception.Message -replace '[\r\n]+', ' ') -replace '%', '%25' -replace ':', '%3A' -replace ',', '%2C'
    Write-Output "::error title=UI catalog validation failed::$detail"
    exit 1
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$appXamlPath = Join-Path $repoRoot 'src/MazandashtInvoiceStudio/App.xaml'
$mainWindowXamlPath = Join-Path $repoRoot 'src/MazandashtInvoiceStudio/MainWindow.xaml'
$catalogPath = Join-Path $repoRoot 'ui-catalog/README_FA.md'
$imagePath = Join-Path $repoRoot 'ui-catalog/MindMazan_Pages_and_Icons_FA.png'
$designDocPath = Join-Path $repoRoot 'docs/UX_UI_DESIGN_SYSTEM_FA.md'
$readmePath = Join-Path $repoRoot 'README.md'

foreach ($path in @($appXamlPath, $mainWindowXamlPath, $catalogPath, $imagePath, $designDocPath, $readmePath)) {
    if (!(Test-Path $path -PathType Leaf)) { throw "UI catalog input is missing: $path" }
}
if ((Get-Item $imagePath).Length -lt 10000) { throw 'The UI catalog image is unexpectedly small or empty.' }

function New-XamlNamespaceManager([xml]$Document) {
    $manager = [System.Xml.XmlNamespaceManager]::new($Document.NameTable)
    $manager.AddNamespace('p', 'http://schemas.microsoft.com/winfx/2006/xaml/presentation')
    $manager.AddNamespace('x', 'http://schemas.microsoft.com/winfx/2006/xaml')
    return ,$manager
}

$xNamespace = 'http://schemas.microsoft.com/winfx/2006/xaml'
[xml]$appXaml = Get-Content $appXamlPath -Raw
$appNamespaces = New-XamlNamespaceManager $appXaml
$expectedCoreIcons = @(
    'IconInvoice', 'IconAdd', 'IconArchive', 'IconSettings', 'IconImport', 'IconInfo', 'IconProduct',
    'IconBasket', 'IconCitrus', 'IconFullscreen', 'IconJournal', 'IconBank', 'IconPeople', 'IconSave',
    'IconPreview', 'IconReport', 'IconConfirm', 'IconPrint', 'IconSendMessage', 'IconPrintReport',
    'IconMoney', 'IconCurrency', 'IconRefresh', 'IconDelete', 'IconMonitor', 'IconMinimize', 'IconClose', 'IconHome'
)
$supplementalIcons = @('IconWeather', 'IconNews', 'IconUndo')
$expectedIcons = @($expectedCoreIcons + $supplementalIcons)
$actualIcons = @(
    $appXaml.SelectNodes('//p:DrawingImage[@x:Key]', $appNamespaces) |
        ForEach-Object { $_.GetAttribute('Key', $xNamespace) }
)
$duplicateIcons = @($actualIcons | Group-Object | Where-Object { $_.Count -gt 1 })
$missingIcons = @($expectedIcons | Where-Object { $_ -notin $actualIcons })
$unexpectedIcons = @($actualIcons | Where-Object { $_ -notin $expectedIcons })
$expectedIconCount = $expectedCoreIcons.Count + $supplementalIcons.Count
if ($actualIcons.Count -ne $expectedIconCount -or $duplicateIcons.Count -gt 0 -or $missingIcons.Count -gt 0 -or $unexpectedIcons.Count -gt 0) {
    throw "DrawingImage catalog mismatch. Actual=$($actualIcons.Count); Expected=$expectedIconCount ($($expectedCoreIcons.Count) illustrated core icons + $($supplementalIcons.Count) supplemental icons); Missing=$($missingIcons -join ', '); Unexpected=$($unexpectedIcons -join ', ')."
}

$expectedNavigation = @(
    [pscustomobject]@{ Name = 'InvoiceNavButton'; Label = 'میزکار و داشبورد'; Click = 'InvoiceWorkspace_Click'; Icon = 'IconHome' },
    [pscustomobject]@{ Name = 'RegistrationNavButton'; Label = 'ثبت و ورود داده'; Click = 'RegistrationHub_Click'; Icon = 'IconAdd' },
    [pscustomobject]@{ Name = 'InvoiceBookNavButton'; Label = 'دفتر فاکتور'; Click = 'InvoiceBook_Click'; Icon = 'IconInvoice' },
    [pscustomobject]@{ Name = 'FinanceBankBookNavButton'; Label = 'دفتر مالی و بانک'; Click = 'FinancialBankBook_Click'; Icon = 'IconBank' },
    [pscustomobject]@{ Name = 'PurchaseBookNavButton'; Label = 'دفتر خرید'; Click = 'PurchaseBook_Click'; Icon = 'IconBasket' },
    [pscustomobject]@{ Name = 'EmployeeBookNavButton'; Label = 'دفتر کارکنان و کارکرد'; Click = 'EmployeeBook_Click'; Icon = 'IconPeople' },
    [pscustomobject]@{ Name = 'SettingsNavButton'; Label = 'دفتر تنظیمات و اطلاعات پایه'; Click = 'Settings_Click'; Icon = 'IconSettings' },
    [pscustomobject]@{ Name = 'HelpNavButton'; Label = 'راهنما، معرفی و برندینگ MindMazan'; Click = 'About_Click'; Icon = 'IconInfo' }
)
[xml]$mainWindowXaml = Get-Content $mainWindowXamlPath -Raw
$windowNamespaces = New-XamlNamespaceManager $mainWindowXaml
$namedButtons = @($mainWindowXaml.SelectNodes('//p:Button[@x:Name]', $windowNamespaces))
$catalogMarkdown = Get-Content $catalogPath -Raw
foreach ($navigation in $expectedNavigation) {
    $buttonMatches = @($namedButtons | Where-Object { $_.GetAttribute('Name', $xNamespace) -eq $navigation.Name })
    if ($buttonMatches.Count -ne 1) { throw "Expected one navigation button named $($navigation.Name); found $($buttonMatches.Count)." }
    $button = $buttonMatches[0]
    $image = $button.SelectSingleNode('.//p:Image[@Source]', $windowNamespaces)
    if (!$image) { throw "Navigation button $($navigation.Name) has no icon image." }
    $iconMatch = [regex]::Match($image.GetAttribute('Source'), '\{StaticResource\s+(Icon[A-Za-z]+)\}')
    if (!$iconMatch.Success) { throw "Navigation button $($navigation.Name) has no static icon resource." }
    $actual = @(
        $button.GetAttribute('AutomationProperties.Name'),
        $button.GetAttribute('Click'),
        $iconMatch.Groups[1].Value
    )
    $expected = @($navigation.Label, $navigation.Click, $navigation.Icon)
    if (($actual -join '|') -ne ($expected -join '|')) {
        throw "Navigation binding changed for $($navigation.Name): actual='$($actual -join '|')'; expected='$($expected -join '|')'."
    }
    $catalogRow = '| `' + $navigation.Name + '` | ' + $navigation.Label + ' | `' + $navigation.Click + '` | `' + $navigation.Icon + '` |'
    if (!$catalogMarkdown.Contains($catalogRow)) { throw "UI catalog documentation has no matching row for $($navigation.Name)." }
}

foreach ($icon in $expectedIcons) {
    if (!$catalogMarkdown.Contains(('`' + $icon + '`'))) { throw "UI catalog documentation is missing icon key $icon." }
}

$returnButtonMatches = @($namedButtons | Where-Object { $_.GetAttribute('Name', $xNamespace) -eq 'ReturnInvoiceToDraftButton' })
if ($returnButtonMatches.Count -ne 1) { throw "Expected one invoice return action button; found $($returnButtonMatches.Count)." }
$returnImage = $returnButtonMatches[0].SelectSingleNode('.//p:Image[@Source]', $windowNamespaces)
$returnIconMatch = if ($returnImage) { [regex]::Match($returnImage.GetAttribute('Source'), '\{StaticResource\s+(Icon[A-Za-z]+)\}') } else { $null }
if (!$returnIconMatch -or !$returnIconMatch.Success -or $returnIconMatch.Groups[1].Value -ne 'IconUndo') {
    throw 'The pre-print invoice return action must use the cataloged IconUndo resource.'
}

$designDoc = Get-Content $designDocPath -Raw
$readme = Get-Content $readmePath -Raw
if (!$designDoc.Contains('../ui-catalog/MindMazan_Pages_and_Icons_FA.png')) { throw 'The design system document does not embed the UI catalog image.' }
if (!$readme.Contains('ui-catalog/README_FA.md')) { throw 'README.md does not link to the maintained UI catalog.' }

Write-Host "UI catalog check passed: 8 navigation destinations, $expectedIconCount DrawingImage resources ($($expectedCoreIcons.Count) illustrated core icons and $($supplementalIcons.Count) supplemental icons), docs and image are synchronized."

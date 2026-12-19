param(
    [switch]$Verify,
    [switch]$Live,
    [switch]$LiveCodex,
    [switch]$LiveGrok,
    [string]$PreviewDirectory,
    [string]$OutputPath
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath $framework)) { $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$compiler = Join-Path $framework 'csc.exe'
$references = @('System.dll','System.Core.dll','System.Xaml.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Web.Extensions.dll',
    'WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\UIAutomationProvider.dll','WPF\UIAutomationTypes.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$common = @('/nologo','/optimize+','/platform:anycpu','/codepage:65001','/utf8output',('/win32manifest:' + (Join-Path $root 'src\app.manifest')),
    ('/win32icon:' + (Join-Path $root 'assets\meter.ico')),('/resource:' + (Join-Path $root 'src\Widget.xaml') + ',Clockwork.Widget.xaml'))
$assetRoot = Join-Path $root 'assets'
$artwork = @(Get-ChildItem -LiteralPath $assetRoot -File -Filter '*.png' | Sort-Object Name)
$artwork += Get-Item -LiteralPath (Join-Path $assetRoot 'meter.ico')
foreach ($asset in $artwork) {
    $common += '/resource:' + $asset.FullName + ',Clockwork.' + $asset.Name
}
$sources = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object FullName)
$output = if ($OutputPath) { [IO.Path]::GetFullPath($OutputPath) } else { Join-Path $root 'SteamPunkUsageGauges-ConceptV4.exe' }
& $compiler @common @references /target:winexe /main:Clockwork.Program ('/out:' + $output) @sources
if ($LASTEXITCODE -ne 0) { throw 'The widget did not compile.' }
Write-Host "Built $output"
if ($Verify -or $Live -or $LiveCodex -or $LiveGrok -or $PreviewDirectory) {
    $testFolder = Join-Path ([System.IO.Path]::GetTempPath()) ('UsageMeter-check-' + [Guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $testFolder
    $tests = Join-Path $testFolder 'MeterChecks.exe'
    try {
        & $compiler @common @references /target:exe /main:Clockwork.Checks ('/out:' + $tests) @sources (Join-Path $root 'tests\Checks.cs')
        if ($LASTEXITCODE -ne 0) { throw 'The widget checks did not compile.' }
        $options = @()
        if ($Live) { $options += '--live' }
        if ($LiveCodex) { $options += '--live-codex' }
        if ($LiveGrok) { $options += '--live-grok' }
        if ($PreviewDirectory) { $options += @('--preview', [IO.Path]::GetFullPath($PreviewDirectory)) }
        & $tests @options
        if ($LASTEXITCODE -ne 0) { throw 'A widget check failed.' }
    }
    finally {
        if (Test-Path -LiteralPath $tests) { Remove-Item -LiteralPath $tests }
        $testPreferences = Join-Path $testFolder 'GaugesConceptV4.settings.json'
        if (Test-Path -LiteralPath $testPreferences) { Remove-Item -LiteralPath $testPreferences }
        [IO.Directory]::Delete($testFolder, $false)
    }
}

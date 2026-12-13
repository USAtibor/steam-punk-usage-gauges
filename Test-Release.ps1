param(
    [Parameter(Mandatory = $true)][string]$Package,
    [Parameter(Mandatory = $true)][string]$Executable,
    [Parameter(Mandatory = $true)][string]$ChecksumFile
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Assert-GaugePackage {
    param([string]$ArchivePath, [string]$ExpectedZip, [string]$ExpectedExe)

    if ((Get-FileHash -LiteralPath $ArchivePath -Algorithm SHA256).Hash -ne $ExpectedZip) {
        throw 'The ZIP differs from its recorded SHA-256.'
    }
    $archive = [System.IO.Compression.ZipFile]::OpenRead($ArchivePath)
    try {
        $expected = @('SteamPunkUsageGauges-ConceptV4.exe', 'README.txt', 'LICENSE.txt')
        if ($archive.Entries.Count -ne $expected.Count -or
            (Compare-Object -ReferenceObject $expected -DifferenceObject @($archive.Entries.FullName) -CaseSensitive)) {
            throw 'The ZIP has missing, duplicate, or unexpected files.'
        }
        $entry = $archive.GetEntry('SteamPunkUsageGauges-ConceptV4.exe')
        $stream = $entry.Open()
        try {
            $packedHash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
        }
        finally { $stream.Dispose() }
        if ($packedHash -ne $ExpectedExe) {
            throw 'The packaged EXE differs from the standalone build.'
        }
    }
    finally { $archive.Dispose() }
}

$zipPath = (Get-Item -LiteralPath $Package).FullName
$exePath = (Get-Item -LiteralPath $Executable).FullName
$checksum = (Get-Content -LiteralPath $ChecksumFile -Raw).Trim()
if ($checksum -notmatch '^([A-Fa-f0-9]{64})[ \t]+\*?([^\r\n]+)$' -or
    $Matches[2] -cne [System.IO.Path]::GetFileName($zipPath)) {
    throw 'Expected one SHA-256 checksum for the selected ZIP.'
}
$zipHash = $Matches[1]
$exeHash = (Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash
Assert-GaugePackage $zipPath $zipHash $exeHash

$scanner = Join-Path $env:ProgramData 'Microsoft\Windows Defender\Platform\CurrentVersion\MpCmdRun.exe'
if (-not (Test-Path -LiteralPath $scanner -PathType Leaf)) {
    $scanner = Join-Path $env:ProgramFiles 'Windows Defender\MpCmdRun.exe'
}
$signature = Get-AuthenticodeSignature -LiteralPath $scanner
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '(^|, )O=Microsoft Corporation(,|$)') {
    throw 'Could not verify the Microsoft Defender scanner.'
}

foreach ($file in @($zipPath, $exePath)) {
    & $scanner -Scan -ScanType 3 -File $file
    if ($LASTEXITCODE -ne 0) {
        throw "Defender scan failed or requires attention (exit code $LASTEXITCODE)."
    }
}

# Defender can return zero after successful remediation. Recheck the actual bytes.
Assert-GaugePackage $zipPath $zipHash $exeHash
if ((Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash -ne $exeHash) {
    throw 'The standalone executable changed during the scans.'
}
$versions = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows Defender\Signature Updates'
[PSCustomObject]@{
    ScanTimeUtc = [DateTime]::UtcNow.ToString('u')
    DefenderIntelligence = $versions.AVSignatureVersion
    DefenderEngine = $versions.EngineVersion
    ZipSHA256 = $zipHash
    ExeSHA256 = $exeHash
    FilesIntact = $true
}

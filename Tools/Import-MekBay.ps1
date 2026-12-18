[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Archive,
    [string]$OutputDirectory = 'D:\UnityDev\PrivateData\MekBay',
    [string]$PolicyPath
)
$ErrorActionPreference = 'Stop'
if (!$PolicyPath) { $PolicyPath = Join-Path $PSScriptRoot '../Assets/Battlefield/Presentation/Resources/UnitUnlockPolicy.json' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$source = (Resolve-Path -LiteralPath $Archive).Path
$hash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant()
$files = @('AlphaStrikeCards', 'unit-summaries', 'mul-availability', 'mulized_availability_weighted',
    'factions-lite', 'sourcebooks', 'ExportSummary', 'assets-manifest')
$staging = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ("AlphaStrikeImport-" + [guid]::NewGuid()))
try {
    $zip = [IO.Compression.ZipFile]::OpenRead($source)
    try {
        foreach ($file in $files) {
            $entryName = "data/$file.json"
            $entries = @($zip.Entries | Where-Object FullName -CEQ $entryName)
            if ($entries.Count -ne 1) { throw "Expected exactly one $entryName" }
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entries[0], (Join-Path $staging "$file.json"))
        }
    } finally { $zip.Dispose() }

    $root = [IO.Path]::GetFullPath($OutputDirectory)
    $project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
    if ($root -eq $project -or $root.StartsWith($project.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Store private database output outside the Unity project.'
    }
    & node (Join-Path $PSScriptRoot 'Import-MekBay.cjs') $staging.FullName $root $hash (Resolve-Path -LiteralPath $PolicyPath).Path
    if ($LASTEXITCODE -ne 0) { throw "MekBay import failed ($LASTEXITCODE)." }
} finally {
    foreach ($file in $files) {
        $entryPath = Join-Path $staging "$file.json"
        if ([IO.File]::Exists($entryPath)) { [IO.File]::Delete($entryPath) }
    }
    [IO.Directory]::Delete($staging.FullName)
}

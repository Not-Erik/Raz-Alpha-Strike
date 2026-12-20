param([Parameter(Mandatory = $true)][string]$Archive)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$destination = Join-Path $project 'Assets/Audio'
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
$prefix = 'Razgriz - Complete Game Audio V1/'
$docs = @('README.txt', 'SFX/README.txt', 'SFX/SOURCES_AND_LICENSES.csv', 'Music/README.txt',
    'Music/SOURCES_AND_LICENSES.csv', 'Music/MUSIC_CREDITS.txt')
$manifest = [Collections.Generic.List[object]]::new()
$files = @{}
$hashes = @{}
$ids = @{}

function Read-SourceCsv([string]$path) {
    $entry = $zip.GetEntry($prefix + $path + '/SOURCES_AND_LICENSES.csv')
    if ($null -eq $entry) { throw "Missing source manifest for $path." }
    $reader = [IO.StreamReader]::new($entry.Open())
    try { $reader.ReadToEnd() | ConvertFrom-Csv }
    finally { $reader.Dispose() }
}

function Confirm-Hash($entry, [string]$sha) {
    $stream = $entry.Open()
    try { $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
    finally { $stream.Dispose() }
    if ($actual -ne $sha) { throw "Checksum mismatch: $($entry.FullName)" }
}

try {
    foreach ($category in @('SFX', 'Music')) {
        foreach ($row in Read-SourceCsv $category) {
            $relative = "$category/$($row.file)"
            if ($relative -cnotmatch '^(SFX/(Combat/(Destruction|Fire|Hit)|Mechanical|Mission|Movement|UI)/[a-z0-9_]+\.wav|Music/(Combat/[0-9]{2} - [A-Za-z0-9 -]+\.mp3|Menu/[0-9]{2} - [A-Za-z0-9 -]+ - Menu Loop\.wav))$') {
                throw "Unexpected audio path: $relative"
            }
            $entry = $zip.GetEntry($prefix + $relative)
            if ($null -eq $entry -or $files.ContainsKey($relative) -or $hashes.ContainsKey($row.sha256)) {
                throw "Missing or duplicate audio source: $relative"
            }
            Confirm-Hash $entry $row.sha256
            $stem = $relative -replace '\.(mp3|wav)$','' -replace '/[0-9]{2} - ','/' -replace ' - Menu Loop$',''
            $id = ($stem -replace '/', '.' -replace '[ -]+', '_').ToLowerInvariant()
            if ($ids.ContainsKey($id)) { throw "Duplicate clip ID: $id" }
            $kind = if ($relative.StartsWith('Music/Combat/')) { 2 }
                elseif ($relative.StartsWith('Music/Menu/')) { 3 }
                elseif ($relative.StartsWith('SFX/Movement/') -and $row.loop_candidate -like 'Yes*') { 1 }
                else { 0 }
            $manifest.Add([pscustomobject]@{ id = $id; eventId = ($id -replace '_alt$',''); relativePath = $relative; kind = $kind })
            $files.Add($relative, $entry)
            $hashes.Add($row.sha256, $true)
            $ids.Add($id, $true)
        }
    }
    if (@($manifest | Where-Object kind -lt 2).Count -ne 56 -or
        @($manifest | Where-Object kind -eq 2).Count -ne 5 -or
        @($manifest | Where-Object kind -eq 3).Count -ne 2) { throw 'Unexpected audio pack inventory.' }
    foreach ($doc in $docs) {
        $entry = $zip.GetEntry($prefix + $doc)
        if ($null -eq $entry) { throw "Missing source documentation: $doc" }
        $files.Add($doc, $entry)
    }
    foreach ($file in $files.GetEnumerator()) {
        $target = Join-Path $destination $file.Key
        if (Test-Path -LiteralPath $target) {
            $localHash = (Get-FileHash -LiteralPath $target).Hash
            Confirm-Hash $file.Value $localHash
        }
    }
    foreach ($file in $files.GetEnumerator()) {
        $target = Join-Path $destination $file.Key
        if (Test-Path -LiteralPath $target) { continue }
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
        [IO.Compression.ZipFileExtensions]::ExtractToFile($file.Value, $target, $false)
    }
    $json = [ordered]@{ version = 1; entries = @($manifest | Sort-Object id) } | ConvertTo-Json -Depth 5
    [IO.File]::WriteAllText((Join-Path $destination 'RazgrizAudioSources.json'), $json, [Text.UTF8Encoding]::new($false))
    "Verified $($manifest.Count) unique audio checksums. Source files and credits are under Assets/Audio."
}
finally { $zip.Dispose() }

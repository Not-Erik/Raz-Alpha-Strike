param([Parameter(Mandatory = $true)][string]$Archive)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$destination = Join-Path $project 'Assets/Battlefield/Presentation/Resources/AlphaStrikePortraitCollection'
$catalogFile = Join-Path $destination 'Definitions/portrait_catalog.json'
$catalog = Get-Content -LiteralPath $catalogFile -Raw | ConvertFrom-Json
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
$prefix = 'Assets/AlphaStrike/Portraits/'

function Set-Field($record, [string]$name, $value) {
    if ($record.PSObject.Properties[$name]) { $record.$name = $value }
    else { $record | Add-Member -NotePropertyName $name -NotePropertyValue $value }
}

try {
    $reader = [IO.StreamReader]::new($zip.GetEntry('portrait_catalog_patch.json').Open())
    try { $patch = $reader.ReadToEnd() | ConvertFrom-Json }
    finally { $reader.Dispose() }
    if (($catalog.canvas -join ',') -ne '512,512' -or $catalog.assets.Count -eq 0 -or $patch.assets.Count -eq 0) {
        throw 'Expected the installed 512px portrait collection and an incremental catalog patch.'
    }
    $byId = [ordered]@{}
    foreach ($asset in $catalog.assets) {
        if (!$asset.id -or $byId.Contains($asset.id)) { throw "Invalid installed portrait ID: $($asset.id)" }
        $byId.Add($asset.id, $asset)
    }
    $updated = @{}
    foreach ($change in $patch.assets) {
        if (!$change.id -or $updated.ContainsKey($change.id)) { throw "Invalid patch portrait ID: $($change.id)" }
        $updated[$change.id] = $true
        if (!$byId.Contains($change.id)) { $byId.Add($change.id, $change); continue }
        $asset = $byId[$change.id]
        foreach ($property in $change.PSObject.Properties) {
            $value = $property.Value
            if ($property.Name -in 'compatibleMouthIds','hiddenCategories' -and $asset.PSObject.Properties[$property.Name]) {
                $value = @(@($asset.($property.Name)) + @($value) | Where-Object { $_ } | Select-Object -Unique)
            }
            Set-Field $asset $property.Name $value
        }
    }
    foreach ($asset in $byId.Values | Where-Object category -eq 'Headgear') {
        $hidden = @(@($asset.hiddenCategories) + 'AnimalEars' | Where-Object { $_ } | Select-Object -Unique)
        Set-Field $asset 'hiddenCategories' $hidden
    }
    if (!$catalog.accessorySelection) { Set-Field $catalog 'accessorySelection' ([pscustomobject]@{}) }
    foreach ($property in $patch.accessorySelection.PSObject.Properties) {
        Set-Field $catalog.accessorySelection $property.Name $property.Value
    }
    $files = @{}
    foreach ($entry in $zip.Entries) {
        if (!$entry.FullName.StartsWith($prefix, [StringComparison]::Ordinal) -or !$entry.Name) { continue }
        $relative = $entry.FullName.Substring($prefix.Length)
        if ($relative -cnotmatch '^Art/[A-Za-z0-9]+/[A-Za-z0-9_]+\.png$' -or $files.ContainsKey($relative)) {
            throw "Unexpected portrait art path: $relative"
        }
        $stream = $entry.Open()
        try {
            $reader = [IO.BinaryReader]::new($stream)
            $header = $reader.ReadBytes(24)
            if ($header.Length -ne 24 -or [BitConverter]::ToString($header, 0, 8) -ne '89-50-4E-47-0D-0A-1A-0A' -or
                [BitConverter]::ToString($header,16,8) -ne '00-00-02-00-00-00-02-00') { throw "Invalid 512px PNG: $relative" }
        }
        finally { $stream.Dispose() }
        $files[$relative] = $entry
    }
    foreach ($asset in $byId.Values) {
        foreach ($relative in @($asset.sprite, $asset.mask)) {
            if ($relative -cnotmatch '^Art/[A-Za-z0-9]+/[A-Za-z0-9_]+\.png$' -or
                (!$files.ContainsKey($relative) -and !(Test-Path -LiteralPath (Join-Path $destination $relative)))) {
                throw "Missing portrait sprite or mask for $($asset.id): $relative"
            }
        }
    }
    foreach ($file in $files.GetEnumerator()) {
        $target = Join-Path $destination $file.Key
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
        [IO.Compression.ZipFileExtensions]::ExtractToFile($file.Value, $target, $true)
    }
    $catalog.assets = @($byId.Values)
    $catalog.spriteLayerCount = $catalog.assets.Count
    $catalog.selectableVariantCount = @($catalog.assets | Where-Object {
        $_.layerRole -ne 'rear' -and $_.selectable -ne $false -and !$_.deprecated
    }).Count
    [IO.File]::WriteAllText($catalogFile, ($catalog | ConvertTo-Json -Depth 50), [Text.UTF8Encoding]::new($false))
    "Imported $($files.Count) PNGs. Catalog: $($catalog.selectableVariantCount) selectable variants, $($catalog.spriteLayerCount) sprite layers. Run AlphaStrike > Refresh Pilot Portrait Framing."
}
finally { $zip.Dispose() }

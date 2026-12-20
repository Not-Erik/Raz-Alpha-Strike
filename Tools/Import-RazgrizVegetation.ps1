param([Parameter(Mandatory = $true)][string]$Archive)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$root = Join-Path $project 'Assets/RazgrizTerrain'
$catalogPath = Join-Path $root 'catalog.json'
$catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)

function Merge-ByKey($existing, $additions, [string]$key) {
    $items = [ordered]@{}
    foreach ($entry in $existing) { $items[$entry.$key] = $entry }
    foreach ($entry in $additions) { $items[$entry.$key] = $entry }
    return @($items.Values)
}

try {
    $reader = [IO.StreamReader]::new($zip.GetEntry('catalog-additions.json').Open())
    try { $additions = $reader.ReadToEnd() | ConvertFrom-Json }
    finally { $reader.Dispose() }
    if ($catalog.formatVersion -ne 2 -or $additions.formatVersion -ne 2 -or
        $catalog.hexPitchUnits -ne $additions.hexPitchUnits -or
        [Math]::Abs($catalog.levelHeightUnits - $additions.levelHeightUnits) -gt 0.000001 -or
        $additions.assets.Count -ne 9 -or @($additions.assets.id | Sort-Object -Unique).Count -ne 9) {
        throw 'The vegetation and base catalog formats or scales do not match.'
    }
    $files = foreach ($asset in $additions.assets) {
        if ($asset.id -cnotmatch '^nature__(dense_star_forest_l2|(?:star|rounded)_woods_(?:light|heavy|ultra_heavy)|jungle_(?:light|heavy|ultra_heavy))$' -or
            $asset.category -ne 'Nature' -or $asset.hexCount -ne 1 -or $asset.lods.Count -ne 3) {
            throw "Unexpected vegetation asset: $($asset.id)"
        }
        for ($i = 0; $i -lt 3; $i++) {
            $path = "Models/Nature/$($asset.id)_LOD$i.fbx"
            $lod = $asset.lods[$i]
            $entry = $zip.GetEntry("Assets/RazgrizTerrain/$path")
            if ($lod.level -ne $i -or $lod.modelPath -cne $path -or $null -eq $entry) {
                throw "Missing vegetation LOD: $path"
            }
            [pscustomobject]@{ Entry = $entry; Path = $path }
        }
    }
    foreach ($file in $files) {
        $destination = Join-Path $root $file.Path
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
        [IO.Compression.ZipFileExtensions]::ExtractToFile($file.Entry, $destination, $true)
    }
    $catalog.assets = Merge-ByKey $catalog.assets $additions.assets 'id'
    $catalog.materials = Merge-ByKey $catalog.materials $additions.materials 'name'
    [IO.File]::WriteAllText($catalogPath, ($catalog | ConvertTo-Json -Depth 50), [Text.UTF8Encoding]::new($false))
    "Imported $($files.Count) FBXs and merged $($additions.assets.Count) models and $($additions.materials.Count) materials. Run Tools > AlphaStrike > Build Razgriz Vegetation in Unity."
}
finally { $zip.Dispose() }

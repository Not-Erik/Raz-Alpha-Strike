param([Parameter(Mandatory)][string] $MekHQ)

$ErrorActionPreference = 'Stop'
$MekHQ = (Resolve-Path -LiteralPath $MekHQ).Path
$source = (Resolve-Path -LiteralPath (Join-Path $MekHQ 'data/images/camo')).Path
$profile = [Environment]::GetFolderPath('UserProfile')
$destination = Join-Path $profile 'AppData/LocalLow/DefaultCompany/AlphaStrike/MiniaturePaint/Patterns/MegaMek-0.51.00'
Add-Type -AssemblyName System.Drawing

$items = @(Get-ChildItem -LiteralPath $source -Recurse -File |
    Where-Object { $_.Extension -in @('.png', '.jpg', '.jpeg', '.gif') })
$converted = 0
foreach ($file in $items) {
    $relative = $file.FullName.Substring($source.Length + 1)
    $target = Join-Path $destination $relative
    [IO.Directory]::CreateDirectory((Split-Path -Parent $target)) | Out-Null
    if (-not (Test-Path -LiteralPath $target)) {
        [IO.File]::Copy($file.FullName, $target, $false)
    } elseif ((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $target).Hash) {
        throw "The local library already contains a different file at $relative."
    }
    if ($file.Extension -eq '.gif') {
        $static = $target + '.png'
        if (-not (Test-Path -LiteralPath $static)) {
            $gif = [Drawing.Image]::FromFile($file.FullName)
            $frame = $null
            $stream = $null
            try {
                $frame = [Drawing.Bitmap]::new($gif)
                $stream = [IO.File]::Open($static, [IO.FileMode]::CreateNew)
                $frame.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
            } finally {
                if ($stream) { $stream.Dispose() }
                if ($frame) { $frame.Dispose() }
                $gif.Dispose()
            }
        }
        $converted++
    }
}

$license = Join-Path $destination 'LICENSE.assets'
if (-not (Test-Path -LiteralPath $license)) {
    [IO.File]::Copy((Join-Path $MekHQ 'LICENSE.assets'), $license, $false)
}
$credits = Join-Path $destination 'ATTRIBUTION.txt'
if (-not (Test-Path -LiteralPath $credits)) {
    @'
Camouflage images from the MegaMek Data collection, bundled with MekHQ 0.51.00.
Credit: MegaMek Development Team and contributing image creators.
Source: https://github.com/MegaMek/mm-data
Collection license: CC BY-NC-SA 4.0
https://creativecommons.org/licenses/by-nc-sa/4.0/
See LICENSE.assets. Individual creator and third-party rights may require further clearance.
Original names and directories retained. GIF patterns display a static first-frame PNG.
AlphaStrike applies optional tint, rotation, scale and offset at render time.
Imported for local noncommercial use. The collection is not embedded in AlphaStrike builds or exports.
'@ | Set-Content -LiteralPath $credits -Encoding UTF8
}

"Verified $($items.Count) local source copies and $converted GIF first-frame previews in $destination."

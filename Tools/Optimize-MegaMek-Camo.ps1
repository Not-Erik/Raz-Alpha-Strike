param([string] $PatternRoot = (Join-Path ([Environment]::GetFolderPath('UserProfile')) 'AppData/LocalLow/DefaultCompany/AlphaStrike/MiniaturePaint/Patterns'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot 'PatternTileResampler.cs') -ReferencedAssemblies System.Drawing
$root = (Resolve-Path -LiteralPath $PatternRoot).Path
$collection = Join-Path $root 'MegaMek-0.51.00'
$output = Join-Path $root 'Derived/SharpV1'
$count = [AlphaStrike.Tools.PatternTileResampler]::Generate($root, $collection, $output)
@'
Derived from the local MegaMek-0.51.00 camouflage library for AlphaStrike.
Credit and asset license: see MegaMek-0.51.00/ATTRIBUTION.txt and LICENSE.assets.
CC BY-NC-SA 4.0: https://creativecommons.org/licenses/by-nc-sa/4.0/
Changes: periodic linear-light bicubic resampling and bounded edge sharpening.
Native proportions are retained at a 512 px long edge for models and 144 px for previews.
Originals and pattern IDs are unchanged. Derivatives are for local use and stay outside builds and Git.
'@ | Set-Content -LiteralPath (Join-Path $output 'ATTRIBUTION.txt') -Encoding UTF8

"Verified $count model tiles and $count previews in $output."

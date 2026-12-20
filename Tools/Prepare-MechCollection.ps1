param(
    [string]$Source = 'C:\Users\Erik\Downloads\3D\MODELOS MECHS\Unity_Models',
    [string]$Pilots = 'C:\Users\Erik\Downloads\3D\MODELOS MECHS\Painting_Pilot',
    [string]$Pipeline = 'C:\Users\Erik\Downloads\3D\MODELOS MECHS\prepare_painting.py',
    [string]$Output = 'D:\UnityDev\AlphaStrike-Artifacts\Painting_Collection',
    [string]$Reports = 'D:\UnityDev\Reports\Phase7',
    [string]$Blender = 'D:\SteamLibrary\steamapps\common\Blender\blender.exe',
    [ValidateRange(1, 32)][int]$Workers = 6,
    [ValidateRange(1, 32)][int]$Threads = 2,
    [ValidateSet(512, 1024, 2048)][int]$Size = 512,
    [string]$RetryResults,
    [switch]$AlternateUv,
    [switch]$PlanarUv,
    [string[]]$Only,
    [string[]]$Defer
)

$ErrorActionPreference = 'Stop'
function Quote-Path([string]$Path) {
    '"' + $Path.TrimEnd('\') + '"'
}

New-Item -ItemType Directory -Path $Reports -Force | Out-Null
$prepare = Join-Path $PSScriptRoot 'Prepare-MechCollection.py'
$common = @(
    '--background', '--factory-startup', "--threads $Threads", '--python-exit-code 2',
    "--python $(Quote-Path $prepare)", '--', "--source $(Quote-Path $Source)",
    "--pilots $(Quote-Path $Pilots)", "--pipeline $(Quote-Path $Pipeline)",
    "--output $(Quote-Path $Output)", "--reports $(Quote-Path $Reports)", "--workers $Workers", "--size $Size"
) -join ' '
if ($RetryResults) {
    if ([IO.Path]::GetFullPath($RetryResults) -eq [IO.Path]::GetFullPath($Reports)) {
        throw 'Use a separate Reports folder for retry results.'
    }
    $common += " --retry-results $(Quote-Path $RetryResults)"
}
if ($AlternateUv) { $common += ' --smart-uv' }
if ($PlanarUv) { $common += ' --planar-uv' }
foreach ($pattern in $Only) { $common += " --only $(Quote-Path $pattern)" }
foreach ($pattern in $Defer) { $common += " --defer $(Quote-Path $pattern)" }
$processes = for ($worker = 0; $worker -lt $Workers; $worker++) {
    $process = Start-Process -FilePath $Blender -ArgumentList "$common --worker $worker" -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $Reports "Blender_$worker.log") `
        -RedirectStandardError (Join-Path $Reports "Blender_${worker}_errors.log")
    $null = $process.Handle
    $process
}
$failures = 0
for ($worker = 0; $worker -lt $Workers; $worker++) {
    $processes[$worker].WaitForExit()
    if ($processes[$worker].ExitCode -ne 0) { $failures++ }
    Select-String -LiteralPath (Join-Path $Reports "Blender_$worker.log") -Pattern '^SUMMARY|^ERROR' |
        ForEach-Object Line
}
if ($failures) { throw "$failures Blender workers returned errors. See $Reports" }

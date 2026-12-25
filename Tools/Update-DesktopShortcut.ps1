param([Parameter(Mandatory)][string]$Executable)

$ErrorActionPreference = 'Stop'
$desktop = [Environment]::GetFolderPath('DesktopDirectory')
$path = Join-Path $desktop 'AlphaStrike.lnk'
if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing desktop shortcut: $path" }

$player = Get-Item -LiteralPath $Executable
$data = Join-Path $player.DirectoryName ($player.BaseName + '_Data')
if ($player.PSIsContainer -or $player.Extension -ne '.exe' -or $player.Length -eq 0 -or
    !(Test-Path -LiteralPath $data -PathType Container)) {
    throw "Incomplete AlphaStrike player at $Executable"
}

$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($path)
if ($link.TargetPath -eq $player.FullName -and $link.WorkingDirectory -eq $player.DirectoryName) { return }
$icon = $link.IconLocation
$arguments = $link.Arguments
$link.TargetPath = $player.FullName
$link.WorkingDirectory = $player.DirectoryName
$link.IconLocation = $icon
$link.Arguments = $arguments
$link.Save()

$saved = $shell.CreateShortcut($path)
if ($saved.TargetPath -ne $player.FullName -or $saved.WorkingDirectory -ne $player.DirectoryName -or
    $saved.IconLocation -ne $icon -or $saved.Arguments -ne $arguments) {
    throw "Shortcut verification failed for $path"
}

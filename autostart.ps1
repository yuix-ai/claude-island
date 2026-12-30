# Pasang shortcut Claude Island dalam folder Startup (buka sendiri lepas log masuk).
# Buang auto start: .\autostart.ps1 -Buang
param([switch]$Buang)
$ErrorActionPreference = 'Stop'
$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'Claude Island.lnk'
if ($Buang) {
    if (Test-Path $lnk) { Remove-Item $lnk }
    "Auto start dibuang"
    return
}
$shell = New-Object -ComObject WScript.Shell
$s = $shell.CreateShortcut($lnk)
$s.TargetPath = Join-Path $PSScriptRoot 'ClaudeIsland.exe'
$s.WorkingDirectory = $PSScriptRoot
$s.Description = 'Progress sesi Claude Code'
$s.Save()
"Dipasang: $lnk"
"Sasaran: " + $shell.CreateShortcut($lnk).TargetPath

# Build ClaudeIsland.exe dengan compiler C# yang datang dengan Windows (tiada download).
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$out = Join-Path $PSScriptRoot 'ClaudeIsland.exe'
& "$fw\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 "/out:$out" `
    "/r:$fw\WPF\PresentationFramework.dll" "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\WindowsBase.dll" `
    "/r:$fw\System.Xaml.dll" "/r:$fw\System.Web.Extensions.dll" `
    "$PSScriptRoot\src\Data.cs" "$PSScriptRoot\src\Island.cs" "$PSScriptRoot\src\Notes.cs" "$PSScriptRoot\src\MotionBlur.cs" "$PSScriptRoot\src\Asks.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build gagal' }
"Siap: $out"

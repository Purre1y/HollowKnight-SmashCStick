param(
    [string]$HollowKnightDir = 'D:\SteamLibrary\steamapps\common\Hollow Knight'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$managed = Join-Path $HollowKnightDir 'hollow_knight_Data\Managed'
$bepCore = Join-Path $HollowKnightDir 'BepInEx\core'
$plugins = Join-Path $HollowKnightDir 'BepInEx\plugins'
$distDir = Join-Path $root 'dist'
$stageDir = Join-Path $distDir 'release_stage'

New-Item -ItemType Directory -Force -Path $distDir | Out-Null
New-Item -ItemType Directory -Force -Path $plugins | Out-Null

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$outDll = Join-Path $distDir 'SmashCStick.dll'
$src = Join-Path $root 'src\SmashCStickPlugin.cs'

& $csc /nologo /noconfig /target:library /optimize+ /nostdlib+ `
    "/out:$outDll" `
    "/r:$managed\mscorlib.dll" `
    "/r:$managed\netstandard.dll" `
    "/r:$managed\System.dll" `
    "/r:$managed\System.Core.dll" `
    "/r:$bepCore\BepInEx.dll" `
    "/r:$bepCore\0Harmony.dll" `
    "/r:$managed\Assembly-CSharp.dll" `
    "/r:$managed\UnityEngine.dll" `
    "/r:$managed\UnityEngine.CoreModule.dll" `
    "/r:$managed\UnityEngine.Physics2DModule.dll" `
    "$src"

if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE" }
Write-Host "Built: $outDll"

# Package clean zip ready for GitHub Releases / Nexus Mods FIRST (never blocked by running game)
if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
$zipPlugins = Join-Path $stageDir 'BepInEx\plugins'
New-Item -ItemType Directory -Force -Path $zipPlugins | Out-Null
Copy-Item $outDll -Destination (Join-Path $zipPlugins 'SmashCStick.dll') -Force
Copy-Item (Join-Path $root 'README.md') -Destination $stageDir -Force
Copy-Item (Join-Path $root 'LICENSE') -Destination $stageDir -Force

$zipOut = Join-Path $distDir 'HollowKnight-SmashCStick-v1.1.0.zip'
if (Test-Path $zipOut) { Remove-Item $zipOut -Force }
Compress-Archive -Path (Join-Path $stageDir '*') -DestinationPath $zipOut -Force
Remove-Item $stageDir -Recurse -Force
Write-Host "Release package ready: $zipOut"

# Deploy into Hollow Knight BepInEx\plugins (if game is closed)
try {
    Copy-Item $outDll -Destination (Join-Path $plugins 'SmashCStick.dll') -Force
    Write-Host "Deployed to: $plugins\SmashCStick.dll"
} catch {
    Write-Host "NOTE: Game is currently running so live plugin DLL is locked. Close Hollow Knight and re-run build.ps1 (or copy dist\SmashCStick.dll) to apply!"
}

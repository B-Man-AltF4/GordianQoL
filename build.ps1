<#
.SYNOPSIS
    Builds GordianQoL.dll on Windows (the PowerShell version of build.sh).

.DESCRIPTION
    Compiles the mod against your installed game's DLLs and BepInEx's DLLs.
    Needs the .NET SDK (https://dotnet.microsoft.com/download), any version from 6 on,
    or a Roslyn csc.exe on your PATH (for example from a Visual Studio Developer prompt).

.PARAMETER GameDir
    Your Gordian Quest folder (the one with GordianQuest.exe), with BepInEx 5 installed.
    Defaults to two folders up from this script, i.e. <game folder>\mods-src\GordianQoL.

.PARAMETER Install
    Also copy the built DLL into the game's BepInEx\plugins folder.

.EXAMPLE
    .\build.ps1 -GameDir "C:\GOG Games\Gordian Quest"

.EXAMPLE
    .\build.ps1 -GameDir "C:\Program Files (x86)\Steam\steamapps\common\Gordian Quest" -Install
#>
[CmdletBinding()]
param(
    [string]$GameDir,
    [switch]$Install
)

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
if (-not $GameDir) { $GameDir = Join-Path $here '..\..' }
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path

$managed = Join-Path $GameDir 'GordianQuest_Data\Managed'
$core = Join-Path $GameDir 'BepInEx\core'
if (-not (Test-Path -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll'))) {
    throw "Gordian Quest not found in '$GameDir'. Pass your game folder with -GameDir (the folder that contains GordianQuest.exe)."
}
if (-not (Test-Path -LiteralPath (Join-Path $core 'BepInEx.dll'))) {
    throw "BepInEx not found in '$GameDir'. Install BepInEx 5 into the game folder first (see the README)."
}

# Find a C# compiler: the one inside the .NET SDK, or else csc on the PATH. (The SDK
# comes first: an old .NET Framework csc.exe on the PATH can't compile this code.)
$compiler = $null
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if ($dotnet) {
    # Lines look like: 8.0.428 [C:\Program Files\dotnet\sdk]; the newest is last.
    $sdk = & $dotnet.Source --list-sdks | Select-Object -Last 1
    if ($sdk -match '^(\S+) \[(.+)\]$') {
        $cscDll = Join-Path (Join-Path $Matches[2] $Matches[1]) 'Roslyn\bincore\csc.dll'
        if (Test-Path -LiteralPath $cscDll) { $compiler = @($dotnet.Source, 'exec', $cscDll) }
    }
}
if (-not $compiler) {
    $csc = Get-Command csc -ErrorAction SilentlyContinue
    if ($csc) { $compiler = @($csc.Source) }
}
if (-not $compiler) {
    throw "No C# compiler found. Install the .NET SDK from https://dotnet.microsoft.com/download, then open a new PowerShell window and run this again."
}

$out = Join-Path $here 'bin'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$dll = Join-Path $out 'GordianQoL.dll'

$references = @(
    "$managed\mscorlib.dll", "$managed\netstandard.dll", "$managed\System.dll", "$managed\System.Core.dll",
    "$core\BepInEx.dll", "$core\0Harmony.dll",
    "$managed\Assembly-CSharp.dll", "$managed\UnityEngine.dll", "$managed\UnityEngine.CoreModule.dll",
    "$managed\UnityEngine.UI.dll", "$managed\UnityEngine.UIModule.dll", "$managed\Unity.TextMeshPro.dll",
    "$managed\UnityEngine.IMGUIModule.dll", "$managed\UnityEngine.TextRenderingModule.dll",
    "$managed\UnityEngine.InputLegacyModule.dll"
) | ForEach-Object { "-r:$_" }

# Same options as build.sh. -deterministic: the same source, compiler and game files
# always give a byte-identical DLL.
$arguments = @('-nologo', '-target:library', '-optimize+', '-deterministic', '-langversion:7.3', '-nostdlib',
               "-out:$dll") + $references + (Get-ChildItem -LiteralPath $here -Filter '*.cs' | ForEach-Object { $_.FullName })

$exe = $compiler[0]
$prefix = @()
if ($compiler.Count -gt 1) { $prefix = $compiler[1..($compiler.Count - 1)] }
& $exe @prefix @arguments
if ($LASTEXITCODE -ne 0) { throw "Build failed (see the errors above)." }
Write-Host "built $dll"

if ($Install) {
    if (Get-Process -Name 'GordianQuest' -ErrorAction SilentlyContinue) {
        throw "Gordian Quest is running. Windows locks the mod's DLL while the game runs, so close the game and run this again."
    }
    $plugins = Join-Path $GameDir 'BepInEx\plugins'
    New-Item -ItemType Directory -Force -Path $plugins | Out-Null
    # Write a new file, then swap it in, so an interrupted copy never leaves a broken DLL.
    $dest = Join-Path $plugins 'GordianQoL.dll'
    Copy-Item -LiteralPath $dll -Destination "$dest.new" -Force
    Move-Item -LiteralPath "$dest.new" -Destination $dest -Force
    Write-Host "installed to $plugins"
}

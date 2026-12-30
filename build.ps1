#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Managed,
    [string]$Core = (Join-Path $PSScriptRoot 'work/BepInEx5/BepInEx/core'),
    [string]$Csc = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe"
)

$ErrorActionPreference = 'Stop'
$assembly = Join-Path $Managed 'Assembly-CSharp.dll'
$expected = 'D7C62E9B45B16707E7DD19CB9AC9E31B731E63FAA5B687BDA3AFCF502652A517'
if ((Get-FileHash -LiteralPath $assembly -Algorithm SHA256).Hash -ne $expected) {
    throw 'Unsupported Assembly-CSharp.dll. Expected Pummel Party 1.14.1k (BuildID 20246854).'
}

$sources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -File -Filter '*.cs' |
    Sort-Object Name | Select-Object -ExpandProperty FullName)
if (!$sources.Count) { throw 'No C# sources found in src.' }

$gameAssemblies = @(
    'mscorlib', 'System', 'System.Core', 'netstandard', 'Assembly-CSharp', 'Lidgren.Network',
    'com.rlabrecque.steamworks.net', 'UnityEngine', 'UnityEngine.CoreModule',
    'UnityEngine.IMGUIModule', 'UnityEngine.InputLegacyModule',
    'UnityEngine.TextRenderingModule', 'UnityEngine.UI', 'UnityEngine.UIModule',
    'Unity.TextMeshPro', 'Rewired_Core', 'UnityEngine.AIModule',
    'Unity.Addressables', 'Unity.ResourceManager', 'UnityEngine.PhysicsModule'
)
$references = foreach ($name in $gameAssemblies) {
    "/reference:$(Join-Path $Managed "$name.dll")"
}
foreach ($name in 'BepInEx', '0Harmony') {
    $references += "/reference:$(Join-Path $Core "$name.dll")"
}

$build = Join-Path $PSScriptRoot 'work/build'
New-Item -ItemType Directory -Path $build -Force | Out-Null
$output = Join-Path $build 'MorePlayers.dll'
& $Csc /noconfig /nostdlib+ /langversion:7.3 /deterministic+ /target:library /optimize+ /utf8output "/out:$output" @references @sources
if ($LASTEXITCODE -ne 0) { throw "C# compilation failed (exit code $LASTEXITCODE)." }

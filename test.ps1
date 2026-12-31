#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Managed,
    [string]$Core = (Join-Path $PSScriptRoot 'work/BepInEx5/BepInEx/core'),
    [string]$Csc = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe"
)

$ErrorActionPreference = 'Stop'
$Managed = (Resolve-Path -LiteralPath $Managed).Path
$Core = (Resolve-Path -LiteralPath $Core).Path
& "$PSScriptRoot/build.ps1" -Managed $Managed -Core $Core -Csc $Csc
$build = Join-Path $PSScriptRoot 'work/build'
$test = Join-Path $build 'MorePlayers.Tests.exe'
$refs = foreach ($name in 'Assembly-CSharp','UnityEngine','UnityEngine.CoreModule','netstandard','com.rlabrecque.steamworks.net','Lidgren.Network') {
    "/r:$Managed\$name.dll"
}
& $Csc /nologo /langversion:7.3 /target:exe /platform:x64 /utf8output "/out:$test" "/r:$Core\BepInEx.dll" "/r:$Core\0Harmony.dll" "/r:$Core\Mono.Cecil.dll" "/r:$build\MorePlayers.dll" @refs "$PSScriptRoot/tests/Check.cs" "$PSScriptRoot/tests/DuoDamageChecks.cs" "$PSScriptRoot/tests/DuoTurnChecks.cs" "$PSScriptRoot/tests/MoreTeamsChecks.cs" "$PSScriptRoot/tests/LobbyMapChecks.cs" "$PSScriptRoot/tests/BoardSpeedChecks.cs" "$PSScriptRoot/tests/GuestJoinChecks.cs" "$PSScriptRoot/tests/LobbyNameChecks.cs" "$PSScriptRoot/tests/FriendRulesChecks.cs" "$PSScriptRoot/tests/FriendGameChecks.cs" "$PSScriptRoot/tests/MinigameOnlyScoreChecks.cs"
if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }
& $test $Core $Managed
if ($LASTEXITCODE -ne 0) { throw 'Offline lobby checks failed' }

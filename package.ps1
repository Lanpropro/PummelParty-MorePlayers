#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Managed,
    [string]$Core,
    [string]$Csc
)

$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/test.ps1" @PSBoundParameters
$work = Join-Path $PSScriptRoot 'work'
$dll = Join-Path $work 'build/MorePlayers.dll'
$version = [Reflection.AssemblyName]::GetAssemblyName($dll).Version.ToString(3)
$archive = Join-Path $work "MorePlayers-$version-friends-test.zip"
$files = [ordered]@{
    'BepInEx/plugins/MorePlayers/MorePlayers.dll' = $dll
    'INSTALL.md' = Join-Path $PSScriptRoot 'INSTALL.md'
}
$buffer = [IO.MemoryStream]::new()
try {
    $zip = [IO.Compression.ZipArchive]::new($buffer, 'Create', $true)
    try {
        foreach ($item in $files.GetEnumerator()) {
            $entry = $zip.CreateEntry($item.Key)
            $entry.LastWriteTime = [DateTimeOffset]::UnixEpoch.AddYears(30)
            $stream = $entry.Open()
            try { $stream.Write([IO.File]::ReadAllBytes($item.Value)) }
            finally { $stream.Dispose() }
        }
    } finally { $zip.Dispose() }

    $buffer.Position = 0
    $zip = [IO.Compression.ZipArchive]::new($buffer, 'Read', $true)
    try {
        if ($zip.Entries.Count -ne $files.Count) { throw 'Unexpected ZIP contents' }
        foreach ($item in $files.GetEnumerator()) {
            $stream = $zip.GetEntry($item.Key).Open()
            try { $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
            finally { $stream.Dispose() }
            if ($hash -ne (Get-FileHash -LiteralPath $item.Value -Algorithm SHA256).Hash) {
                throw "ZIP verification failed for $($item.Key)"
            }
        }
    } finally { $zip.Dispose() }
    [IO.File]::WriteAllBytes($archive, $buffer.ToArray())
} finally { $buffer.Dispose() }
Get-FileHash -LiteralPath $archive -Algorithm SHA256 | Format-List Path, Hash

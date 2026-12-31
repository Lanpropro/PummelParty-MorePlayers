#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Managed,
    [string]$Core,
    [string]$Csc,
    [switch]$Full
)

$ErrorActionPreference = 'Stop'
$testArgs = @{} + $PSBoundParameters
$testArgs.Remove('Full')
& "$PSScriptRoot/test.ps1" @testArgs
$work = Join-Path $PSScriptRoot 'work'
$dll = Join-Path $work 'build/MorePlayers.dll'
$version = [Reflection.AssemblyName]::GetAssemblyName($dll).Version.ToString(3)
$archive = Join-Path $work "MorePlayers-$version-friends-test.zip"
$files = [ordered]@{
    'BepInEx/plugins/MorePlayers/MorePlayers.dll' = $dll
    'BepInEx/plugins/MorePlayers/Docs/MorePlayers-LICENSE.txt' = Join-Path $PSScriptRoot 'LICENSE'
}

if ($Full) {
    $archive = Join-Path $work "MorePlayers-$version-Win64-Full.zip"
    $docs = 'BepInEx/plugins/MorePlayers/Docs'
    $files['MorePlayers-README.txt'] = Join-Path $PSScriptRoot 'INSTALL.md'
    $files["$docs/THIRD-PARTY.txt"] = Join-Path $PSScriptRoot 'THIRD-PARTY.txt'

    # Use the pinned official ZIP as the file list. Exclude generated configs, logs and extra plugins.
    $loader = Join-Path $work 'BepInEx.zip'
    if ((Get-FileHash -LiteralPath $loader).Hash -ne '82F9878551030F54657792C0740D9D51A09500EEAE1FBA21106B0C441E6732C4') {
        throw 'Expected BepInEx_win_x64_5.4.23.5.zip'
    }
    $source = [IO.Compression.ZipFile]::OpenRead($loader)
    try {
        foreach ($entry in $source.Entries) {
            $path = Join-Path $work 'BepInEx5' $entry.FullName
            $stream = $entry.Open()
            try { $hash = (Get-FileHash -InputStream $stream).Hash }
            finally { $stream.Dispose() }
            if ((Get-FileHash -LiteralPath $path).Hash -ne $hash) { throw "Changed loader file: $path" }
            $name = if ($entry.FullName -eq 'changelog.txt') { "$docs/BepInEx-changelog.txt" } else { $entry.FullName }
            $files.Add($name, $path)
        }
    } finally { $source.Dispose() }

    $cache = Join-Path $work 'legal-5.4.23.5'
    [IO.Directory]::CreateDirectory($cache) | Out-Null
    foreach ($notice in (Import-Csv -LiteralPath "$PSScriptRoot/tools/bundle-sources.csv")) {
        $path = Join-Path $cache $notice.Name
        if (!(Test-Path -LiteralPath $path)) {
            Invoke-WebRequest -Uri $notice.Url -OutFile $path
        }
        if ((Get-FileHash -LiteralPath $path).Hash -ne $notice.SHA256) { throw "Unexpected notice or source: $path" }
        $files.Add("$docs/$($notice.Name)", $path)
    }
} else {
    $files['INSTALL.md'] = Join-Path $PSScriptRoot 'INSTALL.md'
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

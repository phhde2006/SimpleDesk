[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][ValidateNotNullOrEmpty()][string]$Executable,
    [Parameter(Mandatory=$true)][ValidateNotNullOrEmpty()][string]$Destination
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

function Get-DeckStreamHash([IO.Stream]$Stream) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($Stream)).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Get-DeckFileHash([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    try { Get-DeckStreamHash $stream }
    finally { $stream.Dispose() }
}

$root = Split-Path -Parent $PSScriptRoot
$exe = (Get-Item -LiteralPath $Executable -Force).FullName
$outDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
if (Test-Path -LiteralPath $outDir) {
    if (!(Test-Path -LiteralPath $outDir -PathType Container) -or
        (Get-ChildItem -LiteralPath $outDir -Force | Select-Object -First 1)) {
        throw '请指定空目录或尚不存在的目录。不会覆盖已有安装包或校验文件。'
    }
}

# Read metadata only. Never run the input or package its working directory.
$info = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
$identity = [Reflection.AssemblyName]::GetAssemblyName($exe)
# ProcessorArchitecture is always None on modern .NET. Read the PE machine field directly.
$reader = [IO.BinaryReader]::new([IO.File]::OpenRead($exe))
try {
    $reader.BaseStream.Position = 0x3C
    $reader.BaseStream.Position = $reader.ReadUInt32()
    $amd64 = $reader.ReadUInt32() -eq 0x4550 -and $reader.ReadUInt16() -eq 0x8664
} finally { $reader.Dispose() }
$version = $info.ProductVersion
if ($info.ProductName -cne '简桌 · SimpleDesk' -or $identity.Name -cne '简桌' -or
    !$amd64 -or $version -cnotmatch '^[0-9]+\.[0-9]+\.[0-9]+$' -or
    $identity.Version.ToString() -cne "$version.0" -or $info.FileVersion -cne "$version.0") {
    throw '请选择产品版本、文件版本及程序集版本一致的简桌 x64 正式程序。'
}
$zipName = "SimpleDesk-v$version-win-x64.zip"
$zipPath = Join-Path $outDir $zipName
$sumPath = Join-Path $outDir 'SHA256SUMS.txt'
$guide = Join-Path $root 'docs\使用说明.txt'
$lines = [IO.File]::ReadAllLines($guide, [Text.UTF8Encoding]::new($false, $true))
if ($lines[0] -cne "简桌 · SimpleDesk    v$version    Windows x64" -or
    $lines -cnotcontains "发行记录  https://github.com/phhde2006/SimpleDesk/releases/tag/v$version" -or
    $lines -cnotcontains "安装包    $zipName") {
    throw "使用说明中的版本、发行地址或安装包名与程序 v$version 不符。"
}

$files = [ordered]@{
    'SimpleDesk/简桌.exe'                 = $exe
    'SimpleDesk/使用说明.txt'             = $guide
    'SimpleDesk/NOTICE.md'               = Join-Path $root 'NOTICE.md'
    'SimpleDesk/notices/PMOS-LICENSE.txt' = Join-Path $root 'notices\PMOS-LICENSE.txt'
}
$sourceHashes = @{}
foreach ($name in $files.Keys) {
    $sourceHashes[$name] = Get-DeckFileHash $files[$name]
}

[void][IO.Directory]::CreateDirectory($outDir)
$stage = Join-Path $outDir ('.package-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
$tempZip = Join-Path $stage $zipName
$tempSum = Join-Path $stage 'SHA256SUMS.txt'
try {
    $zip = [IO.Compression.ZipFile]::Open($tempZip, [IO.Compression.ZipArchiveMode]::Create, [Text.Encoding]::UTF8)
    try {
        foreach ($name in $files.Keys) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip, $files[$name], $name, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $zip.Dispose() }

    # Reopen the completed archive with the default decoder and compare decompressed bytes.
    $archive = [IO.Compression.ZipFile]::OpenRead($tempZip)
    try {
        if ($archive.Entries.Count -ne $files.Count) { throw '安装包文件数量不符。' }
        foreach ($entry in $archive.Entries) {
            $name = $entry.FullName
            if ($files.Keys -cnotcontains $name -or !$sourceHashes.ContainsKey($name)) {
                throw "安装包有多余或重复的文件：$name"
            }
            $stream = $entry.Open()
            try { $hash = Get-DeckStreamHash $stream }
            finally { $stream.Dispose() }
            if ($hash -cne $sourceHashes[$name]) { throw "安装包内容校验失败：$name" }
            $sourceHashes.Remove($name)
        }
    } finally { $archive.Dispose() }

    $digest = Get-DeckFileHash $tempZip
    [IO.File]::WriteAllText($tempSum, "$digest  $zipName`r`n", [Text.Encoding]::ASCII)
    # File.Move refuses to overwrite a file even if it appeared after the initial check.
    [IO.File]::Move($tempZip, $zipPath)
    [IO.File]::Move($tempSum, $sumPath)
} finally {
    [IO.File]::Delete($tempZip)
    [IO.File]::Delete($tempSum)
    [IO.Directory]::Delete($stage, $false)
}
Write-Output $zipPath $sumPath

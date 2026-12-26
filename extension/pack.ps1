# Packs HeyPC.exe and the manifest into HeyPC.mcpb, the extension for the Claude app.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'HeyPC.mcpb'
if (Test-Path $out) { Remove-Item $out }
$zip = [IO.Compression.ZipFile]::Open($out, 'Create')
try {
    $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $PSScriptRoot 'manifest.json'), 'manifest.json')
    $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $root 'HeyPC.exe'), 'server/HeyPC.exe')
} finally { $zip.Dispose() }

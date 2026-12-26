# Downloads whisper.cpp and a language model (about 200 MB) into the folder "whisper".
# Both files are pinned: if a checksum differs, nothing is installed.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$target = Join-Path $PSScriptRoot 'whisper'

$files = @(
    @{ Name = 'whisper-bin-x64.zip'; Size = '9 MB'
       Url  = 'https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip'
       Hash = 'ECCA07B277D943E9B9F4712856A144B857271A6B333104E511E1988E80DB582B' },
    @{ Name = 'ggml-small-q5_1.bin'; Size = '190 MB'
       Url  = 'https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-small-q5_1.bin'
       Hash = 'AE85E4A935D7A567BD102FE55AFC16BB595BDB618E11B2FC7591BC08120411BB' }
)

function Test-Hash($path, $hash) {
    (Test-Path $path) -and (Get-FileHash $path -Algorithm SHA256).Hash -eq $hash
}

$null = New-Item -ItemType Directory -Force $target
foreach ($f in $files) {
    $path = Join-Path $target $f.Name
    if (Test-Hash $path $f.Hash) { Write-Host "$($f.Name) ist schon da."; continue }
    Write-Host "Lade $($f.Name) ($($f.Size)) ..."
    & "$env:WINDIR\System32\curl.exe" -L --fail --progress-bar -o "$path.part" $f.Url
    if ($LASTEXITCODE -ne 0) { throw "Download fehlgeschlagen: $($f.Url)" }
    if (-not (Test-Hash "$path.part" $f.Hash)) {
        Remove-Item "$path.part"
        throw "Die Pruefsumme von $($f.Name) stimmt nicht. Es wurde nichts installiert."
    }
    Move-Item -Force "$path.part" $path
}

# Only the program itself and its libraries, not the other tools in the archive.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipPath = Join-Path $target 'whisper-bin-x64.zip'
$zip = [IO.Compression.ZipFile]::OpenRead($zipPath)
try {
    foreach ($entry in $zip.Entries) {
        if ($entry.Name -match '^(whisper-cli\.exe|whisper\.dll|ggml.*\.dll)$') {
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $target $entry.Name), $true)
        }
    }
} finally { $zip.Dispose() }
Remove-Item $zipPath
Write-Host 'Fertig. Starte HeyPC neu, dann ist die genaue Erkennung an.'

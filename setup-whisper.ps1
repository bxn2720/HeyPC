# Downloads whisper.cpp and a language model (about 200 MB) into the folder "whisper".
# With "gpu": the large model and the version for NVIDIA graphics cards (about 1.3 GB) into "whisper\gpu".
# All files are pinned: if a checksum differs, nothing is installed.
param([ValidateSet('', 'gpu')][string]$Kind = '')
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

$program = '^(whisper-cli\.exe|whisper\.dll|ggml.*\.dll)$'
if ($Kind -eq 'gpu') {
    $target = Join-Path $target 'gpu'
    $files = @(
        @{ Name = 'whisper-bin-win-cuda-12.4.0-x64.zip'; Size = '700 MB'
           Url  = 'https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-win-cuda-12.4.0-x64.zip'
           Hash = '34F872CE724CA1FF0A4AFCA481853E5EE74250F8CB22153E499F953562846039' },
        @{ Name = 'ggml-large-v3-turbo-q5_0.bin'; Size = '550 MB'
           Url  = 'https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-large-v3-turbo-q5_0.bin'
           Hash = '394221709CD5AD1F40C46E6031CA61BCE88931E6E088C188294C6D5A55FFA7E2' }
    )
    $program = '^(whisper-server\.exe|whisper\.dll|ggml.*\.dll|cublas64_12\.dll|cublasLt64_12\.dll|cudart64_12\.dll)$'
}

function Test-Hash($path, $hash) {
    (Test-Path $path) -and (Get-FileHash $path -Algorithm SHA256).Hash -eq $hash
}

$null = New-Item -ItemType Directory -Force $target
foreach ($f in $files) {
    $path = Join-Path $target $f.Name
    if (Test-Hash $path $f.Hash) { Write-Host "$($f.Name) is already there."; continue }
    Write-Host "Downloading $($f.Name) ($($f.Size)) ..."
    & "$env:WINDIR\System32\curl.exe" -L --fail --progress-bar -o "$path.part" $f.Url
    if ($LASTEXITCODE -ne 0) { throw "Download failed: $($f.Url)" }
    if (-not (Test-Hash "$path.part" $f.Hash)) {
        Remove-Item "$path.part"
        throw "The checksum of $($f.Name) is wrong. Nothing was installed."
    }
    Move-Item -Force "$path.part" $path
}

# Only the program itself and its libraries, not the other tools in the archive.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipPath = Join-Path $target $files[0].Name
$zip = [IO.Compression.ZipFile]::OpenRead($zipPath)
try {
    foreach ($entry in $zip.Entries) {
        if ($entry.Name -match $program) {
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $target $entry.Name), $true)
        }
    }
} finally { $zip.Dispose() }
Remove-Item $zipPath
Write-Host 'Done. Restart HeyPC to turn on accurate recognition.'

# Downloads sherpa-onnx, the Supertonic 3 voices and a model for the wake word (about 180 MB) into the folder "voices".
# All files are pinned: if a checksum differs, nothing is installed.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$target = Join-Path $PSScriptRoot 'voices'

# Take: what to unpack. As: under which name, if not its own. Then it is complete when the last one is there.
$files = @(
    @{ Name = 'sherpa-onnx.tar.bz2'; Size = '29 MB'
       Url  = 'https://github.com/k2-fsa/sherpa-onnx/releases/download/v2.0.4/sherpa-onnx-v2.0.4-win-x64-shared-MD-Release.tar.bz2'
       Hash = '5A1AD01F99CC4CCB4DFD2078D55BD96A3B22B369E9C55D293202F5851919A84A'
       Take = '*/lib/onnxruntime.dll', '*/lib/sherpa-onnx-c-api.dll'
       Has  = 'onnxruntime.dll', 'sherpa-onnx-c-api.dll' },
    @{ Name = 'supertonic-3.tar.bz2'; Size = '129 MB'
       Url  = 'https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/sherpa-onnx-supertonic-3-tts-int8-2026-05-11.tar.bz2'
       Hash = '82FA96F91C4EF8ABAAE3A14A3F4153FACF88BED821D1F7331CEC2700F432C427'
       Take = '*/*.onnx', '*/tts.json', '*/*.bin', '*/LICENSE'
       Has  = 'duration_predictor.int8.onnx', 'text_encoder.int8.onnx', 'vector_estimator.int8.onnx', 'vocoder.int8.onnx', 'tts.json', 'unicode_indexer.bin', 'voice.bin' },
    @{ Name = 'wake-word.tar.bz2'; Size = '18 MB'
       Url  = 'https://github.com/k2-fsa/sherpa-onnx/releases/download/kws-models/sherpa-onnx-kws-zipformer-gigaspeech-3.3M-2024-01-01.tar.bz2'
       Hash = 'F170013B4716E41B62B9BFD809687C207CEF798EF9BC6534D524E17AF9B6561A'
       Take = '*/encoder-epoch-12-avg-2-chunk-16-left-64.int8.onnx', '*/decoder-epoch-12-avg-2-chunk-16-left-64.onnx', '*/joiner-epoch-12-avg-2-chunk-16-left-64.int8.onnx', '*/tokens.txt'
       As   = 'wake-encoder.onnx', 'wake-decoder.onnx', 'wake-joiner.onnx', 'wake-tokens.txt'
       Has  = 'wake-encoder.onnx', 'wake-decoder.onnx', 'wake-joiner.onnx', 'wake-tokens.txt' }
)

function Test-Hash($path, $hash) {
    (Test-Path $path) -and (Get-FileHash $path -Algorithm SHA256).Hash -eq $hash
}

$null = New-Item -ItemType Directory -Force $target
$missing = @($files | Where-Object { @($_.Has | Where-Object { -not (Test-Path (Join-Path $target $_)) }).Count -gt 0 })
foreach ($f in $missing) {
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

# Only the libraries and the models, not the other tools in the archives.
if ($missing) { Write-Host 'Unpacking ...' }
foreach ($f in $missing) {
    $path = Join-Path $target $f.Name
    & "$env:WINDIR\System32\tar.exe" -xjf $path -C $target --strip-components ($f.Take[0].Split('/').Count - 1) $f.Take
    if ($LASTEXITCODE -ne 0) { throw "Could not unpack $($f.Name)." }
    for ($i = 0; $i -lt @($f.As).Count -and $f.As; $i++) {
        Move-Item -Force (Join-Path $target $f.Take[$i].Split('/')[-1]) (Join-Path $target $f.As[$i])
    }
    Remove-Item $path
}
Write-Host 'Done. Restart HeyPC to use the wake word model and the natural voices.'

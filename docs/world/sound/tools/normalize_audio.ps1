# T-SOUND04: привести mp3-банк к единой громкости (LUFS) с лимитером по пику.
# Unity Normalize в импорте выключен, поэтому громкость файлов = громкость в игре.
# Пример: .\normalize_audio.ps1 -Path "Assets/_Project/Resources/Audio/UI" -TargetLufs -30
param(
    [Parameter(Mandatory = $true)][string]$Path,
    [Parameter(Mandatory = $true)][double]$TargetLufs,
    [string]$Filter = "*.mp3",
    [double]$TruePeak = -2.0
)

$ErrorActionPreference = "Stop"
$inv = [Globalization.CultureInfo]::InvariantCulture

function Measure-Lufs([string]$file) {
    $out = & ffmpeg -hide_banner -nostats -i $file -af loudnorm=print_format=json -f null - 2>&1 | Out-String
    $m = [regex]::Match($out, '"input_i"\s*:\s*"(-?\d+(?:\.\d+)?)"')
    if (-not $m.Success) { return $null }
    return [double]::Parse($m.Groups[1].Value, $inv)
}

$files = Get-ChildItem -Path $Path -Filter $Filter -File
foreach ($f in $files) {
    $lufs = Measure-Lufs $f.FullName
    if ($null -eq $lufs) { Write-Warning "skip $($f.Name): no loudness"; continue }

    $gain = $TargetLufs - $lufs
    if ([math]::Abs($gain) -lt 0.5) { Write-Output ("{0}: ok ({1:F1} LUFS)" -f $f.Name, $lufs); continue }

    $limit = [math]::Pow(10, $TruePeak / 20.0)
    $gainText = $gain.ToString("0.00", $inv)
    $limitText = $limit.ToString("0.000", $inv)
    $tmp = $f.FullName + ".tmp.mp3"
    & ffmpeg -hide_banner -loglevel error -y -i $f.FullName `
        -af "volume=${gainText}dB,alimiter=limit=${limitText}:attack=5:release=50" `
        -c:a libmp3lame -b:a 192k $tmp
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "ffmpeg failed: $($f.Name)"
        Remove-Item $tmp -ErrorAction SilentlyContinue
        continue
    }
    Move-Item -Force $tmp $f.FullName
    Write-Output ("{0}: {1:F1} -> {2} LUFS (gain {3:F1} dB)" -f $f.Name, $lufs, $TargetLufs, $gain)
}

# T-ALT03: банк высотных предупреждений корабля (EN) + петля скрежета.
# Голос: edge-tts (en-US-AvaNeural, женский «бортовой анонс»). Без atempo:
# естественный темп, лишние внутренние паузы вырезаются. Скржет: процедурные
# металлические резонансы ffmpeg.
# Формат: 44.1 кГц, mono, 16-bit WAV. Файлы в git не попадают (*.wav в .gitignore).
# Запуск из корня проекта:
#   pwsh -File docs/world/sound/tools/build_altitude_bank.ps1
#   pwsh -File docs/world/sound/tools/build_altitude_bank.ps1 -Only Voice -Force
#   pwsh -File docs/world/sound/tools/build_altitude_bank.ps1 -Only Grind -Force
param(
    [string]$ResourcesRoot = "Assets/_Project/Resources/Audio",
    [string[]]$Only = @(),
    [switch]$Force,
    [int]$Seed = 20261202
)

$ErrorActionPreference = "Stop"
$inv = [Globalization.CultureInfo]::InvariantCulture
$rng = [System.Random]::new($Seed)

function Fmt([double]$v) { return $v.ToString("0.###", $inv) }
function Rnd([double]$min, [double]$max) { return $min + $rng.NextDouble() * ($max - $min) }

function Measure-Lufs([string]$file) {
    $out = & ffmpeg -hide_banner -nostats -i $file -af loudnorm=print_format=json -f null - 2>&1 | Out-String
    $m = [regex]::Match($out, '"input_i"\s*:\s*"(-?\d+(?:\.\d+)?)"')
    if (-not $m.Success) { return $null }
    return [double]::Parse($m.Groups[1].Value, $inv)
}

function Normalize-Wav([string]$file, [double]$target, [double]$peak) {
    $lufs = Measure-Lufs $file
    if ($null -eq $lufs) { return }
    $gain = $target - $lufs
    if ([math]::Abs($gain) -lt 0.2) { return }

    $limit = [math]::Pow(10, $peak / 20.0)
    $tmp = $file + ".tmp.wav"
    $filter = "volume=" + (Fmt $gain) + "dB,alimiter=limit=" + (Fmt $limit) + ":attack=5:release=50:level=false"
    & ffmpeg -hide_banner -loglevel error -y -i $file -af $filter -ar 44100 -ac 1 -c:a pcm_s16le $tmp
    if ($LASTEXITCODE -eq 0) { Move-Item -Force $tmp $file } else { Remove-Item $tmp -ErrorAction SilentlyContinue }
}

$bankDir = Join-Path $ResourcesRoot "Ship/Altitude/EN"
New-Item -ItemType Directory -Force -Path $bankDir | Out-Null
$tmp = Join-Path ([IO.Path]::GetTempPath()) ("altbank_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Force -Path $tmp | Out-Null

function Synthesize-Edge([string]$text, [string]$voice, [string]$rate, [string]$pitch, [string]$outFile) {
    $txt = Join-Path $tmp "line.txt"
    [IO.File]::WriteAllText($txt, $text, [Text.UTF8Encoding]::new($false))
    if (Test-Path $outFile) { Remove-Item -LiteralPath $outFile -Force }
    & python -m edge_tts --voice $voice --rate=$rate --pitch=$pitch --file $txt --write-media $outFile 2>&1 | Out-Null
    return ($LASTEXITCODE -eq 0 -and (Test-Path $outFile) -and (Get-Item $outFile).Length -gt 1024)
}

function Build-Voice([string]$name, [string]$text, [string]$voice, [string]$rate, [string]$pitch,
                     [double]$lufs, [double]$minDur, [double]$maxDur) {
    $out = Join-Path $bankDir ($name + ".wav")
    if ((Test-Path $out) -and -not $Force) { Write-Output ("skip: {0}" -f $name); return }

    $raw = Join-Path $tmp ($name + ".raw.mp3")
    $ok = $false
    for ($attempt = 0; $attempt -lt 4 -and -not $ok; $attempt++) {
        if ($attempt -gt 0) { Start-Sleep -Milliseconds 900 }
        $ok = Synthesize-Edge $text $voice $rate $pitch $raw
    }
    if (-not $ok) {
        Write-Warning ("voice failed: {0} ({1})" -f $name, $voice)
        return
    }

    # Без ускорения: убираем только ведущие/хвостовые и длинные внутренние паузы,
    # затем придаём голосу характер бортового объявления (PA-полоса, лёгкий
    # хорус/эхо, компрессия, едва заметный программный пульс).
    $chain = "silenceremove=start_periods=1:start_duration=0.02:start_threshold=-45dB," +
             "silenceremove=stop_periods=-1:stop_duration=0.18:stop_threshold=-40dB," +
             "areverse,silenceremove=start_periods=1:start_duration=0.04:start_threshold=-45dB,areverse," +
             "highpass=f=220,lowpass=f=4800," +
             "equalizer=f=1800:t=q:w=1:g=3,equalizer=f=2800:t=q:w=1:g=2," +
             "acompressor=threshold=-18dB:ratio=3:attack=5:release=80:makeup=2," +
             "chorus=0.6:0.7:55|75:0.35|0.3:0.22|0.28:2|1.8," +
             "aecho=0.8:0.55:28|52:0.18|0.10,tremolo=f=11:d=0.04," +
             "atrim=0:$(Fmt $maxDur),apad=whole_dur=$(Fmt $minDur),asetpts=N/SR/TB," +
             "afade=t=in:d=0.015,areverse,afade=t=in:d=0.06,areverse"
    & ffmpeg -hide_banner -loglevel error -y -i $raw -af $chain -ar 44100 -ac 1 -c:a pcm_s16le $out
    Remove-Item -LiteralPath $raw -ErrorAction SilentlyContinue
    if ($LASTEXITCODE -ne 0) { Write-Warning ("encode failed: {0}" -f $name); return }

    Normalize-Wav $out $lufs -3.0
    Write-Output ("voice: {0}" -f $name)
}

function Build-Grind([string]$name, [int[]]$freqs, [double]$dur, [double]$tremoloA, [double]$tremoloB) {
    $out = Join-Path $bankDir ($name + ".wav")
    if ((Test-Path $out) -and -not $Force) { Write-Output ("skip: {0}" -f $name); return }

    $inputs = @()
    foreach ($f in $freqs) { $inputs += @("-f", "lavfi", "-i", ("sine=f={0}:d={1}:r=44100" -f $f, (Fmt $dur))) }
    $inputs += @("-f", "lavfi", "-i", ("anoisesrc=color=pink:d={0}:a=0.08:r=44100" -f (Fmt $dur)))

    $chains = @()
    for ($i = 0; $i -lt $freqs.Count; $i++) {
        $vol = [math]::Round(0.55 / (1.0 + $i * 0.35), 3)
        $chains += ("[{0}:a]volume={1},highpass=f=90,lowpass=f=5200[a{0}]" -f $i, (Fmt $vol))
    }
    $noiseIndex = $freqs.Count
    $chains += ("[{0}:a]highpass=f=420,lowpass=f=3600,volume=0.35[noise]" -f $noiseIndex)

    $mixInputs = ""
    for ($i = 0; $i -lt $freqs.Count; $i++) { $mixInputs += "[a$i]" }
    $mixInputs += "[noise]"
    $mixCount = $freqs.Count + 1
    $amixTemplate = "{0}amix=inputs={1}:normalize=0,tremolo=f={2}:d=0.38,tremolo=f={3}:d=0.22," +
                    "highpass=f=85,lowpass=f=5400,afade=t=in:d=0.03,areverse,afade=t=in:d=0.03,areverse[o]"
    $chains += ($amixTemplate -f $mixInputs, $mixCount, (Fmt $tremoloA), (Fmt $tremoloB))

    & ffmpeg -hide_banner -loglevel error -y @inputs -filter_complex ($chains -join ";") -map "[o]" `
        -t (Fmt $dur) -ar 44100 -ac 1 -c:a pcm_s16le $out
    if ($LASTEXITCODE -ne 0) { Write-Warning ("grind failed: {0}" -f $name); return }

    Normalize-Wav $out -24.0 -3.0
    Write-Output ("grind: {0}" -f $name)
}

$doVoice = $Only.Count -eq 0 -or $Only -contains "Voice"
$doGrind = $Only.Count -eq 0 -or $Only -contains "Grind"

if ($doVoice) {
    $warnLow = "Warning. Approaching the lower altitude limit."
    $warnHigh = "Warning. Approaching the upper altitude limit."
    $turbulence = "Turbulence! Climb now! Climb now!"
    $overload = "Hull overload! Reduce altitude!"

    Build-Voice "Ship_Alt_WarnLow_01" $warnLow "en-US-AvaNeural" "+0%" "-6Hz" -18 1.5 3.2
    Build-Voice "Ship_Alt_WarnLow_02" $warnLow "en-US-AvaNeural" "+0%" "+0Hz" -18 1.5 3.2
    Build-Voice "Ship_Alt_WarnLow_03" $warnLow "en-US-AvaNeural" "+0%" "+6Hz" -18 1.5 3.2

    Build-Voice "Ship_Alt_WarnHigh_01" $warnHigh "en-US-AvaNeural" "+0%" "-6Hz" -18 1.5 3.2
    Build-Voice "Ship_Alt_WarnHigh_02" $warnHigh "en-US-AvaNeural" "+0%" "+0Hz" -18 1.5 3.2
    Build-Voice "Ship_Alt_WarnHigh_03" $warnHigh "en-US-AvaNeural" "+0%" "+6Hz" -18 1.5 3.2

    Build-Voice "Ship_Alt_Turbulence_01" $turbulence "en-US-AvaNeural" "+0%" "-6Hz" -18 1.5 3.2
    Build-Voice "Ship_Alt_Turbulence_02" $turbulence "en-US-AvaNeural" "+0%" "+0Hz" -18 1.5 3.2
    Build-Voice "Ship_Alt_Turbulence_03" $turbulence "en-US-AvaNeural" "+0%" "+6Hz" -18 1.5 3.2

    Build-Voice "Ship_Alt_Overload_01" $overload "en-US-AvaNeural" "+0%" "-6Hz" -20 1.5 3.2
    Build-Voice "Ship_Alt_Overload_02" $overload "en-US-AvaNeural" "+0%" "+0Hz" -20 1.5 3.2
    Build-Voice "Ship_Alt_Overload_03" $overload "en-US-AvaNeural" "+0%" "+6Hz" -20 1.5 3.2
}

if ($doGrind) {
    Build-Grind "Ship_Alt_Grind_Loop_01" @(173, 419, 733, 1289, 2017, 2633) (Rnd 7.0 8.5) 6.0 11.0
    Build-Grind "Ship_Alt_Grind_Loop_02" @(149, 389, 811, 1427, 2153, 2791) (Rnd 8.0 9.5) 5.0 13.0
}

Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue

$count = (Get-ChildItem $bankDir -Filter *.wav -File).Count
Write-Output "altitude bank: $count wav -> $bankDir"

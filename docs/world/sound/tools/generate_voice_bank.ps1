# T-SOUND10: генерация реплик толпы нейроголосами (RU/EN/ZH/KO) из docs/world/sound/voices/lines.csv.
# Каждая строка CSV -> один mp3 в Assets/_Project/Resources/Audio/Ambience/Voices/<folder>/.
# Существующие файлы пропускаются, поэтому скрипт можно дозапускать после обрыва связи.
# Требуется: python с пакетом edge-tts (python -m pip install --user edge-tts) и ffmpeg в PATH.
# Запуск из корня проекта:
#   pwsh -File docs/world/sound/tools/generate_voice_bank.ps1
#   pwsh -File docs/world/sound/tools/generate_voice_bank.ps1 -Only City_Ru,Farm02_Ko
param(
    [string]$CsvPath = "docs/world/sound/voices/lines.csv",
    [string]$ResourcesRoot = "Assets/_Project/Resources/Audio",
    [double]$TargetLufs = -28.0,
    [string[]]$Only = @(),
    [switch]$Force
)

$ErrorActionPreference = "Stop"
$inv = [Globalization.CultureInfo]::InvariantCulture
$root = Join-Path $ResourcesRoot "Ambience/Voices"
$tmp = Join-Path ([IO.Path]::GetTempPath()) ("voicebank_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Force -Path $tmp | Out-Null

function Fmt([double]$v) { return $v.ToString("0.###", $inv) }

# Запасные голоса: сервис иногда рвёт соединение по конкретному голосу.
$fallback = @{
    "ru" = @("en-US-AndrewMultilingualNeural", "en-US-AvaMultilingualNeural", "en-US-BrianMultilingualNeural", "en-US-EmmaMultilingualNeural")
    "en" = @("en-US-GuyNeural", "en-US-AriaNeural", "en-US-JennyNeural", "en-US-ChristopherNeural")
    "zh" = @("zh-CN-YunxiNeural", "zh-CN-XiaoxiaoNeural", "zh-CN-YunyangNeural", "zh-CN-XiaoyiNeural")
    "ko" = @("ko-KR-InJoonNeural", "ko-KR-SunHiNeural", "ko-KR-HyunsuMultilingualNeural")
}

function Synthesize([string]$voice, [string]$rate, [string]$pitch, [string]$text, [string]$outFile) {
    $txt = Join-Path $tmp "line.txt"
    [IO.File]::WriteAllText($txt, $text, [Text.UTF8Encoding]::new($false))
    if (Test-Path $outFile) { Remove-Item -LiteralPath $outFile -Force }
    & python -m edge_tts --voice $voice --rate=$rate --pitch=$pitch --file $txt --write-media $outFile 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { return $false }
    if (-not (Test-Path $outFile)) { return $false }
    return (Get-Item $outFile).Length -gt 1024
}

function PostProcess([string]$raw, [string]$out, [string]$profile) {
    switch ($profile) {
        "night" { $hp = 150; $lp = 3800; $echo = "aecho=0.6:0.3:55:0.18" }
        "farm"  { $hp = 170; $lp = 5000; $echo = "aecho=0.5:0.2:45:0.12" }
        default { $hp = 180; $lp = 5400; $echo = "aecho=0.6:0.25:35:0.12" }
    }

    $pre = Join-Path $tmp "pre.wav"
    $chain = "aresample=44100,highpass=f=$hp,lowpass=f=$lp,$echo,afade=t=in:d=0.02,areverse,afade=t=in:d=0.05,areverse"
    & ffmpeg -hide_banner -loglevel error -y -i $raw -af $chain -ar 44100 -ac 1 $pre
    if ($LASTEXITCODE -ne 0) { return $false }

    $probe = & ffmpeg -hide_banner -nostats -i $pre -af loudnorm=print_format=json -f null - 2>&1 | Out-String
    $m = [regex]::Match($probe, '"input_i"\s*:\s*"(-?\d+(?:\.\d+)?)"')
    if (-not $m.Success) { return $false }
    $lufs = [double]::Parse($m.Groups[1].Value, $inv)
    $gain = $TargetLufs - $lufs
    $limit = [math]::Pow(10, -2.0 / 20.0)
    $norm = "volume=" + (Fmt $gain) + "dB,alimiter=limit=" + (Fmt $limit) + ":attack=5:release=50"
    & ffmpeg -hide_banner -loglevel error -y -i $pre -af $norm -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $out
    if ($LASTEXITCODE -ne 0) { return $false }

    # loudnorm до кодирования завышает на ~1.5 дБ: подрезаем по факту уже готового mp3.
    $post = & ffmpeg -hide_banner -nostats -i $out -af loudnorm=print_format=json -f null - 2>&1 | Out-String
    $pm = [regex]::Match($post, '"input_i"\s*:\s*"(-?\d+(?:\.\d+)?)"')
    if (-not $pm.Success) { return $true }
    $delta = $TargetLufs - [double]::Parse($pm.Groups[1].Value, $inv)
    if ([math]::Abs($delta) -lt 0.4) { return $true }

    $fix = Join-Path $tmp "fix.mp3"
    $fixFilter = "volume=" + (Fmt $delta) + "dB,alimiter=limit=" + (Fmt $limit) + ":attack=5:release=50"
    & ffmpeg -hide_banner -loglevel error -y -i $out -af $fixFilter -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $fix
    if ($LASTEXITCODE -eq 0) { Move-Item -LiteralPath $fix -Destination $out -Force }
    return $true
}

$rows = Import-Csv -LiteralPath $CsvPath
$index = @{}
$done = 0; $skip = 0; $fail = 0

foreach ($row in $rows) {
    $folder = $row.folder
    if ($Only.Count -gt 0 -and $Only -notcontains $folder) { continue }
    if (-not $index.ContainsKey($folder)) { $index[$folder] = 0 }
    $index[$folder]++

    $dir = Join-Path $root $folder
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $out = Join-Path $dir ("Amb_Voice_{0}_{1:D2}.mp3" -f $folder, $index[$folder])
    if ((Test-Path $out) -and -not $Force) { $skip++; continue }

    $profile = if ($folder -like "Night_*") { "night" } elseif ($folder -like "Farm*") { "farm" } else { "city" }
    $raw = Join-Path $tmp "raw.mp3"

    $ok = Synthesize $row.voice $row.rate $row.pitch $row.text $raw
    if (-not $ok) {
        foreach ($alt in $fallback[$row.lang]) {
            Start-Sleep -Milliseconds 700
            if (Synthesize $alt $row.rate $row.pitch $row.text $raw) { $ok = $true; break }
        }
    }
    if (-not $ok) {
        Write-Warning ("synth failed: {0} [{1}] {2}" -f $folder, $row.voice, $row.text)
        $fail++
        continue
    }
    if (PostProcess $raw $out $profile) { $done++ } else { Write-Warning ("postprocess failed: {0}" -f $out); $fail++ }
    Start-Sleep -Milliseconds 120
}

Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
Write-Output "voice bank: created=$done skipped=$skip failed=$fail -> $root"

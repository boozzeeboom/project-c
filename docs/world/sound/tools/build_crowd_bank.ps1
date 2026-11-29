# T-SOUND04: собрать банк реплик толпы из 10 сгенерированных голосов и нарезки walla.
# Итог: 10 базовых + 30 нарезок из городской/портовой толпы + 80 вариантов (питч/эхо) = 120 файлов.
# Все файлы кладутся в Resources/Audio/Ambience/City/Barks и грузятся через Resources.LoadAll.
param(
    [string]$ResourcesRoot = "Assets/_Project/Resources/Audio",
    [int]$Seed = 20261129
)

$ErrorActionPreference = "Stop"
$inv = [Globalization.CultureInfo]::InvariantCulture
$barks = Join-Path $ResourcesRoot "Ambience/City/Barks"
$city = Join-Path $ResourcesRoot "Ambience/City"
$port = Join-Path $ResourcesRoot "Ambience/Port"
$rng = [System.Random]::new($Seed)

function Fmt([double]$v) { return $v.ToString("0.000", $inv) }

function Duration([string]$file) {
    $d = & ffprobe -v error -show_entries format=duration -of csv=p=0 $file
    return [double]::Parse(($d | Select-Object -First 1), $inv)
}

# --- 1. Нарезки настоящей толпы: 10 из каждой walla (10..40) ---
$walla = @(
    (Join-Path $city "Amb_City_Walla_Loop_01.mp3"),
    (Join-Path $city "Amb_City_Walla_Loop_02.mp3"),
    (Join-Path $port "Amb_Port_Walla_Loop_01.mp3")
)
$index = 11
foreach ($src in $walla) {
    $total = Duration $src
    for ($k = 0; $k -lt 10; $k++) {
        $len = 1.8 + $rng.NextDouble() * 1.2
        $start = $rng.NextDouble() * [math]::Max(0.2, $total - $len - 0.2)
        $pitch = 0.88 + $rng.NextDouble() * 0.28
        $tempo = 1.0 / $pitch
        $out = Join-Path $barks ("Amb_City_Bark_{0:00}.mp3" -f $index)
        & ffmpeg -hide_banner -loglevel error -y -ss (Fmt $start) -t (Fmt $len) -i $src `
            -af "aresample=44100,asetrate=44100*$(Fmt $pitch),aresample=44100,atempo=$(Fmt $tempo),highpass=170,lowpass=5600" `
            -c:a libmp3lame -b:a 160k $out
        if ($LASTEXITCODE -ne 0) { Write-Warning "slice failed: $out" }
        $index++
    }
}

# --- 2. Варианты 10 сгенерированных реплик: 8 на каждую (V01..V08) ---
$pitchTable = @(0.86, 0.92, 0.97, 1.0, 1.04, 1.09, 1.14, 1.2)
for ($b = 1; $b -le 10; $b++) {
    $src = Join-Path $barks ("Amb_City_Bark_{0:00}.mp3" -f $b)
    if (-not (Test-Path $src)) { continue }
    for ($v = 0; $v -lt $pitchTable.Count; $v++) {
        $pitch = $pitchTable[$v]
        $tempo = 1.0 / $pitch
        $extra = if ($v -ge 6) { ",aecho=0.7:0.6:28|55:0.18|0.09" } else { "" }
        $out = Join-Path $barks ("Amb_City_Bark_{0:00}_V{1:00}.mp3" -f $b, ($v + 1))
        & ffmpeg -hide_banner -loglevel error -y -i $src `
            -af "asetrate=44100*$(Fmt $pitch),aresample=44100,atempo=$(Fmt $tempo),highpass=200,lowpass=5400$extra" `
            -c:a libmp3lame -b:a 160k $out
        if ($LASTEXITCODE -ne 0) { Write-Warning "variant failed: $out" }
    }
}

$count = (Get-ChildItem -Path $barks -Filter "*.mp3" -File).Count
Write-Output "Crowd bank ready: $count files in $barks"

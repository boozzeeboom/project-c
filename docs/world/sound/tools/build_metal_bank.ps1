# T-SOUND13: генерация двух банков дальнего металла — город/фермы и корабли.
# По 24 клипа в каждом: скрипы, стоны конструкций, натяжение тросов, лязг.
# Для «очень отдалённого» слоя: -34 LUFS, полоса срезана, без резких атак.
# Запуск из корня проекта:
#   pwsh -File docs/world/sound/tools/build_metal_bank.ps1
#   pwsh -File docs/world/sound/tools/build_metal_bank.ps1 -Count 4 -Only City
param(
    [string]$ResourcesRoot = "Assets/_Project/Resources/Audio",
    [int]$Count = 24,
    [string[]]$Only = @(),
    [int]$Seed = 20261201
)

$ErrorActionPreference = "Stop"
$inv = [Globalization.CultureInfo]::InvariantCulture
$rng = [System.Random]::new($Seed)

function Fmt([double]$v) { return $v.ToString("0.###", $inv) }
function Rnd([double]$min, [double]$max) { return $min + $rng.NextDouble() * ($max - $min) }
function IntRnd([int]$min, [int]$max) { return $rng.Next($min, $max + 1) }

function Measure-Lufs([string]$file) {
    $out = & ffmpeg -hide_banner -nostats -i $file -af loudnorm=print_format=json -f null - 2>&1 | Out-String
    $m = [regex]::Match($out, '"input_i"\s*:\s*"(-?\d+(?:\.\d+)?)"')
    if (-not $m.Success) { return $null }
    return [double]::Parse($m.Groups[1].Value, $inv)
}

function Normalize([string]$file, [double]$target, [double]$peak) {
    $lufs = Measure-Lufs $file
    if ($null -eq $lufs) { return }
    $gain = $target - $lufs
    if ([math]::Abs($gain) -lt 0.3) { return }

    $limit = [math]::Pow(10, $peak / 20.0)
    $tmp = $file + ".tmp.mp3"
    $filter = "volume=" + (Fmt $gain) + "dB,alimiter=limit=" + (Fmt $limit) + ":attack=5:release=50"
    & ffmpeg -hide_banner -loglevel error -y -i $file -af $filter -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $tmp
    if ($LASTEXITCODE -eq 0) { Move-Item -Force $tmp $file } else { Remove-Item $tmp -ErrorAction SilentlyContinue }
}

function Build-City([int]$index) {
    $variant = $index % 3
    $dur = Rnd 3.0 6.0
    $out = Join-Path $cityDir ("Amb_Metal_City_{0:D2}.mp3" -f $index)

    switch ($variant) {
        0 {
            $f = Rnd 85 150
            $v = Rnd 0.8 1.6
            $hp = IntRnd 240 340
            $lp = IntRnd 1300 1900
            $tr = Rnd 1.4 3.0
            $echo = IntRnd 70 120
            $filter = "[0:a]vibrato=f=$(Fmt $v):d=0.8,volume=0.7[a];" +
                      "[1:a]highpass=f=$hp,lowpass=f=$lp,tremolo=f=$(Fmt $tr):d=0.55[b];" +
                      "[a][b]amix=inputs=2:normalize=0,aecho=0.65:0.3:$echo:0.25," +
                      "afade=t=in:d=0.4,areverse,afade=t=in:d=1.4,areverse,volume=-7dB[o]"
        }
        1 {
            $f = Rnd 480 950
            $v = Rnd 4.0 7.5
            $hp = IntRnd 1600 2800
            $lp = IntRnd 3600 5200
            $echo = IntRnd 35 70
            $filter = "[0:a]vibrato=f=$(Fmt $v):d=0.9,volume=0.45[a];" +
                      "[1:a]highpass=f=$hp,lowpass=f=$lp,tremolo=f=$(Fmt (Rnd 5 9)):d=0.7[b];" +
                      "[a][b]amix=inputs=2:normalize=0,aecho=0.5:0.22:$echo:0.18," +
                      "afade=t=in:d=0.08,areverse,afade=t=in:d=0.6,areverse,volume=-10dB[o]"
        }
        default {
            $f = Rnd 200 280
            $hp = IntRnd 300 500
            $lp = IntRnd 1800 2600
            $filter = "[0:a]vibrato=f=$(Fmt (Rnd 1.2 2.4)):d=0.4,volume=0.5[a];" +
                      "[1:a]highpass=f=$hp,lowpass=f=$lp,afade=t=out:st=0.15:d=1.8[b];" +
                      "[a][b]amix=inputs=2:normalize=0,aecho=0.7:0.35:$(IntRnd 90 150):0.3," +
                      "afade=t=in:d=0.12,areverse,afade=t=in:d=1.0,areverse,volume=-8dB[o]"
        }
    }

    & ffmpeg -hide_banner -loglevel error -y `
        -f lavfi -i "sine=f=$(Fmt $f):d=$(Fmt $dur)" `
        -f lavfi -i "anoisesrc=color=pink:d=$(Fmt $dur):a=$(Fmt (Rnd 0.18 0.32))" `
        -filter_complex $filter -map "[o]" -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $out
    if ($LASTEXITCODE -ne 0) { Write-Warning "city metal failed: $out"; return }
    Normalize $out -34.0 -3.0
    Write-Output ("city {0:D2}: {1}" -f $index, (Split-Path $out -Leaf))
}

function Build-Ship([int]$index) {
    $variant = $index % 3
    $dur = Rnd 4.0 8.0
    $out = Join-Path $shipDir ("Amb_Metal_Ship_{0:D2}.mp3" -f $index)

    switch ($variant) {
        0 {
            $f = Rnd 48 76
            $v = Rnd 0.35 0.9
            $hp = IntRnd 110 200
            $lp = IntRnd 600 1000
            $echo = IntRnd 150 260
            $filter = "[0:a]vibrato=f=$(Fmt $v):d=0.85,volume=0.8[a];" +
                      "[1:a]highpass=f=$hp,lowpass=f=$lp,tremolo=f=$(Fmt (Rnd 0.6 1.4)):d=0.45[b];" +
                      "[a][b]amix=inputs=2:normalize=0,aecho=0.7:0.4:$echo:0.35," +
                      "afade=t=in:d=0.6,areverse,afade=t=in:d=1.8,areverse,volume=-7dB[o]"
        }
        1 {
            $f = Rnd 140 270
            $v = Rnd 1.1 2.3
            $hp = IntRnd 260 420
            $lp = IntRnd 1100 1700
            $echo = IntRnd 80 140
            $filter = "[0:a]vibrato=f=$(Fmt $v):d=0.9,volume=0.55[a];" +
                      "[1:a]highpass=f=$hp,lowpass=f=$lp,tremolo=f=$(Fmt (Rnd 1.6 3.2)):d=0.6[b];" +
                      "[a][b]amix=inputs=2:normalize=0,aecho=0.65:0.3:$echo:0.28," +
                      "afade=t=in:d=0.25,areverse,afade=t=in:d=1.2,areverse,volume=-9dB[o]"
        }
        default {
            $f = Rnd 300 540
            $v = Rnd 2.6 5.0
            $hp = IntRnd 700 1100
            $lp = IntRnd 2200 3200
            $filter = "[0:a]vibrato=f=$(Fmt $v):d=0.8,volume=0.4[a];" +
                      "[1:a]highpass=f=$hp,lowpass=f=$lp,tremolo=f=$(Fmt (Rnd 3.5 6.5)):d=0.65[b];" +
                      "[a][b]amix=inputs=2:normalize=0,aecho=0.55:0.25:$(IntRnd 50 90):0.2," +
                      "afade=t=in:d=0.1,areverse,afade=t=in:d=0.9,areverse,volume=-11dB[o]"
        }
    }

    & ffmpeg -hide_banner -loglevel error -y `
        -f lavfi -i "sine=f=$(Fmt $f):d=$(Fmt $dur)" `
        -f lavfi -i "anoisesrc=color=pink:d=$(Fmt $dur):a=$(Fmt (Rnd 0.16 0.28))" `
        -filter_complex $filter -map "[o]" -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $out
    if ($LASTEXITCODE -ne 0) { Write-Warning "ship metal failed: $out"; return }
    Normalize $out -34.0 -3.0
    Write-Output ("ship {0:D2}: {1}" -f $index, (Split-Path $out -Leaf))
}

$cityDir = Join-Path $ResourcesRoot "Ambience/Metal/City"
$shipDir = Join-Path $ResourcesRoot "Ambience/Metal/Ships"
New-Item -ItemType Directory -Force -Path $cityDir, $shipDir | Out-Null

if ($Only.Count -eq 0 -or $Only -contains "City") {
    for ($i = 1; $i -le $Count; $i++) { Build-City $i }
}
if ($Only.Count -eq 0 -or $Only -contains "Ships") {
    for ($i = 1; $i -le $Count; $i++) { Build-Ship $i }
}

$city = (Get-ChildItem $cityDir -Filter *.mp3 -File).Count
$ship = (Get-ChildItem $shipDir -Filter *.mp3 -File).Count
Write-Output "metal bank: city=$city ships=$ship -> $ResourcesRoot"

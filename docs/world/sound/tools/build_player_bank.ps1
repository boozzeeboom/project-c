# T-SOUND14: банк звуков персонажа — голос (SAPI) + физика/дыхание (ffmpeg).
# Голос: короткие выкрики/стоны нейроголосами edge-tts (как банк толпы).
# Физика: свист прыжка, удар тела, замах, попадание; дыхание — шум с огибающей.
# Запуск из корня проекта (PowerShell 7):
#   pwsh -File docs/world/sound/tools/build_player_bank.ps1
#   pwsh -File docs/world/sound/tools/build_player_bank.ps1 -Only Voice
#   pwsh -File docs/world/sound/tools/build_player_bank.ps1 -Only Sfx,Breath -Force
param(
    [string]$ResourcesRoot = "Assets/_Project/Resources/Audio",
    [string[]]$Only = @(),
    [switch]$Force,
    [int]$Seed = 20261201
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

# Короткие усилия (0,2–0,4 с) loudnorm меряет ненадёжно и задирает до 0 dBFS.
# Для них выравниваем по пику.
function Normalize-Peak([string]$file, [double]$peakDb) {
    $out = & ffmpeg -hide_banner -nostats -i $file -af volumedetect -f null - 2>&1 | Out-String
    $m = [regex]::Match($out, 'max_volume:\s*(-?\d+(?:\.\d+)?) dB')
    if (-not $m.Success) { return }
    $max = [double]::Parse($m.Groups[1].Value, $inv)
    $gain = $peakDb - $max
    if ([math]::Abs($gain) -lt 0.5) { return }

    $tmp = $file + ".tmp.mp3"
    & ffmpeg -hide_banner -loglevel error -y -i $file -af ("volume=" + (Fmt $gain) + "dB") -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $tmp
    if ($LASTEXITCODE -eq 0) { Move-Item -Force $tmp $file } else { Remove-Item $tmp -ErrorAction SilentlyContinue }
}

$script:voiceIndex = @{ Male = 0; Female = 0 }
$script:voices = @{
    Male = @("en-US-AndrewMultilingualNeural", "en-US-BrianMultilingualNeural")
    Female = @("en-US-EmmaMultilingualNeural", "en-US-AvaMultilingualNeural")
}

function Synthesize-Edge([string]$text, [string]$voice, [string]$rate, [string]$pitch, [string]$outFile) {
    $txt = Join-Path $tmp "line.txt"
    [IO.File]::WriteAllText($txt, $text, [Text.UTF8Encoding]::new($false))
    if (Test-Path $outFile) { Remove-Item -LiteralPath $outFile -Force }
    & python -m edge_tts --voice $voice --rate=$rate --pitch=$pitch --file $txt --write-media $outFile 2>&1 | Out-Null
    return ($LASTEXITCODE -eq 0 -and (Test-Path $outFile) -and (Get-Item $outFile).Length -gt 1024)
}

function Build-Voice([string]$gender, [string]$name, [string]$text, [int]$rate, [double]$pitch, [double]$maxDur, [double]$lufs) {
    $dir = if ($gender -eq "Female") { $voiceDirF } else { $voiceDirM }
    $out = Join-Path $dir ($name + ".mp3")
    if ((Test-Path $out) -and -not $Force) { return }

    $wav = Join-Path $tmp ($name + ".raw.mp3")
    $rateArg = ("{0}{1}%" -f $(if ($rate -ge 0) { "+" } else { "" }), ($rate * 5))
    $pitchBias = if ($gender -eq "Female") { 0.02 } else { 0.0 }
    $pitchHz = [Math]::Max(-45, [Math]::Min(30, [int](($pitch + $pitchBias - 1.0) * 150)))
    $pitchArg = ("{0}{1}Hz" -f $(if ($pitchHz -ge 0) { "+" } else { "" }), $pitchHz)
    $pool = $script:voices[$gender]
    $ok = $false
    for ($attempt = 0; $attempt -lt 3 -and -not $ok; $attempt++) {
        $voice = $pool[($script:voiceIndex[$gender] + $attempt) % $pool.Count]
        $ok = Synthesize-Edge $text $voice $rateArg $pitchArg $wav
    }
    $script:voiceIndex[$gender]++
    if (-not $ok) { Write-Warning "voice failed: $name (edge-tts)"; return }

    $chain = "silenceremove=start_periods=1:start_duration=0.02:start_threshold=-45dB," +
             "areverse,silenceremove=start_periods=1:start_duration=0.04:start_threshold=-45dB,areverse," +
             "asetrate=44100*$(Fmt $pitch),aresample=44100," +
             "highpass=f=80,lowpass=f=6000,aecho=0.6:0.22:45:0.12," +
             $(if ($name -like "Ply_V_Death_*") { "atempo=0.62," } elseif ($name -like "Ply_V_Respawn_*") { "atempo=0.82," } else { "" }) +
             "atrim=0:$(Fmt $maxDur),asetpts=N/SR/TB," +
             "afade=t=in:d=0.012,areverse,afade=t=in:d=0.10,areverse"
    & ffmpeg -hide_banner -loglevel error -y -i $wav -af $chain -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $out
    Remove-Item -LiteralPath $wav -ErrorAction SilentlyContinue
    if ($LASTEXITCODE -ne 0) { Write-Warning "voice encode failed: $name"; return }
    Normalize $out $lufs -3.0
    Write-Output ("voice {0}: {1}" -f $gender.ToLowerInvariant(), $name)
}

function Build-VoicePair([string]$name, [string]$text, [int]$rate, [double]$pitch, [double]$maxDur, [double]$lufs) {
    Build-Voice "Male" $name $text $rate $pitch $maxDur $lufs
    Build-Voice "Female" $name $text $rate $pitch $maxDur $lufs
}

function Build-Noise([string]$name, [string]$filter, [double]$dur, [double]$lufs) {
    $out = Join-Path $sfxDir ($name + ".mp3")
    if ((Test-Path $out) -and -not $Force) { return }
    & ffmpeg -hide_banner -loglevel error -y `
        -f lavfi -i "anoisesrc=color=pink:d=$(Fmt $dur):a=$(Fmt (Rnd 0.35 0.55))" `
        -af $filter -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $out
    if ($LASTEXITCODE -ne 0) { Write-Warning "sfx failed: $name"; return }
    Normalize $out $lufs -3.0
    Write-Output ("sfx: {0}" -f $name)
}

# Процедурное усилие: полосовой шумовой выдох + тихий низкий тон для «груди».
# Никакого TTS — короткий «хф»/«уф» без произнесённых слов.
function Build-Effort([string]$gender, [string]$name, [double]$dur, [double]$f0, [double]$fall,
    [double]$f1, [double]$f2, [double]$noise, [double]$lufs) {
    $dir = if ($gender -eq "Female") { $voiceDirF } else { $voiceDirM }
    $out = Join-Path $dir ($name + ".mp3")
    if ((Test-Path $out) -and -not $Force) { return }

    $female = $gender -eq "Female"
    $toneF = if ($female) { $f0 * 1.55 } else { $f0 }
    $toneGain = if ($female) { 0.11 } else { 0.16 }
    $noiseHp = [int]($f1 * 0.55)
    $noiseLp = [int]($f2 * 1.65)
    $fadeStart = [Math]::Round($dur * 0.13, 3)
    $fadeLen = [Math]::Round($dur * 0.95, 3)

    $graph =
        "[0:a]lowpass=f=" + (Fmt ([Math]::Max(180, $f1 * 0.7))) + ",volume=" + (Fmt $toneGain) + "[va];" +
        "[1:a]highpass=f=$noiseHp,lowpass=f=$noiseLp,volume=" + (Fmt ([Math]::Min(1.2, $noise))) + "[no];" +
        "[va][no]amix=inputs=2:normalize=0,volume=0.9," +
        "afade=t=in:d=0.006," +
        "afade=t=out:st=" + (Fmt $fadeStart) + ":d=" + (Fmt $fadeLen) + "[o]"

    & ffmpeg -hide_banner -loglevel error -y `
        -f lavfi -i "sine=f=$(Fmt $toneF):d=$(Fmt $dur)" `
        -f lavfi -i "anoisesrc=color=pink:d=$(Fmt $dur):a=0.65" `
        -filter_complex $graph -map "[o]" -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $out
    if ($LASTEXITCODE -ne 0) { Write-Warning "effort failed: $name"; return }
    Normalize-Peak $out -10.0
    Write-Output ("effort {0}: {1}" -f $gender.ToLowerInvariant(), $name)
}

function Build-EffortSet([string]$prefix, [int]$count, [double]$dur, [double]$f0, [double]$fall,
    [double]$f1, [double]$f2, [double]$noise, [double]$lufs) {
    for ($i = 1; $i -le $count; $i++) {
        $name = "{0}_{1:D2}" -f $prefix, $i
        foreach ($gender in @("Male", "Female")) {
            $female = $gender -eq "Female"
            $d = $dur * $(if ($female) { 0.84 } else { 1.0 }) * (Rnd 0.94 1.06)
            $base = if ($female) { $f0 * 1.78 } else { $f0 }
            $fv = $base * (Rnd 0.95 1.05)
            $fallv = $fall * (Rnd 0.9 1.1)
            $ff1 = $(if ($female) { $f1 * 1.30 } else { $f1 }) * (Rnd 0.96 1.04)
            $ff2 = $(if ($female) { $f2 * 1.30 } else { $f2 }) * (Rnd 0.96 1.04)
            $nv = [Math]::Max(0.12, $noise * (Rnd 0.92 1.08))
            Build-Effort $gender $name $d $fv $fallv $ff1 $ff2 $nv $lufs
        }
    }
}

$voiceDirM = Join-Path $ResourcesRoot "Player/Voices/Male"
$voiceDirF = Join-Path $ResourcesRoot "Player/Voices/Female"
$sfxDir = Join-Path $ResourcesRoot "Player/Sfx"
$breathDirM = Join-Path $ResourcesRoot "Player/Breath/Male"
$breathDirF = Join-Path $ResourcesRoot "Player/Breath/Female"
New-Item -ItemType Directory -Force -Path $voiceDirM, $voiceDirF, $sfxDir, $breathDirM, $breathDirF | Out-Null
$tmp = Join-Path ([IO.Path]::GetTempPath()) ("playerbank_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Force -Path $tmp | Out-Null

$doVoice = $Only.Count -eq 0 -or $Only -contains "Voice"
$doSfx = $Only.Count -eq 0 -or $Only -contains "Sfx"
$doBreath = $Only.Count -eq 0 -or $Only -contains "Breath"

if ($doVoice) {
    # Усилие: короткий выдох с минимальной озвучкой. f0, «просадка» высоты, форманты.
    Build-EffortSet "Ply_V_Jump" 3 0.26 116 0.00 620 1080 0.55 -27
    Build-EffortSet "Ply_V_Land" 2 0.34 96 0.10 560 980 0.62 -27
    Build-EffortSet "Ply_V_Attack" 6 0.24 128 0.04 700 1150 0.50 -27
    Build-EffortSet "Ply_V_Hurt" 5 0.40 110 0.18 640 1100 0.55 -27
    Build-EffortSet "Ply_V_Death" 3 1.45 104 0.42 600 1040 0.60 -28
    Build-EffortSet "Ply_V_Respawn" 2 0.85 112 0.00 640 1080 0.72 -29
}

if ($doSfx) {
    for ($i = 1; $i -le 3; $i++) {
        $dur = Rnd 0.30 0.42
        $hp = [int](Rnd 320 480)
        $lp = [int](Rnd 2200 3000)
        $f = "highpass=f=$hp,lowpass=f=$lp,tremolo=f=$(Fmt (Rnd 7 11)):d=0.35," +
             "aecho=0.5:0.2:$( [int](Rnd 40 70) ):0.15,afade=t=in:d=0.04," +
             "areverse,afade=t=in:d=0.18,areverse"
        Build-Noise ("Ply_S_JumpWhoosh_{0:D2}" -f $i) $f $dur -24
    }

    for ($i = 1; $i -le 3; $i++) {
        $dur = Rnd 0.22 0.30
        $freq = [int](Rnd 55 78)
        $filter = "[0:a]lowpass=f=220,volume=0.9[a];" +
                  "[1:a]highpass=f=80,lowpass=f=420,tremolo=f=$(Fmt (Rnd 5 8)):d=0.4[b];" +
                  "[a][b]amix=inputs=2:normalize=0,afade=t=in:d=0.004," +
                  "areverse,afade=t=in:d=0.16,areverse[o]"
        $out = Join-Path $sfxDir ("Ply_S_LandThud_{0:D2}.mp3" -f $i)
        if ((Test-Path $out) -and -not $Force) { continue }
        & ffmpeg -hide_banner -loglevel error -y `
            -f lavfi -i "sine=f=$(Fmt $freq):d=$(Fmt $dur)" `
            -f lavfi -i "anoisesrc=color=pink:d=$(Fmt $dur):a=$(Fmt (Rnd 0.25 0.4))" `
            -filter_complex $filter -map "[o]" -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $out
        if ($LASTEXITCODE -eq 0) { Normalize $out -24 -3.0; Write-Output ("sfx: Ply_S_LandThud_{0:D2}" -f $i) }
    }

    for ($i = 1; $i -le 4; $i++) {
        $dur = Rnd 0.16 0.22
        $f = "highpass=f=$( [int](Rnd 900 1300) ),lowpass=f=$( [int](Rnd 4200 6000) )," +
             "tremolo=f=$(Fmt (Rnd 12 18)):d=0.3,afade=t=in:d=0.03," +
             "areverse,afade=t=in:d=0.10,areverse"
        Build-Noise ("Ply_S_SwingLight_{0:D2}" -f $i) $f $dur -24
    }

    for ($i = 1; $i -le 3; $i++) {
        $dur = Rnd 0.28 0.38
        $f = "highpass=f=$( [int](Rnd 260 380) ),lowpass=f=$( [int](Rnd 1800 2400) )," +
             "tremolo=f=$(Fmt (Rnd 6 9)):d=0.4,aecho=0.5:0.2:50:0.15," +
             "afade=t=in:d=0.05,areverse,afade=t=in:d=0.16,areverse"
        Build-Noise ("Ply_S_SwingHeavy_{0:D2}" -f $i) $f $dur -24
    }

    for ($i = 1; $i -le 4; $i++) {
        $dur = Rnd 0.16 0.24
        $freq = [int](Rnd 62 88)
        $filter = "[0:a]lowpass=f=180,volume=0.8[a];" +
                  "[1:a]highpass=f=140,lowpass=f=$( [int](Rnd 900 1400) ),tremolo=f=$(Fmt (Rnd 8 13)):d=0.5[b];" +
                  "[a][b]amix=inputs=2:normalize=0,afade=t=in:d=0.003," +
                  "areverse,afade=t=in:d=0.11,areverse[o]"
        $out = Join-Path $sfxDir ("Ply_S_HitFlesh_{0:D2}.mp3" -f $i)
        if ((Test-Path $out) -and -not $Force) { continue }
        & ffmpeg -hide_banner -loglevel error -y `
            -f lavfi -i "sine=f=$(Fmt $freq):d=$(Fmt $dur)" `
            -f lavfi -i "anoisesrc=color=pink:d=$(Fmt $dur):a=$(Fmt (Rnd 0.3 0.5))" `
            -filter_complex $filter -map "[o]" -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $out
        if ($LASTEXITCODE -eq 0) { Normalize $out -24 -3.0; Write-Output ("sfx: Ply_S_HitFlesh_{0:D2}" -f $i) }
    }
}

if ($doBreath) {
foreach ($gender in @("Male", "Female")) {
    $female = $gender -eq "Female"
    $breathDir = if ($female) { $breathDirF } else { $breathDirM }
    # Мягкий вдох: узкая «носовая» полоса, длинная атака, без резкого клиппинга.
    $inHp0 = if ($female) { 520 } else { 420 }
    $inHp1 = if ($female) { 680 } else { 560 }
    $inLp0 = if ($female) { 2800 } else { 2200 }
    $inLp1 = if ($female) { 3600 } else { 2900 }
    # Выдох: шире и ниже, с длинным хвостом.
    $outHp0 = if ($female) { 240 } else { 170 }
    $outHp1 = if ($female) { 340 } else { 260 }
    $outLp0 = if ($female) { 1500 } else { 1150 }
    $outLp1 = if ($female) { 2100 } else { 1650 }
    $ampMin = if ($female) { 0.10 } else { 0.12 }
    $ampMax = if ($female) { 0.17 } else { 0.21 }
    for ($i = 1; $i -le 3; $i++) {
        $dur = if ($female) { Rnd 1.15 1.50 } else { Rnd 1.35 1.75 }
        $f = "highpass=f=$( [int](Rnd $inHp0 $inHp1) ),lowpass=f=$( [int](Rnd $inLp0 $inLp1) )," +
             "tremolo=f=$(Fmt (Rnd 1.6 2.6)):d=0.08,afade=t=in:d=$(Fmt ($dur * 0.55))," +
             "areverse,afade=t=in:d=$(Fmt ($dur * 0.25)),areverse"
        $out = Join-Path $breathDir ("Ply_B_In_{0:D2}.mp3" -f $i)
        if ((Test-Path $out) -and -not $Force) { continue }
        & ffmpeg -hide_banner -loglevel error -y `
            -f lavfi -i "anoisesrc=color=pink:d=$(Fmt $dur):a=$(Fmt (Rnd $ampMin $ampMax))" `
            -af $f -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $out
        if ($LASTEXITCODE -eq 0) { Normalize $out -33 -4.0; Write-Output ("breath {0}: Ply_B_In_{1:D2}" -f $gender.ToLowerInvariant(), $i) }
    }

    for ($i = 1; $i -le 3; $i++) {
        $dur = if ($female) { Rnd 1.35 1.70 } else { Rnd 1.55 2.00 }
        $f = "highpass=f=$( [int](Rnd $outHp0 $outHp1) ),lowpass=f=$( [int](Rnd $outLp0 $outLp1) )," +
             "tremolo=f=$(Fmt (Rnd 1.2 2.0)):d=0.08,afade=t=in:d=0.09," +
             "areverse,afade=t=in:d=$(Fmt ($dur * 0.45)),areverse"
        $out = Join-Path $breathDir ("Ply_B_Out_{0:D2}.mp3" -f $i)
        if ((Test-Path $out) -and -not $Force) { continue }
        & ffmpeg -hide_banner -loglevel error -y `
            -f lavfi -i "anoisesrc=color=pink:d=$(Fmt $dur):a=$(Fmt (Rnd $ampMin $ampMax))" `
            -af $f -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $out
        if ($LASTEXITCODE -eq 0) { Normalize $out -33 -4.0; Write-Output ("breath {0}: Ply_B_Out_{1:D2}" -f $gender.ToLowerInvariant(), $i) }
    }
}
}

Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
$voiceM = (Get-ChildItem $voiceDirM -Filter *.mp3 -File).Count
$voiceF = (Get-ChildItem $voiceDirF -Filter *.mp3 -File).Count
$sfx = (Get-ChildItem $sfxDir -Filter *.mp3 -File).Count
$breathM = (Get-ChildItem $breathDirM -Filter *.mp3 -File).Count
$breathF = (Get-ChildItem $breathDirF -Filter *.mp3 -File).Count

# Старые клипы без разделения по полу лежали в корне Voices/Breath — убрать после сборки.
if ($doVoice -and $voiceM -ge 21 -and $voiceF -ge 21) {
    Get-ChildItem (Join-Path $ResourcesRoot "Player/Voices") -File |
        Where-Object { $_.Name -like "Ply_V_*" } | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force }
}
if ($doBreath -and $breathM -ge 6 -and $breathF -ge 6) {
    Get-ChildItem (Join-Path $ResourcesRoot "Player/Breath") -File |
        Where-Object { $_.Name -like "Ply_B_*" } | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force }
}

Write-Output "player bank: male voice=$voiceM breath=$breathM, female voice=$voiceF breath=$breathF, sfx=$sfx -> $ResourcesRoot/Player"

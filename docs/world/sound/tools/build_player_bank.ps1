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
    Build-VoicePair "Ply_V_Jump_01" "Ха!" 1 0.95 0.45 -26
    Build-VoicePair "Ply_V_Jump_02" "Хуп!" 0 0.93 0.42 -26
    Build-VoicePair "Ply_V_Jump_03" "Уп!" 1 0.96 0.38 -26

    Build-VoicePair "Ply_V_Land_01" "Уф!" -1 0.86 0.55 -26
    Build-VoicePair "Ply_V_Land_02" "Ох!" -2 0.84 0.60 -26

    Build-VoicePair "Ply_V_Attack_01" "Ха!" 1 0.94 0.45 -26
    Build-VoicePair "Ply_V_Attack_02" "Хья!" 0 0.92 0.50 -26
    Build-VoicePair "Ply_V_Attack_03" "Ху!" 2 0.95 0.40 -26
    Build-VoicePair "Ply_V_Attack_04" "Ха-а!" -1 0.90 0.60 -26
    Build-VoicePair "Ply_V_Attack_05" "Хмф!" 1 0.88 0.45 -26
    Build-VoicePair "Ply_V_Attack_06" "Ха!" 2 0.97 0.38 -26

    Build-VoicePair "Ply_V_Hurt_01" "Ах!" 0 0.88 0.55 -26
    Build-VoicePair "Ply_V_Hurt_02" "Ох!" -1 0.84 0.60 -26
    Build-VoicePair "Ply_V_Hurt_03" "Ай!" 1 0.90 0.50 -26
    Build-VoicePair "Ply_V_Hurt_04" "Тсс!" -2 0.86 0.60 -26
    Build-VoicePair "Ply_V_Hurt_05" "Ах-х!" -2 0.82 0.75 -26

    Build-VoicePair "Ply_V_Death_01" "А-а-ах..." -3 0.74 2.20 -26
    Build-VoicePair "Ply_V_Death_02" "О-ох..." -4 0.72 2.00 -26
    Build-VoicePair "Ply_V_Death_03" "А-а-а-а..." -4 0.70 2.50 -26

    Build-VoicePair "Ply_V_Respawn_01" "Ха-а..." -2 0.94 1.20 -26
    Build-VoicePair "Ply_V_Respawn_02" "Фух..." -1 0.90 1.00 -26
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
    $inHp0 = if ($female) { 460 } else { 380 }
    $inHp1 = if ($female) { 600 } else { 520 }
    $inLp0 = if ($female) { 3000 } else { 2600 }
    $inLp1 = if ($female) { 3800 } else { 3400 }
    $outHp0 = if ($female) { 220 } else { 160 }
    $outHp1 = if ($female) { 320 } else { 260 }
    $outLp0 = if ($female) { 1800 } else { 1500 }
    $outLp1 = if ($female) { 2400 } else { 2100 }
    $ampMin = if ($female) { 0.18 } else { 0.22 }
    $ampMax = if ($female) { 0.28 } else { 0.34 }
    for ($i = 1; $i -le 3; $i++) {
        $dur = if ($female) { Rnd 1.05 1.40 } else { Rnd 1.25 1.60 }
        $f = "highpass=f=$( [int](Rnd $inHp0 $inHp1) ),lowpass=f=$( [int](Rnd $inLp0 $inLp1) )," +
             "tremolo=f=$(Fmt (Rnd 2.2 3.4)):d=0.18,afade=t=in:d=0.42," +
             "areverse,afade=t=in:d=0.32,areverse"
        $out = Join-Path $breathDir ("Ply_B_In_{0:D2}.mp3" -f $i)
        if ((Test-Path $out) -and -not $Force) { continue }
        & ffmpeg -hide_banner -loglevel error -y `
            -f lavfi -i "anoisesrc=color=pink:d=$(Fmt $dur):a=$(Fmt (Rnd $ampMin $ampMax))" `
            -af $f -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $out
        if ($LASTEXITCODE -eq 0) { Normalize $out -30 -3.0; Write-Output ("breath {0}: Ply_B_In_{1:D2}" -f $gender.ToLowerInvariant(), $i) }
    }

    for ($i = 1; $i -le 3; $i++) {
        $dur = if ($female) { Rnd 1.25 1.65 } else { Rnd 1.45 1.90 }
        $f = "highpass=f=$( [int](Rnd $outHp0 $outHp1) ),lowpass=f=$( [int](Rnd $outLp0 $outLp1) )," +
             "tremolo=f=$(Fmt (Rnd 1.8 2.8)):d=0.15,afade=t=in:d=0.06," +
             "areverse,afade=t=in:d=1.05,areverse"
        $out = Join-Path $breathDir ("Ply_B_Out_{0:D2}.mp3" -f $i)
        if ((Test-Path $out) -and -not $Force) { continue }
        & ffmpeg -hide_banner -loglevel error -y `
            -f lavfi -i "anoisesrc=color=pink:d=$(Fmt $dur):a=$(Fmt (Rnd $ampMin $ampMax))" `
            -af $f -ar 44100 -ac 1 -c:a libmp3lame -b:a 160k $out
        if ($LASTEXITCODE -eq 0) { Normalize $out -30 -3.0; Write-Output ("breath {0}: Ply_B_Out_{1:D2}" -f $gender.ToLowerInvariant(), $i) }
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

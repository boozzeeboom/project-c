# Высотные предупреждения корабля (T-ALT03)

Коротко: локальный пилот слышит английские предупреждения о нижней и верхней
границе коридора, жёсткий «подняться» при турбулентности, перегрузку корпуса и
петлю металлического скрежета. Звук живёт на камере владельца, читает только
серверную телеметрию и не влияет на физику или сеть.

## 1. Компонент и данные

- `Assets/_Project/Scripts/Audio/ShipAltitudeAudio.cs` — `MonoBehaviour` на
  `Assets/_Project/Prefabs/ThirdPersonCamera.prefab`.
- `NetworkPlayer.SpawnCamera` после `InitializeCamera()` вызывает
  `ShipAltitudeAudio.Bind(this)`; компонент активен только при `IsOwner`.
- Компонент читает `NetworkPlayer.CurrentShip`, `ShipTelemetryState`:
  `hasAltitudeCorridor`, `altitudeStatus`, `altitudeSeverity` (0…255),
  `altitudeLowerUnlimited`, `altitudeUpperUnlimited`.
- Формулу статуса и `altitudeSeverity` считает сервер (`AltitudePermitEvaluator`),
  аудио и камера её не дублируют. `altitudeSeverity` общий с T-ALT04.
- Нет RPC, нет физики, чужим игрокам звук не слышен.

## 2. Банк

```
Assets/_Project/Resources/Audio/Ship/Altitude/EN/
├── Ship_Alt_WarnLow_01…03
├── Ship_Alt_WarnHigh_01…03
├── Ship_Alt_Turbulence_01…03
├── Ship_Alt_Overload_01…03
└── Ship_Alt_Grind_Loop_01…02
```

Тексты:

| Банк | Текст | Голос |
|---|---|---|
| WarnLow | Warning. Approaching the lower altitude limit. | en-US-AvaNeural |
| WarnHigh | Warning. Approaching the upper altitude limit. | en-US-AvaNeural |
| Turbulence | Turbulence! Climb now! Climb now! | en-US-AvaNeural |
| Overload | Hull overload! Reduce altitude! | en-US-AvaNeural |

Формат: 44.1 кГц, mono, 16-bit WAV. Уровни: голос −18 LUFS, overload −20 LUFS,
скрежет −24 LUFS. Фразы 1.94–2.62 с на естественном темпе (без `atempo`),
петля скрежета 7.8–9.0 с с 30 мс фейдами на стыке. `.wav` в git не попадают
(`.gitignore`), банк локальный.

## 3. Логика

- `WarningLower` при входе статуса: WarnLow, кулдаун 8 с; пока статус не
  сменился, повторно не играет.
- `WarningUpper`: WarnHigh, кулдаун 8 с.
- `DangerLower`: Turbulence сразу при входе; повтор не чаще 6 с при
  `severity > 0.5`.
- `DangerUpper`: Overload при входе, кулдаун 8 с; Grind loop стартует и плавно
  ведёт громкость 0.35…1.0 и питч 0.88…1.12 от `severity`.
- `Safe`/`Warning*`: Grind плавно уходит в 0 и останавливается.
- `IsDocked`, отсутствие локального пилота, отсутствие телеметрии или
  `hasAltitudeCorridor=false`: голос/тревога стоп, Grind стоп. Ложный `Safe`
  не выдаётся.
- `altitudeLowerUnlimited` / `altitudeUpperUnlimited` (T-ALT02) глушат звуки
  соответствующего снятого предела.

Источники: один `AudioSource` Voice (2D, `AudioChannel.Voice`), один
Alarm/Overload (2D, `AudioChannel.Sfx`), один Grind loop (2D, `AudioChannel.Sfx`).
Банк загружается один раз в `Bind`, в `Update` нет `Resources.Load` и аллокаций.

## 4. F11 и пресет

Секция **«КОРАБЛЬ: ВЫСОТА»** (после «КОРАБЛИ»):

- «Голос (предупреждения)» — 0…1, ключ `shipAltitudeVoiceVolume`, дефолт 0.9.
- «Тревога/перегрузка» — 0…1, ключ `shipAltitudeSfxVolume`, дефолт 0.9.
- «Скрежет металла» — 0…1, ключ `shipAltitudeGrindVolume`, дефолт 0.6.
- Строка состояния: загружено клипов, текущий статус, `grind on/off`.

`Tools/Project C/Audio/Bake F11 Preset to Assets` пишет `_voiceVolume`,
`_sfxVolume`, `_grindVolume` в `ShipAltitudeAudio` на
`ThirdPersonCamera.prefab`; `Clear F11 Preset` удаляет ключи.

## 5. Генерация и импорт

```
pwsh -File docs/world/sound/tools/build_altitude_bank.ps1
pwsh -File docs/world/sound/tools/build_altitude_bank.ps1 -Only Voice -Force
pwsh -File docs/world/sound/tools/build_altitude_bank.ps1 -Only Grind -Force
```

Голос — edge-tts `en-US-AvaNeural` на естественном темпе, без ускорения;
длинные внутренние паузы вырезаются, а характер «бортового объявления» дают
PA-полоса 220…4800 Гц, EQ 1.8/2.8 кГц, компрессор, лёгкий хорус, короткое
эхо и едва заметный программный пульс. Скрежет — процедурные металлические
синусы + pink noise, два тремо-слоя.
После генерации: `AssetDatabase.Refresh` → меню
`Tools/Project C/Audio/Apply Ship Altitude Import Settings`
(`AmbientImportSettingsApplier.ApplyShipAltitude`).

Импорт: `DecompressOnLoad`, `preloadAudioData = true`, Vorbis 0.8, mono,
`Normalize off`.

## 6. Проверка (Play Mode — пользователь)

1. Compile → 0 ошибок; F11 видит 14 клипов, статус и `grind`.
2. Опуститься к нижней границе: WarnLow один раз, затем турбулентность.
3. Подняться к верхней: WarnHigh; выше критической — Overload + скрежет.
4. Вернуться внутрь: скрежет плавно стихает.
5. Снять предел модулем T-ALT02: звук этого предела молчит.
6. Стыковка, выход из корабля, F8/F9, host/client: без ложных предупреждений,
   без повторов каждые 0.2 с, без аллокаций в `Update`.

## 7. Ограничения

- Только английский банк; русских реплик в этом слое нет.
- Звук слышит только локальный пилот; чужие игроки его не получают (MVP).
- Первый `Bind` синхронно загружает 14 коротких клипов; при массовом спавне
  камер это стоит проверить отдельно по `12_AUDIO_PERFORMANCE.md`.

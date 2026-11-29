# Настройки звука: каналы микшера (T-SOUND09)

## Проблема

Ползунок «Общая громкость» работал (`AudioListener.volume`), а «Музыка», «Эффекты»,
«Голос» и «UI» были заглушками: обработчик `_ => { }`, микшера в проекте не было.
Одна и та же страница используется и в главном меню, и в игровом (Esc) меню.

## Устройство

| Что | Где |
|---|---|
| Микшер | `Assets/_Project/Resources/Audio/ProjectMixer.mixer` |
| Группы | `Master` → `Music`, `SFX`, `Voice`, `UI` |
| Параметры | `MusicVolume`, `SfxVolume`, `VoiceVolume`, `UiVolume` (dB) |
| Настройки/PlayerPrefs | `ProjectC.Core.SettingsManager` (`Settings.MusicVolume` и т.д.) |
| Мост настроек → микшер | `ProjectC.Audio.AudioMixSettingsBridge` |
| Доступ к группам | `ProjectC.Audio.AudioMixRouting` |
| Развод источников | `ProjectC.Audio.AudioMixRouter` |
| UI | `AudioSettingsSection` (общая для меню и Esc) |

Мастер остаётся на `AudioListener.volume` — он работал и не зависит от микшера.
Каналы идут в микшер: линейные 0…1 переводятся в децибелы
(`20·log10`, 0 % = −80 дБ, 100 % = 0 дБ).

## Как разведены источники

`AudioMixRouter` создаётся в рантайме (`RuntimeInitializeOnLoadMethod`) и раз в 2.5 с
раскладывает источники по группам. Поэтому не важно, в каком порядке сцены и системы
создают `AudioSource`.

| Владелец источников | Канал |
|---|---|
| `DistantMusicDirector` (меню + дальняя музыка) | Music |
| `WorldSfxPool`, `ShipFlyoverAudio`, `ShipAntiGravityAudio` | SFX |
| `AmbientZone`, `AmbientBed`, быт домов (CityLife) | SFX |
| `FootstepAudioController` | SFX |
| `PortDispatcher` (объявления и гонги) | Voice |
| `UIManager` (клики, открытие/закрытие) | UI |
| всё остальное с пустой группой | SFX (подстраховка) |

Так ни один источник не остаётся вне микшера. Хоровой всплеск идёт вместе с музыкой
через `DistantMusicDirector`.

**Новый звук.** Если он создаётся внутри одной из систем выше — попадёт в её канал
автоматически. Если это отдельная система, добавьте её тип в `AudioMixRouter.Scan`
(иначе сработает подстраховка и звук уйдёт в SFX).

## Пересборка микшера

Микшер создан редакторским скриптом `ProjectC.Editor.Audio.ProjectAudioMixerBuilder`
(внутренний API Unity `AudioMixerController`, YAML руками не пишется). Меню:

- `ProjectC/Audio/Rebuild Project Mixer` — пересоздать ассет;
- `ProjectC/Audio/Ensure Project Mixer` — создать, только если его нет.

## Ручная проверка (Play Mode)

1. Главное меню → Настройки → Звук: подвигать «Музыка», «Эффекты», «Голос», «UI».
2. Музыка должна затухать/появляться; UI-клики — от ползунка «UI»; объявления порта —
   от «Голос»; шаги, ветер, город, корабли — от «Эффекты».
3. Esc → Настройки → Звук: значения сохраняются (PlayerPrefs) и применяются так же.
4. 0 % = тишина канала, 100 % = исходная громкость.

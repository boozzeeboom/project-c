# Runtime audio tuner (T-SOUND05)

Дата: 2026-11-29. Play Mode запускает пользователь; агент не запускает.

## Зачем

Настройка звука «на слух в движении»: бегаешь по городу/порту, открываешь панель
и правишь уровень любого слоя, слыша результат сразу. Без перекомпиляции и перезапуска.

## Как открыть

- **F11** — открыть/закрыть панель `AUDIO TUNER`.
- При открытии курсор разблокируется (иначе ползунки не нажать). Камера перестаёт
  вращаться мышью, но **WASD/движение работают** — можно идти и слушать.
- При закрытии курсор возвращается в прежнее состояние; если открыта игровая панель,
  курсор остаётся свободным.
- Панель создаётся автоматически на старте Play Mode (`RuntimeAudioTuner.Bootstrap`),
  сцену и префабы трогать не нужно. В релизном билде (не Development) не создаётся.

## Что внутри

| Секция | Ручки |
|---|---|
| Мастер | общая громкость `AudioListener`, множитель эмбиента, Mute эмбиента для A/B |
| Ветер | база, порывы |
| Город | постель 2D, петли зон ×, разговоры зон ×, реплики NPC × |
| Порт | постель 2D, зона + гул станции ×, гонг, диспетчер, металл падов/парома ×, скрежет × |
| Корабли | двигатель пролёта ×, гул антигравия ×, Q/E-тяга × |
| Дальний металл | город/фермы ×, корабли ×, счётчики клипов и якорей |
| Шаги | громкость `FootstepAudioController` локального игрока |
| Персонаж | голос, физика тела, дыхание (`PlayerVocalAudio`) + счётчики клипов |
| Интерфейс | общая громкость UI, hover/press/click/open/close/tab/slider/toggle/error × |
| Тест звуков | кнопки UI-клипов и «Объявление в порту» |
| Диагностика | ready, число зон, реплик толпы, линий PA; наличие UIManager и FootstepAudioController; VU-метр выхода (dB RMS) |

Шаги: `FootstepAudioController` появляется после спавна игрока; тюнер сам находит его у
локального `NetworkPlayer` и применяет сохранённое значение. Без пресета берётся текущая
громкость из префаба (0.08).

`×` — множитель к значению, собранному `WorldAmbienceDirector`/`UIManager` при создании;
постели ветра/города/порта — абсолютные базовые громкости.

## Пресеты

- **Сохранить пресет** — пишет все значения в `PlayerPrefs` (`AudioTuner.*`), общую
  громкость дублирует в `SettingsManager`, чтобы Esc-меню показывало то же число.
- **Загрузить** — применяет сохранённый пресет.
- **Сброс** — возвращает значения, зашитые в проекте (T-SOUND04).
- Пресет автоматически применяется после пересборки мира (выгрузка/загрузка
  `WorldScene_0_0`) и после появления `WorldAmbienceDirector`.
- Без сохранённого пресета панель при первом открытии показывает **текущие** значения
  из живых компонентов.

## Технически

- `Assets/_Project/Scripts/Audio/Tools/RuntimeAudioTuner.cs` — IMGUI-оверлей
  (`OnGUI`), `DontDestroyOnLoad`, поиск `WorldAmbienceDirector.Instance` и
  `UIManager.Instance` раз в 0,5 с.
- Компоненты получили публичные ручки: `AmbientBed.BaseVolume/Master`,
  `AmbientZone.LoopGain/OneShotGain/Master`, `CrowdBarkEmitter.Volume/Master`,
  `PortDispatcher.VoiceVolume/ChimeVolume/Master`, `ShipFlyoverAudio.Gain/Master`,
  `ShipAntiGravityAudio.HumGain/ThrusterGain/Master`, `WorldSfxPool.Master`,
  `UIManager.UiVolume` + `*Gain`.
- `WorldAmbienceDirector` прокидывает их наружу (`WindBaseVolume`, `CityZoneLoopGain`,
  `DispatcherVolume`, `EngineGain`, …) и применяет `MixMaster` ко всем созданным слоям.
- `DistantMetalAudio.CityVolume/ShipVolume/Master` — два банка дальнего металла;
  `WorldAmbienceDirector.MetalCityVolume/MetalShipVolume` применяют их и в рантайме,
  и при сборке мира.
- Никаких изменений сцен/префабов/`.meta`: только runtime-объект и PlayerPrefs.

## Как перенести удачные значения в код

1. Настроить в Play Mode, нажать **Сохранить пресет**.
2. Либо записать числа из панели и вписать в соответствующие константы:
   - постели/зоны — `WorldAmbienceDirector.CreateBeds/CreateCityZones/CreatePortSources`;
   - гонг/диспетчер — `PortDispatcher._chimeVolume/_voiceVolume`;
   - двигатель/антигравий — `ShipFlyoverAudio`/`ShipAntiGravityAudio`;
   - UI — `UIManager._uiVolume/_hoverGain/…`.
3. После правки констант удалить пресет (`PlayerPrefs.DeleteKey` не нужен — достаточно
   нажать «Сброс» перед сохранением нового).

## Как закрепить пресет как дефолт проекта

1. В F11 нажать **Сохранить пресет**.
2. Меню `Tools/Project C/Audio/Bake F11 Preset to Assets`:
   - пишет `mixMaster` в `WorldAmbience._masterVolume` на `BootstrapScene` (сцена помечается
     изменённой — сохранить `Ctrl+S`);
   - пишет `stepsVolume` в `FootstepAudioController._masterVolume` обоих префабов игрока;
   - печатает в Console таблицу слойных значений для переноса в константы.
3. Слойные значения (ветер, город, порт, корабли, UI) вписать в константы:
   `WorldAmbienceDirector.CreateBeds/CreateCityZones/CreatePortSources/TickPort*`,
   `PortDispatcher._voiceVolume/_chimeVolume`, `ShipFlyoverAudio._gain`,
   `ShipAntiGravityAudio._humGain/_thrusterGain`, `UIManager._uiVolume/*Gain`.
4. Меню `Tools/Project C/Audio/Clear F11 Preset` — иначе сохранённый пресет будет
   накладываться поверх новых дефолтов.
5. Compile → 0 errors, закоммитить.

Текущие закреплённые значения (2026-11-30): ветер 0,33 / 0,43; город-постель 0,20
(дополнительно умножается на локальную плотность NPC 0,1…1); порт 0,18; гонг 0,40;
диспетчер 0,50; металл 0,33; скрежет 0,54; двигатель ×0,77; антигравий ×0,17 / ×0,16;
шаги 0,2544; UI без изменений. Личный мастер 0,1547 остался в `Settings.MasterVolume`,
в дефолты проекта не записан.

## Проверка (выполняет пользователь)

1. Play Mode, F11 — панель открылась, курсор свободен, WASD двигают персонажа.
2. Дойти до рынка: двигать «Реплики NPC ×», «Петли зон ×», «Постель 2D» — слышно сразу.
3. Порт: «Диспетчер», «Гонг», «Металл», «Скрежет» + кнопка «Объявление в порту».
4. Меню: кнопки теста UI и ползунки hover/press/click.
5. Сохранить пресет, перезайти в Play Mode — значения применились.

## Музыка (T-SOUND07)

Секция **«Музыка»** (после ветра):

- «Меню» — 0…1, ключ `menuMusicVolume`, дефолт 0,30 (T-SOUND08: отдельно от мира).
- «В игре (дальняя)» — 0…1, ключ `worldMusicVolume`, дефолт 0,35; он же масштабирует
  хоровой всплеск.
- Строка состояния показывает число треков в банках и текущий режим (`сейчас меню/мир`).
- Музыка не входит в `MixMaster` и не глушится «Mute эмбиента (A/B)» — это отдельная шина.

Bake-инструмент пишет `menuMusicVolume`/`worldMusicVolume` в
`WorldAmbienceDirector._menuMusicVolume/_worldMusicVolume` на `BootstrapScene`;
значения попадают и в таблицу `[AudioBake]`.
Подробности банка и поведения: `07_DISTANT_MUSIC.md`.

## Дальний металл (T-SOUND13)

Секция **«Дальний металл»** (после «Корабли»):

- «Город/фермы ×» — 0…2, ключ `metalCityVolume`, дефолт 1; скрипы конструкций,
  стоны крыш и тросов у `CityCenter` и зон пяти ферм (`DistantMetalAudio`).
- «Корабли ×» — 0…2, ключ `metalShipVolume`, дефолт 1; гул корпуса и стыковочные
  скрипы у ближайших `ShipController` в радиусе 45…900 м.
- Строка состояния: `клипов: город N, корабли M · якорей K`.
- Оба слоя идут через `AudioLowPassFilter` и Linear rolloff 35…900 м, поэтому
  ручки меняют уровень «дальнего фона», не приближая звук к уху.

Bake пишет `metalCityVolume`/`metalShipVolume` в
`WorldAmbienceDirector._metalCityVolume/_metalShipVolume` на `BootstrapScene`;
`Clear F11 Preset` удаляет эти ключи. Подробности банка: `11_DISTANT_METAL.md`.

## Корабль: высота (T-ALT03)

Секция **«КОРАБЛЬ: ВЫСОТА»** (после «КОРАБЛИ»):

- «Голос (предупреждения)» — 0…1, ключ `shipAltitudeVoiceVolume`, дефолт 0.9.
- «Тревога/перегрузка» — 0…1, ключ `shipAltitudeSfxVolume`, дефолт 0.9.
- «Скрежет металла» — 0…1, ключ `shipAltitudeGrindVolume`, дефолт 0.6.
- Строка состояния: загружено клипов, текущий статус, `grind on/off`.

Ручки применяются к `ShipAltitudeAudio` на камере локального игрока сразу;
Bake пишет их в `ThirdPersonCamera.prefab`, Clear удаляет ключи.
Подробности: `14_SHIP_ALTITUDE_AUDIO.md`.

## Быт города (T-SOUND08)

В секции **«Город»**:

- «Быт домов ×» — 0…2, ключ `cityLifeVolume`, дефолт 1; управляет посудой, чашками,
  кофемашинами, стеклом и звуками админздания (`CityLifeAudio`).
- «Фермы ×» — 0…2, ключ `farmVolume`, дефолт 1; реплики пяти фермерских поселений
  (`FarmBarkEmitter`).
- Строка «домов: N, эмиттеров M · ферм N/M · банков N/M · ночь NN %» — сколько домов
  в индексе, сколько источников и ферм активно, сколько языковых банков загружено
  и насколько глубоко ушёл день.
- Ночь берётся из `DayNightController.DayFactor`; отдельного ползунка нет — так задумано,
  чтобы день/ночь не расходились с освещением. Подробности: `08_CITY_LIFE_AND_NIGHT.md`.

## Персонаж (T-SOUND14)

Секция **«Персонаж»** (после шагов):

- «Голос (прыжок/удар/смерть)» — 0…1, ключ `playerVoiceVolume`, дефолт 0,55.
- «Физика (замах/тело)» — 0…1, ключ `playerSfxVolume`, дефолт 0,5.
- «Дыхание» — 0…1, ключ `playerBreathVolume`, дефолт 0,3.
- Строка состояния: активный пол (Male/Female) и сколько клипов загружено
  в голосе/физике/дыхании.

Bake пишет `_voiceVolume/_sfxVolume/_breathVolume` в `PlayerVocalAudio` обоих
префабов игрока; `Clear F11 Preset` удаляет эти ключи. Подробности банка и хуков:
`13_PLAYER_CHARACTER_SOUNDS.md`.

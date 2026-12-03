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

- **Сохранить пресет** — пишет все значения в `PlayerPrefs` (`AudioTuner.*`) и, в
  редакторе, в билд-профиль `Assets/_Project/Resources/AudioMixProfile.asset`
  (`ProjectC.Audio.AudioMixProfile`). Общую громкость дублирует в `SettingsManager`,
  чтобы Esc-меню показывало то же число. Личный мастер `AudioListener` в профиль
  не пишется — это настройка игрока.
- **Загрузить** — применяет сохранённый пресет.
- **Сброс** — возвращает значения из билд-профиля (или константы, если ассета нет).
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
- Сцены/префабы не переписываются: значения живут в `AudioMixProfile` (Resources),
  PlayerPrefs игрока и runtime-компонентах.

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

С 2026-12-02 отдельный Bake-шаг не обязателен: **Сохранить пресет** в F11 сразу пишет
и `PlayerPrefs`, и `AudioMixProfile.asset` (в редакторе, в том числе в Play Mode).

Как это работает:

1. `RuntimeAudioTuner` при сохранении вызывает `AudioMixProfile.LoadOrCreateAsset()`
   (первый вызов создаёт ассет) и записывает все ручки, затем `AssetDatabase.SaveAssets()`.
2. `AudioMixDefaultsApplier` (`[RuntimeInitializeOnLoadMethod]`, `DontDestroyOnLoad`)
   загружает `Resources.Load<AudioMixProfile>("AudioMixProfile")` и при появлении
   `WorldAmbienceDirector` (после `Ready`), `UIManager`, локального игрока и
   `ShipAltitudeAudio` применяет значения. Работает и в редакторе, и в билде.
3. В редакторе при наличии пресета `PlayerPrefs` («AudioTuner.exists») applier уступает
   управление `RuntimeAudioTuner` — оба пишутся одним нажатием, поэтому значения совпадают.
4. Профиль восстанавливается после пересборки/перезагрузки мира: applier снова применяет
   значения, когда `WorldAmbienceDirector.Ready` станет `true`.

Что не попадает в профиль:

- личная громкость `AudioListener` (`Settings.MasterVolume`, Esc-меню) — это настройка игрока;
- позиции/углы источников, включение слоёв (`_enableCity/_enablePort/...`) — только громкости.

Меню `Tools/Project C/Audio/Bake F11 Preset to Assets` оставлено как ручной вариант:
оно тоже пишет профиль (из `PlayerPrefs`) и дополнительно обновляет сериализованные поля
сцены/префабов. `Tools/Project C/Audio/Clear F11 Preset` стирает только пресет игрока,
билд-профиль не удаляет.

Текущие значения профиля (2026-12-02, совпадают с кодом/префабами): mix 0,80; ветер
0,33 / 0,43; город-постель 0,07 (дополнительно умножается на локальную плотность NPC);
порт 0,18; зоны 1/1/1; гонг 0,40; диспетчер 0,50; clank/screech 1/1; двигатель ×0,77;
антигравий ×0,17 / ×0,16; музыка 0,30 / 0,35; быт/фермы/металл 1; шаги 0,2544;
персонаж 0,55/0,5/0,3; высота 0,9/0,9/0,6; UI 0,5 и множители по умолчанию.

## Проверка (выполняет пользователь)

1. Play Mode, F11 — панель открылась, курсор свободен, WASD двигают персонажа.
2. Дойти до рынка: двигать «Реплики NPC ×», «Петли зон ×», «Постель 2D» — слышно сразу.
3. Порт: «Диспетчер», «Гонг», «Металл», «Скрежет» + кнопка «Объявление в порту».
4. Меню: кнопки теста UI и ползунки hover/press/click.
5. Сохранить пресет, перезайти в Play Mode — значения применились.
6. Выйти из Play Mode, открыть `Assets/_Project/Resources/AudioMixProfile.asset` —
   значения совпадают с сохранёнными. Собрать билд и запустить: громкости те же
   (без F11-панели — её в релизе нет).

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

- «Усилие (прыжок/приземление/удар)» — 0…1, ключ `playerEffortVolume`, дефолт 0,42.
- «Урон/смерть» — 0…1, ключ `playerDamageVolume`, дефолт 0,5.
- «Дыхание (бег/покой)» — 0…1, ключ `playerBreathVolume`, дефолт 0,18.
- «Физика (свист/тело/замах)» — 0…1, ключ `playerSfxVolume`, дефолт 0,45.
- Строка состояния: активный пол (Male/Female) и сколько клипов загружено
  в голосе/физике/дыхании.
- Кнопки прослушки: Прыжок, Приземление, Вдох, Выдох, Удар, Урон, Смерть,
  Респавн — играют клипы текущего тела на игровых громкостях.

Bake пишет `_effortVolume/_damageVoiceVolume/_sfxVolume/_breathVolume` в `PlayerVocalAudio` обоих
префабов игрока и в `AudioMixProfile`; `Clear F11 Preset` удаляет эти ключи.
Подробности банка и хуков:
`13_PLAYER_CHARACTER_SOUNDS.md`.

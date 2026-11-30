# Быт города, ночь и звуки интерфейса (T-SOUND08)

Этап закрывает четыре вещи: молчащий hover в главном меню, ночной режим городских
разговоров, «жизнь» у домов и админздания, а также раздельные громкости музыки меню и мира.

## 1. Интерфейс: почему в главном меню не было hover

Главное меню — мод `Assets/Aura/Mods/ProjectCMainMenu`. Его кнопки — не настоящие
`Button`, а кастомные `VisualElement` с классом `pc-btn` (и именем `pc-btn-<action>`).
`UIManager.FindUiToolkitInteractive` искал только `Button/Toggle/Slider/DropdownField`,
поэтому наведение и клики по меню вообще не давали звука.

Исправление (`UIManager.cs`):

- `FindUiToolkitInteractive` теперь, кроме стандартных контролов, поднимается по дереву
  и возвращает **самый внешний** элемент с маркером кнопки: `btn`, `button`, `-tab`,
  `_tab`, `menu-item`, `menu_action`.
- Добавлен `PointerLeaveEvent`: уход с кнопки сбрасывает `_hoveredToolkitTarget`, поэтому
  повторное наведение на ту же кнопку снова звучит.
- `_hoverGain` поднят 0,32 → 0,50: на фоне меню-музыки тихий hover был не слышен
  (`Ui_Hover_01` = −28 LUFS, при UiVolume 0,5 и gain 0,32 это −44 LUFS).

Та же логика покрывает остальные кастомные окна с классами кнопок — правок в самих окнах не нужно.

## 2. Ночь в городе

Источник времени — `DayNightController.Instance` (`ProjectC.Core`):
`NightFactor = clamp01(1 − DayFactor)`, опрос раз в 1,5 с в `WorldAmbienceDirector`.

| Слой | День | Ночь |
|---|---|---|
| Городская 2D-постель и петли зон | ×1 | ×0,55 (`nightQuiet`) |
| Реплики NPC: громкость | ×1 | ×0,45 |
| Реплики NPC: радиус | 38 м | 23,6 м |
| Реплики NPC: темп | базовый | ×2 медленнее |
| Реплики NPC: питч | 0,90…1,12 | 0,85…0,98 |
| Банк реплик | `Voices/City_*` + `Common_*` | `Voices/Night_*` (60 %) + дневные (40 %) |
| Кафе у домов | кофемашина + гомон | кофемашина гаснет, остаётся тихий гомон |
| Посуда/стекло у домов | базовый темп | ×2,6 медленнее, −60 % громкости |

С T-SOUND10 ночные реплики — отдельные записанные строки (`Voices/Night_*`), а не питч-копии
дневных: см. `10_MULTILINGUAL_CITY_AND_FARMS.md`.

## 3. Быт домов

Банк: `Assets/_Project/Resources/Audio/Ambience/City/`

```
House/
  Amb_House_Dishes_01..03   (-30 LUFS)  посуда/кастрюли
  Amb_House_Cups_01..02     (-34 LUFS)  чашки, приборы
  Amb_House_Glass_01..02    (-34 LUFS)  стекло (редко!)
  Amb_House_Coffee_Loop_01  (-32 LUFS)  кофемашина, 8 с луп
  Amb_House_Indoor_Loop_01  (-30 LUFS)  гомон за стеной, 3 с луп
Admin/
  Amb_Admin_Paper_01        (-34 LUFS)  бумаги
  Amb_Admin_Stamp_01        (≈−34)      печать/штамп по столу
BarksNight/
  Amb_City_Night_01..20     (-28 LUFS)  ночные реплики
```

Посуда/чашки/стекло сделаны из записанных металлических ударов порта (`Amb_Port_Clank_*`):
подняты по высоте, обрезаны полосами, получили короткое «комнатное» эхо. Стекло, кофемашина,
бумага и штамп синтезированы ffmpeg (тон + полосовой шум + огибающая) — записей фоли в проекте нет.
Импорт: `Apply Ambience Import Settings`; лупы — Streaming, остальное DecompressOnLoad,
Normalize off.

## 4. Расстановка по домам

`CityLifeAudio` (`Scripts/Audio/World/CityLifeAudio.cs`) берёт **те же** `HouseMarker`,
что и толпа: группирует маркеры по `houseId`, усредняет позиции, переводит их в локальные
координаты `WorldRoot_0_0` (Floating Origin безопасен).

- **12 эмиттеров + 1 админздание** живут одновременно. Раз в 1,25 с выбираются
  ближайшие дома в радиусе 130 м; у выбранных домов есть гистерезис 1,3×, чтобы источник
  не дёргался при ходьбе.
- Роль дома детерминирована FNV-хешем `houseId`: кафе 14 %, кухня 31 %, «стекло» 5 %,
  тихий дом 50 %. Один и тот же дом всегда звучит одинаково.
- 3D-источник: `Logarithmic`, `minDistance 2,5 м`, `maxDistance 156 м`, доплер выключен;
  точка смещена на 2–5 м от центра дома («у стены/входа»).
- Интервалы: кафе 8–20 с, кухня 22–55 с, стекло 160–380 с (и шанс 25 % → 12 % ночью),
  тихий дом 80–170 с; всё умножается на ночной коэффициент (см. §2).
- Админздание `PRIMUM_ADMIN_S0_ADM_P1_01H` — отдельный эмиттер: бумаги/штамп 9–24 с днём,
  гомон за стеной; ночью почти выключено.

## 5. Музыка: меню и мир раздельно

- В меню теперь **только** `Mus_Menu_Zenith_Silence_Intro` (треки
  `Spaceport Silence` и `Sky Terminal Silence` вынесены из `Resources` в
  `Assets/_Project/Art/Audio/MusicMenuAlt` — в билд не попадают).
- `DistantMusicDirector` получил два независимых множителя: `MenuVolume` (0,30) и
  `WorldVolume` (0,35); `menuGain 0,45`, `worldGain 0,60`, `choirGain 0,45`.
  Эффективно: меню ≈ −37 LUFS, мир ≈ −41,5 LUFS.
- F11: два ползунка «Музыка → Меню» и «Музыка → В игре (дальняя)».
  Ключи пресета `menuMusicVolume` и `worldMusicVolume`.

## 6. F11 и закрепление

Новые элементы панели: «Музыка → Меню / В игре», «Город → Быт домов ×» (0…2, дефолт 1),
строка «домов: N, эмиттеров M · ночь NN %».

Bake (`Tools/Project C/Audio/Bake F11 Preset to Assets`) пишет в `WorldAmbience` на
`BootstrapScene`: `_menuMusicVolume`, `_worldMusicVolume`, `_cityLifeVolume`
(плюс прежние `_masterVolume` и шаги в префабы). Сцену сохранить.

## 7. Как пересобрать банк (если понадобится)

```powershell
# посуда из металла порта
ffmpeg -i Amb_Port_Clank_01.mp3 -af "asetrate=44100*1.18,aresample=44100,atempo=0.847,highpass=f=350,lowpass=f=7500,aecho=0.7:0.35:55:0.20,volume=-5dB" -ar 44100 -ac 1 Amb_House_Dishes_01.mp3
# стекло (синтез)
ffmpeg -f lavfi -i "sine=f=2650:d=0.45" -f lavfi -i "sine=f=4150:d=0.32" -f lavfi -i "anoisesrc=color=white:d=0.55:a=0.45" -filter_complex "[0:a]afade=t=out:st=0.02:d=0.4[a];[1:a]afade=t=out:st=0.01:d=0.3[b];[2:a]highpass=f=4200,afade=t=out:st=0.01:d=0.22[c];[a][b][c]amix=inputs=3:normalize=0,aecho=0.6:0.25:85:0.2,volume=-6dB" Amb_House_Glass_01.mp3
# ночные реплики
ffmpeg -i Amb_City_Bark_01_V01.mp3 -af "asetrate=44100*0.93,aresample=44100,atempo=1.07527,lowpass=f=3200,aecho=0.55:0.25:75:0.18,volume=-2dB" -ac 1 Amb_City_Night_01.mp3
```

Нормализация: `pwsh docs/world/sound/tools/normalize_audio.ps1` (в Windows PowerShell 5.1
скрипт падает на stderr ffmpeg, запускать в `pwsh`).

## 8. Проверка (выполняет пользователь)

1. Compile → 0 errors; в логе `[WorldAmbience] готов: ... музыка 1меню/5мир`.
2. Главное меню: навести на «ОДИНОЧНАЯ ИГРА» / «НАСТРОЙКИ» — тихий tick; уход и повторный
   заход снова звучит; нажатие — press, отпускание — click.
3. Днём пройти по аллее: у ближних домов слышны посуда/чашки, у кафе — шипение кофемашины;
   стекло — редко. У админздания — бумаги/штамп.
4. F8/F9: звук домов остаётся на местах.
5. Дождаться ночи (или прокрутить время): городская толпа тише, реплики медленнее и ниже,
   кафе не шумит, посуда звучит реже.
6. F11: «Быт домов ×» 0 — тишина у домов; «Музыка → Меню» и «В игре» независимы.

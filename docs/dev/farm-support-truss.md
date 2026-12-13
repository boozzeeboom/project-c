# T-FARMGEN02 — адаптивные опоры фермы до террейна (вариант A′)

Дизайн: `docs/dev/FarmParts/T-FARMGEN02_ADAPTIVE_SUPPORTS.md`. Базовый генератор
башен — `docs/dev/support-truss-generator.md` (городской `PlatformSupportTruss`).

## Проблема

Штатные сегменты `PM_FRM_PT_PLATFORM_SUPPORT` в префабе фермы имеют фиксированную
высоту 12,26 м и не знают террейна сцены: поставленная в `WorldScene_*` ферма висит
на высоте префаба, а «ноги» сегментов уходят в скалу или висят в воздухе.

## Решение

Edit-time бейк после постановки фермы в сцену: решётчатые башни генератора опор
ставятся **точно в позициях штатных `Support_*`/`PadSupport_*`** холдеров фермы —
от низа настила до фактического `Terrain.SampleHeight`. Геометрия — локальная под
корнем группы-сиблинга фермы, поэтому при Floating Origin всё едет с `WorldRoot_*`.
В рантайме ничего не генерируется.

## Файлы

| Что | Где |
|---|---|
| Runtime-компонент (параметры) | `Assets/_Project/Scripts/World/Generation/SupportTruss/PlatformSupportTruss.cs` |
| Билдер + forced-хук A′ (`Rebuild(target, forcedXZWorld, dryRun)`, `CreatePlan(target, forcedXZWorld)`, `TryAddTower(..., minShaftHeight = 12)`) | `Assets/_Project/Editor/World/SupportTruss/PlatformSupportTrussBuilder.cs` |
| Враппер ферм: меню, группа/таргеты, пресет, forced-позиции | `Assets/_Project/Editor/World/SupportTruss/FarmPlatformSupportTool.cs` |
| Запечённые меши | `Assets/_Project/Generated/Supports/<Scene>_<FarmInstance>_<Holder>/` |
| Объект в сцене | `<FarmInstanceName>_AdaptiveSupports` — сиблинг инстанса фермы |

Меню: `Tools/ProjectC/World/Farm Supports/{1. Build/Rebuild under selected farm,
2. Dry run selected farm, 3. Remove supports under selected farm, 4. Activate farm supports}`.
Публичный API для тестов/автоматизации: `FarmPlatformSupportTool.{Build,DryRun,Remove,Activate}(GameObject)`.

## Как устроено

- Ферма = outermost prefab instance корня выделения. Валидация: есть прямой ребёнок
  `Platforms` и предок `WorldRoot_*` (иначе `LogError` + стоп — FO-безопасность);
  для Build/DryRun также нужен хотя бы один загруженный террейн (без него бейк
  запрещён: фолбэк-рейкаст билдера мог бы ударить по собственным сегментам фермы).
- Холдеры — дети `Platforms` с ребёнком `Visual` (холдер `Props` пропускается).
  Пады — `holder/Dockings/<PadId>` с визуалом `PadVisual`.
- Таргет на холдер: `<Holder>_SUPPORTS` с `Platform = holder/Visual`;
  на пад: `<PadId>_SUPPORTS` с `Platform = pad/PadVisual`.
  `FootprintFilter = ""`, `RectangleFallback = false`.
- Forced-позиции: мировые XZ прямых детей `holder/Supports` с именами `Support_*`
  (платформа) и `PadSupport_*` (пад; каждый относится к ближайшему паду холдера).
  Неактивные сегменты включаются в сбор (итерация по детям трансформов).
  **T-FARMGEN03:** новые фермы сегментов в префабе не содержат — если `Support_*`-детей нет,
  точки выводятся из геометрии `Visual` холдера (rect — углы с отступом 3.5 м от кромок
  измеренного настила, Hub — 3 точки r=4.2, Annex — центр; те же позиции, что ставил удалённый
  `BuildSupports`). Пады башнями не покрываются (у `DockPad_*` нет `PadVisual` — как и раньше).
- Низ настила в forced-точке: коллайдеры площадки → проба-меш (`DeckProbe`,
  underside) → `bounds.min.y` визуала.
- `GeneratedId` назначается **до первого Rebuild**: `<Scene>_<FarmInstance>_<Holder>`
  (`<Holder>_<PadId>` для падов); если папка с таким id занята чужим таргетом
  (тот же id, другая площадка) — суффиксы `_2`, `_3`… Переименование фермы после
  бейка меши не осиротит, но переименует ли корень группы: группу переименовывать
  вручную по новому имени фермы (поиск группы при Remove/Activate — по текущему имени).
- После Build по холдеру: если суммарно по холдеру (платформа + пады) построено
  `GeneratedTowers > 0` — штатные сегменты `holder/Supports` скрываются сценовым
  оверрайдом; если башен нет (просвет < ~9 м) — сегменты остаются активны.
- DryRun **ничего не создаёт**: оценка по forced-точкам, `Terrain.SampleHeight`
  и `bounds.min.y` визуала; печатает на холдер точки/план/мелко/глубоко/без террейна
  и диапазон просветов.
- Remove: `Builder.Remove` по таргетам (меши+папки), уничтожение группы,
  возврат штатных сегментов. Activate: `Builder.ActivateGenerated` по таргетам +
  `ClearStaticFlags` по группе (StaticEditorFlags = 0, как во всём PRIMUM).

## Фарм-пресет

| Параметр | Значение | Почему |
|---|---|---|
| Spacing | 20 | в forced-режиме сетка не используется; компонент клампит ≥ 20 |
| Jitter | 0 | позиции опор — штатные, не двигаем |
| EdgeInset | 3.2 | в forced-режиме не используется |
| MinDrop / MaxDrop | 5 / 160 | глубже 160 м — `skippedDeep` (DryRun покажет) |
| TopWidth | 5 | платформа 24×16 / 12×8 и хаб |
| Batter | 0.008 | |
| MaxBaseWidth | 8 | |
| TierHeight | 8 | |
| ChordSize / BeltSize / BraceSize | 0.38 / 0.26 / 0.18 | секции под сегмент кита |
| CapitalSpread | 0.8 | |
| FootingHeight / FootingEmbed / FootingOversize | 2.5 / 1.2 / 1.15 | на крутом склоне фундамент режется в скалу от нижней точки пятна |
| LateralTies / Arches / MegaDiagonals | false | связи между башнями фермы не строим |
| minShaftHeight (forced) | 3 | вместо городских 12 |
| Seed | стабильный хеш имени таргета | детерминирован при перегенерации |
| Материалы | IronRust / Steel_v2_Dark / Concrete | палитра кита ферм; `ApplyDefaultMaterials` билдера замещает только null/легаси, пресет сохраняется |

Пути материалов: `Assets/_Project/Materials/Iron/M_PC_IronRust.mat`,
`Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat`,
`Assets/_Project/Materials/Concrete/M_PC_Concrete.mat`.

## Workflow

1. Перетащить префаб фермы под `WorldRoot_X_Y`, выставить Y и имя инстанса.
2. Выделить корень фермы → `Farm Supports/2. Dry run selected farm` — проверить просветы.
3. `Farm Supports/1. Build/Rebuild under selected farm`; в консоли — план по каждому холдеру.
4. Сохранить сцену.
5. `ProjectC → World → Floating Origin → Bake Pilot Catalog (Preview + Apply)` —
   группа опор и таргеты являются обычным сценовым контентом под `WorldRoot_*`.
6. Ручная проверка: F8 (ребейз) → ферма с опорами на месте + 0 errors; F9 → возврат.

Перегенерация: после сдвига фермы/изменения террейна — снова шаг 3 (группа и
таргеты переиспользуются, `GeneratedId` сохраняется, меши обновляются на месте).
Группу-сиблинг и таргеты вручную не двигать: геометрия запечена в локальных
координатах на момент бейка — сдвиг = повторный Build.

## Ограничения

- **Мосты не покрываются**: пролёты между платформами остаются без опор (это пролёт,
  а не опора площадки) — башни ставятся только под самими холдерами/падами.
- **Пары башен пада взаимоперекрываются** (шаг по короткой стороне ~2,6–2,8 м —
  как штатные сегменты): визуально проверить после первого бейка.
- **Мелкие хардкоды городского билдера** (плита фундамента, капитель
  `clamp(…, 5…10 м)`, уровни от 3) при фарм-пресете могут выглядеть неидеально —
  нужна визуальная проверка; при просвете < ~9 м башен нет сознательно (у старых ферм
  остаются штатные сегменты; у новых T-FARMGEN03 сегментов нет — платформы висят до террейна).
- **`MaxDrop = 160`**: фермы над глубокими ущельями получат `skippedDeep` и висящие
  штатные сегменты — DryRun это покажет до бейка.
- **Кнопка инспектора городского тула «Пересобрать опоры» пересоберёт фермные
  таргеты обычным гридом** — для ферм использовать только меню `Farm Supports`.
- Переименование инстанса фермы после бейка: группу переименовать вручную
  (Remove/Activate ищут её по текущему имени фермы).

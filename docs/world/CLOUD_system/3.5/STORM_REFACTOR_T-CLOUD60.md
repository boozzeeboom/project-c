# T-CLOUD60 — Рефакторинг штормов StormDirector

**Дата:** 2026-12-07
**Статус:** 🟡 код и шейдеры компилируются; визуал, молнии и тряска ждут ручной проверки в Play Mode.
**Сцена:** `Assets/_Project/Scenes/BootstrapScene.unity` → `Clouds/StormDirector`.

---

## 1. Что было

- `StormCellDirector` умел рисовать ячейки в `VolumetricClouds`, но в Bootstrap
  `SpawnTestCells = 0` — в игре шторма не появлялись вообще.
- `StormLightningVfx` был подписан на событие директора, но `LightningBolt.vfx`
  — это шаблон `Simple Burst` (квады под гравитацией), а не молния. Параметры
  `StartPos / EndPos / Seed / Intensity` в графе не использовались.
- У штормов не было жизненного цикла, дистанции спавна, исключения поселений
  и влияния на игрока.
- Шейдер давал одинаковый цвет по всей высоте ячейки: не было тёмного основания,
  освещённой вершины, наковальни и подсветки облака вспышкой.

## 2. Новая схема

```
StormCellDirector  (BootstrapScene / Clouds/StormDirector)
 ├─ AutoSpawn: 2 ячейки при старте, далее 1–3 живых вокруг игрока
 ├─ Дрейф по WindManager + MinDriftSpeed
 ├─ Keep-out: MarketZoneRegistry (поселения) → не спавнить и расталкивать
 ├─ FadeIn / FadeOut / Lifetime / DespawnDistance
 ├─ OnLightningStruck(StormStrike)           → StormLightningVfx
 ├─ SampleTurbulence01(worldPos)             → ShipController (только игрок)
 └─ Shader.SetGlobal*                        → VolumetricClouds + flash

StormLightningVfx
 ├─ процедурный канал (LineRenderer core + glow)
 ├─ 0–3 ветки на удар
 └─ Point Light 0.28 с, двойной flicker

VolumetricClouds.shader
 ├─ StormDensity: асимметричная наковальня, twist, тёмное основание
 ├─ вершина светлее, тонкие края светлее ядра
 └─ _StormFlashPos/Radius/Color — вспышка внутри облака
```

### Ключевые поля `StormCellDirector`

| Группа | Поле | Смысл |
|---|---|---|
| Spawning | `AutoSpawn`, `InitialCells`, `SpawnIntervalMin/Max` | автономное появление штормов |
| Spawning | `SpawnDistanceMin/Max` | 4–9 км от игрока |
| Spawning | `CellLifetimeMin/Max`, `FadeInTime`, `FadeOutTime` | жизнь и плавное растворение |
| Settlements | `SettlementClearance` | keep-out от `MarketZone` (ориентир поселения) |
| Settlements | `AvoidSettlements`, `SettlementAvoidanceSpeed` | мягкое расталкивание дрейфующей ячейки |
| Lightning | `LightningIntervalMin/Max`, `FlashStrength`, `FlashRadius`, `FlashColor` | частота и подсветка облака |
| Turbulence | `AffectPlayerShips`, `TurbulenceStrength`, `TurbulenceRadiusScale` | тряска корабля игрока |
| Wind | `WindSpeedMultiplier`, `MinDriftSpeed` | дрейф ячеек |
| Shape | `StormAnvil`, `StormTwist`, `StormBaseDarkness` | наковальня, заворот массы, тёмный низ |

### Тряска

`StormCellDirector.SampleTurbulence01` возвращает 0…1:

- 0 вне столба `CellBottomY…CellTopY`;
- горизонтальный falloff от ядра к краю `Radius * TurbulenceRadiusScale`;
- вертикальный профиль с пиком у основания/середины ячейки;
- пульсация (`PerlinNoise`) для «порывов».

`ShipController.ValidateAndApplyAltitudeEffects` объединяет штормовую и
коридорную турбулентность через `max(...)` и вызывает `TurbulenceEffect` один
раз за FixedUpdate. Штормовая тряска работает и вне коридоров высоты.

**NPC-корабли:** не затрагиваются. Ветка активна только при `_pilots.Count > 0`
и `!_hasNpcPilot`.

## 3. Визуал

`VolumetricClouds.shader`:

- `StormDensity(..., out stormHeight01)` теперь возвращает высоту внутри
  ячейки, а не высоту относительно всего облачного слоя;
- радиус ячейки расширяется к вершине (`_StormAnvil`) → наковальня;
- кластеры заворачиваются по высоте (`_StormTwist`);
- цвет: тёмное основание (`_StormBaseDarkness`), светлее вершина и тонкие края;
- `_StormFlashPos.w` / `_StormFlashRadius` / `_StormFlashColor` добавляют
  свечение внутрь облака на каждом ударе.

`Resources/Clouds/StormLightning.shader` — additive-лента с мягкими краями по
`uv.y`. Шейдер лежит в `Resources` и создаёт два runtime-материала
(`Core`/`Glow`) без `.mat`-ассетов, поэтому в билде нет новой GUID-зависимости.

Legacy `LightningBolt.vfx` не удалён, но `StormLightningVfx.Awake` вызывает
`VisualEffect.Stop()` и выключает компонент — старый бурст больше не проигрывает.

## 4. Проверка

1. Дождаться компиляции Unity: Console → 0 errors. Внешняя проверка Roslyn по
   `Assembly-CSharp.rsp` прошла с 0 errors.
2. Play Mode, Start Host, выйти в небо от Примума. Через ~5 с должны появиться
   1–2 шторма в 4–9 км; над городом штормов быть не должно.
3. Удары молний: болт с ветками + вспышка в облаке + точечный свет. Частота
   1 удар в 8–22 с на ячейку.
4. Влететь в штормовой столб на корабле игрока — тряска; выйти — тряска
   прекращается. NPC-корабль в том же столбе трястись не должен.
5. F8/F9: ячейки и вспышка должны уехать вместе с миром (уже учтено в
   `ApplyRebaseTranslation`).

## 5. Ограничения / дальше

- Шторма пока клиент-локальные (как и раньше): сетевой `WeatherCellManager`
  из плана 3.3 не делался. На host визуал и серверная тряска совпадают.
- NPC-корабли не реагируют — по заданию; маршруты и урон шторма не трогались.
- Грома/звука удара нет: добавлять отдельным аудио-тикетом.
- `MarketZoneRegistry` содержит только загруженные сцены; для поселений вне
  стримингового радиуса проверка не сработает. Для спавна у игрока этого
  достаточно.

## 6. Файлы

- `Assets/_Project/Scripts/World/Clouds/StormCellDirector.cs`
- `Assets/_Project/Scripts/World/Clouds/StormLightningVfx.cs`
- `Assets/_Project/Scripts/World/Clouds/Editor/StormCellDirectorEditor.cs`
- `Assets/_Project/Scripts/Player/ShipController.cs`
- `Assets/_Project/Shaders/Clouds/VolumetricClouds.shader`
- `Assets/_Project/Resources/Clouds/StormLightning.shader` (new)

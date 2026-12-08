# CLOUD_system — Iteration Log

## Итерация от 2026-06-12

**Задача:** Upper-layer billboard quad mode — Phase 0 quick-win test (DEEP_ANALYSIS 2026-06-02, Approach C)

**Коммит:** `7db0825` — T-CLOUD01: Upper-layer billboard quad mode

**Изменения:**
- `Assets/_Project/Scripts/Core/NearCloudRenderer.cs` (+47/-6): Добавлен `UseBillboardQuad` флаг, `CreateDefaultMesh()` создаёт Quad вместо Sphere, `LateUpdate()` доворачивает quads лицом к камере
- `Assets/_Project/Scripts/Core/CloudManager.cs` (+3): `UpperUseBillboardQuad=true` по умолчанию, передаётся в UpperLayer
- `Assets/_Project/Scenes/BootstrapScene.unity`: сериализовано новое поле

**Результат:** Upper слой (6000-8000m) теперь рендерит 80 camera-facing quads вместо 3D-сфер. Middle и Lower слои без изменений.

## Итерация от 2026-08-02

**Задача:** Детальный план реализации Cloud Ocean Medium 3.0 — Фаза 1 (Визуальное ядро)

**Коммит:** `a4e18df` — T-CLOUD01: детальный план реализации Cloud Ocean Medium 3.0 (Фаза 1)

## Итерация от 2026-08-02 (Phase 1 Implementation)

**Задача:** CLOUD_system 3.0 — Phase 1: Визуальное ядро (задачи 1.1–1.7)

**Коммит:** `6add42ac` — T-CLD01: CLOUD_system 3.0 Phase 1 — визуальное ядро (1.1–1.7)

**Изменения:**
- `Assets/_Project/Shaders/Clouds/CloudNoise.hlsl` (NEW) — HLSL-порт CloudMath v7.0: Perlin3D, Fbm, Worley3D, InvertedWorley, uint-хэш, периодический шум
- `Assets/_Project/Shaders/Clouds/CloudCommon.hlsl` (NEW) — хелперы: Remap, HeightProfile, HG, MultiScatter, SilverLining, RaySlabIntersection, CameraRelativePosition, ColorRamp (техническая реализация `GhibliRamp`)
- `Assets/_Project/Shaders/Clouds/VolumetricClouds.shader` (NEW) — Fullscreen raymarch: density + height profile + wind + light marching (6 steps) + HG (g=0.7) + multi-scatter + цветовые рампы дня/заката (GDD-14)
- `Assets/_Project/Shaders/Clouds/BakeCloudNoise.compute` (NEW) — Compute shader 128³ RGBA8 UNORM, каналы Perlin/WorleyLow/WorleyHigh/InvertedWorley
- `Assets/_Project/Scripts/Rendering/VolumetricCloudsRenderFeature.cs` (NEW) — URP RenderGraph RendererFeature, AfterOpaques, fullscreen triangle, WindManager null-guard
- `Assets/_Project/Scripts/World/Clouds/CloudNoiseBaker.cs` (NEW) — Editor MenuItem «Bake 3D Noise Texture», AsyncGPUReadback → Texture3D
- `Assets/_Project/Scripts/World/Clouds/CloudPerfMonitor.cs` (NEW) — CustomSampler + FrameTimingManager + Editor OnGUI overlay
- `docs/world/CLOUD_system/3.0/IMPLEMENTATION_LOG.md` (NEW) — лог реализации

**Изменения:**
- `docs/world/CLOUD_system/3.0/CLOUD_OCEAN_MEDIUM_DETAILED_STEPS.md`: создан документ с 7 пошаговыми задачами Фазы 1

## Итерация от 2026-08-04 (Depth Fix)

**Задача:** Исправить некорректную работу глубины — облака были только за объектами, без depth fade

**Коммит:** `32480d50` — T-CLOUD08: Fix depth — CopyDepthMode AfterTransparents → AfterOpaques

**Изменения:**
- `Assets/_Project/Settings/ProjectC_URP_Renderer.asset`: `m_CopyDepthMode: 1` → `0` (AfterOpaques вместо AfterTransparents)
- `docs/world/CLOUD_system/3.0/IMPLEMENTATION_LOG.md`: задокументирован анализ и фикс

## Итерация от 2026-08-04 (Depth Fix #2 — Reverse-Z)

**Задача:** После фикса CopyDepthMode облака исчезли полностью — depth check в шейдере несовместим с reverse-Z

**Коммит:** `c1c75851` — T-CLOUD09: Fix reverse-Z depth check — sceneDepth < 0.999 → Linear01Depth

**Изменения:**
- `Assets/_Project/Shaders/Clouds/VolumetricClouds.shader`: `sceneDepth < 0.999` → `Linear01Depth(sceneDepth) < 0.999` (строки 310-317)

## Итерация от 2026-08-04 (Depth Fix #3 — ZTest + закрытие фаз)

**Задача:** ZTest LEqual без depth-буфера в RenderGraph → облака не отображались. Актуализация документации.

**Коммит:** `e887c4ee` — T-CLOUD10: ZTest LEqual → Always — RenderGraph pass has no depth attachment

**Изменения:**
- `Assets/_Project/Shaders/Clouds/VolumetricClouds.shader`: `ZTest LEqual` → `ZTest Always`
- `docs/world/CLOUD_system/3.0/IMPLEMENTATION_LOG.md`: консолидированная документация, статус 🟢

**Итог:** Фазы 1.1–3.0 (включая 2.1 LocalDensityBuffer, 2.2B Displacement, multi-layer) закрыты и верифицированы. Depth работает корректно.

## Итерация от 2026-08-04 (Phase 2.3 — VFX Contrail)

**Задача:** Создать VFX Graph конденсационного следа за кораблём

**Коммит:** `ad1f2364` — T-CLOUD11: Phase 2.3 — VFX конденсационный след (Contrail.vfx)

**Изменения:**
- `Assets/_Project/VFX/Contrail.vfx` (NEW) — VFX Graph из шаблона Simple_Trail, частицы спавнятся за кораблём
- `Assets/_Project/Scripts/Ship/ShipContrailVfx.cs`: `GetComponent<ShipController>` → `GetComponentInParent<ShipController>` (авторезолв на родителе)
- `Assets/_Project/Prefabs/Ships/Ship_Light_root.prefab`: добавлен дочерний `ContrailVFX` с `VisualEffect` + `ShipContrailVfx`

## 2026-09-20 (T-FO09P: veil вынесен из CloudManager + FO-адаптация)

**Задача:** veil-raymarch слой сидел на выключенном CloudManager без FO-адаптации; вынести в отдельный контроллер в BootstrapScene и адаптировать под F8.

**Коммиты:** `4e61650e` (вынос + FO), `8ced077c` (фикс startup gate).

**Изменения:**
- `Scripts/World/Clouds/VeilRaymarchMeshController.cs`: синглтон Instance, Awake+DDOL, `ApplyRebaseTranslation` (BaseVeilHeight += t.y + пуш uniforms + Y плейна).
- `Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`: `ShiftVeilPlane` + маркер `VeilShifted` (success / rollback −T / broadcast-handler).
- `Scenes/BootstrapScene.unity`: новый активный корень `VeilController` (без NetworkObject, по образцу WindManager); veil снят с CloudManager.
- Фикс гейта: самодельный GlobalSceneSourceMarker на новом GO ронял pilot (`extra_baked_marker...`) — маркер убран; правило: новые GO без маркера, только через bake каталога.

**Семантика:** 1200 в сцене — authored-фрейм; рантайм −1300 после авторебейса — норма (мир + игрок уехали на тот же T, дельта ~1300 константа). Рантайм-высоту руками не крутить.

**Детали:** `docs/world/CLOUD_system/3.0/VEIL_FO_EXTRACTION_T-FO09P.md`

## 2026-12-07 (T-CLOUD60: рефакторинг StormDirector)

**Задача:** Шторма в Bootstrap не появлялись, молнии не рисовались, визуал не
проработан, влияния на игрока не было.

**Коммит:** `T-CLOUD60` — procedure lightning, autonomous storms, settlement
keep-out, storm turbulence и storm shading.

**Изменения:**
- `StormCellDirector`: автоспавн 1–3 живых ячеек вокруг игрока (4–9 км),
  lifetime + fade in/out, дрейф по ветру, despawn, keep-out и расталкивание от
  `MarketZoneRegistry`, событие `OnLightningStruck`, `SampleTurbulence01`.
- `StormLightningVfx`: процедурные болты (core + glow + ветки) и point-light
  вспышка; legacy `LightningBolt.vfx` выключается в `Awake`.
- `ShipController`: штормовая тряска складывается с коридорной через `max`,
  только для корабля игрока (`!_hasNpcPilot`); NPC не затрагиваются.
- `VolumetricClouds.shader`: наковальня, twist, тёмное основание, светлая
  вершина/края, `stormHeight01` для shading, вспышка `_StormFlash*`.
- `Resources/Clouds/StormLightning.shader` + runtime-материалы core/glow.

**Детали:** `docs/world/CLOUD_system/3.5/STORM_REFACTOR_T-CLOUD60.md`

## 2026-12-07 (T-CLOUD61: шторма на дистанции — один кластер)

**Задача:** издалека шторма читались как многоярусная «этажерка» (20+ слоёв)
вместо одного кластера.

**Коммит:** `T-CLOUD61` — far LOD штормов, без вертикальной слоистости.

**Изменения (`VolumetricClouds.shader`, только `StormDensity`):**
- убран вертикальный сэмпл `0.004` (волна ≈250 м) — он совпадал с шагом марча
  (29 шагов на 4–9 км = 150–350 м) и рисовал плиты; осталась одна
  низкочастотная мода, вытянутая по XZ (частота по Y ×0.12, амплитуда ±22%);
- дальний LOD `stormFar01 (2→8 км)`: расширяется контраст формы, гаснет мелкая
  «капуста» (≈250 м), `cellShape` переходит к крупному биллоу;
- наковальня растянута по высоте `0.68…0.84` → `0.55…0.95`.

**Детали:** `docs/world/CLOUD_system/3.5/STORM_FAR_LOD_T-CLOUD61.md`

## 2026-12-07 (T-CLOUD62: форма шторма из гладкого FBM + индивидуальность ячеек)

**Задача:** «этажность» видна в самой форме (не артефакт марча), соседние
шторма выглядят копиями.

**Коммит:** `T-CLOUD62` — гладкий FBM вместо abs(Perlin), изотропный варп,
per-cell seed и высота столба.

**Изменения:**
- `VolumetricClouds.shader`: `StormBillow/StormBillowFbm` (abs(Perlin)) заменены
  на `StormFbm` (signed Perlin → 0..1); силуэт — узкий порог по FBM; эрозия
  только у кромки; `StormWarp3D` даёт изотропный варп (было `wy * 0.35`);
  per-cell `yaw / пик / наковальня / масштаб / twist` из `_StormCellParams.w`;
  наковальня — расширение envelope вместо растяжения шума.
- `StormCellDirector`: поле `CellHeightJitter`, `StormCell.BottomY/TopY`,
  `Seed` → `_StormCellParams.w`; визуал, молнии, тряска, маркеры и гизмо —
  от высоты конкретной ячейки.
- Проверка: CPU-порт `StormDensity` отрисован в PNG — полок в поле нет;
  силуэты ячеек с разными seed различаются на ~36% сэмплов.

**Детали:** `docs/world/CLOUD_system/3.5/STORM_FBM_T-CLOUD62.md`

## 2026-12-07 (T-CLOUD63: дальний вид шторма без «бочки/воронки»)

**Задача:** после T-CLOUD62 издалека шторма стали однотипной воронкой.

**Причина:** far LOD из T-CLOUD61 заливал форму (`cellShape → 1`) — на 4–9 км
оставались только общие envelope и профиль, то есть гладкая бочка с разлётом
к вершине. Подтверждено CPU-портом: силуэт при `far01 = 1` был гладким.

**Исправление:** заливка удалена; на дистанции огрубляется шум
(`shapeScale = clusterScale · lerp(0.55, 1.50, far01)`), эрозия гаснет к 8 км.
Силуэт остаётся шумовым и разным у ячеек (IoU двух seed 0.61 → 0.50).

**Детали:** `docs/world/CLOUD_system/3.5/STORM_FBM_T-CLOUD62.md`, раздел 7.

## 2026-12-07 (T-CLOUD64: «этажи» шторма — это шаг марча; форма возвращена)

**Задача:** после T-CLOUD63 в игре остались горизонтальные полосы и «воронка».

**Проверка:** CPU-рендер камеры по ячейке (луч → `StormDensity` → Beer–Lambert)
показал: при 29 шагах полосы есть даже с плоским цветом, при 48/96 — нет.
То есть полосы даёт дискретизация марча (150–350 м на шаг), а не форма.

**Изменения (`VolumetricClouds.shader`):**
- форма возвращена к billow (`abs(Perlin)`, T-CLOUD60); сохранены: удаление
  сэмпла 0.004, отсутствие заливки на дистанции, per-cell seed;
- `StormRayHit()` → штормовые лучи марчатся `min(RaymarchSteps·2, 96)`
  шагами, обычные облака не дорожают;
- `CloudStepJitter`: на дистанции минимум 0.35 вместо 0.5.

**Детали:** `docs/world/CLOUD_system/3.5/STORM_FBM_T-CLOUD62.md`, раздел 8.

## 2026-12-07 (T-CLOUD65: шторм появляется ростом геометрии)

**Задача:** шторм появлялся «тыком» — пусто и сразу готовое облако.

**Причина:** непрозрачность ~ `exp(-density * path * 0.014)`. На столбе 4 км
90 % непрозрачности достигается уже при `intensity ≈ 0.027`, то есть весь фейд
по плотности занимает ~0.3 с из 8.

**Изменения (`StormCellDirector`):**
- `StormCell.TargetRadius/TargetBottomY/TargetTopY/Growth01`; `ApplyGrowth()`
  растит рендерящиеся радиус и высоту столба от `SpawnStartScale` до полного;
- новые поля `SpawnStartScale` (0.07), `SpawnGrowTime` (16 с),
  `InitialSpawnStagger` (7 с); `FadeInTime` — резерв;
- плотность идёт вместе с ростом, молнии — только с `Growth01 > 0.6`,
  тряска — от текущего радиуса, затухание — обратное сжатие;
- `ApplyRebaseTranslation` двигает и целевые высоты.

**Детали:** `docs/world/CLOUD_system/3.5/STORM_SPAWN_T-CLOUD65.md`


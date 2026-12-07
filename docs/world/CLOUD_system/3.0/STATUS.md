# CLOUD_system 3.0 — Итоговый статус

**Дата:** 2026-12-04
**Версия:** 3.0 → 4.0 (поэтапная интеграция cloudscape)
**Статус:** 🟡 T-CLOUD55c: в объёмном проходе (единственные видимые облака — `ProjectC_URP_Renderer.asset`, слой сфер `CloudManager` выключен, veil ниже) усилено самозатенение `exp(-τ·0.16)`, ambient стал холодным `0.26`, солнце тёплым, ramp-ы слоёв углублены, `ColorIntensity 5 → 3`. T-CLOUD54 сделал джиттер стабильности полностью статическим. Профиль для ручной приёмки: half-res, тени 512² × 24, displacement 40. Визуал, F8/F9 и время GPU ожидают проверки пользователем; предыдущие этапы ниже — история.

> **T-CLOUD60 (2026-12-07):** шторма вынесены из «тестового» режима —
> автоспавн вокруг игрока, keep-out от рынков, процедурные молнии, вспышка в
> облаке и тряска корабля игрока. Детали:
> [`../3.5/STORM_REFACTOR_T-CLOUD60.md`](../3.5/STORM_REFACTOR_T-CLOUD60.md).

---

## Архитектура (кратко)

Один volumetric raymarch-рендерер (`VolumetricClouds.shader` + `RenderFeature`) на весь мир.
4 слоя облаков с цветовыми рампами день/закат + штормовые ячейки + интерактивный displacement.

```
CloudDensity(worldPos) =
    Σ(layer × HeightProfile × LayerNoiseShape × CoverageNoise × ColorRamp)
    (реализация в коде: GhibliRamp)
  - LocalDensity (корабельный след)
  + StormDensity(originalPos)  ← шторм immune к displacement
```

---

## Фаза 1 — Визуальное ядро ✅ ЗАВЕРШЕНО

| Подфаза | Суть | Статус |
|---|---|---|
| 1.1 | HLSL-порт CloudMath.cs → `CloudNoise.hlsl`, `CloudCommon.hlsl` | ✅ |
| 1.2 | Бейк 128³ 3D-текстуры (`CloudNoise3D.asset`) | ✅ |
| 1.3 | `VolumetricCloudsRenderFeature` + `VolumetricClouds.shader` | ✅ |
| 1.4 | Height profile, coverage, wind (`_WindOffset` из WindManager) | ✅ |
| 1.5 | Light marching (6 шагов), HG, multi-scatter, цветовые рампы | ✅ |
| 1.6 | Half-res, depth-aware upscale, temporal reprojection | 🟡 Half-res и Composite (T-CLOUD47) и temporal History с neighborhood clamp (T-CLOUD48) реализованы; приёмка и F8/F9 NOT RUN |
| 1.7 | `CloudPerfMonitor` | 🟡 Инструмент есть; подтверждённых GPU-замеров cloud-pass нет |
| v4.1 | T-CLOUD43: dual-HG, 3-член Beer–Lambert, powder, crease | ✅ Пользователь: «визуально лучше»; F8/F9 не подтверждены |
| v4.2 | T-CLOUD44: coverage-дом, перистый низ, разделение шума слоёв | 🟡 Код и импорт готовы; визуальная приёмка NOT RUN |
| v4.3 | T-CLOUD45: mid→fine эрозия, early-out, remap края | 🟡 Компиляция 0 errors; визуальная приёмка и F8/F9 NOT RUN |
| v4.4 | T-CLOUD46: mip-chain, footprint LOD, статический IGN | ✅ Пользователь: «оставляем»; F8/F9 не подтверждены |
| v4.5 | T-CLOUD47: half-res RGBA16F + depth-aware Composite | 🟡 Компиляция и шейдер 0 errors; приёмка, F8/F9 и GPU-замеры NOT RUN |
| v4.6 | T-CLOUD48: temporal History — ping-pong, репроекция prevVP, 3×3 clamp, сброс при ребейзе/телепорте | 🟡 Компиляция и шейдер 0 errors; приёмка, F8/F9 и GPU-замеры NOT RUN |
| v4.7 | T-CLOUD49: sun-space карта пропускания, self-shadowing слоёв, лучи; FO-safe (пересчёт каждый кадр) | 🟡 Компиляция и шейдер 0 errors; приёмка, F8/F9 и GPU-замеры NOT RUN |
| v4.8 | T-CLOUD50: displacement — компенсация CenterDelta + trilinear advection, сброс буфера при ребейзе | 🟡 Компиляция 0 errors; приёмка и F8/F9 NOT RUN |
| v4.9 | T-CLOUD51: MaxDisplacement=4 против runaway-накопления; FollowTarget только у игрока | 🟡 Компиляция 0 errors; приёмка и F8/F9 NOT RUN |
| v4.10 | T-CLOUD53: адаптивный джиттер стабильности, затухание на длинных лучах, допуск истории по дистанции | 🟡 Компиляция 0 errors, шейдер 24/24; визуал NOT RUN |
| v4.11 | T-CLOUD54: полностью статический джиттер, без покадровой фазы | 🟡 Компиляция 0 errors, шейдер 24/24; визуал NOT RUN |
| v4.12 | T-CLOUD55: мягкое многократное рассеяние, прохладный ambient, вертикальный градиент альбедо | 🟡 Компиляция 0 errors, шейдер 24/24; визуал NOT RUN |
| v4.12b | T-CLOUD55: `CloudSphere` для ближних сфер `Lower` (градиент, wrapped-свет, rim, шум) | 🟡 Компиляция 0 errors, 2/2 прохода; визуал NOT RUN |
| FO | T-FO09T: authored→runtime высоты облаков/штормов на сервере и клиенте | 🟡 Компиляция 0 errors; F8/F9 NOT RUN |

**Итог:** 4-слойный raymarch. `HalfResRender`, `DepthAwareUpscale`, `TemporalReprojection` и `CloudShadowsV4` доступны для независимого сравнения. Карта теней пересчитывается для активного дневного освещения; это не тень на геометрии мира. Текущие параметры и приёмка — в [T-CLOUD52](../../../dev/T-CLOUD52_CLOUD_RECONSTRUCTION.md); утверждения об ускорении в миллисекундах без GPU-замера нет.

---

## Фаза 2 — Интерактивность ✅ ЗАВЕРШЕНО

| Подфаза | Суть | Статус |
|---|---|---|
| 2.1 | `LocalDensityBuffer` — 96³ тор-окно, ping-pong compute | ✅ |
| 2.2 | SplatDensity API + displacement (корабельный след) | ✅ |
| 2.3 | Конденсационные следы (Contrail VFX) | 🟡 VFX требует ручной настройки. C# готов. |
| 2.4 | Штормовые ячейки (форма + цвет) | ✅ Готово |
| 2.4 VFX | Молнии в грозовых ячейках | ✅ T-CLOUD60 (процедурные болты + flash; ручная приёмка) |
| 2.5 | Мезий-харвест | 🔜 v3.5 |
| 2.6 | Перф-замеры | ✅ `CloudPerfMonitor` |

### Displacement (2.1–2.2)
- Корабль расталкивает обычные облака через `LocalDensityBuffer` в режиме Displacement
- Штормовые облака **иммунны** к displacement (T-CLOUD41) — не продавливаются насквозь
- `LocalDensityBuffer` — singleton на сцене, compute-based, 96³

### Конденсационные следы (2.3)
- `ShipContrailVfx.cs` — контроллер на каждом корабле (2 скрипта нужно добавить)
- `Contrail.vfx` — VFX Graph, требует ручной доводки
- 🔜 Доработка в v3.5

### Штормовые ячейки (2.4)
- `StormCellDirector` — singleton, управляет ячейками
- Автоспавн: вокруг игрока (4–9 км), до 3 ячеек, lifetime + fade, дрейф по ветру
- Поселения: keep-out по `MarketZoneRegistry`, ячейки расталкиваются при дрейфе
- Тряска: `SampleTurbulence01` внутри столба, только корабль игрока
- Форма: procedural `abs(Perlin3D)` FBM — organические кластеры, не цилиндры
- Параметры тюнинга: шум, warp, контраст, anti-banding, vertical peak, anvil, twist
- Сохранение/загрузка параметров через EditorPrefs
- Кастомный инспектор с кнопками Regenerate / Respawn / Save / Apply
- ✅ Молнии: `StormLightningVfx` рисует процедурный канал + ветки, свет и flash в облаке

---

## Фаза 3 — Интеграция в мир

| Подфаза | Суть | Статус |
|---|---|---|
| 3.1 | Облачное море как пол | 🔜 v3.5 |
| 3.2 | Завеса как нижняя граница | 🔜 v3.5 |
| 3.3 | Погодные ячейки от сервера | 🟡 C# готов (StormCellDirector). Серверная часть → v3.5 |
| 3.4 | Сетевые shared-возмущения | 🔜 v3.5 |
| 3.5 | Выпиливание старых Veil-рендереров | 🔜 v3.5 |
| 3.6 | Перф-аудит полного кадра | 🔜 v3.5 |

### Погодные ячейки (3.3)
- `StormCellDirector` — источник ячеек (в тесте: спавн у игрока)
- В будущем: `WeatherCellManager` будет создавать ячейки случайно в мировой зоне 0–79999
- Отдельные настройки для грозовых (anti-banding, vertical noise, warp)
- 🔜 Серверное управление → v3.5

---

## Что НЕ ТРОГАЕМ (старая система)

- `StormController.cs` / `ServerStormManager.cs` / `StormCloudGenerator.cs` — мёртвый код, не используется
- `VeilSystem`, `HorizonVeilRenderer`, `VeilRaymarchBlit` — старая система v1.5, оставлена выключенной
- Старые облачные префабы — не выпиливаются

---

## Ключевые файлы

| Файл | Роль |
|---|---|
| `VolumetricClouds.shader` | Основной реймарч-шейдер (+ StormDensity) |
| `CloudNoise.hlsl` | Perlin3D, Fbm, Worley3D, InvertedWorley |
| `CloudCommon.hlsl` | HeightProfile, HG, ColorRamp (реализация `GhibliRamp`), RaySlabIntersection |
| `BakeCloudNoise.compute` | Бейк 128³ текстуры |
| `VolumetricCloudsRenderFeature.cs` | URP RenderGraph feature |
| `LocalDensityBuffer.cs` | Интерактивный 3D-буфер плотности |
| `StormCellDirector.cs` | Управление штормовыми ячейками |
| `StormCellDirectorEditor.cs` | Кастомный инспектор |
| `StormLightningVfx.cs` | VFX-транслятор молний |
| `ShipContrailVfx.cs` | Контроллер конденсационных следов |
| `WindManager.cs` | Ветер (используется всеми) |
| `CloudPerfMonitor.cs` | Мониторинг перформанса |

---

## Коммиты (хронология)

| Коммит | Тикет | Суть |
|---|---|---|
| `fbc91eea` | T-CLOUD39 | Procedural storm form + runtime save/load + anti-banding |
| `c1284e85` | T-CLOUD40 | Anti-banding tuning params (vertical noise/warp) |
| `4cc74700` | T-CLOUD41 | Storm clouds immune to ship displacement |

*Более ранние коммиты: см. `ITERATIONS.md`*

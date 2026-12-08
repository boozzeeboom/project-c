# T-SNOW01/02 — процедурный снег, накопление и перекрытия

> Статус: реализовано, compile-check пройден, визуальная проверка — за пользователем (Play Mode не запускается агентом).
> Сцена: `Assets/_Project/Scenes/BootstrapScene.unity` → рантайм грузит `WorldScene_0_0`; новых сцен не добавлялось.

## 1. Что сделано

Снег — **один экранный проход** поверх непрозрачной геометрии, который получает данные из `ServerWeatherController`:

- температура ниже `0 °C` — снег накапливается; чем ниже, тем больше покрытие;
- температура `>= 0 °C` — цель покрытия `0`, снег тает;
- календарь даёт сезонный коэффициент удержания (зимой снег держится дольше, летом тает охотнее);
- снег **не ложится под крышами, навесами и в помещениях**: карта перекрытий строится по коллайдерам (`T-SNOW02`);
- при нулевом покрытии Renderer Feature **не ставит проход вообще** — цена в тёплое время нулевая;
- систему можно выключить на трёх уровнях: ассет настроек, Renderer Feature, рантайм-флаг.

Новых сцен, дублей сцен и правок YAML сцен нет. `ProjectC_URP_Renderer.asset` изменён через Editor API установщиком.

## 2. Почему экранный проход, а не шейдер на каждом материале

Ресерч (декабрь 2026) показывает четыре живых подхода:

| Подход | Примеры | Плюсы | Минусы |
|---|---|---|---|
| Слой снега в материале / Shader Graph | [ZLZ Surface Accumulation](https://zlz-studio.github.io/env/shader/snow-accumulation/), [orels Snow Coverage](https://shaders.orels.sh/docs/special/snow-coverage), [PowerLit](https://github.com/redcool/PowerLit) | Лучший контакт с поверхностью, нормали, edge noise, при желании тесселяция и настоящие сугробы | Нужно вставить узел/функцию во все материалы; в проекте 24+ Shader Graph-материала и кастомный террейн; высокая стоимость внедрения |
| Screen-space по depth + normals | [The Knights of U](https://theknightsofu.com/make-it-snow-fast-screen-space-snow-shader/), [Real Snow](https://assetstore-fallback.unity.com/packages/vfx/shaders/fullscreen-camera-effects/real-snow-screen-space-snow-blizzard-snow-cover-frost-on-the-len-405834) | Один проход, не трогает материалы, работает на всей сцене сразу; дёшево; легко выключить | Нет геометрических сугробов; сам по себе не знает про крыши/интерьеры; только видимые пиксели |
| Deferred G-buffer | [Kronnect Global Snow URP](https://kronnect.com/docs/global-snow-urp/introduction/) | Лучшее качество/цена в deferred, occlusion по top-down depth, footprints | Требует **Deferred**; проект сейчас **Forward+** (`m_RenderingMode: 2`), переход — отдельная большая задача |
| Top-down depth / snow shell | Kronnect, Real Snow | Учёт крыш, навесов, мостов; настоящая «экспозиция небу» | Дополнительный проход по сцене сверху; сложнее и дороже для MMO-мира |

Проект уже платит за **DepthNormals-препасс**: его запрашивает `EdgeDetectionRenderFeature` (`ConfigureInput(Depth | Normal)`). Поэтому экранный снег **не добавляет новый препасс**, а переиспользует уже готовые `_CameraDepthTexture` и `_CameraNormalsTexture`. Это лучший вариант «максимально не нагружающий систему» для текущего Forward+ рендерера.

Unity 6 / URP 17 поддерживают такой проход через Render Graph: `ConfigureInput`, `AddCopyPass`, `AddRasterRenderPass` — тот же паттерн, что уже используется в `DistantFocusRenderFeature` и `EdgeDetectionRenderFeature`. См. [Unity Full Screen Pass Renderer Feature](https://docs.unity.com/en-us/engine/6000.6/manual/post-processing-and-full-screen-effects/urp/custom-post-processing/renderer-feature-full-screen-pass) и [URP Render Graph sample](https://github.com/Unity-Technologies/Graphics/blob/master/Packages/com.unity.render-pipelines.universal/Samples~/URPRenderGraphSamples/OutputTexture/OutputTextureRendererFeature.cs).

## 3. Архитектура

```
ServerWeatherController (температура + календарь)
        │  события / polling
        ▼
SnowAccumulationController  (10 Гц: цель, сглаживание, сезон, ветер, FO-origin)
        │  Shader.SetGlobal*
        ▼
SnowOverlayRenderFeature  (URP Render Graph, AfterRenderingOpaques)
        │  один fullscreen-проход
        ▼
SnowOverlay.shader  (depth + normals + noise + occlusion → цвет)
        ▲
SnowOcclusionMap  (редкие raycast-пробы сверху → RFloat-высоты + Rect)
```

### Файлы

| Файл | Назначение |
|---|---|
| `Assets/_Project/Scripts/World/Snow/SnowSettings.cs` | Ассет настроек: пороги, скорости, цвета, выключатели |
| `Assets/_Project/Scripts/World/Snow/SnowShaderIds.cs` | Единые `Shader.PropertyToID` |
| `Assets/_Project/Scripts/World/Snow/SnowAccumulationController.cs` | Рантайм-контроллер, авто-бутстрап, данные календаря/температуры/ветра/FO |
| `Assets/_Project/Scripts/World/Snow/SnowOcclusionMap.cs` | Высотная карта перекрытий по коллайдерам, постепенное построение по бюджету мс |
| `Assets/_Project/Scripts/Rendering/SnowOverlayRenderFeature.cs` | URP Renderer Feature и Render Graph-проход |
| `Assets/_Project/Shaders/Snow/SnowOverlay.shader` | `Hidden/ProjectC/SnowOverlay` |
| `Assets/_Project/Editor/Snow/SnowSystemInstaller.cs` | Установка/починка фичи, меню, проверка шейдера |
| `Assets/_Project/Resources/ProjectC/Snow/SnowSettings.asset` | Боевые настройки (Resources, подхватываются в билде) |

## 4. Как считается снег

### 4.1 Температура → target

В `SnowAccumulationController`:

```
if (temperature >= freezePointC) target = 0
cold     = InverseLerp(freezePointC, freezePointC - fullCoverageSpanC, temperature)
seasonal = 0.55..1.0 по месяцу (зима = 1, лето = 0.55)
target   = cold * maxCoverage * Lerp(1, seasonal, calendarInfluence)
```

При `-10 °C` и `fullCoverageSpanC = 10` получается `cold = 1`, target ≈ `maxCoverage` с сезонной поправкой. При `+1 °C` target = 0.

Сглаживание:

- накопление — `accumulationSeconds` (по умолчанию 90 с до максимума);
- таяние — `meltSeconds` (45 с), ускоряется при температуре выше нуля (до ×8);
- при первом валидном чтении температуры покрытие **сразу** равно target — мир не начинает зиму с чистых крыш.

### 4.2 Нормаль → маска

Шейдер берёт мировую нормаль из `_CameraNormalsTexture`:

```
threshold = Lerp(flatThreshold, steepThreshold, coverage)
mask      = SmoothStep(threshold, threshold + edgeSoftness, normal.y)
```

- при малом покрытии снег ложится только на почти горизонтальные поверхности (`flatThreshold ≈ 0.88`);
- при полном — залезает на склоны и крыши (`steepThreshold ≈ 0.45`);
- шум сдвигает порог, поэтому граница не идеально ровная.

### 4.3 Сугробы и ветер

- `SnowAccumulationController` один раз генерирует 256×256 тайлящуюся fBm-текстуру шума (без ассета и без импорта);
- шейдер сэмплит её по мировым XZ: `(worldPos.xz - noiseOrigin.xz) * driftScale`;
- шум даёт пятна/проплешины (`patchMask`) и лёгкий рельеф через `ddx/ddy` — снег выглядит бугристым, а не плоской заливкой;
- направление ветра из `WindManager` сдвигает UV и чуть опускает порог на подветренной стороне.

### 4.4 Цвет и свет

Экранный проход не знает альбедо материала, поэтому сохраняет освещение исходного пикселя:

```
snowColor = snowColorBase * Lerp(0.58, 1.12, luminance(base))
          + shadowTint в тенях
          * relief
          + sparkle
result    = Lerp(base, snowColor, mask * blendStrength)
```

Это дёшево и не ломает ночь/закат: снег темнеет вместе со сценой, а не светится сам.

### 4.5 Перекрытия: крыши, навесы, интерьеры (T-SNOW02)

Проверка «есть ли что-то над поверхностью» сделана **без второго рендера**: по коллайдерам
строится маленькая высотная карта.

1. Вокруг камеры берётся окно `occlusionWindowMeters` (по умолчанию 640 м).
2. По сетке `occlusionResolution` (по умолчанию 128 → ~5 м на ячейку) сверху вниз бьются
   `Physics.Raycast` (старт `camera.y + 800`, длина 1600 м, триггеры игнорируются).
3. В `R16`-текстуру пишется нормализованная высота первой (верхней) поверхности:
   `(y - minY) / 1600`, где `minY = camera.y - 800`; лучи, не попавшие ни во что,
   пишут 0 («нет перекрытия», высота ниже любой поверхности). Точность ≈ 2.4 см.
4. Шейдер сэмплит карту по мировым XZ и сравнивает высоту перекрытия с `worldPos.y`:

```
covered = occluderY - worldPos.y
blocked = smoothstep(occlusionBias, occlusionBias + 0.75, covered)
snowMask *= 1 - blocked * occlusionStrength * edgeFade
```

Так пол под крышей, улица под мостом/аркой, интерьер дома и место под навесом получают
`blocked ≈ 1`, а сама крыша (её верх) и открытая земля — `blocked ≈ 0`.

Стоимость:

- **в шейдере** — 1 сэмпл `RFloat`-текстуры на пиксель и несколько арифметических операций;
- **на CPU** — только при снеге и только когда камера сместилась на `occlusionMoveThresholdMeters`
  (80 м по умолчанию). 16 384 луча размазаны по бюджету `occlusionRayBudgetMs` (1 мс/кадр),
  без однокадрового пика; в тёплую погоду карта не строится вообще;
- карта живёт в `R16` 128² — 32 КБ, без RenderTexture и без второго прохода по сцене;
  R16 с линейной фильтрацией поддерживается на всех target'ах (в отличие от R32F).

Дома PRIMUM уже имеют отдельные коллайдеры (`Assets/_Project/Prefabs/City/Colliders/*`), поэтому
дополнительная разметка не нужна. Если у какого-то объекта нет коллайдера, снег под ним
считаться перекрытым не будет — это осознанный компромисс дешёвого варианта.

Floating Origin: при смене `CumulativeRebaseFrame` карта инвалидируется и строится заново,
иначе старые высоты/окно не соответствовали бы сдвинутому миру.

## 5. Производительность

| Параметр | Значение |
|---|---|
| Когда снега нет (`coverage <= 0.001`) | Renderer Feature не ставит проход; C# только считает target на 10 Гц |
| Когда снег есть | 1 копия цвета + 1 fullscreen-проход |
| Сэмплы на пиксель | color, depth, normals, 2× noise |
| Дополнительный препасс | **нет**: DepthNormals уже нужен Edge Detection |
| CPU | 10 Гц обновление глобалов, 1 тайл-текстура 256² при старте |
| Окклюзия (CPU) | Только при снеге; 16k raycast'ов раз в ~80 м пути, по 1 мс/кадр |
| Окклюзия (GPU) | +1 сэмпл `RFloat`-текстуры на пиксель; +0 проходов |
| Fillrate | ограничен разрешением экрана; на 1080p ≈ 2.07 млн пикселей |

Если в будущем Edge Detection отключат, снег начнёт сам запрашивать DepthNormals — тогда это станет дополнительным препассом. Это отражено в коде (`ConfigureInput(Normal | Depth)`).

## 6. Floating Origin

Шум нельзя сэмплить по абсолютным мировым координатам: после F8/F9 рисунок «прыгнет». Решение:

```
noiseOrigin = GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset
noiseUV     = (worldPos.xz - noiseOrigin.xz) * driftScale
```

При ребейзе и мир, и origin сдвигаются на одну величину — разность остаётся стабильной. Контроллер живёт на `DontDestroyOnLoad`-объекте вне корней сцен и не требует `ApplyRebaseTranslation`.

## 7. Включение и выключение

### Быстро

| Что | Где | Эффект |
|---|---|---|
| `SnowSettings.enabled` | `Resources/ProjectC/Snow/SnowSettings.asset` | Контроллер не создаётся / не обновляет глобалы |
| Галочка «Snow Overlay» (`isActive`) | `ProjectC_URP_Renderer.asset` | Проход не ставится |
| `SnowAccumulationController.SetRuntimeEnabled(false)` | код / консоль / отладка | Мгновенно скрывает снег без перезапуска |
| `debugOverrideCoverage` + `debugCoverage` | `SnowSettings` | Ручное покрытие для проверки визуала без температуры |
| `occlusionEnabled` | `SnowSettings` | Полностью убрать проверку перекрытий (0 raycast'ов, 0 сэмплов) |
| `occlusionStrength = 0` | `SnowSettings` | Оставить карту, но не гасить снег |

Editor-меню:

- `ProjectC/Snow/Install or Repair Snow System` — создать/починить ассет и фичу;
- `ProjectC/Snow/Toggle Snow Feature Active` — включить/выключить Renderer Feature;
- `ProjectC/Snow/Toggle Snow Runtime Enabled` — включить/выключить `SnowSettings.enabled`;
- `ProjectC/Snow/Verify Snow Shader` — импорт и проверка компиляции шейдера.

### Отладка в рантайме

```csharp
SnowAccumulationController.SetCoverageOverride(0.8f); // принудительно 80%
SnowAccumulationController.ClearCoverageOverride();    // вернуть температуру
SnowAccumulationController.SetRuntimeEnabled(false);   // выключить
SnowAccumulationController.SetOcclusionEnabled(false); // игнорировать крыши/интерьеры
```

## 8. Ручная проверка (Play Mode запускает пользователь)

1. Дождаться компиляции, Console → **0 errors**.
2. Открыть `BootstrapScene`, запустить Play Mode.
3. Быстрый визуал без ожидания зимы: в `SnowSettings` включить `debugOverrideCoverage` и выставить `debugCoverage = 0.8`.
4. Проверить зависимость от температуры: выключить override, в `ServerWeatherController` / админке выставить температуру `+10 °C` → снега нет; `-10 °C` → снег накапливается за ~90 с.
5. Проверить крыши/склоны: при `coverage` около 0.3 снег только на горизонтальных поверхностях, при 0.9 — на крышах и пологих склонах.
6. Перекрытия: зайти в дом — на полу снега нет; выйти на улицу — снег снова есть. Проверить место под мостом/аркой/навесом.
7. F8/F9: рисунок снега не должен «прыгать» вместе с миром; карта перекрытий перестроится сама.
8. Профилировать: Frame Debugger → один проход `SnowOverlay`; в тёплую погоду его нет.

## 9. Ограничения v1 и следующий шаг

Осознанно не делалось в этой итерации:

- **Нет геометрических сугробов** (силуэт не меняется). Это экранный слой: пятна, рельефная подсветка и край. Настоящие сугробы — тесселяция/vertex displacement или snow shell на выбранных мешах; это phase 2 и отдельная цена.
- **Окклюзия по коллайдерам, а не по картинке**: перекрытие без коллайдера (декоративный навес, тент, ветка) снег не остановит; коллайдер без видимой геометрии, наоборот, остановит. Для домов PRIMUM это покрыто.
- **Окно 640 м**: за его пределами перекрытия не учитываются (снег рисуется как на открытой поверхности); край окна плавно затухает, чтобы не было видимой границы.
- **Нет per-object exclusion / coverage mask**: нельзя точечно запретить снег на конкретном объекте.
- **Прозрачные объекты не покрываются** — проход стоит до transparents; это обычно желаемое поведение (стёкла, вода).
- **Постоянный снег террейна остаётся**: кастомный `Terrain.shadergraph` уже рисует снег выше `_Snow_Low`; новый слой дополняет его температурным снегом, а не заменяет высотную снеговую линию.

Phase 2 (если понадобится):

1. Top-down depth capture для точной окклюзии по геометрии (без требования коллайдеров) — альтернатива текущей карте по коллайдерам.
2. Тесселяция/vertex displacement для террейна и крупных крыш — настоящие сугробы.
3. `SnowExclusion`-компонент + stencil-маска для интерьеров и техники.
4. Маска покрытия (текстура/вершинный канал) для художников.

## 10. Источники ресерча

- ZLZ Env Shader — Surface Accumulation: https://zlz-studio.github.io/env/shader/snow-accumulation/
- orels shaders — Snow Coverage: https://shaders.orels.sh/docs/special/snow-coverage
- The Knights of U — fast screen-space snow accumulation: https://theknightsofu.com/make-it-snow-fast-screen-space-snow-shader/
- Kronnect — Global Snow (URP), deferred G-buffer + top-down exposure: https://kronnect.com/docs/global-snow-urp/introduction/
- Kronnect FAQ — почему deferred: https://kronnect.com/docs/global-snow-urp/faq/
- PowerLit — material weather FX (`_SNOW_ON`, ApplySnow/MixSnow): https://github.com/redcool/PowerLit
- Real Snow — screen-space cover/drifts/frost: https://assetstore-fallback.unity.com/packages/vfx/shaders/fullscreen-camera-effects/real-snow-screen-space-snow-blizzard-snow-cover-frost-on-the-len-405834
- Instant Interactive Snow URP — one-slider Shader Graph accumulation: https://assetstore.unity.com/packages/vfx/shaders/instant-interactive-snow-urp-392844
- Unity Manual — Full Screen Pass Renderer Feature: https://docs.unity.com/en-us/engine/6000.6/manual/post-processing-and-full-screen-effects/urp/custom-post-processing/renderer-feature-full-screen-pass
- Unity URP Render Graph sample — OutputTextureRendererFeature: https://github.com/Unity-Technologies/Graphics/blob/master/Packages/com.unity.render-pipelines.universal/Samples~/URPRenderGraphSamples/OutputTexture/OutputTextureRendererFeature.cs

## 11. Настройки по умолчанию

| Поле | Значение | Смысл |
|---|---:|---|
| `freezePointC` | 0 | ниже нуля — снег |
| `fullCoverageSpanC` | 10 | при −10 °C покрытие максимальное |
| `maxCoverage` | 0.9 | максимум покрытия |
| `accumulationSeconds` | 90 | скорость накопления |
| `meltSeconds` | 45 | базовое таяние |
| `calendarInfluence` | 0.25 | сила сезонной поправки |
| `occlusionEnabled` | true | проверять перекрытия |
| `occlusionResolution` | 128 | сетка карты перекрытий (RFloat) |
| `occlusionWindowMeters` | 640 | окно карты вокруг камеры |
| `occlusionMoveThresholdMeters` | 80 | перестроение после смещения камеры |
| `occlusionRayBudgetMs` | 1 | бюджет raycast-проб на кадр |
| `occlusionBias` | 1.0 | порог «что-то есть над поверхностью», м |
| `occlusionStrength` | 1.0 | сила гашения снега под перекрытием |
| `occlusionIncludeTerrain` | true | террейн тоже считается перекрытием (пещеры/террасы) |
| `flatThreshold` | 0.88 | порог при малом покрытии |
| `steepThreshold` | 0.45 | порог при полном покрытии |
| `edgeSoftness` | 0.12 | мягкость края |
| `driftStrength` | 0.7 | сила пятен/сугробов |
| `driftScale` | 0.08 | масштаб пятен, 1/м |
| `windInfluence` | 0.35 | влияние ветра |
| `sparkleStrength` | 0.15 | блеск крупинок |
| `blendStrength` | 0.92 | перекрытие исходного цвета |
| `maxDistance` | 900 | дальность затухания |
| `snowColor` | `#E8F0FA` | цвет снега |
| `shadowTint` | `#B8CCEE` | холодный оттенок теней |
| `updateHz` | 10 | частота обновления глобалов |

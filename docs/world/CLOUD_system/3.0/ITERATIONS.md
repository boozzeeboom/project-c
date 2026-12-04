# Итерации Cloud System 3.0 — Changelog

> **Итоговый статус:** `STATUS.md`

---

## T-CLOUD54 — 2026-12-02

Убрана покадровая фаза стабильности полностью: при стоянке она включалась и двигала луч/blue-noise каждый кадр, из-за чего прыгали все облака; в движении фаза уже была выключена. Теперь `CloudStepJitter` статический, `CloudRayUv` не смещает луч, затухание джиттера на длинных лучах и допуски истории по дистанции сохранены. C# — 0 ошибок, шейдер — 24/24. Визуальная проверка в покое и в полёте — NOT RUN.

## T-CLOUD55 — 2026-12-02

Цвет облаков выведен из однотонного белого. Ambient уменьшен с 0.25 до 0.12 и затемнён по глубине и высоте; световой марш получил мягкое многократное рассеяние `exp(-τ * 0.06)` с потолком τ = 40 вместо 9.21, из-за которого плотный слой с `DensityMultiplier = 10` весь получал одинаковую освещённость. Добавлен вертикальный градиент альбедо 0.72–1.0, ambient тонирован прохладным небом, silver lining привязан к видимости солнца. Высоты слоёв и ramp не менялись. Шейдер — 24/24, C# — 0 ошибок; визуальная приёмка — NOT RUN. Детали: `../../../dev/T-CLOUD52_CLOUD_RECONSTRUCTION.md`.

Вторая часть: крупные белые пятна на скриншоте оказались ближним слоем `Lower` (`CloudManager`, 80 сфер 500–1000 м, высоты 800–1800 м) с материалом URP Lit и белым albedo, а не объёмным проходом. Добавлен `CloudSphere.shader` (вертикальный цветовой градиент, wrapped-свет, rim, крупный шум) и назначен `CloudMaterial.mat`. Компиляция — 2/2 прохода. Визуальная приёмка — NOT RUN.

## T-CLOUD53 — 2026-12-02

Исправлено дальнее мерцание при включённом `CloudStableV4`: покадровый джиттер стабильности больше не меняет выборку в полёте. Фаза включается только после четырёх почти неподвижных кадров (не более 0.2 м и 0.03° за кадр), а на лучах длиной 2–10 км амплитуда джиттера плавно уходит в статический blue-noise. История дальних облаков принимает ошибку глубины до 1% дистанции (не менее 250 м) и больший разброс alpha. Компиляция C# — 0 ошибок, шейдер — 24/24 комбинаций. Визуальная приёмка в полёте — NOT RUN.

## T-CLOUD52 — 2026-12-02

В мировом рендерере восстановлена существующая 3D-текстура формы с mip-цепочкой. Покрытие задаётся в мировом XZ, свет направлен к солнцу, цвет и непрозрачность используют одно и то же пропускание. Half-res использует текстуру blue noise URP, глубину реально видимого облака и глубину геометрии для истории и увеличения разрешения. Корабельное поле ограничено локальной областью. Новый профиль для приёмки: half-res включён, displacement 40, тени 512² × 24. Высоты слоёв, игровые коридоры и рабочие сцены не входят в этап. Обоснование и маршрут ручной проверки: `../../../dev/T-CLOUD52_CLOUD_RECONSTRUCTION.md`. Визуальная приёмка, F8/F9 и GPU-замер — NOT RUN.

## T-CLOUD51 — 2026-11-20
**Статус:** реализовано, визуальная приёмка и F8/F9 — NOT RUN.
Продолжение фикса displacement: после T-CLOUD50 мерцание уменьшилось, но у дальнего корабля дрожал весь облачный массив (полэкрана). Две причины. (1) `ApplySplats_Disp` накапливал вектор без ограничения: 16 сплатов конуса каждые 0.1 с при decay 1.5/с давали равновесную амплитуду ~100, а рендерер умножает её на `DisplacementStrength = 150` — сдвиг шумовых координат на километры внутри окна 1920 м. Добавлен предел длины вектора `MaxDisplacement = 4` (настройка `LocalDensityBuffer`, итоговый сдвиг ≤ 4 × DisplacementStrength) с сохранением направления кильватера. (2) `ShipWakeCloudCutter.Start` назначал `LocalDensityBuffer.FollowTarget` первому инициализировавшемуся кораблю, включая NPC; теперь окно перехватывает только корабль с root-тегом `Player`, иначе действует fallback `Camera.main`. Сплаты, релаксация, конус и T-CLOUD50 не изменены. Через anklebreaker MCP подтверждены загрузка новой C#-сборки, Console — 0 errors, чистый хвост `Logs/Editor.log`. Play Mode и визуальная проверка — за пользователем.

## T-CLOUD50 — 2026-11-20
**Статус:** реализовано, визуальная приёмка и F8/F9 — NOT RUN. Пользователь: T-CLOUD47/48/49 «остальное принимаем пока», GPU-замеры отложены.
Фикс мерцания displacement за кораблями (~3 Гц). Корень: тороидальное окно `LocalDensityBuffer` следует за кораблём каждый кадр, но advection-ядра `LocalDensity.compute` не компенсировали сдвиг центра и читали прошлый кадр ближайшим текселем — поле «прилипало» к окну и дёргалось на границах текселей (при ~60 м/с и текселе 20 м ≈ 3 скачка/с). Исправление классическое для snowflow: в оба advection-ядра (Density и Displacement) добавлена компенсация `_CenterDelta = Center_new - Center_old` при выборке прошлого кадра и трилинейная выборка с тороидальным wrap вместо nearest. В `LocalDensityBuffer.Update` вычисляется `_centerDelta` (первый кадр — нулевой); при смене `CumulativeRebaseFrame` (F8/F9/авторебейз) буфер очищается и delta обнуляется, чтобы сдвиг мира не читался как движение окна. Сплаты, релаксация, режимы и CPU-mirror не изменены. Через anklebreaker MCP подтверждены загрузка новой C#-сборки, Console — 0 errors, чистый хвост `Logs/Editor.log`. Play Mode и визуальная проверка — за пользователем.

## T-CLOUD49 — 2026-11-20
**Статус:** реализовано по явному разрешению пользователя («анализируй — реализуй»), визуальная приёмка, F8/F9 и GPU-замеры — NOT RUN.
Седьмой этап Clouds v4 (шаг 7 плана): тени облаков и солнечные лучи. Новый Pass `VolumetricClouds_Shadow` (индекс 4) строит sun-space карту пропускания R16F: для каждого текселя плоскости, перпендикулярной `_SunDirection`, интегрируется базовая плотность облаков (без fine-деталей, `noiseLod=0`) вдоль луча к солнцу, `exp(-opticalDepth * _LightAbsorption * 0.5)` — та же шкала, что у light march. В raymarch прямой солнечный член (и v3, и v4-путь) домножается на `lerp(1, shadowT, ShadowV4Strength)`; ambient и silver не затемняются. Self-shadowing слоёв + пространственная вариация видимости солнца дают лучи между облаками без отдельного god-ray прохода. Геометрия мира не затемняется. Настройки: `CloudShadowsV4 = true`, `ShadowMapResolution = 1024`, `ShadowAreaSize = 8192`, `ShadowMarchSteps = 48`, `ShadowV4Strength = 0.65`; тени активны только при `_SunDirection.y > 0.02` (та же конвенция, что light march). **FO-контракт:** sun-space базис строится от текущей rebased-позиции камеры каждый кадр с тексельным снэпом центра; карта пересчитывается каждый кадр и не имеет истории — F8/F9/авторебейз безопасны по построению, отдельный аналог `ShiftStormCells()` не требуется. Temporal T-CLOUD48 работает поверх уже затенённого цвета, конфликтов нет. Через anklebreaker MCP подтверждены загрузка новой C#-сборки, Console — 0 errors, `ShaderHasError = false`, чистый хвост `Logs/Editor.log`; `ShadowsV4=True; Res=1024; Area=8192; Steps=48; Strength=0.65`, пользовательские Lighting/Shape/Detail/Stable, HalfRes/DepthAware и Temporal сохранены. `ProjectC_URP_Renderer.asset` не включается в коммит этапа.

## T-CLOUD48 — 2026-11-19
**Статус:** реализовано, визуальная приёмка, F8/F9 и GPU-замеры — NOT RUN.
Шестой этап Clouds v4: временная стабилизация volumetric clouds. Pass `VolumetricClouds_History` перестал быть заглушкой: два history-буфера ping-pong (ARGBHalf, размер как у `cloudRT` — 0.5 при `HalfResRender`) импортируются в RenderGraph; проход репроецирует середину облачного слоя через `_PrevViewProj` в UV прошлого кадра, семплирует историю bilinear, сжимает её 3×3 neighborhood clamp текущего кадра и смешивает `lerp(current, clampedHistory, _TemporalBlend)`. Никакого Catmull-Rom нет — базовый clamp + lerp. Новые настройки: `TemporalBlend = 0.85`, `TemporalTeleportResetDistance = 100`. Обязательные сбросы истории (на кадре сброса `_TemporalBlend` принудительно 0, шейдер не трогает историю): изменение `CumulativeRebaseOffset`/`CumulativeRebaseFrame` (F8, F9, авторебейз), скачок позиции камеры больше `TemporalTeleportResetDistance` (телепорт/респавн), перевыделение history-RT (смена размера/формата экрана), выключенный temporal на прошлом кадре. Порядок важен: сброс выполняется до `ApplyProperties`, иначе кадр после F8 смешался бы со старой матрицей. Composite всегда читает history-write при включённом temporal, иначе `cloudRT`. Через anklebreaker MCP подтверждены загрузка новой C#-сборки, Console — 0 errors, `Shader error = 0` в `Logs/Editor.log`; `Temporal=True; Blend=0.85; TeleportReset=100`, пользовательские Lighting/Shape/Detail/Stable и HalfRes/DepthAware сохранены. `ProjectC_URP_Renderer.asset` не включается в коммит этапа.

## T-CLOUD47 — 2026-11-19
**Статус:** реализовано, визуальная приёмка, F8/F9 и GPU-замеры — NOT RUN.
Пятый этап Clouds v4: raymarch переведён с прямой записи в `colorTarget` на отдельную RGBA16F cloud-текстуру. При `HalfResRender = true` используется масштаб 0.5 по каждой оси, при выключении — full-res через тот же composite для сравнения. Полноразмерный Pass 2 выполняет четырёхточечный bilateral upscale с пространственными весами и относительной eye-depth; при нулевом весе используется ближайший сэмпл. `DepthAwareUpscale = true`, `DepthUpscaleSigma = 0.03`; при отключении depth-aware остаётся обычный bilinear. Footprint T-CLOUD46 учитывает удвоенный угловой размер half-res пикселя. Separate alpha blend сохраняет прежнюю direct-blend модель цвета. Temporal Pass 3 не изменён и остаётся заглушкой. Через anklebreaker MCP подтверждены загрузка новой C#-сборки, Play Mode выключен, Console — 0 errors, `ShaderHasError = false`; параметры сохранены. `ProjectC_URP_Renderer.asset` не включается в коммит этапа.

## T-CLOUD46 — 2026-11-19
**Статус:** принято пользователем — «оставляем»; F8/F9 не подтверждены.
Четвёртый этап Clouds v4: у `CloudNoise3D` включён полный mip-chain; уровень MIP рассчитывается из мирового footprint пикселя и дистанции луча. Mid/fine детали получают согласованные +2/+4 LOD, light march использует тот же footprint без fine. Добавлен статический IGN по экранному пикселю для смещения стартового сэмпла; покадровый golden-ratio jitter намеренно отложен до реализации temporal, чтобы не вносить мерцание. Добавлены `CloudStableV4` и `StableV4Strength = 0.65`. Через anklebreaker MCP выполнены импорт и пересборка текстуры: Play Mode выключен, компиляция завершена, Console — 0 errors; mip 1 размером 64×64 успешно прочитан через GPU copy (4096 пикселей). Текущие Lighting/Shape/Detail настройки не изменялись; `ProjectC_URP_Renderer.asset` не включается в коммит этапа. GPU-замеры — NOT RUN.

## T-CLOUD45 — 2026-11-19
**Статус:** реализовано, визуальная приёмка и F8/F9 — NOT RUN.
Третий этап Clouds v4: двухстадийная mid→fine эрозия существующими GBA-каналами 128³ noise-текстуры, early-out перед fine при плотности ≤0.003 и консервативный remap слабого ореола. Camera/debug лучи получают обе стадии; light march — только mid, без fine и дополнительной резкости. Эрозия применяется к нормированной плотности слоя до `DensityMultiplier`, поэтому сила эффекта не зависит от множителя слоя. StormDensity, LocalDensity, bounds и FO-контракт не изменены. Добавлены `CloudDetailV4` и `DetailV4Strength = 0.55`. Проверено через anklebreaker MCP: Play Mode выключен, компиляция завершена, Console — 0 errors, шейдер найден. Текущая ручная настройка формы пользователя сохранена; `ProjectC_URP_Renderer.asset` не включается в коммит этапа.

## T-FO09T — 2026-11-19
**Статус:** реализовано, runtime и визуальная F8/F9 — NOT RUN.
Исправлен вертикальный Floating Origin для volumetric clouds и штормов. Authored-границы в инспекторе сохраняются без изменений; в raymarch передаются `BottomY/TopY + CumulativeRebaseOffset.y`. Те же runtime-границы используются штормовым шейдером, тестовым спавном, маркерами и gizmos. На втором клиенте `CumulativeRebaseOffset` теперь обновляется из success/rollback broadcast до сдвига локальных участников. Raymarch, LocalDensity и центры ячеек остаются в rebased world space. Проверено через anklebreaker MCP: Play Mode выключен, компиляция завершена, Console — 0 errors. Текущие настройки v4 не изменялись.

## T-CLOUD44 — 2026-11-19
**Статус:** реализовано, визуальная приёмка NOT RUN.
Второй этап Clouds v4: coverage-дом с сужением кверху, перистый низ через переворот только Worley-деталей и постепенное разделение шумовых смещений слоёв. Базовый Perlin, границы слоёв, StormDensity и LocalDensity не изменены. Добавлены `CloudShapeV4` и `ShapeV4Strength = 0.65`; принятое пользователем `LightingV4Strength = 0.70` сохранено. Проверено через anklebreaker MCP: Play Mode выключен, компиляция завершена, Console — 0 errors, параметры и ссылка на шейдер сохранены. Runtime, визуальная проверка, F8/F9 и GPU-замеры — NOT RUN.

## T-CLOUD43 — 2026-11-19
**Статус:** принято пользователем — «визуально лучше стало»; F8/F9 не подтверждены.
Первый этап Clouds v4 по `Fishypants/cloudscape`: двулучевая HG-фаза, трёхчленный Beer–Lambert, powder и crease. Формулы адаптированы к метровой шкале ProjectC и ненормированной HG из `CloudCommon.hlsl`, а не скопированы с километровыми коэффициентами. Добавлены `CloudLightingV4` и `LightingV4Strength` для сравнения с v3 без перезапуска; после ручной настройки сохранено значение 0.70. Проверено через anklebreaker MCP: Play Mode выключен, компиляция завершена, Console — 0 errors, ссылка на `Hidden/ProjectC/VolumetricClouds` сохранена. GPU-замеры — NOT RUN.

## T-CLOUD41 — 2026-08-04
**Коммит:** `4cc74700`  
Штормовые облака иммунны к displacement (корабельный след не продавливает насквозь).

## T-CLOUD40 — 2026-08-04
**Коммит:** `c1284e85`  
Anti-banding: vertical noise/warp параметры. Убран vEnvelope, мягкие fade через StormEdgeSoftness.

## T-CLOUD39 — 2026-08-04
**Коммит:** `fbc91eea`  
Procedural storm form (abs-Perlin FBM вместо texture Worley). EditorPrefs save/load. Кастомный инспектор. Вертикальный шум + warp против слоистости.

## T-CLOUD38 — 2026-08-04
Удаление `_Storm*` из шейдерных Properties → фикс material shadowing. Переписан StormDensity с авто-масштабированием cellSize.

## T-CLOUD37d → T-CLOUD35 — 2026-08-04
StormDensity: cellular FBM, domain warp, color injection. Базовая визуализация штормов.

## T-CLOUD33 → T-CLOUD28 — 2026-08-04
Debug-позиционирование: маркеры, гизмо, поиск игрока по тегу.

## T-CLOUD12 — 2026-08-04
StormCellDirector + переписан StormLightningVfx. Начало фазы 2.4.

## Phase 1–2.3 — 2026-08-02 → 2026-08-04
Визуальное ядро, LocalDensityBuffer, displacement, конденсационные следы.  
*Детали: `IMPLEMENTATION_LOG.md`*

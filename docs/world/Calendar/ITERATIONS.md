# Calendar / TimeManager — Итерации

## Итерация 3 от 2026-12-07 — T-MOON01 rev.2: луна как небесный проход

**Задача:** убрать «белый блин»/засветку ночью, дать луне перекрываться горами
и перестать привязывать её к меню-камере Bootstrap.
**Коммит:** см. `git log --grep T-MOON01`.

**Причины (диагноз):**
- `ResolveCamera()` кэшировал камеру навсегда: до спавна игрока это была
  меню-камера Bootstrap (`far = 1000`), луна ставилась в 850 м от неё, хотя
  экран рисовала камера игрока (`far = 30 000+`);
- `MeshRenderer` в очереди `Geometry` на `0.85·far` рисовался поверх дальних гор;
- яркость 0.9 в LDR (`m_SupportsHDR: 0`) при bloom `threshold 0.32` давала
  гигантский ореол вместо диска.

**Изменения:**
- `Assets/_Project/Scripts/Rendering/MoonSkyRenderFeature.cs` — **создан**:
  проход `AfterRenderingPostProcessing`, рисует `LightMode = MoonSky`;
- `Assets/_Project/Shaders/Moon/MoonLunarPhase.shader` — **переписан**:
  URP HLSL, ручная окклюзия по `_CameraDepthTexture`, альфа `_MoonVisibility`;
- `Assets/_Project/Scripts/Core/DayNight/MoonController.cs` — **изменён**:
  камера перепроверяется каждый кадр (`Billboard.ActiveCamera` → экранная
  игровая → максимальный `far`), передаётся `_MoonVisibility`;
- `Assets/_Project/Settings/ProjectC_URP_Renderer.asset` — **изменён**:
  зарегистрирован `MoonSkyRenderFeature`;
- `Assets/_Project/ScriptableObjects/DayNight/MoonMaterial.mat` — **изменён**:
  параметры пост-проходного диска (rim 0.12/3, brightness 0.95);
- `Assets/_Project/ScriptableObjects/DayNight/Volumes/DayVolumeProfile.asset` —
  **изменён**: bloom threshold 0.18 → 0.52, intensity 0.3 → 0.25;
- `docs/world/Calendar/Day-Night/MOON_SYSTEM.md` — **обновлён** (3.1).

**Проверка:** compile 0 ошибок, шейдер без сообщений; offscreen-рендер
временной камерой: диск 2.86° с терминатором виден, закрывающий куб убирает
его полностью (окклюзия работает). Play Mode — за пользователем.

## Итерация 2 от 2026-12-07 — T-MOON01: луна, календарь и фазы

**Задача:** привести луну к единой небесной модели с солнцем, календарём и фазами.
**Коммит:** см. `git log --grep T-MOON01`.

**Изменения:**
- `Assets/_Project/Scripts/Core/DayNight/MoonController.cs` — **переписан**:
  фаза из `TotalGameDays`, положение = поворот направления на солнце вокруг
  оси суточного вращения, дистанция/масштаб от `camera.farClipPlane`,
  лунный свет по фазе и высоте, публичный API фазы.
- `Assets/_Project/Scripts/Core/DayNight/DayNightController.cs` — **изменён**:
  передаёт `moonVisible` / `moonIntensityMultiplier` в сценовый `MoonController`.
- `Assets/_Project/Shaders/Moon/MoonLunarPhase.shader` — **изменён**:
  терминатор по `_SunDirection`, без fog и без удвоения фазы.
- `docs/world/Calendar/Day-Night/MOON_SYSTEM.md` — **создан**.

## Итерация 1 от 2026-07-27

**Задача:** Реализовать полноценный TimeManager: календарь, персистенция, UI, квестовые триггеры  
**Коммит:** `30fc5dc` — T-TIME01: TimeManager — игровой календарь, персистенция, UI, квестовые триггеры

**Изменения:**
- `Assets/_Project/Scripts/Core/GameTimeData.cs` — **создан** (структура календаря)
- `Assets/_Project/Scripts/Core/ServerWeatherController.cs` — **изменён** (календарь, бродкаст, персистенция)
- `Assets/_Project/Core/WorldEvent.cs` — **изменён** (4 новых WorldEvent типа)
- `Assets/_Project/Scripts/Core/TimePersistence/ITimeRepository.cs` — **создан**
- `Assets/_Project/Scripts/Core/TimePersistence/JsonTimeRepository.cs` — **создан**
- `Assets/_Project/Scripts/UI/Client/CharacterWindow.cs` — **изменён** (time-info-label)
- `Assets/_Project/Quests/Triggers/ConcreteTriggers.cs` — **изменён** (4 календарных триггера)
- `Assets/_Project/Quests/Network/QuestServer.cs` — **изменён** (подписки)
- `docs/world/Calendar/PLAN_TimeManager.md` — **создан** (план)

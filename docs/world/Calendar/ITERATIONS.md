# Calendar / TimeManager — Итерации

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

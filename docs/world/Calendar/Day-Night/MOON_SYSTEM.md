# Луна: небесная дуга, календарь и фазы (T-MOON01)

**Дата:** 2026-12-07
**Статус:** реализовано, компиляция чистая; Play Mode проверяет пользователь
**Файлы:**

| Файл | Роль |
|---|---|
| `Assets/_Project/Scripts/Core/DayNight/MoonController.cs` | положение, фаза, видимость, лунный свет |
| `Assets/_Project/Shaders/Moon/MoonLunarPhase.shader` | терминатор по направлению на солнце, кратеры, rim |
| `Assets/_Project/Scripts/Core/DayNight/DayNightController.cs` | передаёт фазе луны `moonVisible` / `moonIntensityMultiplier` |
| `Assets/_Project/Scenes/BootstrapScene.unity` | объект `Moon` (свет, renderer, материал) |
| `Assets/_Project/ScriptableObjects/DayNight/MoonMaterial.mat` | материал с шейдером `Project C/Moon/MoonLunarPhase` |

---

## 1. Что было сломано

1. **Дуга не совпадала с солнцем.** Луна шла по собственной дуге
   `x=cos, z=sin, y=0.1R+0.8R·sin` и не была связана с положением солнца.
2. **Фаза считалась дважды.** `TotalGameDays` уже содержит дробную часть суток,
   а код прибавлял `TimeOfDay/24` ещё раз.
3. **Шейдер рисовал две фазы за цикл.** В нём было `cos(phase·2π·2)`,
   поэтому визуальная фаза не совпадала с календарём.
4. **Луна была за дальней плоскостью.** Радиус `400 000` при `camera.farClipPlane`
   30 000–120 000 (пресеты дальности) — сферу просто отсекало.
5. **Свет не зависел от фазы.** В новолуние ночью светило так же, как в полнолуние.
6. **`alwaysVisible` перезаписывался каждый кадр** из `DayNightProfile`, причём
   ссылка `moonController` в ассете профиля не может указывать на сценовый объект.

---

## 2. Модель

### 2.1. Время и календарь

Источник — `ServerWeatherController`:

- `TimeOfDay` — часы 0..24;
- `TotalGameDays` — прошедшие игровые дни с дробной частью (`GameTimeData` + `TimeOfDay`).

На клиенте `ServerWeatherController.Instance` может быть `null`, но сам компонент
получает время по RPC. `MoonController` поэтому ищет компонент в сцене
(`FindAnyObjectByType`, включая выключенные), а не полагается только на singleton.

Фаза в начале календаря задаётся полем `moonPhaseAtCalendarEpoch`:

```text
phase01 = Repeat(TotalGameDays / lunarCycleGameDays + moonPhaseAtCalendarEpoch, 1)
```

- `lunarCycleGameDays = 29.5` — синодический месяц;
- `moonPhaseAtCalendarEpoch = 0.5` — в ночь с 1-го дня календаря полная луна;
- `0` — новолуние, `0.25` — первая четверть, `0.5` — полнолуние, `0.75` — последняя.

### 2.2. Положение на небе

Солнце задаёт большую окружность неба той же формулой, что и `DayNightController`
(восход 6:00, закат 20:00, рысканье `-30°`). Направление **на** солнце:

```text
sunDir(hour) = -Quaternion.Euler(SunPitch(hour), skyYawDegrees, 0) * forward
```

Ночью `SunPitch` продолжает дугу под горизонт, а не зажимается на 180°.

Ось суточного вращения неба:

```text
dailyAxis = Quaternion.Euler(0, skyYawDegrees, 0) * right
```

Луна — это направление на солнце, повёрнутое на угол фазы:

```text
moonDir = Quaternion.AngleAxis(-phase01 * 360, dailyAxis) * sunDir
```

Знак минус выбран так, чтобы первая четверть кульминировала на закате,
а последняя — на рассвете.

Следствия (проверено расчётом в редакторе):

| Фаза | Восход | Кульминация | Закат |
|---|---|---|---|
| 0.00 новолуние | вместе с солнцем | вместе с солнцем | вместе с солнцем |
| 0.25 первая четверть | ~13:00 | 20:00 | ~03:00 |
| 0.50 полнолуние | 20:00 | 00:00 | 06:00 |
| 0.75 последняя четверть | ~00:00 | 06:00 | ~13:00 |

### 2.3. Фаза на диске

Угол между `moonDir` и `sunDir` равен фазовому углу, поэтому доля
освещённого диска:

```text
illuminated = (1 - dot(moonDir, sunDir)) / 2
```

`MoonController` передаёт в материал `_SunDirection`, `_MoonPhase`, `_LitFraction`
через `MaterialPropertyBlock` (ассет материала не мутируется).

Шейдер **не рисует** маску фазы по UV. Он считает терминатор по мировым нормалям:

```hlsl
litMask = smoothstep(-0.06, 0.06, dot(normalize(worldNormal), normalize(_SunDirection.xyz)))
```

Поэтому фаза на диске всегда совпадает с реальным положением луны относительно солнца,
и её не нужно подгонять поворотами объекта.

---

## 3. Размер и дальняя плоскость

Старый радиус 400 000 был дальше `camera.farClipPlane` (30 000–120 000),
поэтому в Play Mode луна не рисовалась.

Теперь расстояние — доля дальней плоскости, как у купола звёзд:

```text
distance = camera.farClipPlane * moonDistanceFactor   // 0.85
diameter = 2 * distance * tan(moonAngularDiameterDegrees / 2)
```

- `moonDistanceFactor = 0.85` — сфера всегда ближе far plane;
- `moonAngularDiameterDegrees = 2.86` — прежний видимый размер
  (`20 000` при радиусе `400 000`);
- масштаб пересчитывается при смене пресета дальности, поэтому угловой размер стабилен;
- луна ставится относительно камеры и не кэширует мировые координаты — Floating Origin её не ломает;
- объект ориентирован локальной +Z на камеру (tidally locked), кратеры не «плывут».

Позиция считается от **камеры игрока**, а не просто от `Camera.main`: в Bootstrap есть
вторая камера с тегом `MainCamera`, и `Camera.main` мог вернуть её. `MoonController`
сначала берёт `Billboard.ActiveCamera` (её выставляет `SpringArmCamera.InitializeCamera`),
затем `Camera.main`, затем первую активную игровую камеру.

Материал больше не применяет fog: небесное тело не должно растворяться
в атмосферном тумане на 25 км.

---

## 4. Видимость и свет

Видимость складывается из трёх множителей:

1. **Темнота** — `smoothstep` по высоте солнца: 0 при +8°, 1 при -6°. Связана с реальной дугой, а не с жёстким «21:00».
2. **Горизонт луны** — плавное появление от -0.02 до 0.12 по `moonDir.y`.
3. **Фаза суток** — `TimeOfDayPhase.moonVisible`; `DayNightController` передаёт её через `SetPhaseMoonState`.

`forceVisible` — только отладочный флаг, чтобы посмотреть луну днём или под горизонтом.
В сцене он не включён.

Лунный свет:

```text
intensity = moonLightIntensity * phaseMultiplier * darkness * horizon * illuminated
```

Направление света — от луны к наблюдателю (`-moonDir`). В новолуние интенсивность
стремится к нулю, в полнолуние — к `moonLightIntensity` (0.4).

---

## 5. Интеграция с DayNightController

`DayNightProfile.moonController` — ссылка в ScriptableObject, а луна лежит в сцене,
поэтому эта ссылка всегда `null`. `DayNightController` теперь:

1. берёт `moonController` из профиля, если он есть (для префабов/тестов);
2. иначе один раз ищет `MoonController` в сцене (с троттлингом раз в 2 секунды);
3. каждый кадр вызывает `SetPhaseMoonState(_currentPhase.moonVisible, _currentPhase.moonIntensityMultiplier)`.

Поле `alwaysVisible` удалено: оно больше не перезаписывается из профиля.

---

## 6. Публичный API

```csharp
MoonPhaseNormalized   // 0..1
MoonAgeDays           // дни от новолуния
IlluminatedFraction   // 0..1
MoonAltitudeDegrees
MoonAzimuthDegrees
MoonDirection
SunDirection
IsAboveHorizon
PhaseAllowsMoon
MoonPhaseName         // "Новолуние", "Первая четверть", ...

SetPhaseMoonState(bool visible, float intensityMultiplier)
MoonController.ComputeSunDirection(float hour, float yawDegrees) // static
```

Этого достаточно для календарного UI, админки и квестовых условий
(например, «дождаться полнолуния»).

---

## 7. Что осталось в сцене / ассетах

Сцена `BootstrapScene.unity` не требует ручной перенастройки:

- `Moon` уже содержит `Light`, `MeshRenderer`, `MoonController`, `GlobalSceneSourceMarker`;
- `moonLight` и `moonMeshRenderer` назначены;
- `moonMaterial` указывает на `MoonMaterial.mat`;
- старые сериализованные поля (`moonOrbitRadius`, `selfRotation*`, `alwaysVisible`)
  игнорируются и будут удалены Unity при следующем сохранении сцены.

Новые поля используют значения по умолчанию из скрипта.

---

## 8. Проверка

**Compile:** `check_compile_errors` — 0 ошибок.

**Play Mode (выполняет пользователь):**

1. Открыть `BootstrapScene` + `WorldScene_0_0`, запустить Play.
2. Админкой/`DayNightController` поставить 21:00–23:00.
3. Ожидание: полная луна высоко в небе, свет мягкий, терминатор полный.
4. Поставить 12:00 — луна скрыта (солнце высоко).
5. Поставить 20:00 — полная луна на восточном горизонте, на закате.
6. Поставить 06:00 — полная луна на западном горизонте, на рассвете.
7. Прокрутить календарь на ~7 дней вперёд — фаза должна смениться на четверть,
   а время кульминации сместиться к закату/рассвету.

Быстрая математическая проверка без Play Mode (execute_code):

```text
h=0  ph=0.50 alt=+72°  lit=1.00
h=20 ph=0.50 alt=  0°  lit=1.00
h=6  ph=0.50 alt=  0°  lit=1.00
h=20 ph=0.25 alt=+90°  lit=0.50
h=6  ph=0.75 alt=+90°  lit=0.50
```

**Если луна пропадает в игре:** в Play Mode выделить `Moon`, открыть меню компонента
`MoonController` → `Log Moon State`. В консоль выводится фаза, высота, азимут,
имя камеры, её far/pitch и включён ли renderer. Если `alt` положительный и moon
в пределах кадра, а renderer включён — значит, его перекрывает геометрия/облака/шторм;
если `alt` низкий — луна просто у горизонта.

---

## 9. Ограничения

- Модель не учитывает наклон лунной орбиты (~5°) и либрацию; для визуального прототипа это не нужно.
- Затмения не моделируются: новолуние/полнолуние не проверяют пересечение с плоскостью эклиптики.
- На клиентах время берётся из компонента `ServerWeatherController`, обновляемого RPC.
  Если синхронизация времени на клиенте сломается, луна замрёт вместе с `DayNightController` —
  это общая проблема календаря, а не луны.

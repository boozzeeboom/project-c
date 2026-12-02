# ShipController Custom Editor

> Created: 2026-Q2  
> File: `Assets/_Project/Scripts/Player/Editor/ShipControllerEditor.cs`  
> Pattern: `NpcShipControllerEditor`

## Purpose

Groups ~45 `[SerializeField]` fields of `ShipController` into 8 logical foldout sections, replacing the flat default inspector. Also adds a **Runtime Info** panel visible only in Play Mode.

## Foldout Sections

| # | Section | Default | Fields |
|---|---------|---------|--------|
| 1 | 🚀 Flight & Movement | open | `shipFlightClass`, `_handlingTimeOverride`, `thrustForce` (Н или ввод через «Полный газ, м/с²»), `maxSpeed`, `_yawRateDegPerSecond`, `pitchForce` (модуль C/V), `verticalForce` (Н), `antiGravity` |
| 2 | 🔄 Smoothing | closed | `yawSmoothTime`, `pitchSmoothTime`, `liftSmoothTime`, `thrustSmoothTime`, `yawDecayTime`, `pitchDecayTime` |
| 3 | ⚖️ Physics & Mass | closed | `massMultiplier`, `massLight`..`massHeavyII`, `shipConstraints`, `linearDrag`, `angularDrag` |
| 4 | 🎯 Stabilization | closed | `autoStabilize`, `pitchStabForce`, `rollStabForce`, `maxPitchAngle` |
| 5 | 🌬️ Wind & Corridors | closed | `corridorSystem`, `windInfluence`, `windExposure`, `windDecayTime`, `_globalWindEnabled`, `_globalWindForceScale`, `_globalWindVerticalFactor` |
| 6 | 📦 Cargo Limits | closed | `baseMaxCargoSlots`, `baseMaxCargoWeight`, `baseMaxCargoVolume`, `baseCargoPenaltyFactor` + info box |
| 7 | 🔧 Modules, Meziy & Fuel | closed | `moduleManager`, `meziyActivator`, `fuelSystem`, `meziyVisual` |
| 8 | 🔑 Identity & Debug | open | `_customDisplayName`, `_keyItemData`, `_debugLog`, `_showLegacyMeziyHud` |

## Как настраивать ход (T-SHIP-FLIGHT01)

1. Выберите класс и оставьте **Handling Time Override = 0** для классового наката. Масса в тоннах показана для проверки, а не для настройки чувствительности. Не уменьшайте её, чтобы облегчить поворот: она нужна палубе и столкновениям.
2. Введите **Полный газ, м/с²**. Это ускорение пустого корабля после раскрутки двигателя, в покое и без ветра. Поле пересчитывает тот же `thrustForce`, а не сохраняет второй источник тяги. При дальнейшей смене массы двигатель сохранит силу в Н.
3. Для более длинного разгона **и** торможения увеличьте **Handling Time Override**; для раннего ограничения скорости уменьшите `maxSpeed`. Сглаживание руля/двигателя теперь не перезаписывается при запуске.
4. **Yaw Rate Deg Per Second = −1** — курс по классу; **0** — отключить; положительное число — свой темп в °/с. `90 / темп` — время поворота на 90° уже раскрутившегося руля. Старые `yawForce` были в Н·м, не переносите их вручную. Активный мезиевый pitch/roll/yaw теперь настраивается в модуле через `meziyTurnRateDegPerSecond`, а `meziyForce` в Н остаётся продольному соплу.

Полный разбор, сравнение корпусов и сценарий ручной проверки: `docs/dev/T-SHIP-FLIGHT01_HELM.md`.

## Runtime Info (Play Mode only)

Appears below all foldouts when `Application.isPlaying == true`. Displays (read-only):

- **Speed**: CurrentSpeed, ForwardSpeedMps, VerticalSpeed
- **Altitude**: transform.position.y
- **State**: FlightClass, EngineRunning, IsDocked, IsHullBroken, PilotCount
- **Cargo**: CargoPenalty, ResolvedCargoClass
- **Corridor**: ActiveCorridor.corridorId, CurrentAltitudeStatus
- **Angles**: AngularVelocity, PitchAngle, RollAngle, YawAngle

## Safety Notes

- Uses `FindProperty(name)` with null-guard — silently skips renamed/removed fields
- `OnValidate()` → `ApplyShipClass()` is **not affected** (editor only changes inspector layout, doesn't touch MonoBehaviour code)
- Follows project convention: `#if UNITY_EDITOR` guard, `SerializedObject` pattern

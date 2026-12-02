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
4. **Руль A/D, °/с** — прямое число скорости разворота. 24 значит «24 градуса в секунду»: разворот на 90° — примерно `90 / 24 = 3,8 с` после раскрутки. Поле в инспекторе всегда показывает фактическое значение; кнопка **Класс** возвращает 24 / 15 / 7 / 2 °/с для Light / Medium / Heavy / HeavyII. Старые `yawForce` были в Н·м; их нельзя переносить сюда числом. Активный мезиевый pitch/roll/yaw настраивается в модуле через `meziyTurnRateDegPerSecond`, а `meziyForce` в Н остаётся продольному соплу.
5. **Сцепление корпуса.** Боковой снос гасится по классу: Light быстро, HeavyII широко. В повороте корпус заносит, но он не летит боком. Это не тормоз: продольная скорость и высота не меняются.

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

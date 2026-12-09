# T-NS-STAB01 — платформенная стабилизация корпуса NPC-кораблей

> **Дата:** 2026-12-09 | **Тикет:** `T-NS-STAB01`
> **Код:** `NpcShipController.cs`, `NpcShipNavLog.cs` (NavCodeTag)
> **Связано с:** DEPART4 (выравнивание на взлёте), DEPART9 (набор к маршруту)

## 1. Симптом

После DEPART9 многие корабли «нарушают платформенную стабилизацию»:
задирают нос до ~45°. Баржи должны идти как платформа лифта — корпус
горизонтален, меняется только yaw.

## 2. Факты из сохранённого замера

`ShipPositions.json` (сохранение 18:24, `savedAtUnix=1796822660`) —
кватернионы всех NPC и их `navMode`:

| Корабль | Режим | pitch | roll |
|---|---|---|---|
| Альбатрос | **Berthing** | **−27.5°** | **−41.8°** |
| все остальные (10+ кораблей) | Cruising / WallFollow | ≈ 0° | ≈ 0° |

То есть наклон появляется именно в `Berthing`, а не в круизе.
Профилер-замеры: `ProfilerCaptures/ProjectC_client_2026-12-09_17-47-25.data`
и `..._17-40-00.data` (к наклону не относятся, но сохранены).

## 3. Корень

`TickBerth` управляет только `linearVelocity`/`angularVelocity` и **никогда
не задаёт ориентацию**. Контактный решатель (козырёк, кромка пада, рельеф
в коридоре захода) за один шаг физики поворачивает тело; обнуление
`angularVelocity` угол не возвращает — он копится за 20+ секунд захода.
`HoldLiftAttitude`/yaw-only `MoveRotation` есть в Lifting/Yawing/Cruising/
WallFollow, а в Berthing, AvoidYield, holding и в hold-над-точкой (DEPART9)
выравнивания нет.

## 4. Решение

Единый инвариант «платформа»: **каждый тик полёта корпус горизонтален,
yaw — единственная степень свободы**. Хелпер:

```csharp
void LevelPlatformAttitude(Rigidbody rb) {
    Vector3 e = rb.rotation.eulerAngles;
    rb.MoveRotation(Quaternion.Euler(0f, e.y, 0f));
}
```

Вызовы:

- `FlyTrafficCourse` — yaw к скорости (с порогом), затем **всегда** level.
  Покрывает Cruising, GateApproach, CorridorLeg и все возвраты.
- `TickBerth` — level в начале каждого тика (включая go-around).
- `TickAvoidYield`, `HoverAtHoldingAltitude`, ветка build-обхода в
  `TickAvoid`, ожидание слота в `HandleWallApproach` — level каждый тик.
- `TickWallFollow`/`TickYaw` уже пишут yaw-only; `TickLift` —
  `HoldLiftAttitude` (rate-limited, сохраняем).
- Scatter/recovery в `TickCruise` — level перед возвратом.

Ориентация не следует за вектором набора: при `cruiseClimbCap=8` корабль
летит диагонально, но корпус остаётся горизонтальным — как платформа.

Kill-switch не нужен: это восстановление уже заявленного поведения
(«платформа»), наклон не был фичей.

## 5. FO / сейвы

Только `rb.MoveRotation`, мировых кэшей нет. Сейвы не затронуты.

## 6. Проверка (Play Mode — пользователь)

1. Заход на пад (Berthing): корпус горизонтален на всём Overhead/Descend,
   нос не задирается; после касания — ровно на паду.
2. Набор к эшелону: корпус горизонтален, подъём — диагональ/вертикаль.
3. `ShipPositions.json` после сессии: у всех NPC `|pitch|,|roll| < 2°`
   (кроме Docked на наклонных падах, если такие есть).

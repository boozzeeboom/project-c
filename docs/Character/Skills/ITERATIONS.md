# ITERATIONS — Items/Weapons Refactoring

## Итерация от 2026-07-24

**Задача:** T-WPN-01-REF-02 — Унификация оружия, Items ↔ Equipment ↔ Skills ↔ Combat рефакторинг
**Коммит:** `ac4e8a7ee91dad1ab6a4956502ba2156f457c58e` — T-WPN-01-REF-02: Унификация оружия — WeaponItemData + ThrowableItemData → единый класс

**Изменения:**
- `WeaponItemData.cs` — +WeaponHandling enum, +WeaponClass.Throwable, +throw-поля, R3 equipSlot fix
- `ThrowableItemData.cs` — 🗑 Удалён
- `InventoryWorld.cs` — R2 публичные методы (GetItemId, IsItemRegistered, RegisterIfMissing)
- `EquipmentServer.cs` — R2 без reflection, R5 прямые вызовы
- `EquipmentWorld.cs` — R5 прямой вызов SkillsWorld
- `SkillsServer.cs` — R5 прямые вызовы StatsServer/EquipmentWorld
- `SkillsWorld.cs` — R5 прямой вызов StatsServer.ApplyXpDirect
- `SkillsClientState.cs` — R4 кэш навыков
- `SkillInputService.cs` — R4 кэш, +Throwable в DescribeMaskShort
- `ICombatDamageProvider.cs` — комментарий
- `WeaponClassCatalog.cs` — +Throwable entry
- 4 `.asset` конвертированы Throwables/ → Weapons/
- 4 старых `.asset` удалены из Throwables/

## Fix 1 — 2026-07-24

**Коммит:** `0698138` — fix: клиентский _itemCache заполняется из ItemRegistry

**Проблема:** На чистом клиенте `InventoryWorld.Instance = null` → `_itemCache` пуст → `GetCachedDefinition` всегда null → все предметы в UI показывались как "Welding Mask".

**Fix:** `_itemCache` заполняется из `ItemRegistry.asset` (Resources SO) на обеих сторонах:
```csharp
var registry = Resources.Load<ItemRegistry>("ItemRegistry");
registry.EnsureLoaded();
foreach (var entry in registry.GetEntries())
    _itemCache[entry.id] = entry.item;
```

## Fix 2 — 2026-07-24

**Коммит:** `e2ad10c` — fix: ID-коллизия в GetOrRegisterItemId/RegisterIfMissing

**Проблема:** `_itemDatabase.Count + 1` коллидировал с существующими ID из ItemRegistry. Граната показывалась как "Antigrav Cable", арбалет как "Antigrav Brass AGL-8".

**Fix:**
1. Следующий свободный ID: `while (_itemDatabase.ContainsKey(newId)) newId++`
2. Поиск по `itemName` как fallback (разные SO-инстансы на сцене)
3. `(Clone)`-suffix обработка

## Fix 3 — 2026-07-24

**Коммит:** `8391461` — fix: itemName в снапшоте DTO вместо lookup по кэшу

**Проблема:** Снапшот нёс только `itemId` (int). Клиент делал lookup в кэше, который не синхронизирован с динамическими ID сервера.

**Fix:** `itemName` добавлен в `InventoryItemDto`. Сервер заполняет в `BuildSnapshot`. `InventoryTab` использует `first.itemName` напрямую.

---

## T-CB20 — 2026-12-13 — E2E-ревью боя/знаний/UX CN перед Mixamo-вехой (S0–S5)

Полный разбор, план и целевой контракт: `E2E_REVIEW_T-CB20.md` (тот же каталог). Коммиты: S0 `e856f56fa`, S1 `6d8304189` (серверные learned/known/weaponMask/throwRange/NoAmmo гейты, предикат `SkillVisibility`, хост self-damage, ассет-таблица), S2 `1a051f5de` (`hitMomentSeconds/castDurationSeconds/applyRootMotion`, честный `attackClipSpeed`, watchdog fallback), S3 `10e0efd03` (серверный планировщик hit-moment + `SkillCastStarted` бродкаст + `skillId` в DTO), S4 `b464ae008` (UX: тосты learn/forget и отказов боя, промахи, бинды, E/Tab/I, Esc-стек), S5 `48dd270a0` (Knowledge: veil-инспектор, RNG смерти+тост потери, реконнект-сброс, F12-видимость, `TryUnlockDomain`). Compile 0 CS-ошибок на каждом этапе; Play Mode — ручная приёмка пользователем по чеклисту в E2E-документе.

# Module System — Архитектура

**Дата:** 2026-07-19  
**Статус:** ✅ Phase 1 (Repair Manager + Runtime Install) реализован  
**Последнее изменение:** T-MOD04 — рефакторинг цен (все цены на NPC RepairManager)  

---

## 1. Обзор

Система модулей корабля позволяет менять характеристики корабля через установку модулей в предопределённые слоты. Модули добавляются разработчиком в редакторе (слоты — дочерние GameObject'ы на root корабля). Игрок может менять модули через ремонтного менеджера в доке за кредиты и ресурсы.

### 1.1 Ключевые компоненты

| Компонент | Тип | Назначение |
|---|---|---|
| `ShipModule` | ScriptableObject | Данные модуля: множители, совместимость, энергия |
| `ModuleSlot` | MonoBehaviour | Слот на корабле: тип слота, ссылка на установленный ShipModule |
| `ShipModuleManager` | MonoBehaviour | Менеджер слотов: InstallModule, RemoveModule, ReplaceModule, валидация |
| `ShipModuleServer` | NetworkBehaviour | Серверные RPC для установки/снятия в рантайме |
| `ModuleShopEntry` | ScriptableObject | Запись в каталоге: ShipModule + цена + ресурсы |
| `ModuleShopDatabase` | ScriptableObject | База каталога: список ModuleShopEntry |
| `ShipModuleCatalog` | static class | Статический реестр для lookup модулей по moduleId |
| `RepairManager` | MonoBehaviour | NPC в доке: открывает RepairManagerWindow |
| `RepairManagerWindow` | UIDocument | UI Toolkit окно ремонтного менеджера |

### 1.2 Поток установки модуля

```
Игрок подходит к RepairManager NPC → жмёт E
  → RepairManager.Interact()
  → RepairManagerWindow.Show(database)
  → Игрок выбирает корабль (dropdown) → слот → модуль → «Установить»
  → RepairManagerWindow.OnInstallClicked()
  → ShipModuleServer.RequestInstallModuleRpc(keyInstanceId, slotName, moduleId)
  → [Server] Валидация: владение ключом → IsDocked → совместимость → энергия
  → [Server] ShipModuleManager.ReplaceModule(slot, module)
  → [All Clients] OnModuleChangedClientRpc → обновление UI
```

---

## 2. Структура файлов

```
Assets/_Project/
├── Scripts/Ship/
│   ├── ShipModule.cs              # ScriptableObject: данные модуля
│   ├── ModuleSlot.cs              # MonoBehaviour: слот модуля
│   ├── ShipModuleManager.cs       # MonoBehaviour: управление слотами
│   ├── ShipModuleServer.cs        # NetworkBehaviour: RPC install/remove
│   ├── ShipModuleCatalog.cs       # static: реестр модулей
│   ├── ModuleShopEntry.cs         # ScriptableObject: модуль + цена
│   ├── ModuleShopDatabase.cs      # ScriptableObject: список ShopEntry
│   ├── RepairManager.cs           # MonoBehaviour: NPC в доке
│   └── UI/
│       └── RepairManagerWindow.cs # UI Toolkit окно
├── Data/Modules/
│   ├── MODULE_*.asset             # 8 ShipModule ScriptableObject'ов
│   ├── ShopEntry_*.asset          # 8 ModuleShopEntry (после создания)
│   └── ModuleShopDatabase.asset   # База каталога
└── Resources/UI/
    └── RepairManagerWindow.uxml   # UXML разметка окна
```

---

## 3. ShipModule (ScriptableObject)

Свойства:
- `moduleId` — уникальный ID (например `MODULE_YAW_ENH`)
- `displayName` — читаемое имя
- `type` — ModuleType: Propulsion / Utility / Special
- `tier` — 1-4
- Множители: thrustMultiplier, yawMultiplier, pitchMultiplier, rollMultiplier, liftMultiplier
- Модификаторы: maxSpeedModifier, windExposureModifier
- Cargo: cargoSlotsBonus, cargoWeightBonus, cargoVolumeBonus, cargoPenaltyReduction
- Совместимость: compatibleClasses, requiredModules, incompatibleModules
- Энергия: powerConsumption
- Мезий: isMeziyModule, meziyForce/Duration/Cooldown/FuelCost

---

## 4. ShipModuleServer (NetworkBehaviour)

Размещается на корне корабля (рядом с ShipController, ShipModuleManager).

### RPC:
- `RequestInstallModuleRpc(int keyInstanceId, string slotName, string moduleId)` — сервер
- `RequestRemoveModuleRpc(int keyInstanceId, string slotName)` — сервер
- `OnModuleChangedClientRpc(string slotName, string moduleId, bool isInstall)` — всем клиентам

### Валидация на сервере:
1. `KeyRodInstanceWorld.IsOwnerOfInstance(clientId, keyInstanceId)` — владение ключом
2. `instance.registeredShipId == this.NetworkObjectId` — ключ от этого корабля
3. `ShipController.IsDocked` — корабль в доке
4. `ShipModuleManager.InstallModule` — совместимость + энергия

### Inspector:
- `_shopDatabase` — ссылка на ModuleShopDatabase для lookup модулей на клиенте

---

## 5. RepairManagerWindow (UI Toolkit)

Паттерн: CommPanelWindow (UIDocument singleton).

### UXML структура:
- `repair-ship-dropdown-container` — CustomDropdown выбора корабля
- `repair-ship-class`, `repair-ship-power` — инфо о корабле
- `repair-slots-container` — список слотов с кнопками «Выбрать»/«Снять»
- `repair-modules-container` — список совместимых модулей с кнопкой «Установить»
- `repair-credits-label`, `repair-status-label` — footer

### Key-фильтрация кораблей:
Использует `InventoryWorld.GetMyShips(clientId)` → ShipController → dropdown.
Fallback: `KeyRodInstanceWorld.GetInstancesForPlayer(clientId)`.

---

## 6. Безопасность

- **Владение**: сервер проверяет KeyRodInstanceWorld.IsOwnerOfInstance перед каждой операцией
- **Док**: установка/снятие только когда корабль пристыкован (ShipController.IsDocked)
- **Совместимость**: ShipModuleManager валидирует класс корабля, энергию, несовместимости
- **Стоимость**: клиент знает цену из ModuleShopEntry, сервер авторитативно решает

---

## 7. Визуализация модулей и авто-сканер внешнего HULL (Visual L1 v2, T-MOD06)

Чтобы дизайнеру не приходилось вручную подгонять точку и масштаб каждого слота под корабли разных размеров (от `Лорейн` 5.2 м до `Альбатрос` 100 м и `Гигант` 404 м), визуальная система опирается на `ShipHullVisualScanner`:

1. **Сканирование внешнего HULL (`ShipHullVisualScanner.ScanShipHull`):**
   - Находит рендереры внешнего корпуса (`MainVisual`, `SHIP_VISUAL_*`, `Hull*`), исключая слоты, двигатели, двери, интерактив и дубли `LOD1/LOD2`.
   - Считает габариты корпуса в реальных метрах корабля (`ShipMeters`) и строит 16 продольных срезов по оси $Z$ (реальная ширина и высотные отметки днища `BottomY` и крыши `TopY` от кормы к носу, а также истинный продольный центр симметрии FBX-модели).
2. **Авто-масштаб визуала (`recommendedVisualScale`) и компенсация `lossyScale`:**
   - Вычисляет базовый множитель размера префаба визуала модуля пропорционально габариту корпуса $\sqrt{W \cdot L}$ (`×0.54` на `Лорейн`, `×0.94` на `Шмель/Скат`, `×1.80` на `Горгона`, `×2.38` на `Альбатрос`, `×4.43` на `Вавилон`, `×5.41` на `Гигант`).
   - `ComputeCompensatedLocalScale` автоматически компенсирует неравномерный `localScale` корня корабля (например `(6, 0.9, 12)`), чтобы меш модуля или капсула никогда не сплющивались.
3. **Внешние зоны крепления (`ModuleMountZone`):**
   - `BottomHull` (днище снаружи) — основная зона по умолчанию для большинства модулей (`Propulsion`, `Utility`, `Special`), выстроенная симметричными рядами вдоль киля и скул днища.
   - `FrontRoof` (передняя часть на крыше) — пара точек в передней верхней части корабля для модулей радиосвязи (`MODULE_COMM_RANGE_*`) и высотных датчиков верхнего эшелона (`MODULE_ALT_UPPER_*`).
   - `Stern` — кормовые двигательные слоты (`Slot_Engine`).
4. **Сочетание автоматики и ручной правки (`SlotPlacementMode`):**
   - `AutoHull` (по умолчанию) — автоматическая точка на поверхности HULL + индивидуальные поправки слота на конкретном корабле (`slotPositionOffset`, `slotRotationOffset`, `slotScaleMultiplier`).
   - `ManualSlot` — фиксация ручной позиции `slot.transform` (авто-раскладка не перезаписывает такие слоты).
5. **Отладка на примитиве капсулы:**
   - При отсутствии `visualPrefab` (или при включённом `_useDebugCapsuleFallback` / в превью редактора) спавнится `ModuleVisual_DebugCapsule.prefab` (обтекаемая продольная капсула под днищем и вертикальный обтекатель антенны на передней крыше).
   - Подробный отчёт и замеры по всем 20 кораблям: `docs/Ships/customisation/03_HULL_AUTO_VISUAL_REPORT.md`.

---

## 8. Low-poly визуалы всех модулей (T-MOD07)

Все 49 `ShipModule` получили собственные низкополигональные префабы, собранные по единому пайплайну:

1. **Генерация в Blender:** `Tools/Blender/ShipModules/build_ship_modules.py` строит по одному мешу на модуль; геометрия склеена по материалам — ровно один сабмеш на используемый материал палитры `M_PC_*`. Модели семейств `LIFT/PITCH/YAW/ROLL/THRUST/CARGO/COMM/ALT_*/MEZIY/SPEC/ENGINE`.
2. **Оригин = поверхность крепления:** днищевые модули растут от `Z=0` вниз, крышевые (`COMM`, `ALT_UPPER`) — вверх. В Unity это соответствует оригину на обшивке и геометрии в `−Y` (днище) или `+Y` (крыша).
3. **Импорт:** `Assets/_Project/Editor/Ships/ShipModuleLowPolyImporter.cs` (меню `ProjectC/Ships/Module Visuals (L1)/3. …`) ставит метры 1:1 (`useFileScale=true`, `globalScale=1`, `bakeAxisConversion=false`), отключает камеры/свет/анимацию/сжатие и ремапит материалы FBX по имени на существующие процедурные `M_PC_*` (`SearchAndRemapMaterials`). Коллайдеры в префабы не попадают.
4. **Префабы:** `Assets/_Project/Prefabs/Ships/Modules/<MODULE_ID>.prefab` — чистый корень в оригине + дочерний инстанс модели с импортной ориентацией/масштабом. Префаб привязывается к `ShipModule.visualPrefab`, ручные офсеты сбрасываются, `preferredMountZone` выставляется по типу (`BottomHull` / `FrontRoof` / `Stern`).
5. **Точка крепления на HULL:** `ShipHullVisualScanner` теперь утапливает в обшивку сам оригин (2 см + 3% авто-масштаба), а не центр капсулы — визуал плотно садится на днище/крышу при любом размере корабля.

Отчёт с трисчётчиками, габаритами и списком материалов по каждому модулю: `docs/Ships/customisation/04_MODULE_LOWPOLY_REPORT.md`. Технические детали калибровки осей — `docs/dev/T-MOD07_MODULE_VISUALS_DESIGN.md`.

---

*Документация ведётся агентом Aura. 2026-07-19*

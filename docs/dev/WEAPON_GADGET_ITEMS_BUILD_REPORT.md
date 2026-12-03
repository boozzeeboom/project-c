# T-WPN04 — оружие и гаджеты из decimated-арта

> Дата: 2026-12-03. Скоуп: `Assets/Generated_Models_Rebaked_Decimated/03_Weapons` (37 FBX)
> и `04_Gadgets` (16 FBX), источник — прогон T-WPN03a.

## 1. Итог

| Показатель | Значение |
|---|---:|
| FBX-моделей | 53 |
| Материалов URP/Lit | 53 |
| Visual-префабов пикапов | 53 |
| ItemData (предметов) | 51 |
| — оружие (`WeaponItemData`) | 33 |
| — детали арбалета (`ItemData`, Tech) | 2 |
| — гаджеты (`ItemData`, Equipment) | 16 |
| Записей добавлено в `ItemRegistry` | 51 (id **2113 … 2163**) |
| Ошибок компиляции | 0 |

Модели `CL_F_WPN_XBOW_01_STEEL_2VIEW` и `_SIDE` — дополнительные виды того же
стального арбалета (на иконке `_2VIEW` буквально два вида в одном кадре). Для них
собраны материалы и префабы, но **не** создавались отдельные предметы.
`XBOW_PROD` / `XBOW_STOCK` — сменные детали, оформлены как `ItemData` c `itemType = Tech`.

## 2. Импорт моделей

- У всех 53 FBX выставлен `ModelImporter.globalScale = 100` (`useFileScale = true`):
  исходный меш нормализован в 0.01 юнита, после правки максимальный габарит ≈ 1.0 м.
- `isReadable` не включался: зеркалирование/резка не нужны (в отличие от брони T-ARM04).
- Габариты и число трис совпадают с отчётом T-WPN03a (1596–2249 tris на оружие,
  998–1800 на гаджеты).

## 3. Ассеты

| Что | Куда |
|---|---|
| Материалы оружия | `Assets/_Project/Materials/Weapons/M_WPN_<MODEL>.mat` |
| Материалы гаджетов | `Assets/_Project/Materials/Gadgets/M_GADGET_<MODEL>.mat` |
| Префабы оружия | `Assets/_Project/Prefabs/Items/Weapons/PF_Item_WPN_<MODEL>.prefab` |
| Префабы гаджетов | `Assets/_Project/Prefabs/Items/Gadgets/PF_Item_GADGET_<MODEL>.prefab` |
| Предметы оружия | `Assets/_Project/Resources/Equipment/Weapons/Weapon_<MODEL>.asset` |
| Детали арбалета | `Assets/_Project/Resources/Equipment/Weapons/Components/Item_WPN_XBOW_*.asset` |
| Гаджеты | `Assets/_Project/Resources/Equipment/Gadgets/Gadget_<MODEL>.asset` |
| Иконки | `Assets/Generated_Images/CL_F_WPN_*.png`, `CL_F_GADGET_*.png` |

Материал — URP/Lit с `_BaseMap` = `<MODEL>_Dec_BaseColor.png` (sRGB, mips уже на текстуре),
`_BaseColor = white`, `_Smoothness 0.32`, `_Metallic 0.12`.

Префаб: корень в identity, дочерний узел `Mesh` с `MeshFilter` + `MeshRenderer`.
Узел повёрнут на `-90° X` (конвенция T-ITEM-VIS01: FBX лежит вдоль Z, пикап стоит по Y)
и равномерно отмасштабирован под целевой габарит. Пивот меша — геометрический центр,
поэтому `PickupItem.AlignVisualToGround` и вращение пикапа работают без смещений.

## 4. Иконки

- Источник — существующие `Assets/Generated_Images/CL_F_*` (RGBA, прозрачный фон).
- При сборке выставлен импорт: `Texture Type = Sprite`, `Single`, `Alpha Is Transparency`,
  mips off, `Max Size 256`, `CompressedHQ`.
- Для `SWORD_0X` в наборе только `_v1`/`_v2`; используется `_v1`.
- Для `XBOW_01_STEEL` — `CL_F_WPN_XBOW_01_steel.png`; `2VIEW`/`SIDE` — референс-виды.

## 5. Предметы: имена и статы

Линия материала → тир: `01_STEEL`=1, `02_COMPOSITE`=2, `03_BRONZE`=3, `04_AGRAV`=4.
`basePrice = round(90 × (1 + 0.15 × (tier−1)))`, `baseDamage = базовый + (tier−1)`,
`maxStack = 1`, `equipSlot = WeaponMain`, `attachBoneOverride = LastBone`.

| Семейство | Имена (ST / COMP / BRZ / AGR) | Класс | Кость/урон |
|---|---|---|---|
| AXE | Стальной / Композитный / Бронзовый / Антиграв-топор | Mace; AGRAV → AntigravBlade | d8, base 3, 2.0 м, 2.2 кг |
| SWORD | Стальной / Композитный / Бронзовый / Антиграв-меч | Sword; AGRAV → AntigravBlade | d8, base 2, 2.0 м, 1.4 кг |
| GSWORD | Стальной / Композитный / Бронзовый / Антиграв-двуручный меч | Sword; AGRAV → AntigravBlade | d10, base 4, 2.2 м, 3.4 кг |
| RAPIER | Стальная / Композитная / Бронзовая / Антиграв-рапира | Sword; AGRAV → AntigravBlade | d8, base 2, crit +5, 2.0 м, 1.0 кг |
| KNIFE | Стальной / Композитный / Бронзовый / Антиграв-нож | Dagger; AGRAV → AntigravBlade | d4, base 1, 1.5 м, 0.3 кг |
| CANE | Стальная / Композитная / Бронзовая / Антиграв-трость | Dagger; AGRAV → AntigravBlade | d4, base 1, 2.0 м, 0.9 кг |
| BOW | Стальной / Композитный / Бронзовый / Антиграв-лук | Crossbow | d8, base 3, 25 м, Ballistic, 0.9 кг |
| XBOW | Стальной арбалет (только линия 01) | Crossbow | d10, base 4, 30 м, Ballistic, 3.0 кг |
| PISTOL | Стальной / Композитный / Бронзовый / Антиграв-пистолет | Pneumatic | d8, base 3, 50 м, Ballistic, 1.1 кг |

Линия `04_AGRAV` у ближнего боя получает `WeaponClass.AntigravBlade`, `DamageType.Antigrav`
и `critModifier +10` (класс AntigravBlade в `OnValidate` сам выставляет антиграв-урон).
Луки/арбалеты/пистолеты остаются в своих ranged-классах, у них `critModifier +10`, урон Ballistic.

Габариты (максимальный размер префаба):

| Класс | м | Класс | м |
|---|---:|---|---:|
| AXE | 0.80 | BOW | 1.20 |
| SWORD | 0.95 | XBOW | 0.80 |
| GSWORD | 1.40 | PISTOL | 0.30 |
| RAPIER | 1.10 | PROD / STOCK | 0.70 / 0.65 |
| KNIFE | 0.30 | Gadgets | 0.10–0.90 |

Гаджеты (16): Альтиметр, Полевой тестер, Гравирадар, Гравитационный крюк, Грависани,
Обогреватель, Посадочная платформа, Прослушиватель утечек, Грузовой пояс, Магнитный ранец,
Сборщик мезиума, Мезиметр, СОЛ-жетон, Спиральный ключ, Стабилизатор, Лебёдка.
`itemType = Equipment`, `equipSlot = None`.

## 6. Подключение к игре

- `ItemData.visualPrefab` → собранный префаб; `ItemData.icon` → Sprite из `Generated_Images`.
- Все 51 предмет добавлены в `ItemRegistry` **append-only** (id 2113…2163), существующие
  записи не менялись.
- `PickupItem.EnsureVisualFromItemData` спавнит `visualPrefab` как child и прячет
  старые primitive-заглушки; дополнительный код не потребовался.
- `CharacterEquipmentVisualApplier` надевает `visualPrefab` на `RightHand` для
  `WeaponMain` (стандартный маппинг; `attachBoneOverride = LastBone`).

## 7. Как пересобрать

Меню: `Tools/Project C/Weapons/Build Weapon & Gadget Kits (Idempotent)`.
Проверка: `Tools/Project C/Weapons/Verify Weapon & Gadget Kits` — пишет
`Tools/Blender/CharacterRetopo/_reports/weapon_gadget_items/verify.txt`.
Билдер идемпотентен: материалы/префабы/предметы обновляются, реестр только дополняется.

## 8. Что не сделано

- **Хват в руке не подгонялся.** `attachPositionOffset/RotationOffset/Scale` = 0,
  поэтому при экипировке меч/топор центрируется в кисти. Отдельная задача, если нужен
  правильный хват и позиция для каждого класса.
- `2VIEW` / `SIDE` — префабы-виды без предметов (это не отдельные единицы контента).
- `Assets/Generated_Models*`, `Assets/Generated_Images*` и `*.prefab` в `.gitignore`:
  префабы и иконки лежат в рабочем дереве, но в коммит не входят. Пересоздаются билдером.
- Play Mode не запускался: проверка в живой игре (подбор, дроп, надевание) — за пользователем.

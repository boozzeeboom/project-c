# T-ITEM-VIS01: 3D-визуал pickable-предметов

Дата: 2026-12-01

## Что сделано

- 20 низкополигональных архетипов предметов собраны в Blender и экспортированы в FBX.
- Общие материалы вынесены в `Assets/_Project/Art/Items/PickableModels/Materials/`.
- Из моделей собраны префабы в `Assets/_Project/Prefabs/Items/PickableModels/`.
- `ItemData.visualPrefab` назначен всем 1062 предметам в `Assets/_Project/Resources/Items`.
- Один предмет (`Clothing_SmithApron`) сохранил собственный визуал из пака одежды.
- `.blend`-файлы не создавались и в проект не добавлялись.

## Каталоги

| Что | Путь |
|---|---|
| Исходные FBX | `Assets/_Project/Art/Items/PickableModels/` |
| Общие материалы | `Assets/_Project/Art/Items/PickableModels/Materials/` |
| Префабы | `Assets/_Project/Prefabs/Items/PickableModels/` |
| Карта предмет → группа | `Assets/_Project/Data/Items/ItemVisualMap.csv` |
| Инструмент назначения | `Assets/_Project/Editor/Items/PickableItemVisualSetup.cs` |

## 20 групп

| Группа | Префаб | Предметов | Что покрывает |
|---|---|---:|---|
| Sack | `PF_Item_Sack` | 55 | мешки, сумки, рюкзаки, крупы, сыпучие продукты |
| Crate | `PF_Item_Crate` | 124 | ящики, сундуки, шкафы, мебель, чемоданы |
| Barrel | `PF_Item_Barrel` | 13 | бочки, кадки, баки, чаны |
| Ingot | `PF_Item_Ingot` | 67 | слитки, монеты Skol, доски, металл/ткань листами |
| Ore | `PF_Item_Ore` | 10 | руда, уголь, камень, керамика, графит |
| Crystal | `PF_Item_Crystal` | 14 | мезий, антиграв-камни, кристаллы |
| Bottle | `PF_Item_Bottle` | 93 | бутылки, банки, фляги, напитки, лекарства-жидкости |
| Can | `PF_Item_Can` | 32 | жестянки, вёдра, тушёнка, супы, краски |
| Pot | `PF_Item_Pot` | 40 | котлы, кастрюли, кружки, посуда, столовые приборы |
| Tool | `PF_Item_Tool` | 123 | ключи, отвёртки, молотки, пилы, клещи, brushes |
| Blade | `PF_Item_Blade` | 13 | ножи, кинжалы, мечи, топоры, штыки |
| Gun | `PF_Item_Gun` | 25 | винтовки, пистолеты, дробовики, арбалеты |
| AmmoBox | `PF_Item_AmmoBox` | 9 | патроны, магазины, гранаты, заклёпки |
| Cloth | `PF_Item_Cloth` | 156 | одежда, ткань, канаты, тросы, тряпки, броня-одежда |
| Book | `PF_Item_Book` | 120 | книги, документы, карты, пропуска, письма |
| MedKit | `PF_Item_MedKit` | 49 | аптечки, бинты, таблетки, респираторы |
| Device | `PF_Item_Device` | 67 | техника, батареи, радио, MAG, приборы |
| Lantern | `PF_Item_Lantern` | 17 | фонари, лампы, свечи, горелки, печи |
| Cylinder | `PF_Item_Cylinder` | 8 | газовые баллоны, огнетушители, канистры |
| Key | `PF_Item_Key` | 26 | ключи кораблей и сюжетные ключи |

## Как обновить

Меню: `Tools → Project C → Items → Pickable Visuals → Setup All`.

Инструмент идемпотентен:

1. создаёт/обновляет 20 общих URP Lit материалов;
2. импортирует FBX и пересобирает 20 префабов;
3. читает `ItemVisualMap.csv` и назначает `visualPrefab`;
4. не трогает уже назначенные префабы из `PickableModels`, но заменяет посторонние ссылки (например, случайный анимационный префаб).

Проверка: `Tools → Project C → Items → Pickable Visuals → Verify`.

## Важно

- `PickupItem.EnsureVisualFromItemData` сам спавнит `visualPrefab` как child, если у пикапа ещё нет renderer’а.
- Префабы не содержат коллайдеров: interaction-коллайдер остаётся на корне `PickupItem`.
- Для новых предметов достаточно добавить строку в `ItemVisualMap.csv` и запустить `Setup All`.

## Исправление старых заглушек (2026-12-02)

Симптом: в Editor’е всё назначено, но на земле оставались кубы.

Причины:

- `PickupItem_Test.prefab` (префаб дропа) содержал child `Visual` со встроенным Cube;
- два scene-пикапа `[KeyRod_ShipLight]` и `[KeyRod_ShipMedium]` держали Sphere/Cube прямо на корне.

Что сделано:

- `PickupItem.EnsureVisualFromItemData` теперь различает дизайнерский визуал и primitive-заглушки
  (встроенные Cube/Sphere/Cylinder/Capsule/Plane/Quad, а также renderer на корне пикапа).
  Заглушки отключаются, после чего спавнится `visualPrefab`.
- Масштаб заспавненного визуала компенсирует `lossyScale` корня: старые scene-пикапы
  масштабировали корень под примитив (тонкий стержень ключа), новый меш больше не сплющивается.
- Куб `Visual` удалён из `PickupItem_Test.prefab`.

Меню для повторной очистки префаба дропа:
`Tools → Project C → Items → Pickable Visuals → Fix Drop Pickup Prefab`.

Диагностика открытой сцены:
`Tools → Project C → Items → Pickable Visuals → Report Open Scene Pickups`.

### Дроп без визуала (2026-12-02)

После удаления куба дроп стал пустым: `PickupItem.itemData` — обычное поле и не
передаётся по сети, поэтому клиент не мог построить визуал. Исправлено:

- `InventoryServer.RequestDropRpc` создаёт визуал сразу после назначения `itemData`,
  не дожидаясь `Start`;
- `PickupItem` повторно проверяет `itemData` в `Update` и досоздаёт визуал, если
  данные пришли позже;
- в `PickupItem_Test.prefab` добавлен `PickupItemNetworkState` с
  `NetworkVariable<int> ItemId` и `NetworkVariable<FixedString128Bytes> ItemName`;
  клиент восстанавливает `ItemData` из `ItemRegistry` по id, а для ассетов вне
  реестра (экипировка/модули) — по имени через `Resources`.

Диагностические сообщения в Play Mode:

```
[PickupItem] '<name>': визуал отложен (itemData=..., itemId=...)
[PickupItem] '<name>': spawned visual 'Visual_...' from 'PF_Item_...' for '...'
```

### Предмет не видно после дропа (2026-12-02)

Логи показали, что `visualPrefab` создаётся, но объект не виден. Причина — точка дропа:
на корабле `NetworkPlayer.GetEffectivePosition()` возвращает позицию **корня корабля**,
а не игрока, поэтому предмет оказывался внутри корпуса/под палубой.

Исправлено:

- `InventoryUI` и `InventoryTab` считают `dropPos` от `localPlayer.transform.position`
  (реальная позиция игрока), а не от `GetEffectivePosition()`;
- `PickupItem.AlignVisualToGround()` ставит низ модели на точку пикапа с учётом
  `floatAmplitude`, чтобы предмет не утопал в полу.

Уточнение: за штурвалом камера снаружи следит за корнем корабля, поэтому предмет,
выброшенный у кресла, скрыт корпусом. `NetworkPlayer.GetDropPoint()` в режиме
`IsInShip` кладёт предмет на верхнюю поверхность корпуса (луч сверху вниз по колонке
игрока). Для прохождения range-check в этом случае `playerPos` передаётся равным
точке дропа.

### T-ITEM-VIS02: визуал «исчезал» и дроп не ехал с Floating Origin (2026-12-02)

Две независимые причины, обе воспроизводились при дропе стоя в городе.

**1. Затирался масштаб visualPrefab (визуала не видно).**

`PickupItem.EnsureVisualFromItemData` после `Instantiate` безусловно писал
`visualGo.transform.localScale = GetInverseLossyScale(transform)`. Для корня пикапа
со scale 1 это давало `(1,1,1)` и уничтожало собственный масштаб префаба:

- у новых FBX-архетипов (`PF_Item_*`) корень ×100 (импорт Blender-cm), меш ≈0.003 →
  после сброса предмет становился ~3 мм, т.е. «невидимым»;
- у armor/clothing-префабов (`PF_ARM_*`) корень ≈0.3 — они оставались видны, но
  раздувались до 1 м (отсюда «одежда работает»).

Исправлено: authored-масштаб умножается на компенсацию родителя
(`Vector3.Scale(authoredScale, GetInverseLossyScale(parent))`). Проверка:
`PF_Item_Tool` теперь 0.445×0.060×0.133 м.

**2. Рантайм-дроп не участвовал в ребазе (FO).**

`InventoryServer.RequestDropRpc` делает `Instantiate(_dropPickupPrefab, worldPos, …)`
в корень активной сцены — вне корней `WorldScene_*`, поэтому набор участников
`GlobalMotionControlledRebaseSlice` его не покрывал: после F8/автосдвига мир уезжал,
а предмет оставался в старых координатах (и «пропадал» из кадра).

Исправлено по контракту `09S_NEW_CONTENT_PIPELINE.md` (§3.1, «рантайм-спавн вне
корней — регистрация/хук сдвига»):

- `PickupDeckRide.ApplyRebaseTranslation(translation, shiftTransform)` — двигает
  `transform.position` вместе с кэшами `_platformLastPos`/`_worldBasePosition`,
  когда pickup не покрыт рутом сцены;
- на сервере `ShiftCarryCaches` вторым проходом двигает все scene-инстансы
  `PickupDeckRide`, не входящие в зарегистрированные корни (success и rollback — ±T);
- на клиенте обработчик `RebaseShiftMessage` двигает transform только у корневых
  (runtime) пикапов; authored-пикапы под `WorldScene`-рутами получают только кэши.

Проверка вручную (Play Mode — пользователь): дропнуть предмет в городе, нажать F8 →
предмет остаётся на месте вместе с землёй; F9 → возврат.

# T-COMP01 — Компаньоны (первый вертикальный срез)

Система компаньонов Project C: предмет-компаньон лежит в обычном инвентаре,
а пока он там — рядом с владельцем существует и следует за ним локальный
компаньон. Убрали предмет из инвентаря (дроп / передача / потеря) — компаньон
исчезает вместе с ним.

В срезе два архетипа:

- **Дрон-Сфера «Страж-1»** — летающий робот-сфера, парит над игроком;
- **Гусеничный Робот «Ползун-2»** — едет по поверхностям, держится за землю,
  берёт уклоны и ступеньки, объезжает препятствия.

Компаньон — это **локальная сущность владельца**: сервер авторитетно хранит
только предмет в инвентаре, а движение/визуал строятся на клиенте-владельце.
Так срез не зависит от `NetworkPrefabsList` и не ломает существующий сетевой
инвентарь. Сетевая репликация компаньона для других игроков — следующий тикет
(T-COMP02).

---

## 1. Быстрый старт

1. Откройте `ProjectC → Companions → 1. Rebuild Content (Prefabs + Items)`
   (контент уже собран; меню нужно, если захотите пересобрать префабы).
2. Запустите игру и выдайте себе один из предметов через админ-панель:
   - `2166` — `Item_Companion_SentryBall` (летающий);
   - `2167` — `Item_Companion_Crawler` (гусеничный).
3. Компаньон появится рядом с игроком и начнёт следовать.
4. Дропните предмет из инвентаря — компаньон исчезнет, в мире появится
   обычный `PickupItem`. Подберите его снова — компаньон вернётся.

Альтернатива для теста без админки: перетащите префабы
`Pickup_Companion_SentryBall` / `Pickup_Companion_Crawler` из
`Assets/_Project/Prefabs/Companions/` в `WorldScene_0_0` рядом с точкой спавна.
Они не сетевые: `itemId` уже прописан в префабе.

---

## 2. Что где лежит

| Слой | Файл / папка |
|---|---|
| Тип и данные предмета | `Assets/_Project/Scripts/Companions/CompanionItemData.cs` |
| Привязка инвентарь → компаньон | `Assets/_Project/Scripts/Companions/CompanionInventoryBinder.cs` |
| База агента | `Assets/_Project/Scripts/Companions/CompanionAgent.cs` |
| Летающий компаньон | `Assets/_Project/Scripts/Companions/FlyingCompanionAgent.cs` |
| Гусеничный компаньон | `Assets/_Project/Scripts/Companions/GroundCompanionAgent.cs` |
| Процедурная анимация визуала | `Assets/_Project/Scripts/Companions/CompanionVisualMotion.cs` |
| Raycast-хелперы | `Assets/_Project/Scripts/Companions/CompanionPhysics.cs` |
| Генератор контента | `Assets/_Project/Editor/Companions/CompanionContentBuilder.cs` |
| Префабы | `Assets/_Project/Prefabs/Companions/` |
| Материалы | `Assets/_Project/Materials/Companions/` |
| Предметы | `Assets/_Project/Resources/Items/Companions/` |
| Вход в игрока | `NetworkPlayer.OnNetworkSpawn → InitializeCompanionBinder()` |

Документы:

- [`01_DESIGN.md`](01_DESIGN.md) — правила жизненного цикла и архетипы;
- [`02_RUNTIME.md`](02_RUNTIME.md) — классы, движение, поверхность, ограничения;
- [`03_CONTENT_AND_TEST.md`](03_CONTENT_AND_TEST.md) — ассеты, меню и ручной тест;
- [`04_ROSTER.md`](04_ROSTER.md) — 20 компаньонов T-COMP02 (id `2200–2219`);
- [`05_BLENDER_PIPELINE.md`](05_BLENDER_PIPELINE.md) — модели, пивоты, FBX/импорт;
- [`06_AUDIO_VFX.md`](06_AUDIO_VFX.md) — процедурные звуки и VFX;
- [`07_PROGRESSION_AND_CRAFTING.md`](07_PROGRESSION_AND_CRAFTING.md) — архетипы,
  генератор вариаций, рецепты/тиры, стол сборки и эффекты на персонажа/корабль;
- [`99_CHANGELOG.md`](99_CHANGELOG.md) — изменения.

## 3. Ростер T-COMP02 (20 компаньонов)

Помимо двух прототипов (`2166`, `2167`) собран полноценный ростер:
10 летающих и 10 наземных mid-poly моделей из Blender, с внутренними
анимациями, процедурными звуками и VFX.

Меню:

- `ProjectC → Companions → Roster → 0. Generate Audio` — 60 WAV;
- `ProjectC → Companions → Roster → 1. Build 20 Companions` — префабы,
  предметы, пикапы, реестр;
- `ProjectC → Companions → Roster → 2. Validate Roster` — проверка ссылок;
- `ProjectC → Companions → Roster → 3. Run Roster Self-Test` — edit-mode
  прогон движения всех 20 без Play Mode.

Выдача для теста — админ-панель, id `2200–2219`; полный список с именами,
скоростями, анимациями и звуками — в [`04_ROSTER.md`](04_ROSTER.md).

## 4. Прогрессия и крафт (T-COMP03)

20 компаньонов зарегистрированы как архетипы. Из них генерируются уникальные
экземпляры: редкость `Common..Legendary`, качество `20..100`, 2–6 статов,
свой окрас/масштаб/свечение/питч. Статы работают на персонажа
(HP, регенерация, скорость, броня, STR/DEX/INT, крафт, лут, урон) и на корабль
(авторемонт, макс. корпус, броня, скорость, топливо, трюм).

Крафт — стол `Station_CompanionWorkbench` у Миры в `WorldScene_0_0`,
20 рецептов, 5 тиров. T5 требует 360 очищенного антигравия AG-1 и 10 AGS-40.
Компендиум `2220` открывает все рецепты; чертежи `2221–2240` — по одному.

Подробности и ручной чек-лист: [`07_PROGRESSION_AND_CRAFTING.md`](07_PROGRESSION_AND_CRAFTING.md).



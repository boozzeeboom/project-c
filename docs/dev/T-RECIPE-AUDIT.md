# T-RECIPE-AUDIT — ревизия рецептов и персистенция знаний

Дата: 2026-12-08. Связано с T-COMP03 (крафт компаньонов).

## 1. Рецепты ссылались на незарегистрированные предметы

Аудит всех 48 рецептов (`Resources/Crafting/Recipes`) по `ItemRegistry`:
34 рецепта использовали предметы, которых не было в реестре. В частности
«Стальной слиток» (`Forge_Material_Steel_Ingot`) — все 20 рецептов компаньонов.

Причина: `ItemData`-ассеты существуют и имеют собственные рецепты, но не были
добавлены в `ItemRegistry`. Сервер регистрировал их лениво через
`InventoryWorld.GetOrRegisterItemId`, а клиент — заново в своём порядке,
поэтому int-id могли расходиться, а часть предметов вообще не имела
стабильного id.

### Что сделано

1. В `ItemRegistry` добавлены 9 предметов (`2241–2249`):
   - `Стальной слиток`, `Композитный слиток`, `Бронзовый слиток`;
   - `Steel Toe Boots`, `Work Coveralls`;
   - `Basic Rangefinder`, `Memory Aid`;
   - `Antigrav Grenade`, `Grenade`.
2. Дубликаты по имени (`Item_Железный_слиток` и `Item_Медный_слиток` из папки
   `Crafting/Recipes`) перенаправлены на уже зарегистрированные
   `Item_Resources_Железный_слиток` (id 2014) и `Item_Resources_Медный_слиток`
   (id 2015) в рецептах `Recipe_IronIngot`, `Recipe_CopperIngot`,
   `Recipe_ShipKeyLight`.
3. В рецептах компаньонов «Стальной слиток» заменён на
   **«Оцинкованный стальной лист»** (`Item_Resources_Galvanized_Sheet_Steel`,
   id 1071) — он уже введён в игру и не требует кузнечной цепочки.
   Количества по тирам не менялись.
4. `CompanionProgressionBuilder` обновлён: повторная сборка рецептов даёт тот же
   результат (лист вместо слитка).
5. Добавлен editor-инструмент `RecipeAuditAndRepair`
   (`ProjectC/Crafting/Recipes/1..3`): аудит, регистрация недостающих
   предметов, замена стали в рецептах компаньонов.

Проверка: `recipes=48, withMissingItems=0` (и по входам, и по выходам).

## 2. Знание рецептов терялось при перезаходе

Симптом: игрок открывает рецепт (предмет/чертёж/NPC), рецепт виден, после
перезахода — снова скрыт. В `quest_state_0.json` поле `knownRecipes` пустое,
хотя `knownNpcs`/`knownFactions` сохраняются.

### Причины

1. **Гонка инициализации.** `QuestWorld.LoadPlayer` загружал `knownRecipes`
   в `CraftingWorld` до того, как `CraftingServer.OnNetworkSpawn` вызывал
   `CraftingWorld.CreateAndInitialize()`, а тот делал `_knownRecipes.Clear()`.
   Знания, загруженные с диска, стирались в той же сессии.
2. **Не все пути открытия сохраняли.** Авто-открытие после крафта
   (`CraftingServer`), награда квеста (`QuestWorld.ApplyQuestRewards`) и
   `UnlockAllRecipes` меняли набор в памяти без `SavePlayer`.
3. **Flush при shutdown** обходил только игроков с квестами
   (`_questsByPlayer`), поэтому игрок без квестов не сохранялся.

### Что сделано

1. `CraftingWorld.CreateAndInitialize()` больше не очищает `_knownRecipes`
   (очистка остаётся в `Shutdown()`).
2. `CraftingWorld.UnlockRecipeKnowledge`, `UnlockAllRecipes`,
   `ClearAllRecipeKnowledge`, `ApplyDeathRecipeLoss` сохраняют состояние сразу
   через `QuestWorld.SavePlayer` (только на сервере).
3. `QuestWorld.LoadPlayer` при отсутствии сейва очищает знание рецептов
   клиента, чтобы не оставалось статического мусора от прошлой сессии.
4. `QuestWorld.Shutdown()` дополнительно сохраняет игроков, у которых есть
   только знание рецептов (`CraftingWorld.GetPlayersWithKnownRecipes()`).

### Проверка (edit-mode, без Play Mode)

- `UnlockRecipeKnowledge` → в `quest_state_<id>.json` появился
  `knownRecipes:["recipe_companion_comp_fly_01"]`.
- «Перезаход»: `Shutdown` → `LoadPlayer` (до `CreateAndInitialize`) →
  `CreateAndInitialize` → знание осталось (`1 → 1`).

Play Mode и ручную проверку выполняет пользователь.

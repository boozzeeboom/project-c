# Crafting System — Итерации разработки

---

## Итерация от 2026-07-09

**Задача:** Исправление 5 критических багов (B1-B5) и 7 техдолгов (T1-T7) по плану AUDIT_2026-07-09.md

**Коммит:** `0389336c293f8a4a6eb8f446532e3491977fece8` — T-CRAFT01: исправление 5 критических багов и 7 техдолгов

**Изменения:**
- `Assets/_Project/Scripts/Crafting/CraftingServer.cs` — B1, B2, B3, B4, B5, T4, T5, T6
- `Assets/_Project/Scripts/Crafting/CraftingStation.cs` — B2, T2
- `Assets/_Project/Scripts/Crafting/CraftingWorld.cs` — T1, T2
- `Assets/_Project/Scripts/Crafting/CraftingClientState.cs` — T3 (клиентский кеш)
- `Assets/_Project/Scripts/Crafting/UI/CraftingWindow.cs` — T3 (отвязка от CraftingWorld)
- `Assets/_Project/Scripts/Crafting/Dto/CraftingDtos.cs` — T7 (удалён)
- `docs/Crafting_system/99_CHANGELOG.md` — запись v0.1.1-fixes-session1+2

**Статус:** ✅ Компиляция 0 errors

---

## Итерация от 2026-12-06 (T-CRAFT-REV01)

**Задача:** Полное ревью, доработка и актуализация крафт-системы, интеграция со знаниями (по умолчанию все рецепты закрыты) и параметром INT (случайная редкость, качество и характеристики создаваемых предметов от INT), редизайн UI в стиле нового меню (`[`), создание 4 крафт-столов, 28 рецептов экипировки/оружия/сплавов/имплантов и тестового NPC-мастера рядом с Мирой в `WorldScene_0_0`.

**Изменения:**
- `Assets/_Project/Scripts/Crafting/CraftingQualityEngine.cs` — генератор случайной редкости, качества (10..100%) и аффиксов создаваемых предметов от `INT` игрока на базе `ItemVariationGenerator`.
- `Assets/_Project/Scripts/Crafting/RecipeData.cs`, `CraftingStationConfig.cs` — категории `Weapon`/`Armor`/`Gadget`, гейт `RequiredIntelligenceTier`, `KnowledgeUnlockItem`, `CustomIntXpReward`.
- `Assets/_Project/Scripts/Crafting/CraftingServer.cs`, `CraftingWorld.cs`, `CraftingStation.cs`, `CraftingClientState.cs`, `Dto/*` — агрегация буфера по `itemId` (фикс бага с нажатием `+1`), фикс владельца для Host (`clientId == 0` vs `NoOwner`), серверный гейт знаний и тира `INT`, ролл вариаций при `CollectRpc`, авто-регистрация всех рецептов из `Resources/Crafting/Recipes`.
- `Assets/_Project/Scripts/Crafting/UI/CraftingWindow.cs`, `CraftingWindow.uxml`, `CraftingWindow.uss` — новый интерфейс в палитре `CloudyNavigator` (`[`), плашки знаний и `INT`, полоса шансов редкости, чипы категорий, показ закрытых чертежей, кнопка «Загрузить всё по рецепту» и баннер созданного изделия.
- `Assets/_Project/Scripts/Knowledge/KnowledgeRevealTrigger.cs`, `InventoryWorld.cs`, `QuestWorld.cs`, `QuestServer.cs`, `DialogueAction.cs`, `QuestReward.cs` — фикс триггера зон для Хоста (`clientId == 0`), открытие рецептов при подборе предметов-чертежей, в наградах квестов (`QuestUnlockType.Recipe`) и через диалог (`DialogueActionType.UnlockRecipe` / `ResetRecipes`).
- `Assets/_Project/Scripts/Equipment/EquipmentWorld.cs`, `PlayerTarget.cs`, `WeaponDamageSource.cs`, `PlayerAttacker.cs` — учёт сгенерированных характеристик скрафченных/улучшенных предметов при экипировке и в бою.
- `Assets/_Project/Editor/Crafting/CraftingContentBuilder.cs` — генератор 28 рецептов, 4 крафт-столов, исследовательского стенда и NPC Мастера Игнатия рядом с `[Mira]` в `WorldScene_0_0` + ребейк каталога FO.
- `docs/Crafting_system/00_README_AND_AUTHORING_GUIDE.md` — полный гайд по архитектуре и созданию рецептов/столов/источников знаний.

**Доработка по фидбеку плейтеста (2026-12-06):**
- `Assets/_Project/Scripts/Crafting/CraftingServer.cs` — исправлена проверка владельца в `StartCraftRpc` при пустой станции (`OwnerClientId == NoOwner`), добавлен автодобор недостающих ингредиентов из рюкзака игрока при старте сборки и точный поимённый вывод недостающих предметов (`Не хватает ингредиентов: <предмет> (X/Y)`).
- `Assets/_Project/Scripts/Crafting/UI/CraftingWindow.cs` — добавлена локальная проверка ингредиентов (`InspectRecipeIngredients`) до отправки RPC: без ингредиентов запрос `RequestStartCraft` не отправляется и попап прогресса не всплывает; в карточке чертежа, списке рецептов и футере сразу пишется точный список недостающих предметов; исправлено затирание статусного сообщения в футере ежесекундным `Empty`-snapshot'ом.
- `Assets/_Project/Scripts/Crafting/CraftingProgressController.cs`, `CraftingWindow.uss` — актуализирован UI HUD-попапа прогресса крафта и встроенного прогрессбара под стиль `CloudyNavigator` (`[`), убрана ложная анимация заполнения прогрессбара (`0→100%`) при отказе/прерывании и подавлен дублирующий попап при открытом окне `CraftingWindow`.
- `Assets/_Project/Scripts/Crafting/CraftingStationAudio.cs`, `CraftingStationConfig.cs`, `NetworkPlayer.cs`, `CraftingWindow.cs` — звуки взаимодействия со столами: отдельные открытие и рабочий цикл для каждого типа стола, общие завершение/отказ; клипы назначены в 5 конфигов через `ProjectC → Crafting → Assign Station Audio`.
- `Assets/_Project/Scripts/Audio/AudioMixProfile.cs`, `Tools/RuntimeAudioTuner.cs`, `AudioMixDefaultsApplier.cs` — секция «КРАФТ-СТОЛЫ» в F11 (открытие / петля / завершение-отказ), кнопки прослушивания и сохранение в билд-профиль.

**Статус:** ✅ Компиляция 0 errors, FO каталог синхронизирован (`entries=246`).

---

## Итерация от 2026-12-07 (T-CRAFT-ART01)

**Задача:** Художественная замена кубов-заглушек крафт-столов: пять low/mid-poly
станций в стиле steampunk + dieselpunk America + Bavaria, FBX и префабы с
готовыми процедурными материалами проекта.

**Изменения:**
- `Assets/_Project/Art/Models/Stations/Crafting/*.fbx` — 5 моделей
  (Blender 5.3 через blender-mcp; `.blend` не сохранялись).
- `Assets/_Project/Prefabs/Stations/Crafting/*.prefab` — 5 префабов:
  root (`NetworkObject` + trigger `BoxCollider` + `CraftingStation` с конфигом),
  `Model` (инстанс FBX) и `Collision` (твёрдый коллайдер).
- `Assets/_Project/Editor/Crafting/CraftingStationPrefabBuilder.cs` — импорт FBX,
  явный ремап 32 материалов (включая активный `M_PC_Bronze`, а не архивный дубль),
  идемпотентная сборка префабов, меню валидации и генерация отчёта.
- `docs/Crafting_system/STATIONS_ART.md` — стиль, габариты, контракт префаба,
  пайплайн и ограничения.
- `docs/Crafting_system/STATIONS_ART_REPORT.md` — автогенерируемый отчёт
  (меши, треугольники, вершины, материалы, габариты).
- `docs/Crafting_system/00_README_AND_AUTHORING_GUIDE.md` — ссылка на готовые
  префабы и меню сборки.

**Статус:** ✅ Компиляция 0 errors; 5 префабов, 0 проблем (меню валидации);
≈52 тыс. треугольников на все станции; материалы — все из палитры проекта
(0 архивных/встроенных).

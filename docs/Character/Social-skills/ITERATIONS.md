## Итерация от 2026-07-16

**Задача:** Доработать блок социальных навыков в CharacterWindow — добавить кнопку «ИЗУЧИТЬ НАВЫК», открывающую окно графа социальных навыков (упрощённая версия SkillTreeWindow без слотов биндов).
**Коммит:** `4c9b7246` — T-SOC-01: SocialSkillTreeWindow — окно графа социальных навыков
**Изменения:**
- `Assets/_Project/UI/Resources/UI/CharacterWindow.uxml` — кнопка `open-social-skill-tree-btn` в social-col
- `Assets/_Project/Scripts/UI/Client/CharacterWindow.cs` — метод `InitOpenSocialSkillTreeButton()`
- `Assets/_Project/Resources/UI/SocialSkillTreeWindow.uxml` — создан (упрощённый макет без slot-overview/bind)
- `Assets/_Project/Resources/UI/SocialSkillTreeWindow.uss` — создан (стили)
- `Assets/_Project/Scripts/Skills/UI/SocialSkillTreeWindow.cs` — создан (singleton, фильтр SkillCategory.Social)
- `Assets/_Project/Scripts/Core/NetworkManagerController.cs` — `CreateSocialSkillTreeWindow()` auto-spawn
- `Assets/_Project/Scripts/UI/UIManager.cs` — проверка `SocialSkillTreeWindow` в `IsAnyExternalWindowOpen()`
- `docs/Character/Social-skills/01_IMPLEMENTATION.md` — документация

## Итерация от 2026-12-07 (T-SOC-50)

**Задача:** довести число реально работающих социальных навыков до 50, добавить грейды
и зависимости, подключить механику к подсистемам (торговля, знания, крафт, добыча,
пилотаж, связь, стыковка, компаньоны, выживание).
**Изменения:**
- `Assets/_Project/Scripts/Skills/Social/*` — эффекты, профиль, сервис, каталог 50 навыков
- `Assets/_Project/Editor/Skills/SocialSkillAssetBuilder.cs` — генератор/валидатор ассетов
- `Assets/_Project/Resources/Skills/Skill_Social*.asset` — 45 новых + 5 обновлённых
- хуки в StatsServer, QuestWorld, TradeWorld, ContractWorld, KnowledgeManager,
  CraftingServer, ResourceNode, ShipController, ShipFuelSystem, ShipModuleServer,
  RepairManagerWindow, ShipRadioScanner, DockingServer, CompanionInventoryBinder,
  CompanionAgent, PlayerTarget, SocialSkillTreeWindow
- `docs/Character/Social-skills/02_DESIGN_50.md`, `03_IMPLEMENTATION_T-SOC-50.md`
**Проверка:** `check_compile_errors` — без ошибок; валидатор 50 навыков пройден.

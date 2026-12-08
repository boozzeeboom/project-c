# 99 — Changelog

## 2026-12-08 — T-COMP02 (fix)

Ориентация визуалов компаньонов после импорта из Blender.

- Причина: FBX приходит с корневой осевой поправкой `270° X`
  (`bakeAxisConversion = 0`), а `CompanionRosterBuilder` и сборка пикапов
  затирали её в `identity` — все 20 моделей лежали на боку и ехали боком.
- Сборщик теперь переносит поворот корня модели на `Visual_*` как есть.
- `Repair Visual Orientation` восстановил поправку в 40 готовых префабах
  (20 компаньонов + 20 пикапов).
- `CompanionVisualMotion`: боб летающих считается вдоль локального верха
  родителя (у FBX-корня это +Z, а не `Vector3.up`).
- `PickupItem.EnsureVisualFromItemData`: больше не обнуляет поворот
  `visualPrefab` — дропнутые компаньоны встают ровно.
- `Validate Roster` проверяет совпадение поворота визуала с корнем FBX (20/20 PASS).

## 2026-12-08 — T-RECIPE-AUDIT

Ревизия рецептов и исправление потери знаний рецептов.

- В рецептах компаньонов «Стальной слиток» заменён на «Оцинкованный стальной
  лист» (id 1071); количества по тирам не менялись.
- В `ItemRegistry` добавлены 9 предметов (`2241–2249`), на которые ссылались
  рецепты брони/оружия/модулей: стальной, композитный и бронзовый слитки,
  Steel Toe Boots, Work Coveralls, Basic Rangefinder, Memory Aid,
  Antigrav Grenade, Grenade.
- Дубликаты железного и медного слитков перенаправлены на зарегистрированные
  ассеты.
- Аудит: 48 рецептов, 0 без зарегистрированных ингредиентов/результатов.
- Знание рецептов теперь не стирается при инициализации `CraftingWorld`,
  сохраняется сразу при любом открытии и при shutdown для игроков без квестов.
- Документация: `docs/dev/T-RECIPE-AUDIT.md`.

## 2026-12-07 — T-COMP03

Архетипы, генератор вариаций, крафт компаньонов и эффекты на персонажа/корабль.

- 20 архетипов `Resources/Companions/Archetypes` с тирами 1–5
  (по 4 на тир), подписными статами и базовой палитрой.
- `CompanionVariationGenerator`: редкость, качество, 2–6 статов,
  уникальные окрас/масштаб/свечение/питч и имя экземпляра.
- `CompanionInstanceWorld` + `CompanionInstanceDto`: `instanceId` в Tech-слоте,
  персистентность в `companions_<clientId>.json`, drop/pickup без потери статов.
- Эффекты: HP/регенерация/скорость/броня/STR-DEX-INT/крафт/лут/урон;
  корабль — авторемонт, макс. корпус, броня, скорость, топливо, трюм.
- 20 рецептов `RecipeCategory.Companion`, чертежи `2221–2240`,
  компендиум `2220` (все рецепты сразу), стол `Station_CompanionWorkbench`.
- Стол и компендиум размещены у Миры в `WorldScene_0_0`.
- Документация: `07_PROGRESSION_AND_CRAFTING.md`.

## 2026-12-07 — T-COMP02

Полный ростер компаньонов: 20 mid-poly моделей из Blender.

- Blender-генератор `docs/companions/blender/*` (10 летающих + 10 наземных,
  1 744–5 788 трис на модель), FBX в `Assets/_Project/Art/Companions/Models/`.
- Именованные пивоты для анимаций: `Rotor_AZ`, `Wheel_AX`, `Leg_AX`,
  `Wing_AY`, `Tendril_AX`, `Antenna_AX`, `Jaw_AX`, `Tail_AY`, `Turret_AZ`,
  `Core_AX`, `Orbit_AZ`, `BobRoot`, `Thruster_*`/`Vent_*`.
- `CompanionVisualMotion` переписан: авто-обнаружение пивотов по именам,
  оси из суффиксов, поддержка старых v1-префабов сохранена.
- Добавлены `CompanionPalette` (палитра через MPB), `CompanionAudio`
  (idle/move-петля + чирики), `CompanionVfx` (thrust/dust + свечение).
- Editor: `CompanionRosterDefs`, `CompanionAudioBuilder` (60 WAV),
  `CompanionRosterBuilder` (префабы/предметы/пикапы/реестр),
  `CompanionRosterSelfTest` (валидация + edit-mode прогон 20/20 PASS),
  `CompanionRosterAutoRunner` (поэтапная сборка без блокировки редактора).
- `ItemRegistry`: id `2200–2219`.
- Документация: `04_ROSTER.md`, `05_BLENDER_PIPELINE.md`, `06_AUDIO_VFX.md`.

## 2026-12-07 — T-COMP01

Первый вертикальный срез системы компаньонов.

- Добавлен `CompanionItemData` (подкласс `ItemData`): предмет-компаньон,
  тип движения, префаб и параметры следования.
- Добавлен `CompanionInventoryBinder`: деплой/отзыв компаньона по серверному
  snapshot'у инвентаря; owner-only, локальные сущности.
- Добавлены `FlyingCompanionAgent` (парение, объезд, крен) и
  `GroundCompanionAgent` (луч к поверхности, уклоны, ступеньки, объезд).
- Добавлены `CompanionPhysics` (raycast-пробы с игнором игроков/компаньонов)
  и `CompanionVisualMotion` (винты, колёса, парение, пульс глаза).
- `NetworkPlayer` в owner-ветке добавляет binder.
- Добавлен editor-генератор `CompanionContentBuilder`:
  материалы, визуалы, агенты, два `CompanionItemData`, pickup-префабы,
  записи в `ItemRegistry` (`2166`, `2167`).
- Добавлен edit-mode self-test `CompanionSelfTest` (без Play Mode).
- Документация: `docs/companions/`.


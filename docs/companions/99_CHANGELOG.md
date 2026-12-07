# 99 — Changelog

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


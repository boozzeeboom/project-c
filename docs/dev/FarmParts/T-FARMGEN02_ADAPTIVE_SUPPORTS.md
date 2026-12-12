# T-FARMGEN02 — Адаптивные опоры фермы до террейна (дизайн A′)

Проблема: FarmGenerator ставит фиксированные сегменты `PM_FRM_PT_PLATFORM_SUPPORT` (12,26 м). Префаб фермы не знает террейна сцены, куда его поставят. При постановке в WorldScene платформы висят на высоте префаба.

Канон проекта (PRIMUM): опоры — **edit-time бейк после постановки в сцену** (`PlatformSupportTrussBuilder`, doc `support-truss-generator.md`): по границам палубы и `Terrain.SampleHeight` строит решётчатые башни от низа настила до скалы, меши запекаются в `Generated/Supports/`, геометрия в локальных координатах под `WorldRoot_*` (FO едет с корнем), `StaticEditorFlags=0`, в рантайме ничего не генерируется.

## Факты

- Высоты существующих ферм над террейном в WorldScene_0_0 (замер в редакторе): FARM_0_3 ~12 м, 0_4 ~17 м, 0_2 ~31 м, мега/spacebunny 50–131 м. Террейн один на сцену под `WorldRoot_X_Y`.
- Штатные сегменты в префабе фермы детерминированы (`FarmGenerator.BuildSupports`): Hub — 3 по кругу, rect-платформы — 4 угла, Annex — 1 центр, пады — 4. Итого на типовую ферму 44 позиции `Support_*`/`PadSupport_*`.
- Сегмент не спроектирован для стэкинга: нет нижней плиты (4 бетонных башмака 1,2×1,2), конусность обрывается на шве, башмаки повторяются каждые 12,26 м «в воздухе» (`build_farm_parts.py:852-931`).
- Городские дефолты Truss неприменимы к фермам параметрами: spacing clamp ≥20, minSpacing пол 30 м (`PlatformSupportTrussBuilder.cs:497`), авто-inset 23,3 м — на платформе 24×16 получится ≤1 случайная башня, при drop <25 м — ноль.

## Решение A′: Truss per-platform + forced-позиции + фарм-пресет

1. **Хук в билдере** (~40 строк, `PlatformSupportTrussBuilder.cs`): перегрузка `Rebuild(target, forcedXZWorld, dryRun)`; в forced-ветке сетка/полоса пропускаются, каждая точка идёт в `TryAddTower` с `minShaftHeight=3` (параметризовать константу 12 на `:599`). Существующие вызовы городского тула не ломаются.
2. **Новый враппер** `Editor/World/SupportTruss/FarmPlatformSupportTool.cs`, меню `Tools/ProjectC/World/Farm Supports/{1 Build/Rebuild,2 Dry run,3 Remove,4 Activate}`:
   - ферма = outermost prefab instance корня выделения; валидация: есть `Platforms`, предок `WorldRoot_*`;
   - группа `<Farm>_AdaptiveSupports` — **сиблинг** инстанса фермы (не внутрь префаба — FO-каталог/Bake);
   - таргет на каждый холдер платформы: `Platform = holder/Visual`, `FootprintFilter=""`, `RectangleFallback=false`;
   - forced XZ — мировые координаты существующих `Support_*`/`PadSupport_*` холдера (прямые дети `Supports`, включая неактивные при перегенерации);
   - уникальный `GeneratedId` (`<Scene>_<FarmInstance>_<Holder>`, суффикс при коллизии) — до первого Rebuild;
   - после успешного бейка (`GeneratedTowers>0`): штатные сегменты холдера скрываются сценовым оверрайдом; при drop <~9 м башен нет — сегменты остаются (ногами уходят в террейн — корректно).
3. **Фарм-пресет** (через публичные сеттеры компонента): Spacing 20, Jitter 0, EdgeInset 3.2, MinDrop 5 / MaxDrop 160 (DryRun покажет skippedDeep при больших зазорах), TopWidth 5, Batter 0.008, MaxBaseWidth 8, TierHeight 8, Chord/Belt/Brace 0.38/0.26/0.18, CapitalSpread 0.8, Footing 2.5/1.2/1.15, Ties/Arches/MegaDiagonals = false, материалы IronRust / Steel_v2_Dark / Concrete (палитра кита).

Workflow пользователя: поставить префаб под `WorldRoot_X_Y` → выставить Y/имя инстанса → выделить корень фермы → Dry run → Build/Rebuild → сохранить сцену → Bake Pilot Catalog → F8/F9.

Ограничения: мосты опорами не покрываются (пролёт); пары башен пада в 2,6 м взаимоперекрываются (как штатные сегменты); мелкие хардкоды геометрии города (плита фундамента 5 м и т.п.) при фарм-пресете требуют визуальной проверки; кнопка инспектора городского тула пересоберёт ферму обычным гридом — для ферм только Farm Supports меню.

Альтернативы отклонены: B (стэкинг сегментов — швы/башмаки в воздухе, сотни инстансов, свой коллайдер на башню писать заново), C (рантайм-масштаб Y — противоречит канону edit-time бейка, FO/стриминг террейна, растягивает сегмент).

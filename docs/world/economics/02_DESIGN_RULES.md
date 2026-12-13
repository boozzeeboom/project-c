# 02 — Целевые правила экономики (норматив T-ECON02)

> Этот документ — спецификация, по которой переписываются ассеты и код.
> Плечо цен везде — от канонической `V = TradeItemDefinition.basePrice` товара.

## 1. Принципы (заказ)

1. **Ферма продаёт только свой финальный продукт** темы. Обновление — суточная выработка
   (реген дробится по тикам, суммарно = суточная норма, §7).
2. **Ферма покупает только входы своего производства** (то, что сама не производит)
   и **товары жизни** (готовая еда, чаи, медикаменты), малым списком.
3. **Редкие связанные товары**: каждая ферма может продавать 1 редкий связанный товар
   микропартиями (§5).
4. **Примум — единственный всеядный скупщик**: скупает всё по сильно сниженной ставке;
   продаёт **только накопленное** от скупки и в **12+ раз дороже фермы-производителя**.
5. **Мегаферма — единственный продавец химии.** Химию не продаёт ни Примум, ни склады, ни дороги, ни фермы.
6. **NPC-торговцы зарабатывают**: маршруты строятся по марже «производитель → потребитель» (§03),
   бюджеты конечны (оборотка по классу + аванс при банкротстве, §10), случайный режим торговли выключен.
7. **Игрок видит динамику**: цены ползут от сделок (demand/supply ±0.02/ед., затухание 0.5 дня),
   стоки пустеют при выгребании и восстанавливаются суточной выработкой.

## 2. Ценовая лестница (×V)

| Роль позиции | basePrice | Комиссии рынка | Эффективно на старте |
|---|---:|---|---:|
| Ферма продаёт свой финал | `0.90×V` | buy 1.0 | 0.90×V |
| Ферма покупает вход/жизнь | `1.50×V` | sell 1.0 | игрок/NPC получает до 1.50×V (rev4: насыщение факторов спроса/предложения съедает ~0.4×V — премии 1.1 и 1.2 флоту не хватило, см. 04_SIMULATION) |
| Мегаферма покупает сырьё (raw_mezium/raw_antigrav) | `1.60×V` | sell 1.0 | премия за редкий вход |
| Редкий связанный товар фермы (продажа) | `1.35×V` | buy 1.0 | 1.5× цены производителя |
| Мегаферма продаёт химию | `0.90×V` | buy 1.0 | как прочие продуценты |
| **Примум скупает всё** (buyAnyItem, GlobalBuyPrices) | `0.18×V` плоская | sell 1.0 | **дешёвая скупка** |
| **Примум продаёт накопленное** | `10.8×V` (=12×0.9V) | buy 1.0, floor 1.0 / ceil 1.3 на рынке | **≥12× фермы всегда** |
| Дороги скупают всё / продают жизнь | `0.30×V` / `1.80×V` | 1.0 / 1.0 | придорожная convenience-цена |
| Города (Secundus/Tertius/Quartus) покупают профиль / продают жизнь | `1.60×V` / `1.80×V` | 1.0 / 1.0 | потребители |
| Примум продаёт `gt_*` (собственное производство) | `1.00×V` | buy 1.0 | исключение §6 |

Маржа NPC рождается из зазора 0.90 → 1.10 (+22% база), динамика спрос/предложения может его съесть —
для этого в расписаниях есть price-guard покупки (§9).

## 3. Фермы: продаёт (финалы тем)

Берутся списки `FarmMarketTheme` из генератора, с двумя переопределениями владельца
(конец дублей «кто производит»):

- `resource_salted_butter_box`: производитель Livestock; у Artisan — вход (не продажа).
- `resource_mountain_wool_box`: производитель Livestock; у Fiber — вход (не продажа).

| Тема | Продаёт (allowBuy=1, allowSell=0) |
|---|---|
| Timber | wood, farm_timber, pressed_cork |
| Crops | granulated_sugar, vegetable_oil, wheat_flour, sunflower_seeds, fresh_farm_vegetables |
| Orchard | apple_jam, cherry_preserves, dry_apple_cider, greenhouse_fruits, dry_white_wine, red_wine |
| Livestock | salted_butter, mountain_wool, chicken_eggs, boiled_condensed_milk, salted_pork_fat, flight_dried_meat |
| Apiary | beeswax, mountain_honey, honeycomb |
| Fiber | filter_grade_silk, guild_cloth, lightweight_canvas, canvas_tarpaulin, canvas_apron, multilayer_felt, acoustic_felt |
| Artisan | buckwheat_porridge, butter_pancakes, cafeteria_menu_no5, rye_bread, hard_mountain_cheese, butter_pretzel, honey_gingerbread |
| Carpentry | aviation_plywood, oak_veneer, teak_beam, shellac_varnish, technical_cardboard, corrugated_cardboard, oak_barrel, fiberboard |
| Herbal | black_leaf_tea, activated_charcoal, mountain_herbal_tea, sea_buckthorn_tea, ginger_tea, chicory |

Ручные фермы 0_1…0_4 сохраняют свои курируемые списки продаж (они тематичны), цены приводятся к лестнице.
Склад 0_0 перепрофилируется под Crops (полевая ферма у Примума). Аудит T-ECON05 подтвердил по файлам:
визуал 0_0 — агро-купол/сарай (`AGRO_DOME`/`AGRO_SHED`), тема Crops совпадает, визуал не трогаем.
Размещённого «склада 1_1» не существует: ни зоны, ни инстанса в сценах нет (живой «1_1» в сцене и
маршрутах — только `HIMALAYA_1_1`, тема Crops, не путать); фантомный конфиг `PRIMIUM_FARM_1_1`
удалён в T-ECON11, назначение Artisan для него отменено как беспредметное.

## 4. Фермы: покупает (allowSell=1) = входы темы + жизнь

**Жизнь (общий набор, минус то, что тема производит сама):**
`cafeteria_menu_no5`, `rye_bread_primium`, `buckwheat_porridge_with_butter`, `hard_mountain_cheese`,
`flight_dried_meat`, `salted_pork_fat`, `apple_jam`, `cherry_preserves`,
`black_leaf_tea_primium`, `mountain_herbal_tea`, `ginger_tea`, `sea_buckthorn_tea`, `chicory`,
медикаменты: `surgical_silk_suture`, `activated_charcoal` (если не свой продукт).

**Входы по темам:**

| Тема | Входы (помимо жизни) |
|---|---|
| Timber | activated_charcoal, vegetable_oil, technical_rubber |
| Crops | activated_charcoal, glass_vial_50ml, mountain_honey |
| Orchard | granulated_sugar, pressed_cork, oak_barrel_50l, glass_vial_50ml |
| Livestock | fresh_farm_vegetables, sunflower_seeds, wheat_flour, vegetable_oil |
| Apiary | greenhouse_fruits, fresh_farm_vegetables |
| Fiber | mountain_wool, activated_charcoal, vegetable_oil |
| Artisan | wheat_flour, granulated_sugar, vegetable_oil, salted_butter, chicken_eggs, boiled_condensed_milk, mountain_honey, fresh_farm_vegetables |
| Carpentry | wood_box, farm_timber, pressed_cork, vegetable_oil |
| Herbal | wood_box, fresh_farm_vegetables, greenhouse_fruits |

Удобрения как товара в БД нет — роль «улучшитель почвы/топливо» у `activated_charcoal`
(будущий товар `*_fertilizer_*` — отдельный тикет, не T-ECON02).

## 5. Редкие связанные товары (продажа, микропартии)

| Тема | Редкий товар | Смысл |
|---|---|---|
| Timber | raw_antigrav | глубокая руда в корнях |
| Crops | raw_mezium | мезий в фильтрах теплиц |
| Orchard | honeycomb | соты соседней пасеки |
| Livestock | beeswax | добавка в корм/лечение |
| Apiary | chicory | побочка цветочной гряды |
| Fiber | surgical_silk_suture | мед. шёлк из фильтровального |
| Artisan | skol_5_bronze | токен-редкость (традиция фермы 0_3) |
| Carpentry | book_poetry_above_the_clouds | подарочная книга (традиция 0_2) |
| Herbal | glass_vial_50ml | лабораторная тара из настоек |

## 6. Примум (PRIMIUM)

- `buyAnyItem=1`, global-конфиг — переписанный legacy `GlobalBuyPriceConfig.asset`: **0.18×V, все 143 товара**.
- В `items[]` перечислены все 143: `allowSell=1` (накопление стока от продаж — нужен фикс §9),
  `allowBuy=1` кроме химии (§7) — `allowBuy=0`.
- Продающие позиции: `basePrice=10.8×V`, `initialStock=0`, `regenPerTick=0` — сток только от входящей скупки.
  Рынок: `priceFloorRatio=1.0`, `priceCeilingRatio=1.3` ⇒ цена продажи никогда не ниже 10.8×V = 12× фермы.
- Исключение: `gt_*` — собственное производство Примума: `basePrice=1.0×V`, stock 5, regen на 0.5/day.
- `buyCommission=1.0`, `sellCommission=1.0` (зарплата скупки задана глобал-прайсом, не комиссией).

## 7. Мегаферма (PRIMIUM_FARM_MEGA_1) — единственная химия

Продаёт (27): прежний список мегафермы минус `activated_charcoal` (Herbal) и `shellac_varnish` (Carpentry),
плюс `mesium_canister_v01` и `antigrav_ingot_v01`. Цена `0.90×V`, микропартии §8.
Покупает: `raw_mezium` и `raw_antigrav` по `1.60×V` (источники — редкие продажи Crops/Timber §5),
`technical_graphite`, `copper_box`, `glass_vial_50ml`, `technical_tin` по `1.10×V`, плюс набор жизни.
`buyAnyItem=0` (прежний вселенский скупщик выключен; `GlobalBuyPrices_PrimiumMega` становится инертным).

**Химия = этот список из 27.** Ни одна другая тема/рынок её не продаёт:
Примум — `allowBuy=0` по этому списку, склады/доро́ги/фермы — позиций нет.

## 8. Производство, стоки, реген (настройка позиций)

Реген — дробный, аккумулятор в `MarketItemState` (код T-ECON02): за тик добавляется
`cap × regenPerTick × regenMult` с переносом дробной части; без прежнего `max(1,…)`.
12 тиков/сутки при множителе рынка ×1. `regenMultiplier` рынков = 1.0 (кроме legacy-ненужных).

| Вид позиции | cap (initialStock) | Выработка/сут | regenPerTick |
|---|---:|---:|---:|
| Финал фермы | 60 | 36 | 0.0500 |
| Химия мегафермы | 18 | 9 | 0.0417 |
| Редкий товар фермы | 4 | 1 | 0.0208 |
| Жизнь на дорогах/в городах | 12 | 6 | 0.0417 |
| `gt_*` Примума | 5 | 0.5 | 0.0083 |
| Накопление Примума | 0 | 0 | 0 |
| Покупные позиции ферм (входы/жизнь) | 20 | — | 0 |

## 9. Кодовые правки (минимальный набор T-ECON02)

1. `PriceFormula.RegenerateStock` — дробный аккумулятор вместо `max(1, round(...))`; поле `regenAccumulator` в `MarketItemState` (не персистится, потеря ≤1 ед. на рестарт — приемлемо).
2. `TradeWorld.TryNpcSellCore` — цена NPC-продажи как у игрока: до пересчёта, `× sellCommission` рынка,
   для buyAnyItem — глобальная цена скупки; накапливает сток листингованной позиции.
3. `TradeWorld.TrySellCore` (buyAnyItem-ветка) — если позиция есть в `items[]`, делать `ApplySell` (накопление Примума от игрока).
4. `NpcCargoService` — configured-покупка частичная (best-effort как random), price-guard:
   новое опциональное поле `maxBuyPriceFactor` в `NpcCargoTradeConfig` (0 = выкл): пропуск покупки, если `price > factor × V`.
5. Бюджеты NPC: поле `startingCredits` в `NpcCargoTradeListConfig`; `IPlayerDataRepository.HasSavedCredits(id)`;
   `NpcCargoService` при первом dwell сидит кошелёк, если аккаунта не было; топ-ап до `startingCredits` при `wallet < 20%` (§10).
6. `TradeWorld.MarketTickCore` — помечать состояние грязным от регена/затухания (персист тиков раз в тик, не только по сделкам).
7. `TradeWorld.InitDefaultNPCTraders` — пустой список (ghost-логистика выключена; классы остаются).
8. `TradeWorld.TryNpcBuyCore` — возврат кредитов при отказе cargo-добавления после списания (порядок «деньги раньше груза» сейчас теряет оборотку молча).

## 10. Вместимости и бюджеты кораблей

Классы здесь — **flight-классы префабов** (Light/Medium/Heavy/HeavyII; грузовой ShipClass ложится фолбэком 1-в-1).

| Flight-класс | Слоты | Вес кг | Объём м³ | Ящиков/рейс (slots=4, медиана 25 кг/0.15 м³) | Сид оборотки |
|---|---:|---:|---:|---:|---:|
| Light | 48 | 400 | 3 | ~12 (вес/объём по товару) | 8 000 |
| Medium | 140 | 1 200 | 8 | ~35 | 25 000 |
| Heavy | 360 | 3 500 | 24 | ~90 | 60 000 |
| HeavyII | 720 | 7 000 | 48 | ~180 | 150 000 |

Сейчас в префабах тестовые значения (Light 20/400/1, Medium 2000/3000/4, Heavy 100000/28657/70,
HeavyII 10⁷/121393/400 — ограничивает только объём). Патч префабов ставит тройку по flight-классу корабля
(независимо от прежнего значения), тот же ряд — в `ShipClassLimits.Get` и дефолты `ShipCargoLimitsConfig`/`ShipController`.
Переопределений в сцене нет (проверено: propertyPath по cargo в WorldScene_0_0 — 0 хитов), поэтому правка префабов достаточна.

Бюджет: `startingCredits` в конфиге торговли расписания (значения таблицы по классу судна).
При `wallet < 0.2 × starting` на фазе загрузки — топ-ап до сида («аванс гильдии»): бесконечной ямы нет,
но и бесплатного безлимита нет — рейс меньше оборотки не стартует.

## 11. Дороги и города

- **Road to Secund/Tertius/Quartus** (идентичные франшизы): `buyAnyItem=1`, глобал `GlobalBuyPrices_Road` переписан на `0.30×V` (все 143);
  продаёт только жизнь (§8, `1.80×V`). Химии в продаже нет.
- **Secundus / Tertius / Quartus** (были пусты, `items: []`): минимальные потребители —
  покупает профиль по `1.30×V` (Secundus: мезий/антигравий/топлива; Tertius: волокно/ткани/дерево; Quartus: химия/техника),
  продаёт жизнь по `1.80×V`. Это якоря дальних маршрутов из §03.
- Тестовый `PRIMIUM_TEST_ZONE` (плоские 120 CR) не трогаем — dev-мусор, кандидат на удаление отдельным тикетом.
- Сиротские ассеты (`test_*`, `gen_sample`, `farm_1_1`) патчер переписывает по тем же правилам по детекту темы —
  чтобы при подключении не вернулось старое поведение.

## 12. Что НЕ меняем в T-ECON02

- Сборка рынков при спавне (риск one-shot коллекции) — задокументированный риск, отдельный тикет.
- Стабильный ship-id для груза/бюджетов (ключ = NetworkObjectId) — митигация сидом §10; полноценный GUID-id — отдельный тикет.
- Новых товаров (удобрения, латекс) не добавляем: `.meta` руками не пишем.
- Визуал ферм 0_0/1_1 под новые темы не перестраиваем — закрыто аудитом T-ECON05: 0_0 визуально Crops
  (совпадает с конфигом), размещённого рынка 1_1 нет (конфиг удалён в T-ECON11).

#!/usr/bin/env python3
# patch_economy.py (T-ECON02) — переписывает ассеты экономики по нормативу
# docs/world/economics/02_DESIGN_RULES.md и маршрутным листам 03_ROUTE_SHEETS.md.
# Трогает ТОЛЬКО: Trade/Data/Markets/*.asset (кроме PRIMIUM_TEST_ZONE),
# Trade/Data/GlobalBuyPriceConfig.asset + GlobalBuyPrices_Road.asset,
# NpcShipSchedule_*.asset (11), Prefabs/Ships/*.prefab (вместимость + ссылка расписания).
# .meta не пишет. Запуск: python patch_economy.py [--dry-run]
import argparse, glob, os, re, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..", ".."))
def rp(*parts): return os.path.join(ROOT, *parts)
def read(p): return open(p, encoding="utf-8").read()
def write(p, t): open(p, "w", encoding="utf-8", newline="\n").write(t)
DRY = False
def emit(p, t):
    if DRY: print(f"  [dry] {os.path.relpath(p, ROOT)} ({len(t)} bytes)")
    else: write(p, t)

def esc(s):
    out = []
    for ch in s:
        o = ord(ch)
        if ch == '"': out.append('\\"')
        elif ch == '\\': out.append('\\\\')
        elif 32 <= o < 127: out.append(ch)
        else: out.append('\\u%04X' % o)
    return '"' + ''.join(out) + '"'

def fmt(x):
    return ('%g' % x)

# ---------- товары ----------
ITEMS = {}  # id -> (V, guid)
for p in glob.glob(rp("Assets/_Project/Trade/Data/Items/*.asset")):
    t = read(p); d = {}
    for line in t.splitlines():
        m = re.match(r"^  (\w+): (.*)$", line)
        if m: d[m.group(1)] = m.group(2).strip()
    if "itemId" in d:
        mg = re.search(r"guid: (\w+)", read(p + ".meta"))
        ITEMS[d["itemId"]] = (float(d["basePrice"]), mg.group(1))
assert len(ITEMS) == 143, len(ITEMS)
def V(iid): return ITEMS[iid][0]
def GUID(iid): return ITEMS[iid][1]

# ---------- таблицы тем (зеркало FarmGenerator.cs T-ECON02) ----------
THEME_NAMES = {"Timber": "Лесозаготовка и лесопилка", "Crops": "Поля и теплицы", "Orchard": "Плодовый сад и дендрарий",
               "Livestock": "Скотоводство и птицеводство", "Apiary": "Пасека", "Fiber": "Волокно и ткачество",
               "Artisan": "Пекарня, сыроварня и консервация", "Carpentry": "Столярная и бондарная мастерская",
               "Herbal": "Травы, цветы и чаи"}
THEME_SELL_NEW = {
 "Timber": ["resource_wood_box", "resource_farm_timber_box", "resource_pressed_cork_box"],
 "Crops": ["resource_granulated_sugar_box", "resource_vegetable_oil_box", "resource_wheat_flour_grade_1_box", "resource_sunflower_seeds_box", "resource_fresh_farm_vegetables_box"],
 "Orchard": ["resource_apple_jam_box", "resource_cherry_preserves_box", "resource_dry_apple_cider_box", "resource_greenhouse_fruits_box", "resource_dry_white_table_wine_box", "resource_red_table_wine_box"],
 "Livestock": ["resource_salted_butter_box", "resource_mountain_wool_box", "resource_chicken_eggs_box", "resource_boiled_condensed_milk_box", "resource_salted_pork_fat_box", "resource_flight_dried_meat_box"],
 "Apiary": ["resource_beeswax_box", "resource_mountain_honey_box", "resource_honeycomb_box"],
 "Fiber": ["resource_filter_grade_silk_box", "resource_guild_cloth_box", "resource_lightweight_canvas_box", "resource_canvas_tarpaulin_box", "resource_canvas_apron_box", "resource_multilayer_felt_box", "resource_acoustic_felt_box"],
 "Artisan": ["resource_buckwheat_porridge_with_butter_box", "resource_butter_pancakes_box", "resource_cafeteria_menu_buffet_no5_box", "resource_rye_bread_primium_box", "resource_hard_mountain_cheese_box", "resource_butter_pretzel_box", "resource_honey_gingerbread_box"],
 "Carpentry": ["resource_aviation_plywood_box", "resource_oak_veneer_box", "resource_teak_beam_box", "resource_shellac_varnish_box", "resource_technical_cardboard_box", "resource_corrugated_cardboard_box_box", "resource_oak_barrel_50l_box", "resource_fiberboard_box"],
 "Herbal": ["resource_black_leaf_tea_primium_box", "resource_activated_charcoal_box", "resource_mountain_herbal_tea_box", "resource_sea_buckthorn_tea_box", "resource_ginger_tea_box", "resource_chicory_box"],
}
# старые списки (для детекта темы по текущему sell-набору ассета)
THEME_SELL_OLD = {k: list(v) for k, v in THEME_SELL_NEW.items()}
THEME_SELL_OLD["Fiber"] = THEME_SELL_OLD["Fiber"] + ["resource_mountain_wool_box"]
THEME_SELL_OLD["Artisan"] = THEME_SELL_OLD["Artisan"] + ["resource_salted_butter_box"]

LIFE = ["resource_cafeteria_menu_buffet_no5_box", "resource_rye_bread_primium_box", "resource_buckwheat_porridge_with_butter_box",
        "resource_hard_mountain_cheese_box", "resource_flight_dried_meat_box", "resource_salted_pork_fat_box",
        "resource_apple_jam_box", "resource_cherry_preserves_box", "resource_black_leaf_tea_primium_box",
        "resource_mountain_herbal_tea_box", "resource_ginger_tea_box", "resource_sea_buckthorn_tea_box",
        "resource_chicory_box", "resource_dry_white_table_wine_box", "resource_red_table_wine_box",
        "resource_surgical_silk_suture_box", "resource_activated_charcoal_box", "resource_mezium_fuel_m_100_box"]
THEME_INPUTS = {
 "Timber": ["resource_activated_charcoal_box", "resource_vegetable_oil_box", "resource_technical_rubber_box"],
 "Crops": ["resource_activated_charcoal_box", "resource_glass_vial_50ml_box", "resource_mountain_honey_box"],
 "Orchard": ["resource_granulated_sugar_box", "resource_pressed_cork_box", "resource_oak_barrel_50l_box", "resource_glass_vial_50ml_box"],
 "Livestock": ["resource_fresh_farm_vegetables_box", "resource_sunflower_seeds_box", "resource_wheat_flour_grade_1_box", "resource_vegetable_oil_box"],
 "Apiary": ["resource_greenhouse_fruits_box", "resource_fresh_farm_vegetables_box"],
 "Fiber": ["resource_mountain_wool_box", "resource_activated_charcoal_box", "resource_vegetable_oil_box"],
 "Artisan": ["resource_wheat_flour_grade_1_box", "resource_granulated_sugar_box", "resource_vegetable_oil_box", "resource_salted_butter_box", "resource_chicken_eggs_box", "resource_boiled_condensed_milk_box", "resource_mountain_honey_box", "resource_fresh_farm_vegetables_box", "resource_wood_box", "resource_farm_timber_box"],
 "Carpentry": ["resource_wood_box", "resource_farm_timber_box", "resource_pressed_cork_box", "resource_vegetable_oil_box"],
 "Herbal": ["resource_wood_box", "resource_fresh_farm_vegetables_box", "resource_greenhouse_fruits_box"],
}
THEME_RARE = {"Timber": "resource_raw_antigrav_box", "Crops": "resource_raw_mezium_box", "Orchard": "resource_honeycomb_box",
              "Livestock": "resource_beeswax_box", "Apiary": "resource_chicory_box", "Fiber": "resource_surgical_silk_suture_box",
              "Artisan": "resource_skol_5_bronze_box", "Carpentry": "resource_book_poetry_above_the_clouds_box",
              "Herbal": "resource_glass_vial_50ml_box"}
MEGA_SELL = ["resource_anti_corrosion_enamel_paint_box", "resource_borosilicate_glass_box", "resource_caustic_alkali_box",
 "resource_colored_glass_plumb_box", "resource_fireproof_ceramics_box", "resource_glass_vial_50ml_box", "resource_gmag_grease_s_4_box",
 "resource_mezium_fuel_m_100_box", "resource_mezium_mag_concentrate_box", "resource_mezium_neutralizer_n_7_box", "resource_mezium_oil_box",
 "resource_mezium_resistant_sealant_hm_200_box", "resource_mezium_skin_neutralizer_box", "resource_plumb_glass_writer_box",
 "resource_purified_antigrav_ag_1_box", "resource_refined_mezium_fuel_box", "resource_rigging_impregnation_pt_1_box",
 "resource_round_porthole_glass_box", "resource_seam_sealant_nm_300_box", "resource_technical_antigrav_ag_2_box",
 "resource_technical_graphite_box", "resource_technical_paraffin_box", "resource_universal_solvent_ru_5_box",
 "resource_sulfuric_acid_box", "resource_stabilized_mezium_m_1_box", "mesium_canister_v01", "antigrav_ingot_v01"]
CHEM = set(MEGA_SELL)

def E(iid, mult, cap, regen, ab, asl):  # entry spec
    return dict(id=iid, base=V(iid) * mult, cap=cap, regen=regen, ab=ab, asl=asl)

def farm_entries(theme):
    sells = THEME_SELL_NEW[theme]; rare = THEME_RARE[theme]
    out = [E(i, 0.9, 60, 0.05, 1, 0) for i in sells]
    if rare not in sells: out.append(E(rare, 1.35, 4, 0.0208, 1, 0))
    buy = []
    for i in THEME_INPUTS[theme] + LIFE:
        if i not in sells and i != rare and i not in buy: buy.append(i)
    out += [E(i, 1.5, 20, 0.0, 0, 1) for i in buy]  # rev4: 1.5xV — насыщение факторов съедает ~0.4xV, премия должна переживать равновесие
    return out

def entries_yaml(entries):
    lines = ["  items:"]
    for e in entries:
        lines.append(f"  - itemId: {e['id']}")
        lines.append(f"    definition: {{fileID: 11400000, guid: {GUID(e['id'])}, type: 2}}")
        lines.append(f"    basePrice: {fmt(e['base'])}")
        lines.append(f"    initialStock: {e['cap']}")
        lines.append(f"    regenPerTick: {fmt(e['regen'])}")
        lines.append("    factionRestriction: 0")
        lines.append(f"    allowBuy: {e['ab']}")
        lines.append(f"    allowSell: {e['asl']}")
    return "\n".join(lines) + "\n"

def patch_market_file(path, header, entries, description=None):
    t = read(path)
    if description:
        t, n = re.subn(r"^  description:.*?(?=^  tradeMode:)", lambda m: f"  description: {esc(description)}\n", t, flags=re.M | re.S)
        assert n == 1, (path, "description")
    for k, v in header.items():
        if k == "globalBuyPriceConfig":
            val = "{fileID: 0}" if v is None else f"{{fileID: 11400000, guid: {v}, type: 2}}"
            pat = r"^  globalBuyPriceConfig:.*$"
        else:
            val = fmt(v) if isinstance(v, float) else str(v)
            pat = rf"^  {k}:.*$"
        t, n = re.subn(pat, lambda m, k=k, val=val: f"  {k}: {val}", t, flags=re.M)
        assert n >= 1, (path, k)
    t, n = re.subn(r"^  items:.*$", lambda m: entries_yaml(entries).rstrip("\n"), t, flags=re.M | re.S, count=1)
    assert n == 1, (path, "items")
    emit(path, t)

def current_sell_set(path):
    t = read(path)
    return set(re.findall(r"- itemId: (\S+).*?allowBuy: 1\n\s+allowSell:", t, re.S))

def detect_theme(path):
    cur = current_sell_set(path)
    best, bestscore = None, -10 ** 9
    for theme, lst in THEME_SELL_OLD.items():
        s = set(lst); score = len(cur & s) * 3 - len(cur ^ s)
        if score > bestscore: best, bestscore = theme, score
    return best

def asset_guid(path):
    m = re.search(r"guid: (\w+)", read(path + ".meta")); return m.group(1)

GBP_PRIMUM = asset_guid(rp("Assets/_Project/Trade/Data/GlobalBuyPriceConfig.asset"))
GBP_ROAD = asset_guid(rp("Assets/_Project/Trade/Data/GlobalBuyPrices_Road.asset"))

# rev3: decayHalfLifeSeconds ферм 600 с (было 1800 у всех): факторы спроса/предложения
# затухают за сутки почти в ноль — маржа продуцент->потребитель живёт внутри дня,
# а не съедается накопленным supply. Примум/дороги/города — 1800 (стабильные полки).
FARM_HEADER = dict(tradeMode=0, buyAnyItem=0, sellCommission=1.0, buyCommission=1.0,
                   priceFloorRatio=0.5, priceCeilingRatio=5.0, regenMultiplier=1.0, decayHalfLifeSeconds=600)

def do_markets():
    print("markets:")
    for p in sorted(glob.glob(rp("Assets/_Project/Trade/Data/Markets/*.asset"))):
        t = read(p)
        m = re.search(r"^  locationId: (.+)$", t, re.M)
        if not m: continue
        loc = m.group(1).strip('"')
        name = os.path.basename(p)
        if loc == "PRIMIUM_TEST_ZONE":
            print(f"  skip {loc} (dev test)"); continue
        if loc == "PRIMIUM":
            entries = []
            for iid in sorted(ITEMS):
                if iid.startswith("gt_"):
                    entries.append(E(iid, 1.0, 5, 0.0083, 1, 1))
                elif iid in CHEM:
                    entries.append(E(iid, 10.8, 0, 0.0, 0, 1))
                else:
                    entries.append(E(iid, 10.8, 0, 0.0, 1, 1))
            patch_market_file(p, dict(FARM_HEADER, buyAnyItem=1, globalBuyPriceConfig=GBP_PRIMUM,
                                      priceFloorRatio=1.0, priceCeilingRatio=1.3, decayHalfLifeSeconds=1800),
                              entries,
                              "Примум — перерабатывающий центр. Скупает всё по сниженной ставке; продаёт только накопленное в скупке — в 12+ раз дороже фермы-производителя. Химию не продаёт (только мегаферма). Чертежи gt_* — собственное производство.")
            print(f"  {loc}: primium entries={len(entries)}"); continue
        if loc == "PRIMIUM_FARM_MEGA_1":
            entries = [E(i, 0.9, 18, 0.0417, 1, 0) for i in MEGA_SELL]
            buy = [("resource_raw_mezium_box", 1.6), ("resource_raw_antigrav_box", 1.6), ("resource_copper_box", 1.5), ("resource_technical_tin_box", 1.5)]
            entries += [E(i, mult, 20, 0.0, 0, 1) for i, mult in buy]
            entries += [E(i, 1.5, 20, 0.0, 0, 1) for i in LIFE if i not in CHEM]
            patch_market_file(p, dict(FARM_HEADER, decayHalfLifeSeconds=900), entries,
                              "Мегаферма «Рафинерия-1». Единственный продавец химии и топлива; закупает сырьё (мезий/антигравий) и провиант.")
            print(f"  {loc}: mega entries={len(entries)}"); continue
        if loc.startswith("ROAD TO"):
            entries = [E(i, 1.8, 12, 0.0417, 1, 1) for i in LIFE]
            patch_market_file(p, dict(FARM_HEADER, buyAnyItem=1, globalBuyPriceConfig=GBP_ROAD, decayHalfLifeSeconds=1800), entries,
                              "Придорожный склад: скупает всё по сниженной ставке, продаёт провиант и медикаменты.")
            print(f"  {loc}: road entries={len(entries)}"); continue
        if loc in ("secundus", "tertius", "quartus"):
            profiles = {
              "secundus": ["resource_raw_mezium_box", "resource_raw_antigrav_box", "resource_mezium_fuel_m_100_box", "resource_mezium_oil_box", "resource_refined_mezium_fuel_box", "resource_purified_antigrav_ag_1_box", "resource_technical_antigrav_ag_2_box", "antigrav_ingot_v01", "mesium_canister_v01", "resource_primium_forged_steel_box", "resource_steel_helmet_with_clips_box", "resource_sulfuric_acid_box", "resource_caustic_alkali_box"],
              "tertius": ["resource_mountain_wool_box", "resource_guild_cloth_box", "resource_lightweight_canvas_box", "resource_canvas_tarpaulin_box", "resource_filter_grade_silk_box", "resource_technical_rubber_box", "resource_mountain_honey_box", "resource_beeswax_box"],
              "quartus": ["resource_mezium_mag_concentrate_box", "resource_stabilized_mezium_m_1_box", "resource_technical_antigrav_ag_2_box", "resource_purified_antigrav_ag_1_box", "resource_technical_silver_box", "resource_technical_graphite_box", "resource_copper_box", "resource_glass_vial_50ml_box"],
            }[loc]
            entries = [E(i, 1.6, 20, 0.0, 0, 1) for i in profiles]
            entries += [E(i, 1.8, 12, 0.0417, 1, 1) for i in LIFE if i not in profiles]
            # стабы не имеют полей заголовка — пересобираем файл целиком
            mn = re.search(r"^  m_Name: (.*)$", t, re.M).group(1)
            dn = re.search(r"^  displayName: (.*)$", t, re.M).group(1)
            ms = re.search(r"m_Script: \{fileID: 11500000, guid: (\w+)", t).group(1)
            desc = {"secundus": "Военный анклав. Дефицит мезия и антигравия — платит премию; продаёт провиант.",
                    "tertius": "Торговый хаб. Покупает волокно, ткани и сырьё пасек; продаёт провиант.",
                    "quartus": "Научная станция. Покупает химию и техносирьё; продаёт провиант."}[loc]
            head = ("%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!114 &11400000\nMonoBehaviour:\n"
                    "  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n"
                    "  m_PrefabAsset: {fileID: 0}\n  m_GameObject: {fileID: 0}\n  m_Enabled: 1\n  m_EditorHideFlags: 0\n"
                    f"  m_Script: {{fileID: 11500000, guid: {ms}, type: 3}}\n  m_Name: {mn}\n"
                    "  m_EditorClassIdentifier: Assembly-CSharp::ProjectC.Trade.Config.MarketConfig\n"
                    f"  locationId: {loc}\n  displayName: {dn}\n  description: {esc(desc)}\n"
                    "  tradeMode: 0\n  buyAnyItem: 0\n  globalBuyPriceConfig: {fileID: 0}\n"
                    "  sellCommission: 1\n  buyCommission: 1\n  priceFloorRatio: 0.5\n  priceCeilingRatio: 5\n"
                    "  decayHalfLifeSeconds: 1800\n  regenMultiplier: 1\n  factionWireId: 0\n")
            emit(p, head + entries_yaml(entries))
            print(f"  {loc}: city entries={len(entries)}"); continue
        # фермы
        if loc == "PRIMIUM_FARM_0_0":
            theme, entries = "Crops", farm_entries("Crops")
            patch_market_file(p, FARM_HEADER, entries, "Ферма Примума 0-0 — поля и теплицы у города. Продаёт урожай и редкий товар; закупает входы и провиант.")
            print(f"  {loc}: warehouse->Crops entries={len(entries)}"); continue
        if loc == "PRIMIUM_FARM_1_1":
            theme, entries = "Artisan", farm_entries("Artisan")
            patch_market_file(p, FARM_HEADER, entries, "Фермерский склад 1-1 — пекарня и консервация. Продаёт готовую еду; закупает сырьё и провиант.")
            print(f"  {loc}: warehouse->Artisan entries={len(entries)}"); continue
        if loc in ("PRIMIUM_FARM_0_1", "PRIMIUM_FARM_0_2", "PRIMIUM_FARM_0_3", "PRIMIUM_FARM_0_4"):
            sells = sorted(current_sell_set(p))
            manual_inputs = {
              "PRIMIUM_FARM_0_1": ["resource_fresh_farm_vegetables_box", "resource_sunflower_seeds_box", "resource_wheat_flour_grade_1_box", "resource_mountain_honey_box", "resource_vegetable_oil_box"],
              "PRIMIUM_FARM_0_2": ["resource_activated_charcoal_box", "resource_granulated_sugar_box", "resource_mountain_wool_box", "resource_technical_rubber_box"],
              "PRIMIUM_FARM_0_3": ["resource_salted_butter_box", "resource_chicken_eggs_box", "resource_boiled_condensed_milk_box", "resource_vegetable_oil_box", "resource_fresh_farm_vegetables_box"],
              "PRIMIUM_FARM_0_4": ["resource_granulated_sugar_box", "resource_pressed_cork_box", "resource_oak_barrel_50l_box", "resource_activated_charcoal_box"],
            }[loc]
            entries = []
            for i in sells:
                if i.startswith("resource_skol_"): entries.append(E(i, 1.35, 4, 0.0208, 1, 0))
                else: entries.append(E(i, 0.9, 60, 0.05, 1, 0))
            buy = []
            for i in manual_inputs + LIFE:
                if i not in sells and i not in buy: buy.append(i)
            entries += [E(i, 1.5, 20, 0.0, 0, 1) for i in buy]
            patch_market_file(p, FARM_HEADER, entries)
            print(f"  {loc}: manual sells={len(sells)} buys={len(buy)}"); continue
        theme = detect_theme(p)
        entries = farm_entries(theme)
        patch_market_file(p, FARM_HEADER, entries,
                          f"Фермерский рынок. Тема: {THEME_NAMES[theme]}. Продаёт свой продукт и редкий связанный товар; закупает входы производства и провиант/медикаменты.")
        print(f"  {name}: theme={theme} entries={len(entries)}")

def do_global_buys():
    print("global buys:")
    for fname, mult in [("GlobalBuyPriceConfig.asset", 0.18), ("GlobalBuyPrices_Road.asset", 0.30)]:
        p = rp("Assets/_Project/Trade/Data", fname)
        t = read(p)
        lines = ["  entries:"]
        for iid in sorted(ITEMS):
            lines.append(f"  - itemId: {iid}")
            lines.append(f"    definition: {{fileID: 11400000, guid: {GUID(iid)}, type: 2}}")
            lines.append(f"    buyPrice: {fmt(V(iid) * mult)}")
        t, n = re.subn(r"^  entries:.*$", lambda m: "\n".join(lines), t, flags=re.M | re.S, count=1)
        assert n == 1, fname
        emit(p, t)
        print(f"  {fname}: x{mult} entries=143")

# ---------- расписания и префабы ----------
# legs[cycle], prefClass, seed, buyItems[(id, qty)], displayName
ROUTES = {
 "SCH-NPC-001": (["PRIMIUM_FARM_0_0", "PRIMIUM_FARM_0_3", "PRIMIUM_FARM_0_1", "PRIMIUM_FARM_0_2", "PRIMIUM_FARM_0_4"], 1, 25000,
   [("resource_fresh_farm_vegetables_box", 5), ("resource_wheat_flour_grade_1_box", 5), ("resource_vegetable_oil_box", 4), ("resource_granulated_sugar_box", 4),
    ("resource_buckwheat_porridge_with_butter_box", 4), ("resource_rye_bread_primium_box", 4), ("resource_cafeteria_menu_buffet_no5_box", 4),
    ("resource_mountain_wool_box", 4), ("resource_guild_cloth_box", 4), ("resource_salted_butter_box", 4),
    ("resource_wood_box", 4), ("resource_farm_timber_box", 4), ("resource_aviation_plywood_box", 3), ("resource_oak_barrel_50l_box", 2),
    ("resource_dry_white_table_wine_box", 3), ("resource_red_table_wine_box", 3), ("resource_imported_olive_oil_box", 3)],
   "Кольцо ферм Примума"),
 "SCH-NPC-002": (["PRIMIUM_FARM_0_0", "PRIMIUM_FARM_0_3"], 0, 8000,
   [("resource_fresh_farm_vegetables_box", 4), ("resource_wheat_flour_grade_1_box", 4), ("resource_granulated_sugar_box", 3),
    ("resource_buckwheat_porridge_with_butter_box", 3), ("resource_rye_bread_primium_box", 3)],
   "Челнок Примум — поля — пекарня"),
 "SCH-NPC-LIGHT-DEFAULT": (["PRIMIUM_FARM_MEGA_1", "PRIMIUM_FARM_0_0"], 0, 8000,
   [("resource_mezium_fuel_m_100_box", 5)],
   "Топливный челнок мегафермы"),
 "SCH-NPC-MEDIUM-DEFAULT": (["HIMALAYA_1_0", "HIMALAYA_1_1", "HIMALAYA_2_0", "HIMALAYA_3_0"], 1, 25000,
   [("resource_fresh_farm_vegetables_box", 6), ("resource_wheat_flour_grade_1_box", 5), ("resource_sunflower_seeds_box", 4), ("resource_granulated_sugar_box", 3),
    ("resource_guild_cloth_box", 5), ("resource_lightweight_canvas_box", 4), ("resource_acoustic_felt_box", 3),
    ("resource_rye_bread_primium_box", 5), ("resource_hard_mountain_cheese_box", 3), ("resource_cafeteria_menu_buffet_no5_box", 4)],
   "Запад Гималаев"),
 "SCH-NPC-HEAVY-DEFAULT": (["HIMALAYA_5_0", "HIMALAYA_7_0", "PRIMIUM_FARM_MEGA_1", "HIMALAYA_10_0"], 2, 60000,
   [("resource_raw_mezium_box", 6), ("resource_mezium_fuel_m_100_box", 9)],
   "Восток и химия"),
 "SCH-NPC-HEAVYII-DEFAULT": (["PRIMIUM_FARM_MEGA_1", "PRIMIUM_FARM_0_3", "PRIMIUM_FARM_0_1"], 3, 150000,
   [("resource_mezium_fuel_m_100_box", 28), ("resource_buckwheat_porridge_with_butter_box", 11),
    ("resource_rye_bread_primium_box", 11), ("resource_hard_mountain_cheese_box", 6), ("resource_chicken_eggs_box", 8), ("resource_salted_pork_fat_box", 7)],
   "Топливный/HIM рейс Пещеры"),
 "SCH-NPC-АЛЬБАТРОС": (["HIMALAYA_7_0", "HIMALAYA_8_0", "HIMALAYA_9_0"], 2, 60000,
   [("resource_wood_box", 5), ("resource_farm_timber_box", 4),
    ("resource_rye_bread_primium_box", 8), ("resource_hard_mountain_cheese_box", 6), ("resource_cafeteria_menu_buffet_no5_box", 7)],
   "Север центральной гряды"),
 "SCH-NPC-ВАВИЛОН": (["HIMALAYA_10_0", "HIMALAYA_6_0", "PRIMIUM_FARM_MEGA_1"], 3, 150000,
   [("resource_raw_mezium_box", 8), ("resource_fresh_farm_vegetables_box", 11), ("resource_wheat_flour_grade_1_box", 10),
    ("resource_cafeteria_menu_buffet_no5_box", 10), ("resource_rye_bread_primium_box", 8), ("resource_mezium_fuel_m_100_box", 14)],
   "Дальний восток — сырьё в Рафинерию"),
 "SCH-NPC-ГИГАНТ": (["PRIMIUM", "PRIMIUM_FARM_MEGA_1", "secundus"], 3, 150000,
   [("resource_mezium_fuel_m_100_box", 24), ("resource_purified_antigrav_ag_1_box", 12), ("resource_technical_antigrav_ag_2_box", 12),
    ("mesium_canister_v01", 16), ("antigrav_ingot_v01", 10), ("resource_sulfuric_acid_box", 8), ("resource_refined_mezium_fuel_box", 12)],
   "Химия — военному анклаву"),
 "SCH-NPC-МАСТОДОНТ": (["PRIMIUM", "PRIMIUM_FARM_0_3", "PRIMIUM_FARM_0_1", "PRIMIUM_FARM_0_2", "PRIMIUM_FARM_0_4"], 3, 150000,
   [("resource_buckwheat_porridge_with_butter_box", 24), ("resource_rye_bread_primium_box", 24), ("resource_cafeteria_menu_buffet_no5_box", 20),
    ("resource_hard_mountain_cheese_box", 12), ("resource_mountain_wool_box", 16), ("resource_guild_cloth_box", 14),
    ("resource_aviation_plywood_box", 16), ("resource_oak_barrel_50l_box", 10), ("resource_red_table_wine_box", 12), ("resource_imported_olive_oil_box", 10)],
   "Скупщик Примума (субсидируемый)"),
 "SCH-NPC-СИЛЬФИДА": (["PRIMIUM_FARM_MEGA_1", "PRIMIUM_FARM_0_0"], 1, 25000,
   [("resource_mezium_fuel_m_100_box", 12)],
   "Топливо с Рафинерии"),
}
def schedule_key_for(path):
    base = os.path.basename(path)
    if "Courier" in base: return "SCH-NPC-001"
    if "Trader" in base: return "SCH-NPC-002"
    norm = base.upper().replace("_", "-")
    for k in ("HEAVYII-DEFAULT", "LIGHT-DEFAULT", "MEDIUM-DEFAULT", "HEAVY-DEFAULT"):
        if k in norm: return "SCH-NPC-" + k
    folder = os.path.basename(os.path.dirname(path))
    return "SCH-NPC-" + folder.upper()

def do_schedules():
    print("schedules:")
    for p in sorted(glob.glob(rp("Assets/_Project/**/NpcShipSchedule_*.asset"), recursive=True)):
        key = schedule_key_for(p)
        if key not in ROUTES:
            print(f"  skip {p} key={key}"); continue
        legs, pref, seed, buy, disp = ROUTES[key]
        bad = [i for i, q in buy if i not in ITEMS]
        assert not bad, (key, bad)
        buy = [(i, q) for i, q in buy if i in ITEMS]
        # дедуп по itemId
        seen = {}; 
        for i, q in buy: seen[i] = max(seen.get(i, 0), q)
        buy = sorted(seen.items())
        t = read(p)
        ms = re.search(r"m_Script: \{fileID: 11500000, guid: (\w+)", t).group(1)
        mn = re.search(r"^  m_Name: (.*)$", t, re.M).group(1)
        sid_line = "scheduleId: " + re.search(r"^\s*scheduleId: (.*)$", t, re.M).group(1)
        mean_iv = re.search(r"meanArrivalIntervalSec: ([\d.]+)", t).group(1)
        std = re.search(r"arrivalIntervalStdDev: ([\d.]+)", t).group(1)
        spc = re.search(r"minArrivalSpacingSec: ([\d.]+)", t).group(1)
        out = ["%YAML 1.1", "%TAG !u! tag:unity3d.com,2011:", "--- !u!114 &11400000", "MonoBehaviour:",
               "  m_ObjectHideFlags: 0", "  m_CorrespondingSourceObject: {fileID: 0}", "  m_PrefabInstance: {fileID: 0}",
               "  m_PrefabAsset: {fileID: 0}", "  m_GameObject: {fileID: 0}", "  m_Enabled: 1", "  m_EditorHideFlags: 0",
               f"  m_Script: {{fileID: 11500000, guid: {ms}, type: 3}}", f"  m_Name: {mn}",
               "  m_EditorClassIdentifier: Assembly-CSharp::ProjectC.PeacefulShip.Stations.NpcShipSchedule",
               f"  {sid_line}", f"  displayName: {esc(disp)}", "  scheduleType: 0", "  routes:"]
        cyc = legs + [legs[0]]
        for a, b in zip(cyc, cyc[1:]):
            out += [f"  - fromLocationId: {a}", f"    toLocationId: {b}", "    dwellTimeSec: 60",
                    "    dwellRandomAddMinSec: 0", "    dwellRandomAddMaxSec: 60", "    flightDurationSec: 0",
                    f"    preferredShipClass: {pref}", "    demandCategory: 0"]
        out += [f"  meanArrivalIntervalSec: {mean_iv}", f"  arrivalIntervalStdDev: {std}", f"  minArrivalSpacingSec: {spc}",
                "  minDwellTimeSec: 60", "  maxDwellTimeSec: 120", "  cargoTrade:",
                "    useUnlimitedCredits: 0", f"    startingCredits: {fmt(seed)}", "    sellAllOnArrival: 1",
                "    buyConfiguredItemsAfterSell: 1", "    randomTradeItems: 0", "    buyItems:"]
        guard = GUARDS.get(key, 1.3)  # rev2: жёсткий guard — насыщенный продуцент (до 2.25xV) не покупаем
        for iid, q in buy:
            out += ["    - tradeItem: {fileID: 0}", f"      itemId: {iid}", f"      desiredQuantity: {q}",
                    "      sellOnArrival: 1", "      maxKeepQuantity: 0", f"      maxBuyPriceFactor: {fmt(guard)}"]
        emit(p, "\n".join(out) + "\n")
        print(f"  {key}: legs={len(legs)} buy={len(buy)} seed={seed}")

GUARDS = {"SCH-NPC-ГИГАНТ": 1.6}  # химия анклаву терпит более широкий коридор продуцента

PREFAB_ASSIGN = {  # stem префаба -> ключ расписания
 "Лорейн": "SCH-NPC-LIGHT-DEFAULT", "Скат": "SCH-NPC-LIGHT-DEFAULT", "Шмель": "SCH-NPC-LIGHT-DEFAULT",
 "Горгона": "SCH-NPC-001", "Жук": "SCH-NPC-001", "Угольщик": "SCH-NPC-MEDIUM-DEFAULT",
 "Летучий": "SCH-NPC-MEDIUM-DEFAULT", "Торренс": "SCH-NPC-MEDIUM-DEFAULT", "Сильфида": "SCH-NPC-СИЛЬФИДА",
 "Альбатрос": "SCH-NPC-АЛЬБАТРОС", "Берег": "SCH-NPC-HEAVY-DEFAULT", "Ветроворот": "SCH-NPC-ВАВИЛОН",
 "Олимп": "SCH-NPC-ВАВИЛОН", "Река": "SCH-NPC-АЛЬБАТРОС", "Странник": "SCH-NPC-АЛЬБАТРОС", "Цитадель": "SCH-NPC-HEAVY-DEFAULT",
 "Вавилон": "SCH-NPC-ВАВИЛОН", "Гигант": "SCH-NPC-ГИГАНТ", "Мастодонт": "SCH-NPC-МАСТОДОНТ", "Пещера": "SCH-NPC-HEAVYII-DEFAULT",
}
CAP_BY_FLIGHT = {0: (48, 400, 3), 1: (140, 1200, 8), 2: (360, 3500, 24), 3: (720, 7000, 48)}

def do_prefabs():
    print("prefabs:")
    guid_by_key = {}
    for p in glob.glob(rp("Assets/_Project/**/NpcShipSchedule_*.asset"), recursive=True):
        guid_by_key[schedule_key_for(p)] = asset_guid(p)
    for p in sorted(glob.glob(rp("Assets/_Project/Prefabs/Ships/*.prefab"))):
        stem = os.path.splitext(os.path.basename(p))[0]
        t = read(p)
        fc = re.search(r"shipFlightClass: (\d+)", t)
        if not fc: continue
        flight = int(fc.group(1)); slots, wt, vol = CAP_BY_FLIGHT[flight]
        t2 = re.sub(r"baseMaxCargoSlots: [\d.]+", f"baseMaxCargoSlots: {slots}", t)
        t2 = re.sub(r"baseMaxCargoWeight: [\d.]+", f"baseMaxCargoWeight: {wt}", t2)
        t2 = re.sub(r"baseMaxCargoVolume: [\d.]+", f"baseMaxCargoVolume: {vol}", t2)
        note = ""
        if stem in PREFAB_ASSIGN:
            g = guid_by_key[PREFAB_ASSIGN[stem]]
            t2, n = re.subn(r"(schedule: \{fileID: \d+, guid: )\w+", rf"\g<1>{g}", t2, count=1)
            note = f"schedule->{PREFAB_ASSIGN[stem]} n={n}"
        if t2 != t:
            emit(p, t2)
            print(f"  {stem}: flight={flight} cap=({slots},{wt},{vol}) {note}")
        else:
            print(f"  {stem}: без изменений (flight={flight})")

def main():
    global DRY
    ap = argparse.ArgumentParser(); ap.add_argument("--dry-run", action="store_true")
    ap.add_argument("--only", default="", help="markets|globals|schedules|prefabs")
    a = ap.parse_args(); DRY = a.dry_run
    if not a.only or a.only == "markets": do_markets()
    if not a.only or a.only == "globals": do_global_buys()
    if not a.only or a.only == "schedules": do_schedules()
    if not a.only or a.only == "prefabs": do_prefabs()
    print("DONE", "dry" if DRY else "written")

if __name__ == "__main__":
    main()

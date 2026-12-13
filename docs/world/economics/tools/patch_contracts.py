#!/usr/bin/env python3
# patch_contracts.py (T-CON01) — перепись ContractCatalog.asset под 05_CONTRACTS.md:
#   * добавляет все 59 ферм HIMALAYA_* в locations (enabled=1);
#   * достраивает полную матрицу дистанций для всех включённых локаций
#     (прежние 78 пар Примум-района сохраняются как есть);
#   * вписывает в contractTypes дистанционную формулу срока (05 §4): referenceSpeedMps/
#     timeLimitFactor/timeBufferSeconds/minTimeLimitSeconds, timeLimitSeconds=0 (легаси выключен).
# Координаты: мировые позиции prefab-инстансов FARM_GEN_Himalaya_* в WorldScene_0_0.unity
# (контейнер HimalayaEast_Generated у origin сцены; извлечено 2026-12-13, 59/59),
# ручные фермы/мега — центры из HimalayaEastLayout.ProtectedSettlements,
# города/доро́ги — TRS-позиции их MarketZone (сходятся с прежним графом каталога: 31.7/52.0/47.0 км от Примума).
# PRIMIUM_FARM_1_1 и PRIMIUM_TEST_ZONE остаются disabled: у них нет размещённых MarketZone.
# Идемпотентен: повторный запуск ничего не меняет.
import argparse, math, os, re, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..", ".."))
ASSET = os.path.join(ROOT, "Assets/_Project/Trade/Resources/ContractCatalog.asset")

COORDS = {
    "PRIMIUM": (40241, 39939),
    "SECUNDUS": (16364, 61163), "TERTIUS": (4457, 2288), "QUARTUS": (76306, 70050),
    "PRIMIUM_FARM_0_0": (45402, 39554), "PRIMIUM_FARM_0_1": (45299, 37614),
    "PRIMIUM_FARM_0_2": (46802, 36455), "PRIMIUM_FARM_0_3": (46753, 35352),
    "PRIMIUM_FARM_0_4": (47714, 34877),
    "PRIMIUM_FARM_MEGA_1": (56538, 24630),
    "ROAD TO SECUND": (16364, 61163), "ROAD TO TERTIUS": (4457, 2288), "ROAD TO QUARTUS": (76306, 70050),
    "HIMALAYA_1_0": (48452, 40070), "HIMALAYA_1_1": (49678, 43002), "HIMALAYA_1_2": (50714, 45942),
    "HIMALAYA_1_3": (51630, 48718), "HIMALAYA_1_4": (52352, 51712),
    "HIMALAYA_2_0": (51572, 40467), "HIMALAYA_2_1": (52514, 37520), "HIMALAYA_2_2": (53455, 34517),
    "HIMALAYA_2_3": (54531, 31991), "HIMALAYA_2_4": (55825, 29267),
    "HIMALAYA_3_0": (54822, 39497), "HIMALAYA_3_1": (55537, 42253), "HIMALAYA_3_2": (56238, 45376),
    "HIMALAYA_3_3": (56649, 48377), "HIMALAYA_3_4": (57330, 51617), "HIMALAYA_3_5": (58088, 54578),
    "HIMALAYA_4_0": (58160, 38998), "HIMALAYA_4_1": (58405, 36257), "HIMALAYA_4_2": (58548, 33300),
    "HIMALAYA_4_3": (58498, 30366), "HIMALAYA_4_4": (58368, 27137),
    "HIMALAYA_5_0": (61278, 38855), "HIMALAYA_5_1": (61168, 35929), "HIMALAYA_5_2": (61342, 32653),
    "HIMALAYA_5_3": (61226, 29659), "HIMALAYA_5_4": (61238, 26631),
    "HIMALAYA_6_0": (64576, 38862), "HIMALAYA_6_1": (65267, 35955), "HIMALAYA_6_2": (65701, 33274),
    "HIMALAYA_6_3": (66429, 30510), "HIMALAYA_6_4": (67048, 27848), "HIMALAYA_6_5": (67799, 24886),
    "HIMALAYA_6_6": (68814, 22033),
    "HIMALAYA_7_0": (67834, 39635), "HIMALAYA_7_1": (68809, 42564), "HIMALAYA_7_2": (69996, 45630),
    "HIMALAYA_7_3": (71240, 48425), "HIMALAYA_7_4": (72425, 51478), "HIMALAYA_7_5": (73773, 54151),
    "HIMALAYA_8_0": (70974, 40175), "HIMALAYA_8_1": (71319, 37420), "HIMALAYA_8_2": (72014, 34313),
    "HIMALAYA_8_3": (72622, 31394), "HIMALAYA_8_4": (73282, 28764), "HIMALAYA_8_5": (74288, 25659),
    "HIMALAYA_8_6": (75044, 22476), "HIMALAYA_8_7": (75910, 19917), "HIMALAYA_8_8": (76925, 17352),
    "HIMALAYA_9_0": (74144, 40012), "HIMALAYA_9_1": (74822, 42626), "HIMALAYA_9_2": (75682, 45432),
    "HIMALAYA_9_3": (76719, 48416), "HIMALAYA_9_4": (77393, 51038), "HIMALAYA_9_5": (78144, 54216),
    "HIMALAYA_10_0": (77196, 39793), "HIMALAYA_10_1": (77174, 37015), "HIMALAYA_10_2": (77257, 34238),
    "HIMALAYA_10_3": (77194, 31503), "HIMALAYA_10_4": (76844, 28408),
}
TYPE_TIME = {  # type -> (referenceSpeedMps, timeLimitFactor, timeBufferSeconds, minTimeLimitSeconds)
    0: (20, 1, 600, 900),    # Standard
    1: (40, 1, 420, 900),    # Urgent
    2: (25, 1, 900, 1200),   # Receipt
}

def parse_asset(text):
    head = text.split("  locations:")[0]
    locs = re.findall(r"  - locationId: (.*)\n    enabled: (\d)", text)
    dists = re.findall(r"  - fromLocationId: (.*)\n    toLocationId: (.*)\n    distanceKm: ([\d.]+)", text)
    types_raw = text.split("  contractTypes:")[1]
    types = []
    for block in re.finditer(r"  - type: (\d)\n(.*?)(?=\n  - type: |\Z)", types_raw, re.S):
        fields = {}
        order = []
        for line in block.group(2).strip("\n").splitlines():
            m = re.match(r"\s+(\w+): (.*)$", line)
            if m:
                fields[m.group(1)] = m.group(2)
                order.append(m.group(1))
        types.append((int(block.group(1)), order, fields))
    return head, locs, dists, types

def dist_km(a, b):
    ax, az = COORDS[a]; bx, bz = COORDS[b]
    return max(0.05, round(math.hypot(ax - bx, az - bz) / 1000.0, 3))

def build(head, locs, dists, types):
    enabled = [loc for loc, en in locs if en == "1"]
    names = [loc for loc, _ in locs]
    for loc in COORDS:
        if loc not in names:
            locs.append((loc, "1"))
        elif locs[names.index(loc)][1] != "1" and loc.startswith("HIMALAYA"):
            locs[names.index(loc)] = (loc, "1")
    enabled = [loc for loc, en in locs if en == "1"]
    have = {frozenset((a, b)) for a, b, _ in dists}
    added = 0
    for i in range(len(enabled)):
        for j in range(i + 1, len(enabled)):
            pair = frozenset((enabled[i], enabled[j]))
            if pair in have: continue
            dists.append((enabled[i], enabled[j], f"{dist_km(enabled[i], enabled[j]):g}"))
            have.add(pair); added += 1
    out = [head + "  locations:\n"]
    for loc, en in locs:
        out.append(f"  - locationId: {loc}\n    enabled: {en}\n")
    out.append("  distances:\n")
    for a, b, d in dists:
        out.append(f"  - fromLocationId: {a}\n    toLocationId: {b}\n    distanceKm: {d}\n")
    out.append("  contractTypes:\n")
    for typ, order, fields in types:
        out.append(f"  - type: {typ}\n")
        ref, factor, buf, mn = TYPE_TIME[typ]
        new_fields = {
            "timeLimitSeconds": "0",
            "referenceSpeedMps": str(ref),
            "timeLimitFactor": str(factor),
            "timeBufferSeconds": str(buf),
            "minTimeLimitSeconds": str(mn),
        }
        emitted = set()
        for key in order:
            if key in new_fields:
                out.append(f"    {key}: {new_fields[key]}\n"); emitted.add(key)
            else:
                out.append(f"    {key}: {fields[key]}\n"); emitted.add(key)
        for key, val in new_fields.items():
            if key not in emitted:
                out.append(f"    {key}: {val}\n")
    return "".join(out), added, len(enabled), len(dists)

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--dry-run", action="store_true")
    args = ap.parse_args()
    text = open(ASSET, encoding="utf-8").read()
    head, locs, dists, types = parse_asset(text)
    new_text, added, n_enabled, n_dists = build(head, list(locs), list(dists), types)
    changed = new_text != text
    print(f"enabled locations={n_enabled} distances={n_dists} added_pairs={added} changed={changed}")
    if args.dry_run:
        print("dry-run: not writing")
        return 0
    if changed:
        with open(ASSET, "w", encoding="utf-8", newline="\n") as f:
            f.write(new_text)
        print("written", ASSET)
    return 0

if __name__ == "__main__":
    sys.exit(main())

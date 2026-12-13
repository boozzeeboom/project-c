#!/usr/bin/env python3
# check_contracts.py (T-CON01) — оффлайн-проверка контрактной сети без Unity:
#   1) ContractCatalog.Validate-совместимость: >=2 enabled, полная матрица дистанций >0;
#   2) для каждой включённой локации и каждого типа есть кандидат генерации по правилам 05 §3
#      (товар: allowBuy в отправлении, цена <=2.0×V; сток>0 для Standard/Urgent;
#       назначение: allowSell или buyAnyItem) — по живым MarketConfig/Data Items;
#   3) таблица сроков типовых плеч по формуле 05 §4.
# Выход: код 0 = всё ок, 1 = есть проблемы. Запуск: python docs/world/economics/tools/check_contracts.py
import glob, math, os, re, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..", ".."))

def read(p):
    with open(p, encoding="utf-8", errors="ignore") as f: return f.read()

def norm(s): return (s or "").strip().upper()

# --- канонические цены V из TradeItemDefinition ---
V = {}
for p in glob.glob(os.path.join(ROOT, "Assets/_Project/Trade/Data/Items/*.asset")):
    t = read(p)
    iid = re.search(r"^  itemId: (\S+)$", t, re.M)
    bp = re.search(r"^  basePrice: ([\d.]+)$", t, re.M)
    if iid and bp: V[iid.group(1)] = float(bp.group(1))

# --- рынки ---
markets = {}  # norm loc -> dict(buy_any, items{id: (price, stock, allowBuy, allowSell)})
for p in glob.glob(os.path.join(ROOT, "Assets/_Project/Trade/Data/Markets/*.asset")):
    t = read(p)
    loc = re.search(r"^  locationId: (.*)$", t, re.M)
    if not loc: continue
    items = {}
    for m in re.finditer(
        r"- itemId: (\S+)\n\s+definition: \{fileID:[^}]*\}\n\s+basePrice: ([\d.]+)\n\s+initialStock: (\d+)\n"
        r"\s+regenPerTick: ([\d.]+)\n\s+factionRestriction: \d+\n\s+allowBuy: (\d)\n\s+allowSell: (\d)", t):
        items[m.group(1)] = (float(m.group(2)), int(m.group(3)), m.group(5) == "1", m.group(6) == "1")
    buy_any = re.search(r"^  buyAnyItem: (\d)$", t, re.M)
    markets[norm(loc.group(1))] = dict(buy_any=bool(buy_any and buy_any.group(1) == "1"), items=items, file=os.path.basename(p))

# --- каталог контрактов ---
cat = read(os.path.join(ROOT, "Assets/_Project/Trade/Resources/ContractCatalog.asset"))
locs = [(norm(a), b == "1") for a, b in re.findall(r"  - locationId: (.*)\n    enabled: (\d)", cat)]
enabled = [a for a, e in locs if e]
dists = {}
for a, b, d in re.findall(r"  - fromLocationId: (.*)\n    toLocationId: (.*)\n    distanceKm: ([\d.]+)", cat):
    dists[frozenset((norm(a), norm(b)))] = float(d)
types = {}
for m in re.finditer(r"  - type: (\d)\n(.*?)(?=\n  - type: |\Z)", cat.split("  contractTypes:")[1], re.S):
    f = dict(re.findall(r"^\s+(\w+): (.*)$", m.group(2), re.M))
    types[int(m.group(1))] = f

problems = []
if len(enabled) < 2: problems.append("enabled locations < 2")
for i, a in enumerate(enabled):
    for b in enabled[i + 1:]:
        d = dists.get(frozenset((a, b)))
        if d is None: problems.append(f"missing distance {a}<->{b}")
        elif d <= 0: problems.append(f"distance<=0 {a}<->{b}")
for a in enabled:
    if a not in markets: problems.append(f"enabled location {a} has no MarketConfig")
print(f"locations: {len(locs)} total, {len(enabled)} enabled; distances: {len(dists)} (expect {len(enabled)*(len(enabled)-1)//2})")

def time_limit(typ, dist_km):
    f = types[typ]
    ref = float(f.get("referenceSpeedMps", 0) or 0)
    if ref <= 0: return float(f.get("timeLimitSeconds", 0) or 0)
    return max(float(f.get("minTimeLimitSeconds", 0) or 0),
               dist_km * 1000.0 / ref * float(f.get("timeLimitFactor", 1) or 0) + float(f.get("timeBufferSeconds", 0) or 0))

TYPE_NAMES = {0: "Standard", 1: "Urgent", 2: "Receipt"}
def candidates(origin, typ):
    """(item, dest, qty) список допустимых офферов для типа в точке отправления (05 §3)."""
    om = markets.get(origin)
    if not om: return []
    is_receipt = typ == 2
    out = []
    for item, (price, stock, allow_buy, _) in om["items"].items():
        if not allow_buy or price <= 0: continue
        v = V.get(item)
        if not v or price > 2.0 * v: continue
        if not is_receipt and stock <= 0: continue
        dests = [d for d in enabled if d != origin and (
            markets[d]["buy_any"] or (item in markets[d]["items"] and markets[d]["items"][item][3]))]
        if dests: out.append((item, dests))
    return out

empty = 0
for typ in sorted(types):
    bad = []
    for loc in enabled:
        if not candidates(loc, typ): bad.append(loc)
    print(f"type {TYPE_NAMES.get(typ, typ)}: locations without candidates: {len(bad)}")
    for loc in bad: print(f"  EMPTY {loc}")
    empty += len(bad)
problems += [f"{empty} (location,type) pairs without candidates"] if empty else []

print("\ntime limits (s) / examples:")
for a, b in [("PRIMIUM", "PRIMIUM_FARM_0_3"), ("PRIMIUM", "PRIMIUM_FARM_MEGA_1"),
             ("PRIMIUM", "HIMALAYA_1_0"), ("HIMALAYA_5_0", "HIMALAYA_10_0"),
             ("PRIMIUM", "SECUNDUS"), ("TERTIUS", "QUARTUS"),
             ("PRIMIUM_FARM_0_0", "HIMALAYA_8_8")]:
    d = dists.get(frozenset((a, b)))
    if d is None: continue
    print(f"  {a} -> {b}: {d:.1f} km | " + " ".join(f"{TYPE_NAMES[t]}={time_limit(t, d):.0f}s" for t in sorted(types)))

if problems:
    print(f"\nFAIL ({len(problems)}):")
    for p in problems[:30]: print(" -", p)
    sys.exit(1)
print("\nOK: catalog complete, every enabled location can generate every contract type.")

#!/usr/bin/env python3
# sim_economy.py (T-ECON01) — автономная симуляция экономики Project C без Unity.
#
# Читает живые ассеты репозитория:
#   Assets/_Project/Trade/Data/Items/*.asset          (TradeItemDefinition: V, вес, объём, слоты)
#   Assets/_Project/Trade/Data/Markets/*.asset        (MarketConfig: basePrice/stock/regen/allow*, комиссии, коридор)
#   Assets/_Project/Trade/Data/GlobalBuyPrices*.asset (buyAnyItem-цены скупки)
#   Assets/_Project/**/NpcShipSchedule_*.asset        (маршруты, buyItems, unlimited/random-флаги)
#
# Воспроизводит серверную механику TradeWorld/PriceFormula:
#   price = base*(1+demand-supply)*event, кламп [floor*base, ceil*base];
#   покупка: demand += 0.02*qty (max 1.5), сток -= qty; продажа: supply += 0.02*qty, сток += qty;
#   decay demand/supply: half-life 1800 с; игровой день = 3600 с => x0.25/сутки;
#   реген: cap*regenPerTick*regenMult за тик, тиков/сутки = 12 (тик 300 с), только вверх к cap.
# NPC dwell (NpcCargoService): unload всего допустимого -> load по buyItems (или random до упора).
#
# Режимы:
#   --mode current  текущая механика как в коде (unlimited кошельки из ассетов, NPC-продажа x0.8 после ApplySell,
#                   атомарная покупка в configured-режиме, ghost-трейдеры MarketTrader включены, capacity static)
#   --mode tuned    целевая механика T-ECON02 (кошельки с сидом по классу + топ-ап при банкротстве,
#                   NPC-продажа по sellCommission/global-цене рынка ДО пересчёта, частичная покупка,
#                   price-guard maxBuyPriceFactor*V, ghost-трейдеры выключены, capacity tuned)
#
# Дистанции: схематичная карта км (см. COORDS) — центры из HimalayaEastLayout/дисков ферм,
# шаги централей ~3.2 км, веток ~3 км. Скорости крейсерские по классам — допущение, правится CLI.
import argparse, csv, glob, heapq, math, os, random, re, statistics, sys
from collections import defaultdict

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..", ".."))

def read(path):
    with open(path, encoding="utf-8", errors="ignore") as f:
        return f.read()

def field2(text, key):
    m = re.search(rf"^  {key}: (.*)$", text, re.M)
    return m.group(1).strip() if m else None

def load_items():
    items = {}
    for p in sorted(glob.glob(os.path.join(ROOT, "Assets/_Project/Trade/Data/Items/*.asset"))):
        t = read(p); d = {}
        for line in t.splitlines():
            m = re.match(r"^  (\w+): (.*)$", line)
            if m: d[m.group(1)] = m.group(2).strip()
        if "itemId" in d:
            items[d["itemId"]] = dict(
                V=float(d.get("basePrice", 0)), w=float(d.get("weight", 1)),
                v=float(d.get("volume", 0.1)), slots=int(float(d.get("slots", 1))))
    return items

def load_global_buys():
    out = {}
    for p in sorted(glob.glob(os.path.join(ROOT, "Assets/_Project/Trade/Data/GlobalBuyPrice*.asset"))):
        t = read(p)
        ents = {}
        for m in re.finditer(r"- itemId: (\S+).*?\n\s+definition:.*?\n\s+buyPrice: ([\d.]+)", t, re.S):
            ents[m.group(1)] = float(m.group(2))
        out[os.path.basename(p)] = ents
    return out

def parse_market(path):
    t = read(path)
    def g(k, default=None):
        m = re.search(rf"^  {k}: (.*)$", t, re.M)
        return m.group(1).strip() if m else default
    loc = g("locationId")
    if not loc: return None
    gb = g("globalBuyPriceConfig", "")
    m = re.search(r"guid: (\w+)", gb or "")
    entries = []
    for mm in re.finditer(
        r"- itemId: (\S+)\n\s+definition: \{fileID:[^}]*\}\n\s+basePrice: ([\d.]+)\n\s+initialStock: (\d+)\n"
        r"\s+regenPerTick: ([\d.]+)\n\s+factionRestriction: \d+\n\s+allowBuy: (\d)\n\s+allowSell: (\d)", t):
        entries.append(dict(id=mm.group(1), base=float(mm.group(2)), cap=int(mm.group(3)),
                            regen=float(mm.group(4)), allowBuy=mm.group(5) == "1", allowSell=mm.group(6) == "1"))
    return dict(loc=loc, file=os.path.basename(path),
                tradeMode=int(g("tradeMode", "0")), buyAny=g("buyAnyItem", "0") == "1",
                gbGuid=m.group(1) if m else None,
                sellComm=float(g("sellCommission", "1")), buyComm=float(g("buyCommission", "1")),
                floor=float(g("priceFloorRatio", "0.5")), ceil=float(g("priceCeilingRatio", "5")),
                halfLife=float(g("decayHalfLifeSeconds", "1800")), regenMult=float(g("regenMultiplier", "1")),
                items=entries)

def guid_to_global():
    """asset guid (из .meta) -> имя GlobalBuyPrices файла -> цены."""
    res = {}
    globals_ = load_global_buys()
    for p in glob.glob(os.path.join(ROOT, "Assets/_Project/Trade/Data/GlobalBuyPrice*.asset")):
        meta = p + ".meta"
        if os.path.exists(meta):
            m = re.search(r"guid: (\w+)", read(meta))
            if m: res[m.group(1)] = globals_.get(os.path.basename(p), {})
    return res

# --- схематичная карта (метры, XZ) ---
COORDS = {
    "PRIMIUM": (39460.0, 40000.0),
    "PRIMIUM_FARM_0_0": (45402.0, 39554.0),
    "PRIMIUM_FARM_0_1": (45299.0, 37614.0),
    "PRIMIUM_FARM_0_2": (46802.0, 36455.0),
    "PRIMIUM_FARM_0_3": (46753.0, 35352.0),
    "PRIMIUM_FARM_0_4": (47714.0, 34877.0),
    "PRIMIUM_FARM_1_1": (43800.0, 41200.0),
    "PRIMIUM_FARM_MEGA_1": (56538.0, 24630.0),
    "PRIMIUM_FARM_GEN_01": (48500.0, 39000.0),
    "PRIMIUM_FARM_GEN_SAMPLE": (48500.0, 39000.0),
    "ROAD TO SECUND": (30000.0, 30000.0), "ROAD TO TERTIUS": (26000.0, 38000.0),
    "ROAD TO QUARTUS": (22000.0, 46000.0),
    "secundus": (30000.0, 30000.0), "tertius": (26000.0, 38000.0), "quartus": (22000.0, 46000.0),
}
def coords_for(loc):
    if loc in COORDS: return COORDS[loc]
    m = re.match(r"HIMALAYA_(\d+)_(\d+)$", loc or "")
    if m:
        k, i = int(m.group(1)), int(m.group(2))
        cx, cz = 45402.0 + 3250.0 * k, 39668.0 + 500.0 * math.sin(k * 1.7)
        if i == 0: return (cx, cz)
        side = 1.0 if (k % 2 == 0) else -1.0
        return (cx + 650.0 * i, cz + side * 2850.0 * i)
    return (39460.0, 40000.0)

def dist_m(a, b):
    ax, az = coords_for(a); bx, bz = coords_for(b)
    return math.hypot(ax - bx, az - bz)

# Вместимости по FLIGHT-классу (Light/Medium/Heavy/HeavyII — префабы Ships имеют именно его).
# current: фактические baseMaxCargo* префабов (патч-значения на класс, см. load_fleet_prefabs).
# tuned: целевая лестница T-ECON02 §10 (slots, кг, м3) -> ящиков slots=4: 12/35/90/180 при медиане 25кг/0.15м3.
CAP_PREFAB_CURRENT = {"Light": (20, 400, 1), "Medium": (2000, 3000, 4), "Heavy": (100000, 28657, 70), "HeavyII": (10000000, 121393, 400)}
CAP_TUNED = {"Light": (48, 400, 3), "Medium": (140, 1200, 8), "Heavy": (360, 3500, 24), "HeavyII": (720, 7000, 48)}
CRUISE = {"Light": 18.0, "Medium": 12.0, "Heavy": 8.0, "HeavyII": 6.0}  # GetClassBaseSpeeds, NpcShipController
SEED_WALLET = {"Light": 8000.0, "Medium": 25000.0, "Heavy": 60000.0, "HeavyII": 150000.0}
FLIGHT_NAMES = ["Light", "Medium", "Heavy", "HeavyII"]

def load_guid_map():
    """guid ассета (из .meta) -> путь .asset, для всех NpcShipSchedule."""
    mp = {}
    for p in glob.glob(os.path.join(ROOT, "Assets/_Project/**/NpcShipSchedule_*.asset"), recursive=True):
        meta = p + ".meta"
        if os.path.exists(meta):
            m = re.search(r"guid: (\w+)", read(meta))
            if m: mp[m.group(1)] = p
    return mp

def load_fleet_prefabs():
    """Реальный флот сцены: 20 именных префабов Ships (по 1 инстансу в WorldScene_0_0).
    Базы Ship_*_base и DONT-DELETE REFERENCE не размещены — исключены явно."""
    fleet = []
    skip = ("Ship_", "DONT-DELETE")
    for pf in sorted(glob.glob(os.path.join(ROOT, "Assets/_Project/Prefabs/Ships/*.prefab"))):
        name = os.path.basename(pf)
        if name.startswith(skip): continue
        t = read(pf)
        fc = re.search(r"shipFlightClass: (\d+)", t)
        flight = FLIGHT_NAMES[int(fc.group(1))] if fc and int(fc.group(1)) < 4 else "Medium"
        def num(pat, default):
            m = re.search(pat, t); return float(m.group(1)) if m else default
        cap = (int(num(r"baseMaxCargoSlots: ([\d.]+)", CAP_PREFAB_CURRENT[flight][0])),
               num(r"baseMaxCargoWeight: ([\d.]+)", CAP_PREFAB_CURRENT[flight][1]),
               num(r"baseMaxCargoVolume: ([\d.]+)", CAP_PREFAB_CURRENT[flight][2]))
        sg = re.search(r"schedule: \{fileID:\s*\d+,\s*guid:\s*(\w+)", t)
        fleet.append(dict(prefab=name, flight=flight, cap=cap, schedGuid=sg.group(1) if sg else None))
    return fleet

def load_schedules():
    ships = {}
    paths = sorted(set(glob.glob(os.path.join(ROOT, "Assets/_Project/Resources/PeacefulShip/NpcShipSchedule_*.asset")) +
                       glob.glob(os.path.join(ROOT, "Assets/_Project/Prefabs/**/NpcShipSchedule_*.asset"), recursive=True)))
    for p in paths:
        t = read(p)
        def g(k, default=None):
            m = re.search(rf"{k}: (.*)", t)
            return m.group(1).strip() if m else default
        routes = []
        for m in re.finditer(r"fromLocationId: (\"?[^\n\"]*\"?)\n\s+toLocationId: (\"?[^\n\"]*\"?)", t):
            routes.append((m.group(1).strip('"'), m.group(2).strip('"')))
        if not routes: continue
        # dwell по легам: dwellTimeSec + Random(addMin,addMax), кламп [minDwell,maxDwell] расписания
        dmin = float(g("minDwellTimeSec", "60") or 60); dmax = float(g("maxDwellTimeSec", "90") or 90)
        dwells = []
        for m in re.finditer(r"dwellTimeSec: ([\d.]+)\n\s+dwellRandomAddMinSec: ([\d.]+)\n\s+dwellRandomAddMaxSec: ([\d.]+)", t):
            base, a, b = float(m.group(1)), float(m.group(2)), float(m.group(3))
            dwells.append(min(max(base + (a + b) / 2.0, dmin), max(dmax, dmin)))
        buy = []
        if "maxBuyPriceFactor" in t:
            for m in re.finditer(r"itemId: (\S+)\s*\n\s*desiredQuantity: (\d+)\s*\n\s*sellOnArrival: \d+\s*\n\s*maxKeepQuantity: \d+\s*\n\s*maxBuyPriceFactor: ([\d.]+)", t):
                buy.append((m.group(1), int(m.group(2)), float(m.group(3))))
        else:
            for m in re.finditer(r"itemId: (\S+).*?desiredQuantity: (\d+)", t, re.S):
                buy.append((m.group(1), int(m.group(2)), 0.0))
        sched_id = (g("scheduleId", "?") or "?").strip('"')
        meta = p + ".meta"
        guid = None
        if os.path.exists(meta):
            mm = re.search(r"guid: (\w+)", read(meta)); guid = mm.group(1) if mm else None
        ships[guid] = dict(path=os.path.relpath(p, ROOT), scheduleId=sched_id, guid=guid,
                           display=(g("displayName", "?") or "?")[:40],
                           routes=routes, dwells=dwells, buyItems=buy,
                           unlimited=g("useUnlimitedCredits", "1") == "1",
                           random=g("randomTradeItems", "0") == "1",
                           gate=float(g("meanArrivalIntervalSec", "480") or 480))
    return ships

class ItemState:
    __slots__ = ("cfg", "stock", "demand", "supply", "regen_acc")
    def __init__(self, cfg):
        self.cfg = cfg; self.stock = cfg["cap"]; self.demand = 0.0; self.supply = 0.0; self.regen_acc = 0.0

class Market:
    def __init__(self, cfg, global_buys):
        self.cfg = cfg; self.loc = cfg["loc"]
        self.global_buys = global_buys.get(cfg["gbGuid"], {}) if cfg["buyAny"] else {}
        self.items = {e["id"]: ItemState(e) for e in cfg["items"]}
        self.last_decay = 0.0
    def decay_to(self, t):
        """Непрерывное затухание demand/supply как в игре (тики 300 с -> экспонента по dt)."""
        if t <= self.last_decay: return
        hl = self.cfg["halfLife"]
        f = math.pow(0.5, (t - self.last_decay) / hl) if hl > 0 else 0.0
        if f < 1.0:
            for st in self.items.values():
                st.demand *= f; st.supply *= f
        self.last_decay = t
    def price(self, st):
        base = st.cfg["base"]
        if base <= 0: return 0.0
        p = base * (1 + min(st.demand, 1.5) - min(st.supply, 1.5))
        return min(max(p, base * self.cfg["floor"]), base * self.cfg["ceil"])

class Sim:
    def __init__(self, args):
        self.args = args; self.rng = random.Random(args.seed)
        self.items_db = load_items()
        self.markets = {}
        for p in sorted(glob.glob(os.path.join(ROOT, "Assets/_Project/Trade/Data/Markets/*.asset"))):
            cfg = parse_market(p)
            if cfg and cfg["loc"] not in self.markets:
                self.markets[cfg["loc"]] = Market(cfg, guid_to_global())
        self.schedules = load_schedules()
        self.prefab_fleet = load_fleet_prefabs()
        self.mode = args.mode
        self.capacity_mode = args.capacity or ("tuned" if args.mode == "tuned" else "current")
        self.stats = defaultdict(lambda: dict(price_sum=0.0, price_min=1e18, price_max=0.0, samples=0, empty_days=0, stock_sum=0.0))
        self.day = 0
        self.build_fleet()
    def build_fleet(self):
        self.fleet = []
        for pf in self.prefab_fleet:
            s = self.schedules.get(pf["schedGuid"])
            if not s: continue
            for k in range(self.args.ships_per_schedule):
                cycle = [s["routes"][0][0]] + [r[1] for r in s["routes"]]
                loop = []
                for x in cycle:
                    if not loop or loop[-1] != x: loop.append(x)
                if len(loop) > 1 and loop[0] == loop[-1]: loop = loop[:-1]
                if len(loop) < 2: continue
                cls = pf["flight"]
                cap = CAP_TUNED[cls] if self.capacity_mode == "tuned" else pf["cap"]
                ship = dict(sched=s, loop=loop, idx=0, cargo=defaultdict(int), prefab=pf["prefab"],
                            cls=cls, cap=cap, wallet=SEED_WALLET[cls] if self.mode == "tuned" else 0.0,
                            seed=SEED_WALLET[cls], revenue=0.0, cost=0.0, trips=0, empty_trips=0,
                            units_bought=0, units_sold=0, topups=0, stuck=0)
                self.fleet.append(ship)
        # пустые расписания (Light/Medium/Heavy_Default без маршрутов) в флот не входят: кораблей без маршрута в сцене нет
    # --- торговля ---
    def cargo_totals(self, cargo):
        sl = w = v = 0.0
        for iid, q in cargo.items():
            if q <= 0: continue
            d = self.items_db.get(iid)
            if d: sl += d["slots"] * q; w += d["w"] * q; v += d["v"] * q
        return sl, w, v
    def max_by_capacity(self, cargo, cls, iid, ship=None):
        d = self.items_db.get(iid)
        if not d: return 0
        ms, mw, mv = ship["cap"] if ship else CAP_TUNED[cls]; sl, w, v = self.cargo_totals(cargo)
        n = 10 ** 9
        if d["slots"] > 0: n = min(n, int((ms - sl) // d["slots"]))
        if d["w"] > 0: n = min(n, int((mw - w) // d["w"]))
        if d["v"] > 0: n = min(n, int((mv - v) // d["v"]))
        return max(0, n)
    def npc_sell_price(self, mkt, st, iid, qty, price_before):
        if self.mode == "tuned":
            if mkt.cfg["buyAny"] and iid in mkt.global_buys:
                return mkt.global_buys[iid] * mkt.cfg["sellComm"]
            return price_before * mkt.cfg["sellComm"]
        return None  # current: после ApplySell x0.8 — считает вызывающий
    def dwell(self, ship, loc, t=0.0):
        mkt = self.markets.get(loc)
        if not mkt: return
        mkt.decay_to(t)
        s = ship["sched"]
        traded = False
        # unload
        if s["random"] or True:  # sellAllOnArrival у всех текущих ассетов = 1
            keep = {}
            if not s["random"]:
                for iid, q, *_g in s["buyItems"]:
                    keep[iid] = q  # maxKeepQuantity в ассетах текущих = 0; поле не парсится — допущение 0
            for iid in list(ship["cargo"].keys()):
                qty = ship["cargo"][iid]
                if qty <= 0: continue
                if not s["random"] and keep.get(iid) is not None:
                    qty = max(0, qty - 0)
                if qty <= 0: continue
                st = mkt.items.get(iid)
                global_price = mkt.global_buys.get(iid) if mkt.cfg["buyAny"] else None
                if self.mode == "tuned":
                    if global_price is None and (st is None or not st.cfg["allowSell"]): continue
                else:
                    if st is None or not st.cfg["allowSell"]: continue
                price_before = mkt.price(st) if st else (global_price or 0)
                if st:
                    st.stock += qty
                    st.supply = min(1.5, st.supply + qty * 0.02)
                rev = self.npc_sell_price(mkt, st, iid, qty, price_before)
                if rev is None:  # current механика
                    rev = (mkt.price(st) if st else price_before) * qty * 0.8
                else:
                    rev = rev * qty
                ship["cargo"][iid] -= qty
                if ship["cargo"][iid] <= 0: del ship["cargo"][iid]
                ship["revenue"] += rev; ship["units_sold"] += qty; traded = True
                if self.mode == "tuned": ship["wallet"] += rev
        # load
        if self.mode == "tuned" and ship["wallet"] < 0.2 * ship["seed"] and ship["seed"] > 0:
            ship["wallet"] = ship["seed"]; ship["topups"] += 1
        def try_buy(iid, desired, item_guard=0.0):
            nonlocal traded
            st = mkt.items.get(iid)
            if not st or not st.cfg["allowBuy"]: return 0
            price = mkt.price(st)
            if price <= 0: return 0
            guard = item_guard if (self.mode == "tuned" and item_guard and item_guard > 0) else self.args.price_guard
            if self.mode == "tuned" and guard > 0 and iid in self.items_db and price > guard * self.items_db[iid]["V"]:
                return 0
            qty = min(desired, st.stock, self.max_by_capacity(ship["cargo"], ship["cls"], iid, ship))
            if self.mode == "current" and not s["random"] and qty < desired:
                return 0  # атомарность configured-режима как в коде
            if qty <= 0: return 0
            cost = price * qty  # NPC-покупка без buyCommission — как в TryNpcBuyCore
            if self.mode == "tuned":
                if cost > ship["wallet"]:
                    qty = int(ship["wallet"] // price)
                    if qty <= 0: return 0
                    cost = price * qty
                ship["wallet"] -= cost
            ship["cost"] += cost; ship["units_bought"] += qty
            st.stock -= qty; st.demand = min(1.5, st.demand + qty * 0.02)
            ship["cargo"][iid] += qty; traded = True
            return qty
        if s["random"]:
            cand = [iid for iid, st in mkt.items.items() if st.cfg["allowBuy"] and st.stock > 0 and iid in self.items_db]
            self.rng.shuffle(cand)
            for iid in cand:
                try_buy(iid, 10 ** 9)
        else:
            for iid, q, g in s["buyItems"]:
                try_buy(iid, q, g)
        ship["trips"] += 1
        if not traded: ship["empty_trips"] += 1
        _, _, _ = self.cargo_totals(ship["cargo"])
    def ghost_traders(self):
        # MarketTrader дефолты из TradeWorld.InitDefaultNPCTraders: объём/тик x12 тиков
        routes = [("primium", "tertius", "mesium_canister_v01", 6.5), ("primium", "secundus", "antigrav_ingot_v01", 4),
                  ("tertius", "quartus", "latex_roll_v01", 10), ("secundus", "primium", "mesium_canister_v01", 3)]
        for a, b, iid, vol in routes:
            ma, mb = self.markets.get(a.upper()) or self.markets.get(a), self.markets.get(b.upper()) or self.markets.get(b)
            if not ma or not mb: continue
            sa, sb = ma.items.get(iid), mb.items.get(iid)
            if not sa or not sb: continue
            q = min(int(vol * 12), sa.stock)
            if q > 0:
                sa.stock -= q; sa.demand = min(1.5, sa.demand + q * 0.02)
                sb.stock += q; sb.supply = min(1.5, sb.supply + q * 0.02)
    def end_of_day(self, t_end=None):
        for mkt in self.markets.values():
            if t_end is not None: mkt.decay_to(t_end)
            for iid, st in mkt.items.items():
                if st.stock < st.cfg["cap"] and st.cfg["regen"] > 0:
                    st.regen_acc += st.cfg["cap"] * st.cfg["regen"] * mkt.cfg["regenMult"] * 12
                    add = int(st.regen_acc); st.regen_acc -= add
                    st.stock = min(st.cfg["cap"], st.stock + add)
                s = self.stats[(mkt.loc, iid)]
                p = mkt.price(st)
                s["price_sum"] += p; s["price_min"] = min(s["price_min"], p); s["price_max"] = max(s["price_max"], p)
                s["samples"] += 1; s["stock_sum"] += st.stock
                if st.stock == 0: s["empty_days"] += 1
    def player_trips_per_day(self):
        # бенчмарк игрока: арбитражные рейсы в день (CLI), грузоподъёмность Light-класса
        cls = "Light"; done = 0
        for _ in range(self.args.player_trips):
            best = None
            for iid, db in self.items_db.items():
                buy_m = buy_p = sell_m = sell_p = None
                for loc, mkt in self.markets.items():
                    if loc == "PRIMIUM_TEST_ZONE": continue  # dev-рынок без зоны, игроку недоступен
                    st = mkt.items.get(iid)
                    if st and st.cfg["allowBuy"] and st.stock > 0:
                        p = mkt.price(st) * mkt.cfg["buyComm"]
                        if buy_p is None or p < buy_p: buy_p, buy_m = p, (mkt, st)
                    # buyAnyItem: продажа всегда по глобал-цене (как TrySellCore), листинг — только накопление
                    if mkt.cfg["buyAny"] and iid in mkt.global_buys:
                        p = mkt.global_buys[iid] * mkt.cfg["sellComm"]
                        if sell_p is None or p > sell_p: sell_p, sell_m = p, (mkt, st)
                    elif st and st.cfg["allowSell"]:
                        p = mkt.price(st) * mkt.cfg["sellComm"]
                        if sell_p is None or p > sell_p: sell_p, sell_m = p, (mkt, st)
                cap = CAP_TUNED[cls] if self.capacity_mode == "tuned" else CAP_PREFAB_CURRENT[cls]
                if buy_p and sell_p and sell_p > buy_p and buy_m[0] is not sell_m[0]:
                    q = min(buy_m[1].stock, int(cap[0] // max(1, db["slots"])),
                            int(cap[1] // max(db["w"], 0.01)), int(cap[2] // max(db["v"], 0.001)))
                    if q > 0 and (best is None or (sell_p - buy_p) * q > best[0]):
                        best = ((sell_p - buy_p) * q, iid, q, buy_m, sell_m, buy_p, sell_p)
            if not best: break
            _, iid, q, (bm, bs), (sm, ss), bp, sp = best
            bs.stock -= q; bs.demand = min(1.5, bs.demand + q * 0.02)
            if ss: ss.stock += q; ss.supply = min(1.5, ss.supply + q * 0.02)
            self.player_profit += (sp - bp) * q; self.player_units += q; done += 1
        return done
    def run(self):
        self.player_profit = 0.0; self.player_units = 0
        heap = []
        for i, sh in enumerate(self.fleet):
            heapq.heappush(heap, (0.0, i))
        DAY = 3600.0; total_time = self.args.days * DAY
        next_day_mark = DAY
        while heap:
            t, i = heapq.heappop(heap)
            if t > total_time: break
            while next_day_mark <= t:
                self.day += 1
                if self.mode == "current": self.ghost_traders()
                self.player_trips_per_day()
                self.end_of_day(next_day_mark)
                next_day_mark += DAY
            sh = self.fleet[i]; loc = sh["loop"][sh["idx"]]
            self.dwell(sh, loc, t)
            nxt = sh["loop"][(sh["idx"] + 1) % len(sh["loop"])]
            sh["idx"] = (sh["idx"] + 1) % len(sh["loop"])
            trav = dist_m(loc, nxt) / max(1.0, CRUISE[sh["cls"]] * self.args.speed_factor)
            dw = sh["sched"].get("dwells") or []
            dwell_here = dw[(sh["idx"] - 1) % len(dw)] if dw else 75.0
            cycle = trav + dwell_here
            if self.args.gate > 0:
                cycle = max(cycle, self.args.gate * sh["sched"]["gate"])
            heapq.heappush(heap, (t + cycle, i))
        while self.day < self.args.days:
            self.day += 1; self.end_of_day(self.day * 3600.0)
        return self.report()
    def report(self):
        rows = []
        for (loc, iid), s in sorted(self.stats.items()):
            if s["samples"] == 0: continue
            rows.append(dict(location=loc, item=iid, avg_price=s["price_sum"] / s["samples"],
                             min_price=s["price_min"], max_price=s["price_max"],
                             empty_pct=100.0 * s["empty_days"] / s["samples"], avg_stock=s["stock_sum"] / s["samples"]))
        ships = []
        for sh in self.fleet:
            ships.append(dict(schedule=sh["sched"]["scheduleId"], ship=sh["prefab"], cls=sh["cls"], loop=">".join(sh["loop"]),
                              trips=sh["trips"], empty_trips=sh["empty_trips"],
                              bought=sh["units_bought"], sold=sh["units_sold"],
                              revenue=round(sh["revenue"]), cost=round(sh["cost"]),
                              profit=round(sh["revenue"] - sh["cost"]),
                              profit_per_trip=round((sh["revenue"] - sh["cost"]) / max(1, sh["trips"])),
                              wallet_end=round(sh["wallet"]), topups=sh["topups"],
                              cargo_end=";".join(f"{k}x{v}" for k, v in sh["cargo"].items())))
        return rows, ships

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--days", type=int, default=1000)
    ap.add_argument("--seed", type=int, default=42)
    ap.add_argument("--mode", choices=["current", "tuned"], default="current")
    ap.add_argument("--capacity", choices=["current", "tuned"], default=None)
    ap.add_argument("--ships-per-schedule", type=int, default=1)
    ap.add_argument("--gate", type=float, default=0.5, help="доля meanArrivalIntervalSec как мин. цикла лега (0=выкл)")
    ap.add_argument("--speed-factor", type=float, default=1.0)
    ap.add_argument("--price-guard", type=float, default=2.4, help="tuned: дефолт price-guard factor x V (перекрывается полем ассета)")
    ap.add_argument("--player-trips", type=int, default=3)
    ap.add_argument("--out", default="")
    args = ap.parse_args()
    sim = Sim(args)
    rows, ships = sim.run()
    out = args.out or os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "results", f"{args.mode}_{args.days}d")
    os.makedirs(out, exist_ok=True)
    with open(os.path.join(out, "market_item_stats.csv"), "w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=["location", "item", "avg_price", "min_price", "max_price", "empty_pct", "avg_stock"])
        w.writeheader()
        for r in rows: w.writerow({k: (round(v, 2) if isinstance(v, float) else v) for k, v in r.items()})
    with open(os.path.join(out, "npc_stats.csv"), "w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=list(ships[0].keys()) if ships else ["schedule"])
        w.writeheader()
        for r in ships: w.writerow(r)
    deficits = [r for r in rows if r["empty_pct"] > 30]
    deficits.sort(key=lambda r: -r["empty_pct"])
    primium = [(r["item"], round(r["avg_stock"], 1), round(r["avg_price"], 1)) for r in rows if r["location"] == "PRIMIUM"]
    primium.sort(key=lambda x: -x[1])
    tot_profit = sum(s["profit"] for s in ships)
    with open(os.path.join(out, "summary.md"), "w", encoding="utf-8") as f:
        f.write(f"# Симуляция экономики — режим {args.mode}, {args.days} дней, seed={args.seed}\n\n")
        f.write(f"- Рынков: {len(sim.markets)}, позиций: {len(rows)}, кораблей: {len(ships)}\n")
        f.write(f"- Игрок-арбитражёр: {args.player_trips} рейс/сутки, прибыль суммарно {sim.player_profit:,.0f} CR, единиц {sim.player_units}\n")
        f.write(f"- NPC суммарно: прибыль {tot_profit:,.0f} CR за {args.days} дн ({tot_profit/max(1,args.days):,.0f} CR/день на весь флот)\n\n")
        f.write("## Корабли\n\n| Расписание | Корабль | Класс | Маршрут | Рейсов | Пустых | Купл. | Прод. | Выручка | Затраты | Прибыль | Приб/рейс | Кошелёк | Топапов |\n|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|\n")
        for s in ships:
            f.write(f"| {s['schedule']} | {s['ship']} | {s['cls']} | {s['loop']} | {s['trips']} | {s['empty_trips']} | {s['bought']} | {s['sold']} | {s['revenue']} | {s['cost']} | {s['profit']} | {s['profit_per_trip']} | {s['wallet_end']} | {s['topups']} |\n")
        f.write("\n## Топ дефицитов (доля дней с пустым стоком > 30%)\n\n")
        for r in deficits[:40]:
            f.write(f"- {r['location']} :: {r['item']} — пусто {r['empty_pct']:.0f}% дней, ср. цена {r['avg_price']:.1f} (min {r['min_price']:.1f} / max {r['max_price']:.1f}), ср. сток {r['avg_stock']:.1f}\n")
        if not deficits: f.write("- нет\n")
        f.write("\n## Сток Примума (средний за период, топ-20 по накоплению)\n\n")
        for iid, st, p in primium[:20]:
            f.write(f"- {iid}: сток {st}, цена {p}\n")
    print(f"OK mode={args.mode} days={args.days} markets={len(sim.markets)} ships={len(ships)} positions={len(rows)}")
    print(f"NPC profit total={tot_profit:,.0f} CR ({tot_profit/max(1,args.days):,.0f}/day fleet) | player arb profit={sim.player_profit:,.0f} CR, units={sim.player_units}")
    print(f"out={out}")

if __name__ == "__main__":
    main()

import json, pathlib, collections, csv

BASE = pathlib.Path(r"C:\Users\leon7\AppData\Local\Temp\opencode\gtnh\catalog")
OUT = pathlib.Path(r"C:\Users\leon7\AppData\Local\Temp\opencode\gtnh\recal")

# ---------- form_class по выходному префиксу ----------
FORM0 = {"ingot","dust","dustSmall","dustTiny","dustDiv72","nugget","blockRaw","ore",
         "crushed","crushedCentrifuged","crushedPurified","crushedPurifiedTiny","crushedCentrifugedTiny"}
FORM1 = {"plate","stick","stickLong","ring","wireFine","wireGt01","wireGt02","plateDense"}
FORM2 = {"gearGt","gearGtSmall","screw","bolt","spring","rotor","foil"}
# сборка/узел (будущая фаза B2): motor, piston, conveyor, circuit*, battery*, electric*, robot*
def form_class(out_prefix, out_kind):
    if out_kind == "fluid" or out_prefix is None:
        return 0
    p = out_prefix
    if p.startswith(("motor","piston","conveyor","circuit","battery","electric","robot","engine","hull","machine")):
        return 3
    if p in FORM0: return 0
    if p in FORM1: return 1
    if p in FORM2: return 2
    return 1  # неизвестный префикс: простое формообразование (консервативно)

# ---------- базовая таблица depth x form ----------
BASE_TABLE = {
    0: {1:0, 2:1, 3:1, 4:2},
    1: {1:1, 2:1, 3:2, 4:2},
    2: {1:2, 2:2, 3:2, 4:3},
    3: {1:2, 2:2, 3:2, 4:3, 5:4},
}
def base_int(depth, form):
    d = max(1, min(depth or 1, 5))
    t = BASE_TABLE[form]
    return t.get(d, t[max(t)])

def eu_bonus(eu_total):
    # log-ступень с капом +1: только экстремальный суммарный EU
    return 1 if (eu_total is not None and eu_total >= 50000) else 0

def fluid_bonus(fluid_class):
    return 1 if fluid_class in ("F2","F3") else 0

def recal_int(rec):
    outs = [o for o in rec.get("outputs", []) if o.get("kind") in ("item","fluid")]
    o0 = outs[0] if outs else {}
    form = form_class(o0.get("prefix"), o0.get("kind"))
    depth = rec.get("chain_depth") or 1
    val = base_int(depth, form) + eu_bonus(rec.get("eu_total")) + fluid_bonus(rec.get("fluid_class"))
    return max(0, min(10, val)), form

def main():
    recs = [json.loads(l) for l in (BASE/"pilot_depth_int.jsonl").read_text(encoding="utf-8").splitlines() if l.strip()]
    print("records:", len(recs))
    rows = []
    for r in recs:
        ni, form = recal_int(r)
        rows.append((r, ni, form))
    # --- распределение общее ---
    hist = collections.Counter(ni for _, ni, _ in rows)
    print("\n== NEW distribution (v1) ==")
    for t in range(11):
        c = hist.get(t, 0)
        print(f"INT {t}: {c} ({100*c/len(rows):.1f}%)")
    old = collections.Counter(r.get("int_score") for r, _, _ in rows)
    print("\n== OLD distribution ==")
    for t in sorted(old, key=lambda x: (x is None, x)):
        print(f"INT {t}: {old[t]} ({100*old[t]/len(rows):.1f}%)")
    t02 = sum(hist.get(t,0) for t in (0,1,2))
    t5p = sum(hist.get(t,0) for t in range(5,11))
    print(f"\nT0-T2 share: {t02} ({100*t02/len(rows):.1f}%), T5+ share: {t5p} ({100*t5p/len(rows):.1f}%)")
    # --- по картам ---
    print("\n== NEW by map_field (top) ==")
    bymap = collections.defaultdict(collections.Counter)
    for r, ni, _ in rows:
        bymap[r["map_field"]][ni] += 1
    for m in sorted(bymap):
        c = bymap[m]; tot = sum(c.values())
        print(f"{m:18s} n={tot:5d} " + " ".join(f"T{t}={c.get(t,0)}" for t in range(7)))
    # --- по формам ---
    print("\n== NEW by form_class x depth ==")
    fd = collections.Counter((form, r.get("chain_depth") or 1) for r, _, form in rows)
    for form in range(4):
        print("form", form, {d: fd.get((form,d),0) for d in range(1,6)})
    # --- fluid classes present ---
    print("\nfluid_class hist:", collections.Counter(r.get("fluid_class") for r in recs))
    print("depth hist:", collections.Counter(r.get("chain_depth") for r in recs))
    print("eu_total None:", sum(1 for r in recs if r.get("eu_total") is None))
    # --- примеры ---
    print("\n== EXAMPLES ==")
    def outs(r): return [o for o in r["outputs"] if o.get("kind")=="item"]
    targets = [("Fe","ingot"),("Fe","plate"),("Fe","gearGt"),("Fe","wireFine"),("Fe","screw"),("Fe","bolt"),("Fe","spring"),
               ("Bronze","ingot"),("Brass","ingot"),("Steel","ingot"),("StainlessSteel","ingot"),("Fe","foil"),("Fe","stick"),("Fe","ring")]
    bykey = {(r["id"]): (r, ni, form) for r, ni, form in rows}
    for mat, pref in targets:
        cand = [r for r in recs if any(o.get("material")==mat and o.get("prefix")==pref for o in outs(r))]
        # предпочитаем "канонический" маршрут: RollingMill для plate, Lathe для screw, RollBender для spring, Wiremill для wireFine, Crucible для ingot если есть
        prefmap = {"plate":"RollingMill","screw":"Lathe","spring":"RollBender","wireFine":"Wiremill"}
        cand.sort(key=lambda r: (0 if r["map_field"]==prefmap.get(pref) else 1, r["id"]))
        if not cand:
            print(f"{pref}:{mat} — нет item-выходов"); continue
        r = cand[0]; _, ni, form = bykey[r["id"]]
        print(f"{pref}:{mat} via {r['map_field']} depth={r.get('chain_depth')} eu_tot={r.get('eu_total')} form={form} OLD={r.get('int_score')} -> NEW={ni}")
    # Cu dust->ingot: ищем любой маршрут Cu->ingot (item или fluid)
    cuc = [r for r in recs if "Cu" in r.get("materials",[]) and any(o.get("prefix")=="ingot" for o in r["outputs"])]
    print(f"Cu ingot item-рецептов: {len(cuc)}")
    for r in cuc[:3]:
        _, ni, form = bykey[r["id"]]
        print(f"  {r['id']} {r['map_field']} depth={r.get('chain_depth')} form={form} OLD={r.get('int_score')} -> NEW={ni} outs={[(o.get('kind'),o.get('prefix'),o.get('material')) for o in r['outputs']]}")
    # StainlessSteel: mixer/Crucible
    ssc = [r for r in recs if "StainlessSteel" in r.get("materials",[]) and r["map_field"] in ("Mixer","CrucibleSmelting") and any(o.get("prefix")=="ingot" for o in r["outputs"] if o.get("kind")=="item")]
    print(f"StainlessSteel ingot (Mixer/Crucible): {len(ssc)}")
    for r in ssc[:3]:
        _, ni, form = bykey[r["id"]]
        print(f"  {r['id']} {r['map_field']} depth={r.get('chain_depth')} form={form} OLD={r.get('int_score')} -> NEW={ni}")
    # --- сохранить результат ---
    with open(OUT/"recal_v1.csv", "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f); w.writerow(["id","map_field","depth","form","fluid","eu_total","int_old","int_new"])
        for r, ni, form in rows:
            w.writerow([r["id"], r["map_field"], r.get("chain_depth"), form, r.get("fluid_class"), r.get("eu_total"), r.get("int_score"), ni])
    print("\nwrote", OUT/"recal_v1.csv")

if __name__ == "__main__":
    main()

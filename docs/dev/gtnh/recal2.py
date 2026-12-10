import json, pathlib, collections, csv, sys
sys.path.insert(0, r"C:\Users\leon7\AppData\Local\Temp\opencode\gtnh\recal")
BASE = pathlib.Path(r"C:\Users\leon7\AppData\Local\Temp\opencode\gtnh\catalog")
OUT = pathlib.Path(r"C:\Users\leon7\AppData\Local\Temp\opencode\gtnh\recal")

FORM0 = {"ingot","dust","dustSmall","dustTiny","dustDiv72","nugget","blockRaw","ore",
         "crushed","crushedCentrifuged","crushedPurified","crushedPurifiedTiny","crushedCentrifugedTiny"}
FORM1 = {"plate","stick","stickLong","ring","wireFine","wireGt01","wireGt02","plateDense"}
FORM2 = {"gearGt","gearGtSmall","screw","bolt","spring","rotor","foil"}
def form_class(out_prefix, out_kind):
    if out_kind == "fluid" or out_prefix is None:
        return 0
    p = out_prefix
    if p.startswith(("motor","piston","conveyor","circuit","battery","electric","robot","engine","hull","machine")):
        return 3
    if p in FORM0: return 0
    if p in FORM1: return 1
    if p in FORM2: return 2
    return 1

BASE_TABLE = {
    0: {1:0, 2:0, 3:1, 4:2, 5:2},   # v2: depth2 -> 0 (якоря Fe/Cu ingot INT0)
    1: {1:1, 2:1, 3:2, 4:2, 5:3},
    2: {1:2, 2:2, 3:2, 4:3, 5:3},
    3: {1:2, 2:2, 3:3, 4:4, 5:5},   # B2-сборки: motor/piston/conveyor/circuit...
}
def base_int(depth, form):
    d = max(1, min(depth or 1, 5))
    return BASE_TABLE[form][d]
def recal_int(rec):
    outs = [o for o in rec.get("outputs", []) if o.get("kind") in ("item","fluid")]
    o0 = outs[0] if outs else {}
    form = form_class(o0.get("prefix"), o0.get("kind"))
    val = base_int(rec.get("chain_depth") or 1, form)
    if rec.get("eu_total") is not None and rec["eu_total"] >= 50000: val += 1
    if rec.get("fluid_class") in ("F2","F3"): val += 1
    return max(0, min(10, val)), form

recs = [json.loads(l) for l in (BASE/"pilot_depth_int.jsonl").read_text(encoding="utf-8").splitlines() if l.strip()]
rows = []
for r in recs:
    ni, form = recal_int(r)
    rows.append((r, ni, form))
hist = collections.Counter(ni for _, ni, _ in rows)
print("== NEW distribution (v2: form0 depth2->0) ==")
for t in range(11):
    c = hist.get(t, 0)
    print(f"INT {t}: {c} ({100*c/len(rows):.1f}%)")
print(f"T0-T2: {sum(hist.get(t,0) for t in (0,1,2))} ({100*sum(hist.get(t,0) for t in (0,1,2))/len(rows):.1f}%), T3+: {sum(hist.get(t,0) for t in range(3,11))}, T5+: {sum(hist.get(t,0) for t in range(5,11))}")
print("\n== by map ==")
bymap = collections.defaultdict(collections.Counter)
for r, ni, _ in rows: bymap[r["map_field"]][ni] += 1
for m in sorted(bymap):
    c = bymap[m]
    print(f"{m:18s} n={sum(c.values()):5d} " + " ".join(f"T{t}={c.get(t,0)}" for t in range(4)))
print("\n== by category ==")
bycat = collections.defaultdict(collections.Counter)
for r, ni, _ in rows: bycat[r["category"]][ni] += 1
for m in sorted(bycat):
    c = bycat[m]
    print(f"{m:22s} n={sum(c.values()):5d} " + " ".join(f"T{t}={c.get(t,0)}" for t in range(5)))

def show(r, ni, form):
    outs = [o for o in r["outputs"] if o.get("kind")=="item"]
    o = outs[0] if outs else {}
    print(f"{r['id']} {r['map_field']} out={o.get('prefix')}:{o.get('material')} depth={r.get('chain_depth')} eu_tot={r.get('eu_total')} form={form} OLD={r.get('int_score')} -> NEW={ni}")

byid = {r["id"]:(r,ni,f) for r,ni,f in rows}
print("\n== EXAMPLES v2 ==")
def outs(r): return [o for o in r["outputs"] if o.get("kind")=="item"]
targets = [("Fe","ingot"),("Fe","plate"),("Fe","gearGt"),("Fe","wireFine"),("Fe","screw"),("Fe","bolt"),("Fe","spring"),
           ("Bronze","ingot"),("Brass","ingot"),("Steel","ingot"),("StainlessSteel","ingot")]
prefmap = {"plate":"RollingMill","screw":"Lathe","spring":"RollBender","wireFine":"Wiremill","ingot":"CrucibleSmelting"}
for mat, pref in targets:
    cand = [r for r in recs if any(o.get("material")==mat and o.get("prefix")==pref for o in outs(r))]
    cand.sort(key=lambda r: (0 if r["map_field"]==prefmap.get(pref) else 1, r["id"]))
    if cand:
        r = cand[0]; show(r, *byid[r["id"]][1:])
    else:
        print(f"{pref}:{mat} — нет")

print("\n== Cu маршруты к ingot/molten ==")
cuc = [r for r in recs if "Cu" in r.get("materials",[]) and any(o.get("prefix")=="ingot" or o.get("fluid_name")=="molten.copper" for o in r["outputs"])]
print("count:", len(cuc))
for r in cuc[:5]:
    print(f"  {r['id']} {r['map_field']} depth={r.get('chain_depth')} OLD={r.get('int_score')} NEW={byid[r['id']][1]} outs={[(o.get('kind'),o.get('prefix'),o.get('material'),o.get('fluid_name')) for o in r['outputs']]}")
print("\n== StainlessSteel Mixer ==")
ssm = [r for r in recs if r["map_field"]=="Mixer" and "StainlessSteel" in r.get("materials",[])]
print("count:", len(ssm))
for r in ssm[:5]:
    print(f"  {r['id']} depth={r.get('chain_depth')} OLD={r.get('int_score')} NEW={byid[r['id']][1]} outs={[(o.get('kind'),o.get('prefix'),o.get('material')) for o in r['outputs'] if o.get('kind')=='item']}")
print("\n== Mixer вообще: выходы ==")
mix = [r for r in recs if r["map_field"]=="Mixer"]
print(collections.Counter(o.get("prefix") for r in mix for o in r["outputs"] if o.get("kind")=="item").most_common(8))

with open(OUT/"recal_v2.csv","w",newline="",encoding="utf-8") as f:
    w = csv.writer(f); w.writerow(["id","map_field","depth","form","fluid","eu_total","int_old","int_new"])
    for r, ni, form in rows:
        w.writerow([r["id"], r["map_field"], r.get("chain_depth"), form, r.get("fluid_class"), r.get("eu_total"), r.get("int_score"), ni])
print("\nwrote", OUT/"recal_v2.csv")

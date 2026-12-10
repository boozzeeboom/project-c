import json, pathlib, collections
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
OUT=ROOT/'catalog'
raw=json.loads((OUT/'phaseA_raw_recipes.json').read_text(encoding='utf-8'))
tech=[json.loads(l) for l in (OUT/'techA.jsonl').read_text(encoding='utf-8').splitlines() if l.strip()]
pilot=[json.loads(l) for l in (OUT/'pilot.jsonl').read_text(encoding='utf-8').splitlines() if l.strip()]
def fluids(r):
    fi=r.get('fluid_inputs') or [e for e in r.get('inputs',[]) if e.get('kind')=='fluid']
    fo=r.get('fluid_outputs') or [e for e in r.get('outputs',[]) if e.get('kind')=='fluid']
    return fi,fo
def find_raw(mapfield,outname):
    res=[]
    for i,r in enumerate(raw):
        if r.get('src_tag')!='Alloys': continue
        fi,fo=fluids(r)
        if any(f.get('fluid_name')==outname for f in fo): res.append((i,r,fi,fo))
    return res
def show(tag,cond,detail):
    print(f"{'OK ' if cond else 'FAIL'} {tag}: {detail}")
print('=== Alloys raw count ===')
al=[r for r in raw if r.get('src_tag')=='Alloys']
print('raw Alloys:',len(al), collections.Counter(r['field'] for r in al))
print('by generation:',collections.Counter(r['generation'] for r in al))
# 1 smelter anneal
c=find_raw('Smelter','molten.annealedcopper')
r=c[0][1] if c else None
show('1 Smelter anneal', bool(c) and r['eu_t']==16 and r['duration']==16, f"count={len(c)} eu={r['eu_t'] if r else None} dur={r['duration'] if r else None} in={[f.get('fluid_name') for f in c[0][2]] if c else None} out={[f.get('fluid_name') for f in c[0][3]] if c else None}")
# 2 constantan copper variant
c2=[x for x in find_raw('Mixer','molten.constantan') if any(f.get('fluid_name')=='molten.copper' for f in x[2])]
r=c2[0][1] if c2 else None
show('2 Mixer constantan(Cu)', bool(c2) and r['eu_t']==16 and r['duration']==2, f"variants={len(find_raw('Mixer','molten.constantan'))} copper_variant={len(c2)} in={[(f.get('fluid_name'),f.get('amount_mb')) for f in c2[0][2]] if c2 else None} out={[(f.get('fluid_name'),f.get('amount_mb')) for f in c2[0][3]] if c2 else None} eu={r['eu_t'] if r else None} dur={r['duration'] if r else None}")
# 3 stainless
c3=find_raw('Mixer','molten.stainlesssteel')
r=[x for x in c3 if any(f.get('fluid_name')=='molten.iron' and f.get('amount_mb')==6 for f in x[2])]
show('3 Mixer stainlesssteel(Fe6)', bool(r), f"total_stainless={len(c3)} fe6_variant={len(r)} in={[(f.get('fluid_name'),f.get('amount_mb')) for f in r[0][2]] if r else None} out={[(f.get('fluid_name'),f.get('amount_mb')) for f in r[0][3]] if r else None} eu={r[0][1]['eu_t'] if r else None} dur={r[0][1]['duration'] if r else None}")
# 4 hsss
c4=find_raw('Mixer','molten.hsss')
r=[x for x in c4 if any(f.get('fluid_name')=='molten.hssg' for f in x[2])]
show('4 Mixer hsss', bool(r), f"count={len(c4)} in={[(f.get('fluid_name'),f.get('amount_mb')) for f in r[0][2]] if r else None} out={[(f.get('fluid_name'),f.get('amount_mb')) for f in r[0][3]] if r else None} eu={r[0][1]['eu_t'] if r else None} dur={r[0][1]['duration'] if r else None}")
# 5 lumium
c5=find_raw('Mixer','molten.lumium')
names=sorted({f.get('fluid_name') for x in c5 for f in x[2] if f.get('fluid_name') not in ('molten.tin','molten.silver')})
show('5 Mixer lumium(glowstone loop)', len(c5)==7, f"count={len(c5)} glowstone_variants={names} in0={[(f.get('fluid_name'),f.get('amount_mb')) for f in c5[0][2]] if c5 else None} dur={c5[0][1]['duration'] if c5 else None}")
print('\n=== Alloys in techA (real-material filter) ===')
ta=[r for r in tech if r['source_tag']=='Alloys']
print('techA Alloys count:',len(ta))
for r in ta: print(r['id'],r['map_internal'],[(e['fluid_name'],e['amount_mb']) for e in r['inputs']],'->',[(e['fluid_name'],e['amount_mb']) for e in r['outputs']],'EU',r['eu_t'],'dur',r['duration_ticks'],'mats',r['materials'])
print('\n=== pilot asserts ===')
mixer_pilot=[r for r in pilot if r['map_field']=='Mixer']
show('pilot Mixer solid-only', all(not r['has_fluid_in'] and not r['has_fluid_out'] for r in mixer_pilot), f'mixer_pilot={len(mixer_pilot)} with_fluids={sum(1 for r in mixer_pilot if r["has_fluid_in"] or r["has_fluid_out"])}')
CANON={'Iron':'Fe','Copper':'Cu','AnnealedCopper':'Cu','Aluminium':'Al','Aluminum':'Al','Nickel':'Ni','Chromium':'Cr','Manganese':'Mn','Lead':'Pb','Silver':'Ag','Gold':'Au','Tin':'Sn','Zinc':'Zn','Tungsten':'W','Silicon':'Si','Carbon':'C'}
PILOT_MATS={'Fe','WroughtIron','Steel','Cu','Sn','Zn','Al','Pb','Ni','Bronze','Brass','StainlessSteel','Rubber'}
bad=[r['id'] for r in pilot if {CANON.get(m,m) for m in r['materials']}-PILOT_MATS]
show('pilot materials subset', not bad, f'violations={bad[:10]} total_bad={len(bad)}')
print('\n=== pilot samples per map ===')
seen=set()
for r in pilot:
    if r['map_field'] in seen: continue
    seen.add(r['map_field'])
    print(r['map_field'],r['id'],'EU',r['eu_t'],'dur',r['duration_ticks'],'mats',r['materials'])
    print('  in:',[(e['kind'],e['ore_name'] or e['ref'],e['amount'],e.get('amount_mb')) for e in r['inputs']][:5])
    print('  out:',[(e['kind'],e['ore_name'] or e['ref'],e['amount'],e.get('amount_mb'),e.get('chance')) for e in r['outputs']][:5])
print('\n=== counters ===')
print('techA by map_field top:',collections.Counter(r['map_field'] for r in tech).most_common(15))
print('techA by category:',dict(collections.Counter(r['category'] for r in tech)))
print('techA by fluid:',dict(collections.Counter(r['fluid_class'] for r in tech)))
print('techA by source:',dict(collections.Counter(r['source_tag'] for r in tech)))
print('pilot by map:',dict(collections.Counter(r['map_field'] for r in pilot)))
print('pilot no_material_refs:',sum(1 for r in pilot if r['pilot_no_material_refs']))
uf=json.loads((OUT/'unresolved_fluids.json').read_text(encoding='utf-8'))
print('unresolved fluids:',uf['top'][:15])
pairs=json.loads((OUT/'pilot_pairs.json').read_text(encoding='utf-8'))
print('\npilot pairs count',pairs['count'])
for p in pairs['pairs']: print(p['material'],p['prefix'],p['recipe_count'],'Q' if p['questionable'] else '',p['dict_status'])

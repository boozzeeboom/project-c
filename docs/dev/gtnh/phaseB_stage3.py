import pathlib, re, json, collections, csv, math
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
OUT=ROOT/'catalog'
rawB=json.loads((OUT/'phaseB_stage2_raw.json').read_text(encoding='utf-8'))
pilotA=[json.loads(l) for l in (OUT/'pilot.jsonl').read_text(encoding='utf-8').splitlines()]
mats=json.loads((OUT/'mats.json').read_text(encoding='utf-8'))['materials']
MAT={m['qualified']:m for m in mats}
ELEMENT_ALIAS={'Iron':'Fe','Copper':'Cu','AnnealedCopper':'Cu','Aluminium':'Al','Aluminum':'Al','Nickel':'Ni','Chromium':'Cr','Manganese':'Mn','Lead':'Pb','Silver':'Ag','Gold':'Au','Tin':'Sn','Zinc':'Zn','Tungsten':'W','Silicon':'Si','Carbon':'C','Platinum':'Pt','Iridium':'Ir','Rhodium':'Rh'}
def canon(m): return ELEMENT_ALIAS.get(m,m) if m else m
CAT_GROUPS={
 'ore_processing':{'Crusher','Mortar','Sifting','Sluice','MagneticSeparator'},
 'smelting_alloy':{'Furnace','Smelter','Melter','CrucibleSmelting','CrucibleAlloying','BlastFurnace','CokeOven','Microwave'},
 'forming_machining':{'Press','Extruder','Wiremill','ClusterMill','RollingMill','RollBender','RollFormer','Lathe','Slicer','LaserEngraver','Anvil','AnvilBendSmall','AnvilBendBig','Sharpening','Laminator','Loom','Debarker','PressureWasher'},
 'chem_fluids':{'Mixer','HeatMixer','BurnMixer','CryoMixer','Bath','Distillery','DistillationTower','CryoDistillationTower','SteamCracking','CatalyticCracking','Autoclave','Freezer','VacuumFreezer','Electrolyzer','Roasting','Calciner','Coagulator','CrystallisationCrucible','Drying','Injector','Polarizer','Centrifuge','Cooking'},
 'components_machines':{'Assembler','Autocrafter','CNC','Welder','Compressor','ImplosionCompressor','Boxinator','Unboxinator','Canner','Shredder','ToolHeads','ManualCrafting'},
 'scanning_science':{'ScannerVisuals','ScannerMolecular','Replicator','Massfab','Nanofab','Printer','Generifier','Fusion','Lightning','Plantalyzer','Bumblelyzer'},
}
def category(field,src=None):
    if field=='Hammer': return 'ore_processing'
    if field=='Cutter': return 'forming_machining'
    for c,s in CAT_GROUPS.items():
        if field in s: return c
    return 'components_machines'

def canon_entry(e):
    if e.get('kind')=='fluid':
        return ('fluid',(e.get('fluid_name') or '').lower(),e.get('amount_mb') if 'amount_mb' in e else e.get('amount'))
    return ('item',e.get('prefix'),canon(e.get('material')),e.get('amount'),e.get('ref'))
def dedup_key(r):
    ins=tuple(sorted(str(canon_entry(e)) for e in r.get('inputs',[])+r.get('fluid_inputs',[])))
    outs=tuple(sorted(str(canon_entry(e)) for e in r.get('outputs',[])+r.get('fluid_outputs',[])))
    return (r.get('map_internal'),ins,outs)
seen=set(); deduped=[]; dups=0
for r in rawB:
    k=dedup_key(r)
    if k in seen: dups+=1; continue
    seen.add(k); deduped.append(r)
print('B dedup:',len(rawB),'->',len(deduped),'dups dropped',dups)

# ---------- graph depth (A pilot + B) ----------
def node_of(e):
    if e.get('kind')=='fluid':
        fn=e.get('fluid_name')
        return ('f',fn.lower()) if fn else None
    if e.get('kind')=='item' and e.get('prefix') and e.get('material'):
        return ('i',e['prefix'],canon(e['material']))
    return None
def entries_of(r):
    ins=list(r.get('inputs') or [])+list(r.get('fluid_inputs') or [])
    outs=list(r.get('outputs') or [])+list(r.get('fluid_outputs') or [])
    return ins,outs
adj=collections.defaultdict(set); radj=collections.defaultdict(set); nodes=set()
for r in pilotA+deduped:
    ins,outs=entries_of(r)
    in_nodes={node_of(e) for e in ins}-{None}
    out_nodes={node_of(e) for e in outs}-{None}
    nodes|=in_nodes|out_nodes
    for a in in_nodes:
        for b in out_nodes:
            if a!=b:
                adj[a].add(b); radj[b].add(a)
# Kosaraju iterative
visited=set(); order=[]
for s in nodes:
    if s in visited: continue
    stack=[(s,0)]
    while stack:
        v,idx=stack[-1]
        if idx==0:
            if v in visited: stack.pop(); continue
            visited.add(v)
        neigh=[x for x in adj.get(v,()) if x not in visited]
        if neigh:
            stack[-1]=(v,1); stack.append((neigh[0],0))
        else:
            order.append(v); stack.pop()
comp={}; cid=0
for s in reversed(order):
    if s in comp: continue
    stack=[s]; comp[s]=cid
    while stack:
        v=stack.pop()
        for w in radj.get(v,()):
            if w not in comp: comp[w]=cid; stack.append(w)
    cid+=1
# condensation DAG longest path
cad_j=collections.defaultdict(set); nodes_in_comp=collections.defaultdict(set)
for v in nodes: nodes_in_comp[comp[v]].add(v)
for a in adj:
    for b in adj[a]:
        if comp[a]!=comp[b]: cad_j[comp[a]].add(comp[b])
indeg=collections.Counter()
for a in cad_j:
    for b in cad_j[a]: indeg[b]+=1
cdepth={c:0 for c in nodes_in_comp}
from collections import deque
q=deque([c for c in nodes_in_comp if indeg[c]==0])
indeg2=dict(indeg)
while q:
    c=q.popleft()
    for b in cad_j.get(c,()):
        if cdepth[b]<cdepth[c]+1: cdepth[b]=cdepth[c]+1
        indeg2[b]-=1
        if indeg2[b]==0: q.append(b)
node_depth={v:cdepth[comp[v]] for v in nodes}
print('graph nodes',len(nodes),'SCCs',cid,'max depth',max(cdepth.values()) if cdepth else 0)
def recipe_depths(r):
    ins,outs=entries_of(r)
    din=[node_depth.get(node_of(e),0) for e in ins if node_of(e)]
    dout=[node_depth.get(node_of(e),0) for e in outs if node_of(e)]
    return (max(din) if din else 0),(max(dout) if dout else 0)

TIERS=[(8,'ULV'),(32,'LV'),(128,'MV'),(512,'HV'),(2048,'EV'),(8192,'IV')]
def tier_est(r):
    eu=r.get('eu_t')
    melt=r.get('special_value')
    if isinstance(eu,(int,float)) and eu and eu>0:
        for i,(thr,name) in enumerate(TIERS):
            if eu<=thr: return {'tier':name,'index':i,'confidence':'medium','basis':f'EUt={eu}'}
        return {'tier':'LuV+','index':6,'confidence':'medium','basis':f'EUt={eu}'}
    if melt:
        idx=0 if melt<1000 else 1 if melt<1600 else 2 if melt<2200 else 3
        return {'tier':['ULV','LV','MV','HV'][idx],'index':idx,'confidence':'low','basis':f'meltingPoint={melt} (EU=0)'}
    return {'tier':None,'index':None,'confidence':'low','basis':'unresolved'}
def int_score(r,tier,depth_out,questionable):
    eu=r.get('eu_total')
    if eu is None: eu_pts=1
    elif eu==0: eu_pts=1 if depth_out>=1 else 0
    elif eu<=500: eu_pts=1
    elif eu<=2000: eu_pts=2
    elif eu<=10000: eu_pts=3
    elif eu<=50000: eu_pts=4
    elif eu<=250000: eu_pts=5
    else: eu_pts=6
    depth_pts=0 if depth_out<=1 else 1 if depth_out==2 else 2 if depth_out==3 else 3
    ti=tier.get('index') or 0
    tier_pts=2 if ti>=4 else 1 if ti>=2 else 0
    fluid_pts={'F0':0,'F1':0,'F2':1,'F3':2}.get(r.get('fluid_class','F1'),0)
    rarity_pts=1 if questionable else 0
    total=eu_pts+depth_pts+tier_pts+fluid_pts+rarity_pts
    return max(0,min(10,total)),{'eu':eu_pts,'depth':depth_pts,'tier':tier_pts,'fluid':fluid_pts,'rarity':rarity_pts}

# ---------- annotate B ----------
counters=collections.Counter()
def annotate(r,is_b):
    din,dout=recipe_depths(r)
    quest=r.get('questionable_materials') or ([m for m in r.get('materials',[]) if MAT.get(m,{}).get('status')=='questionable'])
    # A pilot entries: materials may include aliases; compute questionable via MAT
    tier=tier_est(r)
    _eu=r.get('eu_total')
    if _eu is None and isinstance(r.get('eu_t'),(int,float)) and isinstance(r.get('duration_ticks'),(int,float)):
        _eu=r['eu_t']*r['duration_ticks']
    rr=dict(r); rr['eu_total']=_eu
    sc,parts=int_score(rr,tier,dout,quest)
    r2=dict(r)
    r2['chain_depth']=dout; r2['depth_in']=din
    r2['machine_tier_est']=tier; r2['int_score']=sc; r2['int_parts']=parts
    r2['eu_total']=r.get('eu_total') if r.get('eu_total') is not None else (r['eu_t']*r['duration_ticks'] if isinstance(r.get('eu_t'),(int,float)) and isinstance(r.get('duration_ticks'),(int,float)) else None)
    return r2

B=[]
seq=collections.Counter()
for r in deduped:
    field=r['map_field']; seq[field]+=1
    slug=re.sub(r'[^a-z0-9]+','_',field.lower()).strip('_')
    # merge fluids into inputs/outputs like Phase A schema, keep separate too
    inputs=list(r.get('inputs') or [])+list(r.get('fluid_inputs') or [])
    outputs=list(r.get('outputs') or [])+list(r.get('fluid_outputs') or [])
    ts=r.get('template_source') or ''
    mline=re.search(r':(\d+)',ts)
    rec={'id':f'gt_{slug}_b{seq[field]:05d}','map_internal':r.get('map_internal') or mapinfo_internal(field),'map_field':field,
         'category':category(field),'fluid_class':r.get('fluid_class') or 'F1',
         'has_fluid_in':bool(r.get('fluid_inputs')),'has_fluid_out':bool(r.get('fluid_outputs')),
         'generation_kind':r.get('generation_kind'),'template_source':ts,
         'source_file':ts.split(':')[0] if ts else None,'source_line':int(mline.group(1)) if mline else None,
         'pair_source':r.get('pair_source'),'inputs':inputs,'outputs':outputs,
         'fluid_inputs':r.get('fluid_inputs') or [],'fluid_outputs':r.get('fluid_outputs') or [],
         'eu_t':r.get('eu_t'),'duration_ticks':r.get('duration_ticks'),'duration_formula':r.get('duration_formula'),
         'materials':r.get('materials') or [],'questionable_materials':r.get('questionable_materials') or [],
         'byproducts':r.get('byproducts') or [],'unresolved_refs':r.get('unresolved_refs') or []}
    if r.get('special_value') is not None: rec['special_value']=r['special_value']
    if r.get('extruder_variant'): rec['extruder_variant']=r['extruder_variant']
    if r.get('shape'): rec['shape']=r['shape']
    B.append(annotate(rec,True))
def mapinfo_internal(f): return f'gt.recipe.{f.lower()}'
# fix map_internal for B recs lacking (stage recipes have map_internal set by add_recipe) - already set
A=[]
for r in pilotA:
    r2=annotate(dict(r),False)
    A.append(r2)

with open(OUT/'phaseB_pilot.jsonl','w',encoding='utf-8') as f:
    for r in B: f.write(json.dumps(r,ensure_ascii=False)+'\n')
with open(OUT/'pilot_depth_int.jsonl','w',encoding='utf-8') as f:
    for r in A+B: f.write(json.dumps(r,ensure_ascii=False)+'\n')

# matrix csv map x prefix
mat_counter=collections.Counter()
for r in B:
    for e in r['inputs']:
        if e.get('kind')=='item' and e.get('prefix'): mat_counter[(r['map_internal'],e['prefix'],'in')]+=1
        elif e.get('kind')=='fluid': mat_counter[(r['map_internal'],'fluid:'+(e.get('fluid_name') or '?'),'in')]+=1
    for e in r['outputs']:
        if e.get('kind')=='item' and e.get('prefix'): mat_counter[(r['map_internal'],e['prefix'],'out')]+=1
        elif e.get('kind')=='fluid': mat_counter[(r['map_internal'],'fluid:'+(e.get('fluid_name') or '?'),'out')]+=1
keys=sorted(set((m,p) for m,p,_ in mat_counter))
with open(OUT/'phaseB_matrix.csv','w',newline='',encoding='utf-8') as f:
    w=csv.writer(f); w.writerow(['map_internal','prefix','in_count','out_count'])
    for m,p in keys: w.writerow([m,p,mat_counter.get((m,p,'in'),0),mat_counter.get((m,p,'out'),0)])

def hist(vals):
    buckets={'0':0,'1-500':0,'501-2000':0,'2001-10000':0,'10001-50000':0,'50001-250000':0,'>250000':0,'unknown':0}
    for v in vals:
        if v is None: buckets['unknown']+=1
        elif v==0: buckets['0']+=1
        elif v<=500: buckets['1-500']+=1
        elif v<=2000: buckets['501-2000']+=1
        elif v<=10000: buckets['2001-10000']+=1
        elif v<=50000: buckets['10001-50000']+=1
        elif v<=250000: buckets['50001-250000']+=1
        else: buckets['>250000']+=1
    return buckets
def per_map_hist(recs,keyfn):
    out={}
    bymap=collections.defaultdict(list)
    for r in recs: bymap[r['map_internal']].append(keyfn(r))
    for m,vals in bymap.items(): out[m]=hist(vals) if keyfn.__name__=='euof' else dict(collections.Counter(vals))
    return out
def euof(r): return r.get('eu_total')
summary={
 'phaseB_count':len(B),'deduped_raw':len(rawB),'dups_dropped':dups,
 'by_map_internal':dict(collections.Counter(r['map_internal'] for r in B).most_common()),
 'by_map_field':dict(collections.Counter(r['map_field'] for r in B).most_common()),
 'by_generation':dict(collections.Counter(r['generation_kind'] for r in B)),
 'by_pair_source':dict(collections.Counter(str(r.get('pair_source')) for r in B)),
 'by_fluid_class':dict(collections.Counter(r['fluid_class'] for r in B)),
 'by_category':dict(collections.Counter(r['category'] for r in B)),
 'output_prefix_counts':dict(collections.Counter(e.get('prefix') for r in B for e in r['outputs'] if e.get('kind')=='item').most_common()),
 'input_prefix_counts':dict(collections.Counter(e.get('prefix') for r in B for e in r['inputs'] if e.get('kind')=='item').most_common()),
 'eu_total_hist_by_map':per_map_hist(B,euof),
 'eu_total_hist_all':hist([r.get('eu_total') for r in B]),
 'depth_hist_by_map':per_map_hist(B,lambda r:r.get('chain_depth')),
 'depth_hist_all':dict(sorted(collections.Counter(r['chain_depth'] for r in B).items())),
 'int_hist_all':dict(sorted(collections.Counter(r['int_score'] for r in B).items())),
 'int_hist_pilotAB':dict(sorted(collections.Counter(r['int_score'] for r in A+B).items())),
 'tier_hist':dict(collections.Counter(str((r.get('machine_tier_est') or {}).get('tier')) for r in B)),
 'tier_confidence':dict(collections.Counter(str((r.get('machine_tier_est') or {}).get('confidence')) for r in B)),
 'graph':{'nodes':len(nodes),'scc':cid,'max_depth':max(cdepth.values()) if cdepth else 0,'recipes_ab':len(A)+len(B),'pilotA':len(A)},
 'stage1_stats':json.load(open(OUT/'phaseB_stage1_stats.json',encoding='utf-8')),
 'stage2_stats':json.load(open(OUT/'phaseB_stage2_stats.json',encoding='utf-8')),
 'int_formula':'INT=clamp(eu_pts+depth_pts+tier_pts+fluid_pts+rarity_pts,0,10); eu_pts: 0->1(depth>=1) else 0, <=500:1, <=2000:2, <=10000:3, <=50000:4, <=250000:5, >:6 (None->1); depth_pts: <=1:0,2:1,3:2,>=4:3; tier_pts: idx>=4:2, >=2:1; fluid: F2+1 F3+2; rarity: questionable+1',
 'tier_rule':'tier by EUt thresholds 8/32/128/512/2048/8192 -> ULV/LV/MV/HV/EV/IV/LuV+; EUt=0 -> by meltingPoint (<1000 ULV,<1600 LV,<2200 MV,else HV) confidence low; EUt from template literal confidence medium. EUt of recipe is power draw, machine tier must be >= tier(EUt) but can be higher (overclock), hence estimate not identity.',
 'unresolved':{
   'condition_unresolved_recipes':sum(1 for r in B if 'condition_unresolved' in (r.get('unresolved_refs') or [])),
   'byproducts_unparsed_recipes':sum(1 for r in B if 'prefix_byproducts_unparsed' in (r.get('unresolved_refs') or [])),
   'duration_unresolved':sum(1 for r in B if r.get('duration_ticks') is None),
   'eu_unresolved':sum(1 for r in B if r.get('eu_t') is None),
   'unknown_fluid_names':dict(collections.Counter(e.get('fluid_name') for r in B for e in r['fluid_inputs']+r['fluid_outputs'] if e.get('fluid_name') and e.get('fluid_name').startswith('unresolved:')).most_common(20)),
 },
}
(OUT/'phaseB_summary.json').write_text(json.dumps(summary,ensure_ascii=False,indent=1),encoding='utf-8')
print(json.dumps({'B':len(B),'by_map':summary['by_map_field'],'by_gen':summary['by_generation'],'by_pair':summary['by_pair_source'],'eu_hist':summary['eu_total_hist_all'],'depth_hist':summary['depth_hist_all'],'int_hist':summary['int_hist_all'],'tier':summary['tier_hist'],'unresolved':summary['unresolved']},ensure_ascii=False,indent=1))
print('wrote phaseB_pilot.jsonl pilot_depth_int.jsonl phaseB_matrix.csv phaseB_summary.json')

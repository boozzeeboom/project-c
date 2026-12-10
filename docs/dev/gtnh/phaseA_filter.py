import pathlib, re, json, collections, csv
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
SUB=ROOT/'decompiled-subset'
OUT=ROOT/'catalog'
raw=json.loads((OUT/'phaseA_raw_recipes.json').read_text(encoding='utf-8'))
mats=json.loads((OUT/'mats.json').read_text(encoding='utf-8'))['materials']
MAT={m['qualified']:m for m in mats}; STATUS={m['qualified']:m['status'] for m in mats}
# known fluids (same heuristic as parser)
fluid_to_mat={}
for m in mats:
    cand=set()
    for base in [m.get('internal'),m['field'],m.get('local')]:
        if base: cand.add(base.lower()); cand.add(base.lower().replace(' ','').replace('_',''))
    for c in cand:
        for pre in ('molten.','liquid.','gas.','plasma.'): fluid_to_mat.setdefault(pre+c,m['qualified'])
known_fluids=set(fluid_to_mat)
lf=(SUB/'gregtech/loaders/a/Loader_Fluids.java').read_text(errors='ignore')
for s in re.findall(r'"([a-zA-Z][\w.-]{2,60})"',lf):
    if re.match(r'^(molten|liquid|gas|plasma)\.',s): known_fluids.add(s)

rm_rows=list(csv.DictReader(open(ROOT/'rm_maps.csv',encoding='utf-8')))
MAPINFO={}
for r in rm_rows:
    inn,outt,minf=int(r['inFluids'] or 0),int(r['outFluids'] or 0),int(r['minInFluids'] or 0)
    fc='F0' if inn==0 and outt==0 else ('F2' if minf>=1 else 'F1')
    if r['field'] in ('Canner','Replicator'): fc='F3'
    MAPINFO[r['field']]={'internal':r['internal'],'local':r['local'],'fluid_class':fc}
recmap=(ROOT/'decompiled/gregapi/recipes/Recipe$RecipeMap.java').read_text(errors='ignore')
for a,b in re.findall(r's(\w+)Recipes\s*=\s*RM\.(\w+)',recmap):
    if b in MAPINFO: MAPINFO[a]=MAPINFO[b]
MAPINFO['ManualCrafting']={'internal':'minecraft:crafting_manual','local':'Manual Crafting','fluid_class':'F0'}
def mapinfo(field):
    return MAPINFO.get(field,{'internal':f'gt.recipe.{field.lower()}','local':field,'fluid_class':'F1'})
CAT_GROUPS={
 'ore_processing':{'Crusher','Mortar','Sifting','Sluice','MagneticSeparator'},
 'smelting_alloy':{'Furnace','Smelter','Melter','CrucibleSmelting','CrucibleAlloying','BlastFurnace','CokeOven','Microwave'},
 'forming_machining':{'Press','Extruder','Wiremill','ClusterMill','RollingMill','RollBender','RollFormer','Lathe','Slicer','LaserEngraver','Anvil','AnvilBendSmall','AnvilBendBig','Sharpening','Laminator','Loom','Debarker','PressureWasher'},
 'chem_fluids':{'Mixer','HeatMixer','BurnMixer','CryoMixer','Bath','Distillery','DistillationTower','CryoDistillationTower','SteamCracking','CatalyticCracking','Autoclave','Freezer','VacuumFreezer','Electrolyzer','Roasting','Calciner','Coagulator','CrystallisationCrucible','Drying','Injector','Polarizer','Centrifuge','Cooking'},
 'components_machines':{'Assembler','Autocrafter','CNC','Welder','Compressor','ImplosionCompressor','Boxinator','Unboxinator','Canner','Shredder','ToolHeads','ManualCrafting'},
 'scanning_science':{'ScannerVisuals','ScannerMolecular','Replicator','Massfab','Nanofab','Printer','Generifier','Fusion','Lightning','Plantalyzer','Bumblelyzer'},
}
def category(field,src):
    if src=='Ores' and field in ('Bath','Centrifuge','Sifting','Crusher','Hammer'): return 'ore_processing'
    if field=='Hammer': return 'ore_processing'
    if field=='Cutter': return 'forming_machining'
    for c,s in CAT_GROUPS.items():
        if field in s: return c
    return 'components_machines'

EXCLUDE_MAPS={'Vanilla':{'Squeezer','Juicer'},'Other':{'Nanofab','Massfab','Replicator','Fusion','Lightning','Juicer','Squeezer'}}
TOKEN_EXCLUDE=re.compile(r'(?i)bee|honey|plant|crop|fruit|berry|sapling|thaum|mana|essentia|botania|food|bread|cake|cookie|stew|soup|\bwax\b')

ELEMENT_FLUID={'tin':'Sn','zinc':'Zn','lead':'Pb','silicon':'Si','carbon':'C','aluminium':'Al','aluminum':'Al','silver':'Ag','gold':'Au','tungsten':'W','nickel':'Ni','chromium':'Cr','manganese':'Mn','platinum':'Pt','iridium':'Ir','rhodium':'Rh','copper':'Cu','iron':'Fe','antimony':'Sb','magnesium':'Mg','vanadium':'V','bismuth':'Bi','cobalt':'Co','lithium':'Li','boron':'B','phosphorus':'P','sulfur':'S','titanium':'Ti','zirconium':'Zr','mercury':'Hg','cadmium':'Cd','arsenic':'As'}
for _k,_v in ELEMENT_FLUID.items(): known_fluids.add('molten.'+_k)
def materials_of(r):
    mats=set()
    for e in r.get('inputs',[])+r.get('outputs',[])+r.get('fluid_inputs',[])+r.get('fluid_outputs',[]):
        mq=e.get('material')
        if mq and mq in MAT: mats.add(mq)
        fn=e.get('fluid_name')
        if fn and fn.lower() in fluid_to_mat: mats.add(fluid_to_mat[fn.lower()])
        if fn and fn.lower().startswith('molten.') and fn.lower()[7:] in ELEMENT_FLUID: mats.add(ELEMENT_FLUID[fn.lower()[7:]])
    return mats

def recipe_text(r):
    parts=[]
    for e in r.get('inputs',[])+r.get('outputs',[])+r.get('fluid_inputs',[])+r.get('fluid_outputs',[]):
        parts += [str(e.get(k) or '') for k in ('ref','ore_name','fluid_name','prefix','material')]
    return ' '.join(parts)

stats=collections.Counter(); dropped_mat=collections.Counter(); phaseB=[]
tech=[]
for r in raw:
    src=r.get('src_tag')
    if r.get('listener_template') or r.get('template_phaseB') or 'aEvent.' in recipe_text(r):
        phaseB.append(r); stats['phaseB_template']+=1; continue
    field=r.get('field')
    if field in EXCLUDE_MAPS.get(src,set()):
        stats[f'excluded_map_{src}_{field}']+=1; continue
    if src in ('Other','Vanilla') and TOKEN_EXCLUDE.search(recipe_text(r)):
        stats[f'excluded_token_{src}']+=1; continue
    ms=materials_of(r)
    bad=[m for m in ms if STATUS.get(m,'excluded').startswith('excluded')]
    if bad:
        stats['excluded_material']+=1
        for b in sorted(bad): dropped_mat[b]+=1
        continue
    r['_mats']=sorted(ms)
    tech.append(r)
print('techA pre-id count',len(tech),'phaseB',len(phaseB))
print('exclusions',dict(stats))
print('dropped materials top',dropped_mat.most_common(20))

def norm_entry(e,chance=None):
    return {'kind':e.get('kind'),'prefix':e.get('prefix'),'material':e.get('material'),'ore_name':e.get('ore_name') or e.get('fluid_name'),
            'fluid_name':e.get('fluid_name'),'amount':e.get('amount'),'amount_mb':e.get('amount_mb') if e.get('kind')=='fluid' else None,
            'amount_expr':e.get('amount_expr'),'chance':chance,'ref':e.get('ref')}

counters=collections.Counter()
def make_id(field):
    counters[field]+=1
    slug=re.sub(r'[^a-z0-9]+','_',field.lower()).strip('_')
    return f'gt_{slug}_{counters[field]:05d}'

out_recs=[]
for r in tech:
    field=r['field']; mi=mapinfo(field); src=r.get('src_tag')
    chances=r.get('chances')
    def ch(i):
        if not chances: return 10000
        if i<len(chances) and chances[i] is not None: return chances[i]
        if len(chances)==1 and chances[0] is not None: return chances[0]
        return 10000
    inputs=[norm_entry(e) for e in r.get('inputs',[])]+[norm_entry(e) for e in r.get('fluid_inputs',[])]
    outputs=[norm_entry(e,ch(i)) for i,e in enumerate(r.get('outputs',[]))]+[norm_entry(e,ch(len(r.get('outputs',[]))+i)) for i,e in enumerate(r.get('fluid_outputs',[]))]
    unresolved=[]
    for e in r.get('inputs',[])+r.get('outputs',[])+r.get('fluid_inputs',[])+r.get('fluid_outputs',[]):
        if e.get('unresolved_var') or (e.get('ref') and re.search(r'\b(tStack|aStack|aFluid|tFluid|aEvent|tInput|tOutput|aMaterial)\b',str(e.get('ref')))):
            unresolved.append(str(e.get('ref')))
        fn=e.get('fluid_name')
        if fn and fn.lower() not in known_fluids: unresolved.append('fluid:'+fn)
    if r.get('loop_unresolved'): unresolved.append('loop_unresolved')
    ms=r['_mats']
    matflags=[m for m in ms if STATUS.get(m) in ('questionable','real_rare')]
    srcfile,_,srcline=r.get('source','').rpartition(':')
    rec={'id':make_id(field),'map_internal':r.get('map_internal') or mi['internal'],'map_field':field,'map_local':mi.get('local'),
         'category':category(field,src),'fluid_class':mi.get('fluid_class','F1'),
         'has_fluid_in':bool(r.get('fluid_inputs')),'has_fluid_out':bool(r.get('fluid_outputs')),
         'generation_kind':r.get('generation','literal'),'source_file':srcfile,'source_line':int(srcline) if srcline.isdigit() else None,'source_tag':src,
         'inputs':inputs,'outputs':outputs,'eu_t':r.get('eu_t'),'eu_expr':r.get('eu_expr'),'duration_ticks':r.get('duration'),'dur_expr':r.get('dur_expr'),
         'materials':ms,'material_flags':matflags,'questionable_materials':[m for m in ms if STATUS.get(m)=='questionable'],
         'unresolved_refs':sorted(set(unresolved)),'helper':r.get('helper'),'loop_vars':r.get('loop_vars') or {}}
    out_recs.append(rec)

# pilot
PILOT_MATS={'Fe','WroughtIron','Steel','Cu','Sn','Zn','Al','Pb','Ni','Bronze','Brass','StainlessSteel','Rubber'}
PILOT_FIELDS={'Crusher','CrucibleSmelting','Furnace','Smelter','Hammer','Press','Anvil','Lathe','Extruder','Wiremill','Assembler','Mixer','Compressor','Sifting','Centrifuge'}
PILOT_OPTIONAL={'Sifting','Centrifuge','Compressor'}
ELEMENT_CANON={'Iron':'Fe','Copper':'Cu','AnnealedCopper':'Cu','Aluminium':'Al','Aluminum':'Al','Nickel':'Ni','Chromium':'Cr','Manganese':'Mn','Lead':'Pb','Silver':'Ag','Gold':'Au','Tin':'Sn','Zinc':'Zn','Tungsten':'W','Silicon':'Si','Carbon':'C'}
def canon_mat(m): return ELEMENT_CANON.get(m,m)
pilot=[]
for r in out_recs:
    if r['map_field'] not in PILOT_FIELDS: continue
    if {canon_mat(m) for m in r['materials']}-PILOT_MATS: continue
    if r['map_field']=='Mixer' and (r['has_fluid_in'] or r['has_fluid_out']): continue
    if 'loop_unresolved' in r['unresolved_refs']: continue
    r2=dict(r); r2['pilot_optional_map']=r['map_field'] in PILOT_OPTIONAL
    r2['pilot_no_material_refs']=len(r['materials'])==0
    pilot.append(r2)
print('pilot count',len(pilot))

def write_jsonl(path,recs):
    with open(path,'w',encoding='utf-8') as f:
        for r in recs: f.write(json.dumps(r,ensure_ascii=False)+'\n')
write_jsonl(OUT/'techA.jsonl',out_recs)
write_jsonl(OUT/'pilot.jsonl',pilot)
# phaseB templates minimal
with open(OUT/'phaseB_templates.jsonl','w',encoding='utf-8') as f:
    for r in phaseB:
        f.write(json.dumps({'field':r.get('field'),'src_tag':r.get('src_tag'),'source':r.get('source'),'listener_template':bool(r.get('listener_template')),'template_phaseB':bool(r.get('template_phaseB'))},ensure_ascii=False)+'\n')

def summary(recs):
    return {'count':len(recs),
     'by_map_internal':dict(collections.Counter(r['map_internal'] for r in recs).most_common()),
     'by_map_field':dict(collections.Counter(r['map_field'] for r in recs).most_common()),
     'by_category':dict(collections.Counter(r['category'] for r in recs)),
     'by_fluid_class':dict(collections.Counter(r['fluid_class'] for r in recs)),
     'by_generation':dict(collections.Counter(r['generation_kind'] for r in recs)),
     'by_source':dict(collections.Counter(r['source_tag'] for r in recs)),
     'no_material_refs':sum(1 for r in recs if not r['materials']),
     'unresolved_fluid_recipes':sum(1 for r in recs if any(u.startswith('fluid:') for u in r['unresolved_refs']))}
tech_sum=summary(out_recs); pilot_sum=summary(pilot)
tech_sum['exclusions']=dict(stats); tech_sum['dropped_by_material_top']=dropped_mat.most_common(30)
(OUT/'techA_summary.json').write_text(json.dumps(tech_sum,ensure_ascii=False,indent=1),encoding='utf-8')
(OUT/'pilot_summary.json').write_text(json.dumps(pilot_sum,ensure_ascii=False,indent=1),encoding='utf-8')
print(json.dumps({'techA':tech_sum['count'],'by_category':tech_sum['by_category'],'by_fluid':tech_sum['by_fluid_class'],'by_source':tech_sum['by_source']},ensure_ascii=False,indent=1))
print('pilot by map',pilot_sum['by_map_field'])
# pilot csv
with open(OUT/'pilot.csv','w',newline='',encoding='utf-8') as f:
    w=csv.writer(f); w.writerow(['id','map_internal','map_field','category','fluid_class','eu_t','duration_ticks','generation_kind','materials','inputs','outputs','source_file','source_line','pilot_optional_map','pilot_no_material_refs'])
    for r in pilot:
        def fmt(es): return '; '.join(f"{e['kind']}:{(e['ore_name'] or e['fluid_name'] or e['ref'] or '')}x{e['amount']}" for e in es)
        w.writerow([r['id'],r['map_internal'],r['map_field'],r['category'],r['fluid_class'],r['eu_t'],r['duration_ticks'],r['generation_kind'],'|'.join(r['materials']),fmt(r['inputs']),fmt(r['outputs']),r['source_file'],r['source_line'],r['pilot_optional_map'],r['pilot_no_material_refs']])
# pilot pairs
pair_counter=collections.Counter()
for r in pilot:
    seen=set()
    for e in r['inputs']+r['outputs']:
        if e.get('kind')=='item' and e.get('prefix') and e.get('material'):
            seen.add((e['prefix'],e['material']))
    for p in seen: pair_counter[p]+=1
pairs=[]
for (prefix,matq),cnt in sorted(pair_counter.items(),key=lambda kv:(kv[0][1],kv[0][0])):
    st=STATUS.get(matq)
    questionable = (st=='questionable') or (matq in ('StainlessSteel','Rubber'))
    pairs.append({'prefix':prefix,'material':matq,'ore_name':ore_name if False else f"{prefix}{matq.split('.')[-1]}",'recipe_count':cnt,'dict_status':st,'questionable':questionable})
(OUT/'pilot_pairs.json').write_text(json.dumps({'count':len(pairs),'pairs':pairs},ensure_ascii=False,indent=1),encoding='utf-8')
print('pilot pairs',len(pairs))
# unresolved fluids top from ALL parsed recipes (pre-material-filter), literal fluid names only
uf=collections.Counter()
for r in raw:
    for e in r.get('fluid_inputs',[])+r.get('fluid_outputs',[]):
        fn=e.get('fluid_name')
        if fn and fn.lower() not in known_fluids: uf[fn]+=1
(OUT/'unresolved_fluids.json').write_text(json.dumps({'top':uf.most_common(50),'distinct':len(uf),'scope':'all parsed Phase A recipes before material filter'},ensure_ascii=False,indent=1),encoding='utf-8')
print('unresolved fluids distinct',len(uf),'top',uf.most_common(15))
print('wrote techA.jsonl pilot.jsonl pilot.csv pilot_pairs.json techA_summary.json pilot_summary.json unresolved_fluids.json phaseB_templates.jsonl')

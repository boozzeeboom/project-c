import pathlib, json, collections, re, math
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
OUT=ROOT/'spec04'
exec(open(OUT/'spec04_build.py',encoding='utf-8').read())
OUT=ROOT/'spec04'
print('\n===== SPEC04 STAGE2 =====')
# graph depth over gt03 + candidates (item-key nodes)
def all_entries_spec(r):
    return list(r.get('inputs') or []), list(r.get('outputs') or [])
gt03=json.loads(pathlib.Path(r'C:\Projects\ProjectC_client\docs\dev\gtnh\gt03_spec.json').read_text(encoding='utf-8'))
def sig_of_spec(r):
    return (tuple(sorted((e['item'],e['qty']) for e in r['inputs'])),tuple(sorted((e['item'],e['qty']) for e in r['outputs'])))
base_sigs=set(sig_of_spec(r) for r in gt03['recipes'])
final=[]; seen=set(); dups=0
for c in recipes_new:
    sig=sig_of_spec(c)
    if sig in base_sigs or sig in seen: dups+=1; continue
    seen.add(sig); final.append(c)
print('final new:',len(final),'dups dropped:',dups)
# prune unused new items (keep only referenced)
used_keys={e['item'] for c in final for e in c['inputs']+c['outputs']}
pruned={k:v for k,v in new_items.items() if k in used_keys}
print('new items before prune',len(new_items),'after prune',len(pruned),'pruned unused:',sorted(set(new_items)-set(pruned))[:20])
# graph
adj=collections.defaultdict(set); radj=collections.defaultdict(set); nodes=set()
def nodes_of(entries):
    return {e['item'] for e in entries if e.get('item')}
for r in gt03['recipes']:
    ins,outs=all_entries_spec(r)
    for a in nodes_of(ins):
        for b in nodes_of(outs):
            if a!=b: adj[a].add(b); radj[b].add(a); nodes.add(a); nodes.add(b)
for c in final:
    ins={e['item'] for e in c['inputs']}; outs={e['item'] for e in c['outputs']}
    for a in ins:
        for b in outs:
            if a!=b: adj[a].add(b); radj[b].add(a); nodes.add(a); nodes.add(b)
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
        if neigh: stack[-1]=(v,1); stack.append((neigh[0],0))
        else: order.append(v); stack.pop()
comp={}; cid=0
for s in reversed(order):
    if s in comp: continue
    stack=[s]; comp[s]=cid
    while stack:
        v=stack.pop()
        for w in radj.get(v,()):
            if w not in comp: comp[w]=cid; stack.append(w)
    cid+=1
cad_j=collections.defaultdict(set)
for a in adj:
    for b in adj[a]:
        if comp[a]!=comp[b]: cad_j[comp[a]].add(comp[b])
indeg=collections.Counter()
for a in cad_j:
    for b in cad_j[a]: indeg[b]+=1
cdepth={c:0 for c in set(comp.values())}
from collections import deque
q=deque([c for c in cdepth if indeg[c]==0]); indeg2=dict(indeg)
while q:
    c=q.popleft()
    for b in cad_j.get(c,()):
        if cdepth[b]<cdepth[c]+1: cdepth[b]=cdepth[c]+1
        indeg2[b]-=1
        if indeg2[b]==0: q.append(b)
node_depth={v:cdepth[comp[v]] for v in nodes}
print('graph nodes',len(nodes),'SCC',cid,'maxdepth',max(cdepth.values()) if cdepth else 0)
# build final recipes
used_rids=set(BASE_RIDS) if 'BASE_RIDS' in dir() else set()
BASE_RIDS_SET={r['recipeId'] for r in gt03['recipes']}
seq=collections.Counter(); out_recipes=[]
for c in final:
    r=c['rec']; mf=c['map_field']
    slug=re.sub(r'[^a-z0-9]+','_',(r.get('id') or 'rec').lower()).strip('_')
    rid=f"recipe_gt_crx_{slug}"
    if len(rid.encode())>61: rid=rid[:61]
    base_rid=rid; n=2
    while rid in used_rids or rid in BASE_RIDS_SET:
        rid=f"{base_rid}_{n}"; n+=1
    used_rids.add(rid)
    outs=c['outputs']; ins=c['inputs']
    o0=outs[0] if outs else {}
    # form: fluid first output -> 0 else by prefix of first item output
    first_item_out=next((e for e in outs if not e['item'].startswith('gt_fluid_')),outs[0] if outs else {})
    form=form_class(first_item_out.get('item','').split('_')[1] if False else None, 'fluid' if outs and outs[0]['item'].startswith('gt_fluid_') else 'item', first_item_out.get('item'))
    # simpler: recal2 form_class expects (prefix,kind,ref): use item from first output entry original kind
    orig_outs=list(r.get('outputs') or [])+list(r.get('fluid_outputs') or [])
    if orig_outs and orig_outs[0].get('kind')=='fluid': form=0
    depth=max([node_depth.get(e['item'],0) for e in outs] or [0])
    eu=r.get('eu_t'); dur=r.get('duration_ticks') or r.get('duration')
    eu_total=(eu*dur if isinstance(eu,(int,float)) and isinstance(dur,(int,float)) else None)
    fluid_class=r.get('fluid_class') or (MAPINFO.get(mf,{}) .get('fluid_class') if 'MAPINFO' in dir() else None) or 'F1'
    int_tier=recal_int(depth,form,eu_total,fluid_class)
    manual=eu is None
    secs=craft_seconds(int_tier,dur,manual)
    rec={'recipeId':rid,'station':'CRX','inputs':ins,'outputs':outs,'tools':c['tools'],
         'eu_t':eu,'duration_ticks':dur,'eu_total':eu_total,'fluid_class':fluid_class,
         'fluid_amounts_mb_original':{'in':c['orig_in'],'out':c['orig_out']},'solid_amounts_original':{'in':c.get('orig_solid_in') or {},'out':c.get('orig_solid_out') or {}},
         'int':int_tier,'craftSeconds':secs,'customIntXp':xp_for(int_tier),
         'category':'Material' if form==0 else 'Module','knowledge':None,
         'catalog_ref':f"{r.get('id')} {r.get('template_source') or r.get('source') or c['src']} map={mf}",
         'byproduct_unresolved':False,'notes':'bottle rule: in ceil(amb/1000)x1000>=orig, out round_half_up'}
    out_recipes.append(rec)
print('chem recipes final:',len(out_recipes))
merged_items=list(gt03['items'])+[pruned[k] for k in sorted(pruned)]
merged_recipes=list(gt03['recipes'])+out_recipes
stations=[]
for st in gt03['stations']:
    st2=dict(st); stations.append(st2)
for r in out_recipes:
    pass
crx={'code':'CRX','name':'Station_ChemicalReactor','displayName':'Химический реактор','stationType':'ChemicalReactor',
     'description':'Химические процессы: кислоты, электролиз, дистилляция, окисление (бутыли 1000 мл).',
     'craftSpeedMultiplier':0.85,'recipeIds':[r['recipeId'] for r in out_recipes]}
stations.append(crx)
# stats
fluid_inv=collections.Counter(); fluid_in_out=collections.defaultdict(lambda:[0,0])
for c in final:
    for e in c['inputs']:
        if e['item'].startswith('gt_fluid_') and not e['item'].startswith('gt_fluid_molten'):
            fluid_inv[e['item']]+=1; fluid_in_out[e['item']][0]+=1
    for e in c['outputs']:
        if e['item'].startswith('gt_fluid_') and not e['item'].startswith('gt_fluid_molten'):
            fluid_inv[e['item']]+=1; fluid_in_out[e['item']][1]+=1
stage1stats=json.load(open(OUT/'spec04_stage1_stats.json',encoding='utf-8')) if (OUT/'spec04_stage1_stats.json').exists() else {}
gaps=[
 {'id':'chem_not_parsed_maps','gap':'Chem.java части карт Lightning/Fermenter не включены (вне списка карт батча); Pyrolyse карта в каталогах не встречается как отдельный RM field в выбранных записях','pilot':'Lightning/Fermenter отложены; Pyrolyse — проверить при унификации'},
 {'id':'excluded_fantasy_fluids','gap':'Исключённые fluid-ключи (счётчики в summary.stats excluded_fluid_*): vitriols, chloroauric/chloroplatinic acids, stannicchloride, UF6/U238F6/U235F6, D2O/T2O/HDO, SpDew/MnWtr, Reikanol/Reikygen, Biomass, lava, конкрет/латекс/смолы','pilot':'не включены; счётчики сохранены'},
 {'id':'canner_excluded','gap':'Canner-рецепты (тара<->жидкость) исключены полностью по правилу бутыли','pilot':'счётчик excluded_canner в stats'},
 {'id':'recycling_notdiv','gap':'Recycling molten ниже кратности 144 не в батче 3 (батч-3 правило сохранено)','pilot':'отложены; chem molten через существующие carriers gt03'},
 {'id':'chem_loader_unparsed_parts','gap':'Chem.java циклы по CS.FluidsGT.OXYGEN/AIR разрешены в единственное значение (oxygen/air); FL.waters — только Water/DistW (MnWtr/SpDew исключены)','pilot':'варианты авторов модов не представлены'},
]
spec={'meta':{'phase':'spec04 merged','base':'gt03_spec.json (project copy) unchanged records','new_items':len(pruned),'new_recipes':len(out_recipes)},
 'items':merged_items,'recipes':merged_recipes,'stations':stations,'gaps':gaps}
(OUT/'gt04_spec.json').write_text(json.dumps(spec,ensure_ascii=False,indent=1),encoding='utf-8')
summary={'base_items':len(gt03['items']),'base_recipes':len(gt03['recipes']),'new_items':len(pruned),'new_recipes':len(out_recipes),
 'total_items':len(merged_items),'total_recipes':len(merged_recipes),'dups_dropped':dups,
 'by_station_new':dict(collections.Counter(r['station'] for r in out_recipes)),
 'by_gt_map':dict(collections.Counter(c['map_field'] for c in final)),
 'int_hist_new':dict(sorted(collections.Counter(r['int'] for r in out_recipes).items())),
 'fluid_inventory':{k:{'in':v[0],'out':v[1]} for k,v in sorted(fluid_in_out.items())},
 'stats':stage1stats.get('stats',{})}
(OUT/'spec04_summary.json').write_text(json.dumps(summary,ensure_ascii=False,indent=1),encoding='utf-8')
lines=[]
lines.append('# T-GT01 Spec04 — химия (бутыли 1000 мл)')
lines.append('')
lines.append(f"База gt03 без изменений ({len(gt03['items'])}/{len(gt03['recipes'])}). Items: {len(merged_items)} (новых {len(pruned)}). Recipes: {len(merged_recipes)} (новых {len(out_recipes)}, дублей с базой отброшено {dups}).")
lines.append('')
lines.append('## Рецепты по подкартам GT (новые, станция CRX)')
lines.append('')
for k,v in summary['by_gt_map'].items(): lines.append(f'- {k}: {v}')
lines.append('')
lines.append('## Инвентарь жидкостей (новые бутыли, in/out)')
lines.append('')
for k in sorted(fluid_in_out): lines.append(f"- `{k}`: in {fluid_in_out[k][0]}, out {fluid_in_out[k][1]}")
lines.append('')
lines.append('## Примеры')
lines.append('')
def fmt(es): return ', '.join(f"{e['item']}×{e['qty']}" for e in es)
for pat in ('electrolyzer','acid','distillation','bath','autoclave','roasting'):
    r=next((x for x in out_recipes if pat in x['recipeId'].lower()),None)
    if r: lines.append(f"- `{r['recipeId']}`: {fmt(r['inputs'])} → {fmt(r['outputs'])} | INT{r['int']} | {r['craftSeconds']}с | XP{r['customIntXp']} | {r['catalog_ref']}")
lines.append('')
lines.append('## Gaps')
lines.append('')
for g in gaps: lines.append(f"- **{g['id']}**: {g['gap']} → {g['pilot']}")
lines.append('')
lines.append('Бутыль-правило: вход ceil(amb/1000) (мин.1), выход round_half_up (мин.1); molten — существующие носители 144 мл батча 3 (ceil/round по 144). Пустой тары нет нигде.')
(OUT/'GT04_SPEC.md').write_text('\n'.join(lines),encoding='utf-8')
print('wrote gt04_spec.json GT04_SPEC.md new_items',len(pruned),'new_recipes',len(out_recipes))
for pat in ('electrolyzer','distillation','autoclave'):
    r=next((x for x in out_recipes if pat in x['recipeId'].lower() or pat in x.get('catalog_ref','').lower() or pat in str(x.get('inputs')).lower()),None)
    print(pat, r['recipeId'] if r else 'NONE', (r['inputs'],r['outputs']) if r else '')

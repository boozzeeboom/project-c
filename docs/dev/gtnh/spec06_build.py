import json, pathlib, collections, re
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
OUT=ROOT/'spec06'
spec=json.loads(pathlib.Path(r'C:\Projects\ProjectC_client\docs\dev\gtnh\gt05_spec.json').read_text(encoding='utf-8'))
anydata=json.loads((ROOT/'catalog/any.json').read_text(encoding='utf-8'))
CANON={'Iron':'Fe','Copper':'Cu','AnnealedCopper':'Cu','Aluminium':'Al','Aluminum':'Al','Nickel':'Ni','Chromium':'Cr','Manganese':'Mn','Lead':'Pb','Silver':'Ag','Gold':'Au','Tin':'Sn','Zinc':'Zn','Tungsten':'W','Silicon':'Si','Carbon':'C'}
def canon(m): return CANON.get(m,m) if m else m
# ANY groups: field -> canon expansion set
ANY_SETS={}
for field,exp in anydata.get('expansions',{}).items():
    s=set()
    for x in exp.get('re_registrations') or []:
        s.add(canon(x.split('.')[-1]))
    for x in exp.get('steal_targets') or []:
        s.add(canon(x.replace('MT.','').split('.')[-1]))
    if s: ANY_SETS[field]=s
def any_group(matq):
    cands=[f for f,s in ANY_SETS.items() if matq in s]
    if not cands: return matq
    return sorted(cands,key=lambda f:(len(ANY_SETS[f]),f))[0]
MANUAL_GROUPS=[{'IronMagnetic','SteelMagnetic'}]
def slot_key(item):
    if item.startswith('gt_fluid_molten_') or item.startswith('gt_solder_carrier_'):
        return ('carrier','')
    if item.startswith('gt_comp_'):
        return ('comp',item)
    rest=item[3:] if item.startswith('gt_') else item
    if '_' not in rest: return ('item',item)
    prefix,matq=rest.split('_',1)
    for gi,g in enumerate(MANUAL_GROUPS):
        if matq in g: return (prefix,f'MANUAL{gi}')
    return (prefix,any_group(canon(matq)))
def sig_of(r,slotify=True):
    ins=tuple(sorted((slot_key(e['item']) if slotify else e['item'],e['qty']) for e in r['inputs']))
    outs=tuple(sorted((e['item'],e['qty']) for e in r['outputs']))
    tools=tuple(sorted((t['tool'],t['count']) for t in (r.get('tools') or [])))
    return (r['station'],outs,ins,tools,r.get('fluid_class'))
# audit
groups=collections.defaultdict(list)
for r in spec['recipes']:
    groups[sig_of(r)].append(r)
merge_groups={k:v for k,v in groups.items() if len(v)>1}
print('signature groups total:',len(groups),'mergeable groups:',len(merge_groups),'recipes in them:',sum(len(v) for v in merge_groups.values()))
for k,v in sorted(merge_groups.items(),key=lambda kv:-len(kv[1]))[:15]:
    print(f"\nGROUP n={len(v)} station={k[0]} fluid={k[4]} outs={k[1]}")
    for r in sorted(v,key=lambda x:x['recipeId']):
        print(' ',r['recipeId'],[(e['item'],e['qty']) for e in r['inputs']],'INT',r['int'],'sec',r['craftSeconds'])
# whole-path alternatives: same station+outputs, different signatures
by_out=collections.defaultdict(set)
for r in spec['recipes']:
    by_out[(r['station'],tuple(sorted((e['item'],e['qty']) for e in r['outputs'])))].add(sig_of(r))
wholepath=sum(1 for k,v in by_out.items() if len(v)>1)
print('\n(station,outputs) keys with multiple distinct signatures (whole-path alternatives, untouched):',wholepath)
# transform
def pascal_from_id(rid):
    s=rid[len('recipe_'):] if rid.startswith('recipe_') else rid
    return ''.join(p[:1].upper()+p[1:] for p in s.split('_') if p)
merged={}  # sig -> primary recipe (copy)
dropped=[]
for sig,grp in groups.items():
    if len(grp)==1:
        merged[grp[0]['recipeId']]=grp[0]; continue
    # eligibility: same fluid_class & tools already in sig; INT/sec min
    grp_sorted=sorted(grp,key=lambda x:x['recipeId'])
    primary=json.loads(json.dumps(grp_sorted[0]))
    # collect alternatives per slot index aligned by slotkey+qty order: inputs order in primary defines slots; variants aligned by slotkey
    alt_map={}  # (slotkey,qty,occurrence) -> set items
    for r in grp_sorted:
        occ=collections.Counter()
        for e in r['inputs']:
            k=(slot_key(e['item']),e['qty']); idx=occ[k]; occ[k]+=1
            alt_map.setdefault((k,idx),set()).add(e['item'])
    occ=collections.Counter()
    for e in primary['inputs']:
        k=(slot_key(e['item']),e['qty']); idx=occ[k]; occ[k]+=1
        alts=sorted(alt_map.get((k,idx),set())-{e['item']})
        if alts: e['alternatives']=alts
    primary['int']=min(r['int'] for r in grp_sorted)
    primary['craftSeconds']=min(r['craftSeconds'] for r in grp_sorted)
    primary['customIntXp']=min(1000,round(15*(1.7**primary['int'])))
    primary['merged_from']=[r['recipeId'] for r in grp_sorted[1:]]
    primary['notes']=(primary.get('notes') or '')+f" UNIFY06: merged {len(grp_sorted)} variants {sorted(r['recipeId'] for r in grp_sorted)}"
    merged[primary['recipeId']]=primary
    for r in grp_sorted[1:]:
        dropped.append({'recipeId':r['recipeId'],'file':f"Recipe_{pascal_from_id(r['recipeId'])}.asset",'merged_into':primary['recipeId']})
new_recipes=[merged[r['recipeId']] for r in spec['recipes'] if r['recipeId'] in merged]
# items: drop items unused after merge (list separately, remove from spec per user instruction: "из spec лучше убрать")
used={e['item'] for r in new_recipes for e in r['inputs']+r['outputs']}
used|= {a for r in new_recipes for e in r['inputs'] for a in (e.get('alternatives') or [])}
removed_items={i['key']:i for i in spec['items'] if i['key'] not in used}
new_items=[i for i in spec['items'] if i['key'] in used]
print('recipes after merge:',len(new_recipes),'dropped:',len(dropped),'items removed (unused after merge):',sorted(removed_items)[:20],len(removed_items))
stations=[]
for st in spec['stations']:
    st2=dict(st); st2['recipeIds']=[r['recipeId'] for r in new_recipes if r['station']==st['code']]
    stations.append(st2)
out_spec={'meta':{'phase':'spec06 alternatives','base':'gt05_spec.json unchanged records except merged primaries','merged_groups':len(merge_groups),'dropped_recipes':len(dropped)},
 'items':new_items,'recipes':new_recipes,'stations':stations,'gaps':spec.get('gaps',[])}
(OUT/'gt06_spec.json').write_text(json.dumps(out_spec,ensure_ascii=False,indent=1),encoding='utf-8')
summary={'base_items':len(spec['items']),'base_recipes':len(spec['recipes']),'new_items':len(new_items),'new_recipes':len(new_recipes),
 'merge_groups':len(merge_groups),'dropped':dropped,'removed_items':{k:v.get('file') for k,v in removed_items.items()},
 'wholepath_groups':wholepath,
 'by_station_before':dict(collections.Counter(r['station'] for r in spec['recipes'])),
 'by_station_after':dict(collections.Counter(r['station'] for r in new_recipes)),
 'audit_top_groups':[{'n':len(v),'station':k[0],'outputs':k[1],'ids':sorted(r['recipeId'] for r in v)} for k,v in sorted(merge_groups.items(),key=lambda kv:-len(kv[1]))[:15]]}
(OUT/'spec06_summary.json').write_text(json.dumps(summary,ensure_ascii=False,indent=1),encoding='utf-8')
# MD
lines=[]
lines.append('# T-GT01 Spec06 — ИЛИ-слоты (свёртка дублей)')
lines.append('')
lines.append(f"База gt05: {len(spec['items'])} предметов / {len(spec['recipes'])} рецептов. После свёртки: {len(new_items)} / {len(new_recipes)} (слияний групп: {len(merge_groups)}, дропнуто рецептов: {len(dropped)}).")
lines.append('')
lines.append('## Аудит до свёртки')
lines.append('')
lines.append(f'- Сигнатурных групп (station+outputs+slots+tools+fluid_class): {len(groups)}; с >1 рецептом: {len(merge_groups)} (рецептов в них: {sum(len(v) for v in merge_groups.values())}).')
lines.append(f'- Целиком разные пути к тем же выходам (station+outputs с разными сигнатурами, не трогались): {wholepath} групп.')
lines.append('')
lines.append('## Топ групп слияния')
lines.append('')
for g in summary['audit_top_groups'][:10]:
    lines.append(f"- n={g['n']} {g['station']} → {g['outputs']}: {g['ids'][:4]}")
lines.append('')
lines.append('## Примеры до/после')
lines.append('')
shown=0
for sig,grp in sorted(merge_groups.items(),key=lambda kv:-len(kv[1])):
    if shown>=10: break
    prim=sorted(grp,key=lambda x:x['recipeId'])[0]
    newr=merged[prim['recipeId']]
    lines.append(f"- `{prim['recipeId']}` (+{len(grp)-1} вариантов): входы {[(e['item'],e['qty'],e.get('alternatives')) for e in newr['inputs']]} → выходы {[(e['item'],e['qty']) for e in newr['outputs']]} INT{newr['int']} {newr['craftSeconds']}с")
    shown+=1
lines.append('')
lines.append('## Удалено из spec (предметы)')
lines.append('')
for k,v in sorted(removed_items.items()): lines.append(f'- `{k}` → `{v.get("file")}`')
lines.append('')
lines.append('## Дропнутые рецепты (файлы билдера)')
lines.append('')
for d in dropped[:30]: lines.append(f"- `{d['recipeId']}` → `{d['file']}` (в `{d['merged_into']}`)")
if len(dropped)>30: lines.append(f"- … ещё {len(dropped)-30} (полный список — spec06_summary.json)")
(OUT/'GT06_SPEC.md').write_text('\n'.join(lines),encoding='utf-8')
print('wrote gt06_spec.json GT06_SPEC.md removed_items:',sorted(removed_items)[:20])

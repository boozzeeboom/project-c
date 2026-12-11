import json, pathlib, collections, re
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
OUT=ROOT/'spec05'
spec=json.loads(pathlib.Path(r'C:\Projects\ProjectC_client\docs\dev\gtnh\gt04_spec.json').read_text(encoding='utf-8'))
def pascal_from_id(rid):
    s=rid[len('recipe_'):] if rid.startswith('recipe_') else rid
    return ''.join(p[:1].upper()+p[1:] for p in s.split('_') if p)
def recipe_file(rid):
    return f"Recipe_{pascal_from_id(rid)}.asset"
items={i['key']:i for i in spec['items']}
# ---------- AUDIT ----------
carrier_out=[r for r in spec['recipes'] if any(e['item']=='gt_carrier_empty' for e in r['outputs'])]
paired=[]
for r in spec['recipes']:
    ins={e['item'] for e in r['inputs']}; outs={e['item'] for e in r['outputs']}
    inter=ins&outs
    if inter: paired.append((r,sorted(inter)))
dustdiv_items=[k for k in items if 'dustdiv' in k]
scrap_items=[k for k in items if 'scrap' in k]
dusttiny_items=[k for k in items if 'dusttiny' in k]
used_before={e['item'] for r in spec['recipes'] for e in r['inputs']+r['outputs']}
unused_before=sorted(set(items)-used_before)
audit={
 'carrier_empty_recipes':len(carrier_out),
 'carrier_empty_by_station':dict(collections.Counter(r['station'] for r in carrier_out)),
 'paired_recipes':len(paired),
 'paired_by_item':dict(collections.Counter(x for _,xs in paired for x in xs).most_common()),
 'dustdiv_items':dustdiv_items,
 'scrap_items':scrap_items,
 'dusttiny_items_count':len(dusttiny_items),
 'unused_before':unused_before,
 'empty_named_items':[k for k in items if 'empty' in k],
}
print(json.dumps(audit,ensure_ascii=False,indent=1)[:3000])
# ---------- TRANSFORM ----------
removed_items_info={}
new_recipes=[]; dropped=[]; changed=[]
for r in spec['recipes']:
    r2=json.loads(json.dumps(r))  # deep copy
    ins0={e['item'] for e in r2['inputs']}; outs0={e['item'] for e in r2['outputs']}
    inter=sorted(ins0&outs0)
    changes=[]
    # (a) carrier_empty outputs
    if any(e['item']=='gt_carrier_empty' for e in r2['outputs']):
        r2['outputs']=[e for e in r2['outputs'] if e['item']!='gt_carrier_empty']
        changes.append('gt_carrier_empty(out)')
    # dustDiv entries both sides
    dd_in=[e['item'] for e in r2['inputs'] if 'dustdiv' in e['item']]
    dd_out=[e['item'] for e in r2['outputs'] if 'dustdiv' in e['item']]
    if dd_in or dd_out:
        r2['inputs']=[e for e in r2['inputs'] if 'dustdiv' not in e['item']]
        r2['outputs']=[e for e in r2['outputs'] if 'dustdiv' not in e['item']]
        changes.append(f"dustDiv({','.join(sorted(set(dd_in+dd_out)))})")
    # scrap outputs remove; scrap-only-input recipes drop later via empty-output/input logic (none expected)
    sc_out=[e['item'] for e in r2['outputs'] if 'scrap' in e['item']]
    if sc_out:
        r2['outputs']=[e for e in r2['outputs'] if 'scrap' not in e['item']]
        changes.append(f"scrap_out({','.join(sorted(set(sc_out)))})")
    # identity pairs: remove both sides
    if inter:
        r2['inputs']=[e for e in r2['inputs'] if e['item'] not in inter]
        r2['outputs']=[e for e in r2['outputs'] if e['item'] not in inter]
        changes.append(f"identity_pair({','.join(inter)}: form=station)")
    if not r2['inputs'] or not r2['outputs']:
        dropped.append({'recipeId':r['recipeId'],'file':recipe_file(r['recipeId']),'reason':'; '.join(changes) or 'emptied','station':r['station']})
        continue
    if changes:
        r2['notes']=(r2.get('notes') or '')+f" UNIFY05: убрано {'; '.join(changes)}"
        changed.append(r['recipeId'])
    new_recipes.append(r2)
print('dropped recipes:',len(dropped),'changed recipes:',len(changed))
# items: remove carrier_empty + dustdiv + scrap items; then delete newly-unused (transform-caused)
used_after={e['item'] for r in new_recipes for e in r['inputs']+r['outputs']}
remove_keys=set()
for k in list(items):
    if k=='gt_carrier_empty' or 'dustdiv' in k or 'scrap' in k:
        remove_keys.add(k)
newly_unused=sorted((used_before-used_after)-remove_keys)
for k in newly_unused: remove_keys.add(k)
for k in sorted(remove_keys):
    removed_items_info[k]={'file':items[k].get('file'),'itemName':items[k].get('itemName')}
new_items=[i for i in spec['items'] if i['key'] not in remove_keys]
print('removed items:',removed_items_info)
print('newly unused (transform-caused):',newly_unused)
# stations
stations=[]
for st in spec['stations']:
    st2=dict(st); st2['recipeIds']=[r['recipeId'] for r in new_recipes if r['station']==st['code']]
    stations.append(st2)
out_spec={'meta':{'phase':'spec05 unify','base':'gt04_spec.json (project copy) unchanged records except UNIFY05 edits','removed_items':sorted(remove_keys),'dropped_recipes':[d['recipeId'] for d in dropped]},
 'items':new_items,'recipes':new_recipes,'stations':stations,'gaps':spec.get('gaps',[])}
(OUT/'gt05_spec.json').write_text(json.dumps(out_spec,ensure_ascii=False,indent=1),encoding='utf-8')
summary={'base_items':len(spec['items']),'base_recipes':len(spec['recipes']),'new_items':len(new_items),'new_recipes':len(new_recipes),
 'changed_recipes':len(changed),'dropped_recipes':len(dropped),'removed_items':removed_items_info,'newly_unused_removed':newly_unused,
 'audit':audit,'dropped_list':dropped}
(OUT/'spec05_summary.json').write_text(json.dumps(summary,ensure_ascii=False,indent=1),encoding='utf-8')
# MD
lines=[]
lines.append('# T-GT01 Spec05 — унификация (аудит + трансформация)')
lines.append('')
lines.append(f"База gt04: {len(spec['items'])} предметов / {len(spec['recipes'])} рецептов. После UNIFY05: {len(new_items)} / {len(new_recipes)} (изменено {len(changed)}, дропнуто {len(dropped)}).")
lines.append('')
lines.append('## Аудит')
lines.append('')
lines.append(f"- gt_carrier_empty в выходах: {audit['carrier_empty_recipes']} рецептов (casting SM + Bath AS), по станциям {audit['carrier_empty_by_station']}.")
lines.append(f"- Identity-пары вход∩выход (форма=станок): {audit['paired_recipes']} рецептов, предметы: {audit['paired_by_item']}.")
lines.append(f"- dustDiv72: предметов {audit['dustdiv_items']}, в рецептах только выход screw_Fe (пилот). scrap*: предметов {audit['scrap_items']}, в рецептах 0 (отсечён форм-фильтром батча 2).")
lines.append(f"- dustTiny сохранены: {audit['dusttiny_items_count']} предметов, входов {sum(1 for r in spec['recipes'] if any('dusttiny' in e['item'] for e in r['inputs']))} рецептов.")
lines.append(f"- Неиспользуемых предметов в gt04 до трансформации: {audit['unused_before']}.")
lines.append('')
lines.append('## Классификация *_empty*')
lines.append('')
lines.append('- `gt_carrier_empty` — (а) тара-возврат: удалён из выходов и из items (файл для удаления главным агентом: `Item_Tech_CarrierEmpty.asset`).')
lines.append('- `gt_comp_battery_lead_cell_empty` — (б) расходуемый компонент (корпус ячейки внутрь filled/battery): оставлен, обоснование — это крафтовый выход-компонент, а не возврат тары.')
lines.append('- `gt_comp_circuit_plate_empty` — (б) расходуемая заготовка платы (вход Press → Circuit_Plate_Copper): оставлена.')
lines.append('')
lines.append('## Дропнутые рецепты (identity, опустели)')
lines.append('')
for d in dropped[:25]: lines.append(f"- `{d['recipeId']}` → `{d['file']}` ({d['reason']})")
if len(dropped)>25: lines.append(f"- … и ещё {len(dropped)-25} (полный список в spec05_summary.json)")
lines.append('')
lines.append('## Удалённые предметы')
lines.append('')
for k,v in sorted(removed_items_info.items()): lines.append(f"- `{k}` → `{v['file']}`")
lines.append('')
lines.append('## Примеры до/после')
lines.append('')
def fmt(es): return ', '.join(f"{e['item']}×{e['qty']}" for e in es)
shown=0
by_id={r['recipeId']:r for r in new_recipes}
for rid in changed:
    if shown>=10: break
    old=next(r for r in spec['recipes'] if r['recipeId']==rid); new=by_id.get(rid)
    if not new: continue
    lines.append(f"- `{rid}`: было [{fmt(old['inputs'])} → {fmt(old['outputs'])}] стало [{fmt(new['inputs'])} → {fmt(new['outputs'])}]")
    shown+=1
(OUT/'GT05_SPEC.md').write_text('\n'.join(lines),encoding='utf-8')
print('wrote gt05_spec.json GT05_SPEC.md')

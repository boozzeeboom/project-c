import json, pathlib, collections, math
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
spec=json.loads((ROOT/'spec04/gt04_spec.json').read_text(encoding='utf-8'))
base=json.loads(pathlib.Path(r'C:\Projects\ProjectC_client\docs\dev\gtnh\gt03_spec.json').read_text(encoding='utf-8'))
items={i['key']:i for i in spec['items']}; base_items={i['key']:i for i in base['items']}
print('items total',len(items),'base',len(base_items),'new',len(items)-len(base_items))
print('base items unchanged:',all(items.get(k)==v for k,v in base_items.items()))
missing=set()
for r in spec['recipes']:
    for e in r['inputs']+r['outputs']:
        if e['item'] not in items: missing.add(e['item'])
print('missing refs:',sorted(missing)[:15],len(missing))
ids=[r['recipeId'] for r in spec['recipes']]
print('recipes',len(ids),'unique',len(set(ids)),'maxbytes',max(len(x.encode()) for x in ids),'ascii',all(all(ord(c)<128 for c in x) for x in ids))
base_recs={r['recipeId']:r for r in base['recipes']}; merged={r['recipeId']:r for r in spec['recipes']}
print('base recipes unchanged:',sum(1 for k,v in base_recs.items() if merged.get(k)==v),'of',len(base_recs))
for st in spec['stations']:
    expect=[r['recipeId'] for r in spec['recipes'] if r['station']==st['code']]
    print(st['code'],st['stationType'],'listed',len(st['recipeIds']),'actual',len(expect),'match',set(st['recipeIds'])==set(expect))
old_st={s['code']:s for s in base['stations']}
for st in spec['stations'][:6]:
    print(st['code'],'pointers superset of base:',set(old_st[st['code']]['recipeIds'])<=set(st['recipeIds']))
# bottle rule on new CRX recipes
viol=0; checked=0
for r in spec['recipes']:
    if r['station']!='CRX': continue
    orig=r.get('fluid_amounts_mb_original') or {'in':{},'out':{}}
    for side in ('inputs','outputs'):
        for e in r[side]:
            if e['item'].startswith('gt_fluid_') and not e['item'].startswith('gt_fluid_molten'):
                amb=e.get('amount_mb_original')
                if amb is None: continue
                checked+=1
                if side=='inputs':
                    if not (e['qty']*1000>=amb and e['qty']==max(1,math.ceil(amb/1000))): viol+=1; print('BOTTLE IN VIOL',r['recipeId'],e)
                else:
                    exp=max(1,int(math.floor(amb/1000+0.5)))
                    if e['qty']!=exp: viol+=1; print('BOTTLE OUT VIOL',r['recipeId'],e,'expected',exp)
print('bottle checks:',checked,'violations:',viol)
print('INT hist total:',dict(sorted(collections.Counter(r['int'] for r in spec['recipes']).items())))
print('new recipes by station:',collections.Counter(r['station'] for r in spec['recipes'] if r['recipeId'] not in base_recs))
summ=json.loads((ROOT/'spec04/spec04_summary.json').read_text(encoding='utf-8'))
print('summary new items/recipes:',summ['new_items'],summ['new_recipes'])
print('fluid inventory keys:',len(summ['fluid_inventory']))

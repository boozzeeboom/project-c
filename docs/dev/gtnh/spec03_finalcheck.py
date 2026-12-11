import json, pathlib, collections
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
spec=json.loads((ROOT/'spec03/gt03_spec.json').read_text(encoding='utf-8'))
base=json.loads(pathlib.Path(r'C:\Projects\ProjectC_client\docs\dev\gtnh\gt02_spec.json').read_text(encoding='utf-8'))
items={i['key']:i for i in spec['items']}
base_items={i['key']:i for i in base['items']}
print('items total',len(items),'base',len(base_items),'new',len(items)-len(base_items))
print('base items unchanged:',all(items.get(k)==v for k,v in base_items.items()))
missing=set()
for r in spec['recipes']:
    for e in r['inputs']+r['outputs']:
        if e['item'] not in items: missing.add(e['item'])
print('missing refs:',sorted(missing)[:20],len(missing))
ids=[r['recipeId'] for r in spec['recipes']]
print('recipes',len(ids),'unique',len(set(ids)),'maxbytes',max(len(x.encode()) for x in ids),'ascii',all(all(ord(c)<128 for c in x) for x in ids))
base_recs={r['recipeId']:r for r in base['recipes']}
merged_recs={r['recipeId']:r for r in spec['recipes']}
print('base recipes unchanged:',sum(1 for k,v in base_recs.items() if merged_recs.get(k)==v),'of',len(base_recs))
for st in spec['stations']:
    expect=[r['recipeId'] for r in spec['recipes'] if r['station']==st['code']]
    print(st['code'],st['stationType'],'listed',len(st['recipeIds']),'actual',len(expect),'match',set(st['recipeIds'])==set(expect))
unused=set(items)-{e['item'] for r in spec['recipes'] for e in r['inputs']+r['outputs']}
print('unused items:',sorted(unused))
print('INT hist total:',dict(sorted(collections.Counter(r['int'] for r in spec['recipes']).items())))
print('new recipes by station:',collections.Counter(r['station'] for r in spec['recipes'] if r['recipeId'] not in base_recs))
summ=json.loads((ROOT/'spec03/spec03_summary.json').read_text(encoding='utf-8'))
print('summary new items/recipes:',summ['new_items'],summ['new_recipes'],'carriers',len(summ['carriers']),'stock_no_casting',summ['stock_no_casting'])
print('deferred fluid recipes: see stage1 stats recycling_notdiv144_deferred; names: molten solder carriers in Bath entries')
print('chem nonmolten recipes:',summ['chem_nonmolten_recipes'],'top:',summ['chem_nonmolten_top'][:8])

import json, pathlib, collections
spec=json.loads(pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh\spec01\gt01_spec.json').read_text(encoding='utf-8'))
items={i['key']:i for i in spec['items']}
print('items',len(items),'new',sum(1 for i in spec['items'] if not i.get('reuse_existing')),'reuse',sum(1 for i in spec['items'] if i.get('reuse_existing')))
print('unique files:',len(set(i['file'] for i in spec['items'])))
missing=set()
for r in spec['recipes']:
    for e in r['inputs']+r['outputs']:
        if e['item'] not in items: missing.add(e['item'])
print('recipe item refs missing from items[]:',sorted(missing)[:20],len(missing))
ids=[r['recipeId'] for r in spec['recipes']]
print('recipes',len(ids),'unique ids',len(set(ids)),'max id bytes',max(len(x.encode()) for x in ids),'all ascii',all(all(ord(c)<128 for c in x) for x in ids))
for st in spec['stations']:
    expect=[r['recipeId'] for r in spec['recipes'] if r['station']==st['code']]
    print(st['code'],st['stationType'],'listed',len(st['recipeIds']),'actual',len(expect),'match',set(st['recipeIds'])==set(expect))
print('INT hist:',dict(sorted(collections.Counter(r['int'] for r in spec['recipes']).items())))
print('craftSeconds range:',min(r['craftSeconds'] for r in spec['recipes']),max(r['craftSeconds'] for r in spec['recipes']))
print('byproduct_unresolved recipes:',sum(1 for r in spec['recipes'] if r['byproduct_unresolved']))
print('xp range:',min(r['customIntXp'] for r in spec['recipes']),max(r['customIntXp'] for r in spec['recipes']))
print('categories:',collections.Counter(r['category'] for r in spec['recipes']))
items_without_recipe_use=set(items)-{e['item'] for r in spec['recipes'] for e in r['inputs']+r['outputs']}
print('items never used in recipes:',sorted(items_without_recipe_use))

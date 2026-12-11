import json, pathlib, collections
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
spec=json.loads((ROOT/'spec06/gt06_spec.json').read_text(encoding='utf-8'))
base=json.loads(pathlib.Path(r'C:\Projects\ProjectC_client\docs\dev\gtnh\gt05_spec.json').read_text(encoding='utf-8'))
items={i['key']:i for i in spec['items']}
print('items',len(items),'base',len(base['items']),'removed',[k for k in {i['key'] for i in base['items']}-set(items)])
missing=set()
for r in spec['recipes']:
    for e in r['inputs']+r['outputs']:
        if e['item'] not in items: missing.add(e['item'])
        for a in e.get('alternatives') or []:
            if a not in items: missing.add(a)
print('missing refs (incl alternatives):',sorted(missing)[:15],len(missing))
ids=[r['recipeId'] for r in spec['recipes']]
print('recipes',len(ids),'unique',len(set(ids)),'maxbytes',max(len(x.encode()) for x in ids),'ascii',all(all(ord(c)<128 for c in x) for x in ids))
base_recs={r['recipeId']:r for r in base['recipes']}
merged={r['recipeId']:r for r in spec['recipes']}
changed=[rid for rid in merged if merged[rid]!=base_recs.get(rid)]
print('changed records (merged primaries):',len(changed))
print('dropped count:',len(set(base_recs)-set(merged)))
unchanged_ok=all(merged[rid]==base_recs[rid] for rid in merged if rid not in changed)
print('unchanged byte-identical:',unchanged_ok)
for st in spec['stations']:
    expect=[r['recipeId'] for r in spec['recipes'] if r['station']==st['code']]
    print(st['code'],st['stationType'],'listed',len(st['recipeIds']),'actual',len(expect),'match',set(st['recipeIds'])==set(expect))
print('alternatives total entries:',sum(len(e.get('alternatives') or []) for r in spec['recipes'] for e in r['inputs']))
print('recipes with alternatives:',sum(1 for r in spec['recipes'] if any(e.get('alternatives') for e in r['inputs'])))
print('INT hist:',dict(sorted(collections.Counter(r['int'] for r in spec['recipes']).items())))
# verify merged INT/sec are mins
bad=0
for r in spec['recipes']:
    if r.get('merged_from'):
        srcs=[base_recs[x] for x in r['merged_from']]
        if r['int']!=min(x['int'] for x in srcs+[r]) or r['craftSeconds']!=min(x['craftSeconds'] for x in srcs+[r]): bad+=1
print('merged INT/sec min violations:',bad)
unused=set(items)-{e['item'] for r in spec['recipes'] for e in r['inputs']+r['outputs']}-{a for r in spec['recipes'] for e in r['inputs'] for a in (e.get('alternatives') or [])}
print('unused items (incl alternatives as used):',sorted(unused))

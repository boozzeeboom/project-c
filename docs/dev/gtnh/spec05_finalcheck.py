import json, pathlib, collections
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
spec=json.loads((ROOT/'spec05/gt05_spec.json').read_text(encoding='utf-8'))
base=json.loads(pathlib.Path(r'C:\Projects\ProjectC_client\docs\dev\gtnh\gt04_spec.json').read_text(encoding='utf-8'))
items={i['key']:i for i in spec['items']}
print('items',len(items),'base',len(base['items']),'removed',[k for k in {i['key'] for i in base['items']}-set(items)])
missing=set()
for r in spec['recipes']:
    for e in r['inputs']+r['outputs']:
        if e['item'] not in items: missing.add(e['item'])
print('missing refs:',sorted(missing)[:15],len(missing))
ids=[r['recipeId'] for r in spec['recipes']]
print('recipes',len(ids),'unique',len(set(ids)),'maxbytes',max(len(x.encode()) for x in ids))
print('carrier_empty refs:',sum(1 for r in spec['recipes'] for e in r['inputs']+r['outputs'] if e['item']=='gt_carrier_empty'))
print('dustdiv refs:',sum(1 for r in spec['recipes'] for e in r['inputs']+r['outputs'] if 'dustdiv' in e['item']))
print('scrap refs:',sum(1 for r in spec['recipes'] for e in r['inputs']+r['outputs'] if 'scrap' in e['item']))
paired=[r['recipeId'] for r in spec['recipes'] if {e['item'] for e in r['inputs']} & {e['item'] for e in r['outputs']}]
print('remaining input-output pairs:',len(paired),paired[:5])
for st in spec['stations']:
    expect=[r['recipeId'] for r in spec['recipes'] if r['station']==st['code']]
    print(st['code'],st['stationType'],'listed',len(st['recipeIds']),'actual',len(expect),'match',set(st['recipeIds'])==set(expect))
summ=json.loads((ROOT/'spec05/spec05_summary.json').read_text(encoding='utf-8'))
changed=set()
# changed = recipes in spec with UNIFY05 in notes
changed={r['recipeId'] for r in spec['recipes'] if 'UNIFY05' in (r.get('notes') or '')}
base_recs={r['recipeId']:r for r in base['recipes']}
unchanged_ok=all(spec_r==base_recs[spec_r['recipeId']] for spec_r in spec['recipes'] if spec_r['recipeId'] not in changed)
print('changed recipes:',len(changed),'unchanged byte-identical:',unchanged_ok)
unused=set(items)-{e['item'] for r in spec['recipes'] for e in r['inputs']+r['outputs']}
print('unused items after transform:',sorted(unused))
print('dropped count:',len(summ['dropped_list']))

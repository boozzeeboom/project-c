import json, pathlib
spec=json.loads(pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh\spec03\gt03_spec.json').read_text(encoding='utf-8'))
def show(pat):
    for r in spec['recipes']:
        if pat in r['recipeId']:
            print(r['recipeId'],'INT',r['int'],'sec',r['craftSeconds'],'XP',r['customIntXp'],'EU',r['eu_t'],r['duration_ticks'])
            print(' in:',[(e['item'],e['qty']) for e in r['inputs']],'tools:',r.get('tools'))
            print(' out:',[(e['item'],e['qty']) for e in r['outputs']])
            print(' ref:',r.get('catalog_ref'))
            return
    print(pat,'NOT FOUND')
for pat in ['cast_fe','anneal','pump_lv','circuit_good','circuit_basic']:
    show(pat)
# carrier items sample
for i in spec['items']:
    if i['key'] in ('gt_fluid_molten_fe','gt_fluid_molten_annealedcopper','gt_solder_carrier_sn'):
        print(i)

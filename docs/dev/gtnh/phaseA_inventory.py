import pathlib, json, collections, os
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
OUT=ROOT/'catalog'
print('=== catalog files ===')
for p in sorted(OUT.iterdir()):
    print(f"{p.stat().st_size:>10} {p.name}")
tech=[json.loads(l) for l in (OUT/'techA.jsonl').read_text(encoding='utf-8').splitlines()]
pilot=[json.loads(l) for l in (OUT/'pilot.jsonl').read_text(encoding='utf-8').splitlines()]
print('\n=== pilot composition ===')
for mf in sorted(set(r['map_field'] for r in pilot)):
    sub=[r for r in pilot if r['map_field']==mf]
    print(mf,'total',len(sub),'with_materials',sum(1 for r in sub if r['materials']),'no_material',sum(1 for r in sub if not r['materials']),'sources',dict(collections.Counter(r['source_tag'] for r in sub)))
print('\n=== techA by map_internal (all) ===')
for k,v in collections.Counter(r['map_internal'] for r in tech).most_common(): print(v,k)
print('\n=== techA generation ===',dict(collections.Counter(r['generation_kind'] for r in tech)))
print('=== pilot generation ===',dict(collections.Counter(r['generation_kind'] for r in pilot)))
print('=== dict summary ===')
print((OUT/'dict_summary.json').read_text(encoding='utf-8'))
print('=== materials status real/questionable/rare ===')
mats=json.loads((OUT/'mats.json').read_text(encoding='utf-8'))['materials']
for st in ('real','real_rare','questionable'):
    print(st,[m['qualified'] for m in mats if m['status']==st])
print('=== parse stats ===')
print((ROOT/'catalog/phaseA_parse_stats.json').read_text(encoding='utf-8')[:1200])

import json, pathlib, collections
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
OUT=ROOT/'catalog'
B=[json.loads(l) for l in (OUT/'phaseB_pilot.jsonl').read_text(encoding='utf-8').splitlines()]
AB=[json.loads(l) for l in (OUT/'pilot_depth_int.jsonl').read_text(encoding='utf-8').splitlines()]
def outs(r): return [e for e in r['outputs'] if e.get('kind')=='item']
def ins(r): return [e for e in r['inputs'] if e.get('kind')=='item']
def find(recs,out_prefix=None,out_mat=None,in_prefix=None,mapfield=None):
    res=[]
    for r in recs:
        if mapfield and r.get('map_field')!=mapfield: continue
        if out_prefix and not any(e.get('prefix')==out_prefix and (not out_mat or e.get('material')==out_mat) for e in outs(r)): continue
        if in_prefix and not any(e.get('prefix')==in_prefix for e in ins(r)): continue
        res.append(r)
    return res
def show(r):
    if not r: return 'ABSENT'
    return f"{r['id']} {r['map_internal']} EUt={r.get('eu_t')} dur={r.get('duration_ticks')} eu_total={r.get('eu_total')} depth={r.get('chain_depth')} tier={r.get('machine_tier_est')} INT={r.get('int_score')} in={[(e.get('prefix'),e.get('material'),e.get('amount')) for e in ins(r)]} out={[(e.get('prefix'),e.get('material'),e.get('amount')) for e in outs(r)]} gen={r.get('generation_kind')} tmpl={r.get('template_source')}"
print('=== FACT 1: plate from ingot (hammer/press/rolling/extruder) ===')
for mf in ('RollingMill','Anvil','Press','Extruder'):
    c=find(B,'plate','Fe','ingot',mf)
    print(mf,'Fe ingot->plate count',len(c)); 
    if c: print(' ',show(c[0]))
print('\n=== FACT 2: ingot from dust (smelting map) ===')
for mf in ('CrucibleSmelting','Furnace','Smelter','Melter'):
    c=find(B,'ingot','Fe','dust',mf)
    print(mf,'Fe dust->ingot count',len(c))
    if c: print(' ',show(c[0]))
c=find(B,'ingot','Cu','dust','CrucibleSmelting')
print('CrucibleSmelting Cu dust->ingot',len(c), show(c[0]) if c else '')
print('\n=== FACT 3: wire from ingot/plate/stick ===')
for mf,ip in (('Wiremill','stick'),('Wiremill','ingot'),('Extruder','ingot'),('ClusterMill','plate')):
    for op in ('wireFine','wireGt01'):
        c=find(B,op,None,ip,mf)
        print(mf,ip,'->',op,'count',len(c), show(c[0]) if c else '')
print('\n=== FACT 4: screw/bolt from stick/plate (lathe/extruder) ===')
for mf,ip,op in (('Lathe','bolt','screw'),('Extruder','ingot','bolt'),('Extruder','dust','bolt'),('Lathe','ingot','stick')):
    c=find(B,op,'Fe',ip,mf)
    print(mf,ip,'->',op,'Fe count',len(c), show(c[0]) if c else '')
print('\n=== FACT 5: gear mechanism ===')
for mf in ('Extruder','Lathe','Anvil','Press'):
    c=find(B,'gearGt','Fe',None,mf)
    print(mf,'gearGt Fe count',len(c), show(c[0]) if c else '')
    c2=find(B,'gearGtSmall','Fe',None,mf)
    print(mf,'gearGtSmall Fe count',len(c2), show(c2[0]) if c2 else '')
print('\n=== rotor / spring / circuit / motor presence (A+B) ===')
for name,pref in [('rotor','rotor'),('spring','spring'),('circuit','circuit'),('motor(ref)','Motor')]:
    if pref=='Motor':
        hits=[r for r in AB if 'Motor' in json.dumps(r)]
    else:
        hits=[r for r in AB if any(e.get('prefix')==pref for e in outs(r))]
    print(name,'count',len(hits), show(hits[0]) if hits else '')
techA=[json.loads(l) for l in (OUT/'techA.jsonl').read_text(encoding='utf-8').splitlines()]
print('techA Motor refs:',sum(1 for r in techA if 'Motor' in json.dumps(r)),'circuit refs:',sum(1 for r in techA if 'circuit' in json.dumps(r).lower()))
print('\n=== INT examples table ===')
examples=[
 ('ingot (Furnace ore->ingot)','ingot','Fe','oreRaw','Furnace'),
 ('ingot (Crucible dust->ingot)','ingot','Fe','dust','CrucibleSmelting'),
 ('plate (RollingMill)','plate','Fe','ingot','RollingMill'),
 ('gearGt (Extruder)','gearGt','Fe','ingot','Extruder'),
 ('wireFine (Wiremill)','wireFine','Fe','stick','Wiremill'),
 ('screw (Lathe)','screw','Fe','bolt','Lathe'),
 ('bolt (Extruder)','bolt','Fe','ingot','Extruder'),
 ('spring (RollBender)','spring','Fe','stickLong','RollBender'),
 ('rotor','rotor','Fe','plateCurved','Welder'),
 ('circuit','circuit','Fe',None,None),
]
for label,op,mat,ip,mf in examples:
    c=find(AB,op,mat,ip,mf) if mf else find(AB,op,None,ip,None)
    print(label,':',show(c[0]) if c else 'ABSENT')
print('\n=== INT/depth/eu histograms by map (B) ===')
summ=json.loads((OUT/'phaseB_summary.json').read_text(encoding='utf-8'))
for m in summ['by_map_internal']:
    print(m,'n=',summ['by_map_field'].get(m.split('.')[-1],'?'),'eu_hist=',summ['eu_total_hist_by_map'].get(m),'depth=',summ['depth_hist_by_map'].get(m))
# unresolved combined
ures={'phaseA_fluids':json.loads((OUT/'unresolved_fluids.json').read_text(encoding='utf-8')),
      'phaseB':summ['unresolved'],
      'templates_skipped_by_map':{k.replace('skip_map_',''):v for k,v in summ['stage1_stats'].get('tmpl_stats',{}).items() if k.startswith('skip_map_')},
      'stage2':summ['stage2_stats'].get('stage2_stats',{})}
(OUT/'phaseB_unresolved.json').write_text(json.dumps(ures,ensure_ascii=False,indent=1),encoding='utf-8')
print('\nwrote phaseB_unresolved.json')

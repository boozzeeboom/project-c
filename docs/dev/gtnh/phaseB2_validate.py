import json, pathlib, collections
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
OUT=ROOT/'catalog'
B=[json.loads(l) for l in (OUT/'phaseB2_pilot.jsonl').read_text(encoding='utf-8').splitlines()]
SUB=ROOT/'decompiled-subset'
MIT=ROOT/'decompiledB2/gregtech/items/MultiItemTechnological.java'
def verbatim(path,lineno):
    ls=path.read_text(errors='ignore').splitlines()
    return ls[lineno-1].strip()
def find(out_ref=None,out_prefix=None,mat=None,src=None):
    res=[]
    for r in B:
        if src and r['source_kind']!=src: continue
        for e in r['outputs']:
            if out_ref and e.get('ref')!=out_ref: continue
            if out_prefix and e.get('prefix')!=out_prefix: continue
            if mat and e.get('material')!=mat: continue
            res.append(r); break
    return res
def show(r):
    print(' ID:',r['id'],r['source_kind'],r['map_internal'],'EU',r.get('eu_t'),'dur',r.get('duration_ticks'),'manual',r.get('manual'))
    print('  IN:',[(e.get('kind'),e.get('prefix'),e.get('material'),e.get('ref'),e.get('amount'),e.get('amount_mb')) for e in r['inputs']])
    print('  TOOLS:',r.get('tools'))
    print('  OUT:',[(e.get('kind'),e.get('prefix'),e.get('material'),e.get('ref'),e.get('amount')) for e in r['outputs']])
    print('  mats:',r['materials'],'quest:',r['questionable_materials'],'tmpl:',r['template_source'])
print('=== Electric_Motor_LV (compact item, MIT) ===')
print('CODE:',verbatim(MIT,537)[:600])
for r in find(out_ref='IL.Electric_Motor_LV'): show(r)
print('\n=== Electric Motor LV (multiblock, MultiTileEntities) ===')
mte=SUB/'gregtech/loaders/b/Loader_MultiTileEntities.java'
print('CODE:',verbatim(mte,1853)[:700])
for r in B:
    if any(e.get('ref')=='multiblock:Electric Motor (LV)' for e in r['outputs']): show(r)
print('\n=== Piston LV (MIT loop i=1, line 550) ===')
print('CODE:',verbatim(MIT,550)[:600])
for r in find(out_ref='IL.Electric_Piston_LV'): show(r)
print('\n=== Conveyor_Module LV (MIT loop i=1, line 549) ===')
print('CODE:',verbatim(MIT,549)[:500])
for r in find(out_ref='IL.Conveyor_Module_LV'): show(r)
print('\n=== Circuit_Basic chain ===')
print('Part_Basic Press code:',verbatim(MIT,708)[:500])
pb=find(out_ref='IL.Circuit_Part_Basic')
print('Circuit_Part_Basic in B2 pilot:',len(pb),'(expected 0: Redstone input dropped by pilot material filter)')
for r in pb[:2]: show(r)
print('Board_Basic Press code:',verbatim(MIT,777)[:400])
for r in find(out_ref='IL.Circuit_Board_Basic'): show(r)
print('Circuit_Basic Bath code:',verbatim(MIT,817)[:400])
for r in find(out_ref='IL.Circuit_Basic')[:3]: show(r)
print('\n=== rotor ===')
print('Welder code:',verbatim(SUB/'gregtech/loaders/c/Loader_Recipes_Handlers.java',337)[:500])
for r in find(out_prefix='rotor',mat='Fe',src='welder_handler'): show(r)
print('CraftFrom code:',verbatim(SUB/'gregtech/loaders/b/Loader_OreProcessing.java',185)[:500])
for r in find(out_prefix='rotor',mat='Fe',src='craftfrom'): show(r)
print('\n=== counts ===')
print('by source:',dict(collections.Counter(r['source_kind'] for r in B)))
summ=json.loads((OUT/'phaseB2_summary.json').read_text(encoding='utf-8'))
print('stats welder_fluid_nonempty:',summ['stats'].get('welder_fluid_nonempty',0))
print('dropped mats top:',[(k,v) for k,v in summ['stats'].items() if k.startswith('dropped_mat_')][:12])
print('other_vanilla_tools_target_hits:',summ['stats'].get('other_vanilla_tools_target_hits'))
print('\n=== outputs.csv head ===')
print((OUT/'phaseB2_outputs.csv').read_text(encoding='utf-8')[:1500])

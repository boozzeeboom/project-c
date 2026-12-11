import pathlib, json, collections, re
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
OUT=ROOT/'spec03'
exec(open(OUT/'spec03_build.py',encoding='utf-8').read())
OUT=ROOT/'spec03'
print('\n===== SPEC03 STAGE2 =====')
_data_txt=(ROOT/'decompiled2/gregapi/data/MT$DATA.java').read_text(errors='ignore')
ELECTRIC_T=[x.strip() for x in re.search(r'Electric_T = new OreDictMaterial\[\]\{([^}]*)\}',_data_txt).group(1).split(',')]
def comp_item_for_ref(ref):
    if ref in COMP_ITEMS:
        key,ru,en,fname,wt,price,vis,cat=COMP_ITEMS[ref]
        return key,{'key':key,'file':f'Assets/_Project/Resources/Items/{fname}','itemName':ru,'enGloss':en,'itemType':'Tech','itemTypeId':7,'maxStack':20,'weightKg':wt,'basePrice':price,'visual':vis,'reuse_existing':None,'component_ref':ref}
    const=ref[3:] if ref.startswith('IL.') else ref
    key='gt_comp_'+re.sub(r'[^a-z0-9]+','_',const.lower()).strip('_')
    pascal=''.join(w.capitalize() for w in re.split(r'[^A-Za-z0-9]+',const) if w)
    return key,{'key':key,'file':f'Assets/_Project/Resources/Items/Item_Tech_{pascal}.asset','itemName':const.replace('_',' '),'enGloss':const.replace('_',' '),'itemType':'Tech','itemTypeId':7,'maxStack':20,'weightKg':1.0,'basePrice':120,'visual':'PF_Item_Device','reuse_existing':None,'component_ref':ref}
# --- (b) casting synthesized ---
INGOT_MAP={'Fe':'gt_ingot_fe','WroughtIron':'gt_ingot_fe','Cu':'gt_ingot_cu','AnnealedCopper':'gt_ingot_cu'}
all_item_keys=set(BASE_ITEMS)|set(new_items)
for g in CARRIER_GROUPS:
    ckey=carrier_key(g)
    if ckey not in new_items and ckey not in BASE_ITEMS: continue
    ikey=INGOT_MAP.get(g) or f"gt_ingot_{g.lower()}"
    if ikey not in all_item_keys:
        if ckey in new_items: new_items[ckey]['stock_no_casting']=True
        stats[f'casting_no_ingot_{g}']+=1; continue
    emit('SM',f"cast_{g.lower()}",[{'item':ckey,'qty':1}],[{'item':ikey,'qty':1,'chance':10000},{'item':'gt_carrier_empty','qty':1,'chance':10000}],[],
         16,32,'F2',2,0,ikey,f'SYNTHESIZED casting inverse of RecyclingProcessing (carrier -> ingot + empty carrier); no direct catalog casting recipe',
         notes='synthesized: GT casting via Crucible/Smelter fluid-in not in catalogs as such recipe')
print('after casting:',len(recipes_new),{k:v for k,v in stats.items() if 'casting' in k})
# --- (c) Alloys fluid->fluid (techA + AB smelter) ---
def fluid_to_carrier(e):
    g=fluid_group(e.get('fluid_name'))
    if not g or g not in CARRIER_GROUPS: return None
    ckey=carrier_key(g)
    if ckey not in new_items and ckey not in BASE_ITEMS: add_carrier(g)
    return ckey
for r in techA+AB:
    fi,fo=fluid_entries(r)
    if not fi or not fo: continue
    # only fluid->fluid recipes (Alloys): item inputs none or amount0
    ii=[e for e in r.get('inputs',[]) if e.get('kind')=='item']
    if ii and not all(e.get('amount')==0 for e in ii): continue
    fins=[];fouts=[];ok=True
    for e in fi:
        ck=fluid_to_carrier(e)
        if not ck: ok=False; break
        fins.append({'item':ck,'qty':int(e.get('amount_mb') or e.get('amount') or 1)})
    if not ok: stats['alloys_fluid_group_skip']+=1; continue
    for e in fo:
        ck=fluid_to_carrier(e)
        if not ck: ok=False; break
        fouts.append({'item':ck,'qty':int(e.get('amount_mb') or e.get('amount') or 1),'chance':10000})
    if not ok or not fouts: continue
    # materials pass check via fluid groups
    emit('SM',f"alloys_{r.get('id','x').lower().replace(':','_')}",fins,fouts,[],r.get('eu_t'),r.get('duration_ticks'),'F2',3,0,fouts[0]['item'],
         f"{r.get('id')} techA/AB Alloys fluid-fluid (amounts interpreted as carrier counts, x144 scale documented)")
print('after alloys:',len(recipes_new))
# --- Bath circuit fluid-in recipes (B2) with solder carriers ---
SOLDER_CARRIER={'Pb':'gt_solder_carrier_pb','Sn':'gt_solder_carrier_sn','SolderingAlloy':'gt_solder_carrier_solderingalloy'}
for r in B2:
    fi,fo=fluid_entries(r)
    if not fi: continue
    g=fluid_group(fi[0].get('fluid_name'))
    if not g or g not in SOLDER_CARRIER: stats['bath_fluid_skip']+=1; continue
    ii=[e for e in r.get('inputs',[]) if e.get('kind')=='item']
    oo=[e for e in r.get('outputs',[]) if e.get('kind')=='item']
    if not ii or not oo: continue
    inputs=[]
    for e in ii:
        k=key_of_entry(e) if 'key_of_entry' in dir() else None
        # B2 entries: IL refs
        if e.get('ref') and e['ref'].startswith('IL.'):
            kk,_d=comp_item_for_ref(e['ref'])
            if kk not in BASE_ITEMS and kk not in new_items: new_items[kk]=_d
            inputs.append({'item':kk,'qty':int(e.get('amount') or 1)})
        elif e.get('prefix') and e.get('material'):
            kk=register_pair(e['prefix'],e['material'])
            if kk: inputs.append({'item':kk,'qty':int(e.get('amount') or 1)})
    if not inputs: continue
    inputs.append({'item':SOLDER_CARRIER[g],'qty':1})
    outputs=[]
    ofirst=None
    for e in oo:
        if e.get('ref') and e['ref'].startswith('IL.'):
            kk,_d=comp_item_for_ref(e['ref'])
            if kk not in BASE_ITEMS and kk not in new_items: new_items[kk]=_d
            outputs.append({'item':kk,'qty':int(e.get('amount') or 1),'chance':10000})
            ofirst=kk
        elif e.get('prefix') and e.get('material'):
            kk=register_pair(e['prefix'],e['material'])
            if kk: outputs.append({'item':kk,'qty':int(e.get('amount') or 1),'chance':10000}); ofirst=kk
    if not outputs: continue
    outputs.append({'item':'gt_carrier_empty','qty':1,'chance':10000})
    emit('AS',f"bath_{oo[0].get('ref','x').replace('IL.','').lower()}_{g.lower()}",inputs,outputs,[],
         r.get('eu_t'),r.get('duration_ticks'),'F2',2,3,ofirst,
         f"{r.get('id')} {r.get('template_source')} Bath fluid {fi[0].get('fluid_name')} -> solder carrier {SOLDER_CARRIER[g]} (72mL), empty carrier returned")
print('after bath carriers:',len(recipes_new))
# --- Pumps MIT loop (synthesized from MIT:548 pattern, tiers passing) ---
for i in range(10):
    matq=ELECTRIC_T[i]
    if canon(matq) not in PASS_SET: stats[f'pump_tier{i}_mat_skip']+=1; continue
    motor_key=['gt_comp_motor_ulv','gt_comp_motor_lv','gt_comp_motor_mv','gt_comp_motor_hv','gt_comp_motor_ev'][i] if i<5 else None
    # motor items in base use gt_comp_motor_lv only for LV; other tiers may exist in gt02 as gt_comp_motor_mv? check base keys
    cand=[k for k in BASE_ITEMS if k.endswith(f'motor_{["ulv","lv","mv","hv","ev","iv"][i]}') ] if i<6 else []
    if not cand:
        # register comp item for motor tier from B2 MIT recipes if present in B2 at all
        rr=find_b2(out_ref=f'IL.Electric_Motor_{["ULV","LV","MV","HV","EV","IV"][i]}') if i<6 else []
        if not rr: stats[f'pump_tier{i}_no_motor']+=1; continue
        motor_key=key_of_entry(oo(rr[0])[0]) if False else None
        # find comp key via outputs ref
        mref=[e.get('ref') for e in oo(rr[0]) if e.get('ref')][0]
        motor_key,_d=comp_item_for_ref(mref)
        if motor_key not in BASE_ITEMS and motor_key not in new_items: new_items[motor_key]=_d
    else:
        motor_key=cand[0]
    rk=register_pair('rotor',matq); sk=register_pair('screw',matq); pk=register_pair('plateCurved',matq)
    if not (rk and sk and pk): continue
    rk2=register_pair('ring','Rubber')
    tiername=['ulv','lv','mv','hv','ev','iv'][i]
    pkey,_d=comp_item_for_ref(f'IL.Pump_{tiername.upper()}') if False else (f'gt_comp_pump_{tiername}',None)
    if pkey not in BASE_ITEMS and pkey not in new_items:
        new_items[pkey]={'key':pkey,'file':f'Assets/_Project/Resources/Items/Item_Tech_Pump{tiername.capitalize()}.asset','itemName':f'Насос (Compact Electric Pump {tiername.upper()})','enGloss':f'Compact Electric Pump {tiername.upper()}','itemType':'Tech','itemTypeId':7,'maxStack':20,'weightKg':3.0,'basePrice':300,'visual':'PF_Item_Device','reuse_existing':None,'component_ref':f'IL.Pump_{tiername.upper()}'}
    emit('AS',f'pump_{tiername}',[{'item':sk,'qty':2},{'item':pk,'qty':1},{'item':motor_key,'qty':1},{'item':rk,'qty':1},{'item':register_pair('ring','Rubber'),'qty':1}],
         [{'item':pkey,'qty':1,'chance':10000}],[{'tool':'craftingToolScrewdriver','count':1},{'tool':'craftingToolWrench','count':1}],
         None,None,'F0',2,3,pkey,'MultiItemTechnological.java:548 PUMPS[i] loop pattern TXO/dPw/OMT (parsed in batch3; absent in B2 catalog parse)')
print('after pumps:',len(recipes_new))
# ---------- dedup vs pilot gt02 + internal, ids ----------
def sig_of(r):
    return (r['station'],tuple(sorted((e['item'],e['qty']) for e in r['inputs'])),tuple(sorted((e['item'],e['qty']) for e in r['outputs'])))
base_sigs=set(sig_of(r) for r in gt02['recipes'])
final_new=[]; seen2=set(); dupn=0
for r in recipes_new:
    s=sig_of(r)
    if s in base_sigs or s in seen2: dupn+=1; continue
    seen2.add(s); final_new.append(r)
print('final new recipes:',len(final_new),'dups dropped:',dupn)
# merged
merged_items=list(gt02['items'])+[new_items[k] for k in sorted(new_items) if k not in BASE_ITEMS]
# ensure all recipe refs resolve: drop recipes with missing items (count)
valid=[]
for r in final_new:
    if all(e['item'] in {i['key'] for i in merged_items} for e in r['inputs']+r['outputs']):
        valid.append(r)
print('recipes with unresolved refs dropped:',len(final_new)-len(valid))
merged_recipes=list(gt02['recipes'])+valid
stations=[]
for st in gt02['stations']:
    st2=dict(st); st2['recipeIds']=list(st['recipeIds'])+[r['recipeId'] for r in valid if r['station']==st['code']]
    stations.append(st2)
# deferred fluids inventory (chem non-molten from techA)
chem=collections.Counter(); chem_rec=0
for r in techA:
    fi,fo=fluid_entries(r)
    names=[e.get('fluid_name') for e in fi+fo if e.get('fluid_name') and not str(e.get('fluid_name')).startswith('molten.')]
    if names: chem_rec+=1
    for n in names: chem[n]+=1
gaps=[
 {'id':'fluids_batch3_chem','gap':f'Не-molten жидкости не генерировались: рецептов techA с не-molten fluid {chem_rec}, имён {len(chem)} (кислоты/газы/steam/красители карьерно не парсились)','pilot':'батч 3+; инвентарь: топ имён в summary'},
 {'id':'recycling_notdiv144','gap':f'Recycling рецепты, где amount_mb не кратен 144: {stats.get("recycling_notdiv144_deferred",0)}','pilot':'отложены с пометкой; носитель 144мБ не масштабируется без дробления'},
 {'id':'cupronickel_molten','gap':'Отдельного molten.cupronickel в каталогах нет (Cupronickel ≡ Constantan в MT:4190, fluid = molten.constantan)','pilot':'носитель не создавался; медь-никель идёт через constantan carrier'},
 {'id':'il_high_tiers','gap':'IL-тиры выше HV (motor/piston/robot/emitter/sensor/circuit Master+) отсечены материалами (NeodymiumMagnetic/Ti/Graphene/гемы)','pilot':'батч 4 при расширении whitelist'},
 {'id':'battery_filled','gap':'Battery filled-ячейки: каталожного рецепта наполнения (Canner) нет; NiCd/Li отсечены по Cd/Co/LiClO4/KOH/MnO2','pilot':'только Lead-Acid Cell Empty (пилот) + multiblock батареи вне батча'},
 {'id':'casting_synth','gap':'Прямого каталожного casting molten->ingot нет (Crucible в каталоге = solid->ingot)','pilot':'синтез carrier->ingot+empty (EU16/dur32), помечен в notes'},
]
spec={'meta':{'phase':'spec03 merged','base':'gt02_spec.json (project copy, 495/2985) unchanged records','new_items':len(merged_items)-len(gt02['items']),'new_recipes':len(valid)},
 'items':merged_items,'recipes':merged_recipes,'stations':stations,'gaps':gaps}
(OUT/'gt03_spec.json').write_text(json.dumps(spec,ensure_ascii=False,indent=1),encoding='utf-8')
summary={'base_items':len(gt02['items']),'base_recipes':len(gt02['recipes']),'new_items':len(merged_items)-len(gt02['items']),'new_recipes':len(valid),'total_items':len(merged_items),'total_recipes':len(merged_recipes),
 'by_station_new':dict(collections.Counter(r['station'] for r in valid)),
 'by_station_total':dict(collections.Counter(r['station'] for r in merged_recipes)),
 'int_hist_new':dict(sorted(collections.Counter(r['int'] for r in valid).items())),
 'int_hist_total':dict(sorted(collections.Counter(r['int'] for r in merged_recipes).items())),
 'carriers':sorted(k for k in new_items if k.startswith('gt_fluid_molten')),
 'stock_no_casting':sorted(k for k,v in new_items.items() if v.get('stock_no_casting')),
 'stats':dict(stats),'chem_nonmolten_recipes':chem_rec,'chem_nonmolten_top':chem.most_common(20),'dups_dropped':dupn}
(OUT/'spec03_summary.json').write_text(json.dumps(summary,ensure_ascii=False,indent=1),encoding='utf-8')
lines=[]
lines.append('# T-GT01 Spec03 — жидкости-расплавы + IL-тиры (сводка)')
lines.append('')
lines.append(f"База gt02 без изменений (495/2985). Items: {len(merged_items)} (новых {len(merged_items)-len(gt02['items'])}). Recipes: {len(merged_recipes)} (новых {len(valid)}).")
lines.append('')
lines.append('## Рецепты по станциям (новые)')
lines.append('')
for st in stations:
    lines.append(f"- {st['code']} {st['stationType']}: новых {summary['by_station_new'].get(st['code'],0)}, всего {summary['by_station_total'].get(st['code'],0)}")
lines.append('')
lines.append('## Molten carriers (созданы)')
lines.append('')
for k in summary['carriers']: lines.append(f'- `{k}`')
lines.append('')
lines.append('## IL-тиры покрытие')
lines.append('')
lines.append('- Motor/Piston/Conveyor: ULV–HV из батчей 1–2 (EV+ отсечены NeodymiumMagnetic/Ti).')
lines.append('- Pump: ULV–EV добавлены в батче 3 (MIT:548, в B2 не парсились).')
lines.append('- Robot Arm: ULV–EV в gt02; Emitter/Sensor: ULV–MV (HV отсечён гемом Emerald).')
lines.append('- Circuit: Basic (пилот, Pb-carrier) + Good/Advanced/Elite/Master/Ultimate (Bath, Sn/SolderingAlloy носители 72мл).')
lines.append('- Battery: Lead-Acid Cell Empty (пилот); остальные ячейки отсечены (Cd/Co/Li/KOH/MnO2 вне whitelist).')
lines.append('')
lines.append('## Примеры')
lines.append('')
def fmt(es): return ', '.join(f"{e['item']}×{e['qty']}" for e in es)
for pat in ('cast_fe','anneal','motor_lv','circuit_good','pump_lv'):
    r=next((x for x in valid if pat in x['recipeId']),None)
    if r: lines.append(f"- `{r['recipeId']}`: {fmt(r['inputs'])} → {fmt(r['outputs'])} | INT{r['int']} | {r['craftSeconds']}с | XP{r['customIntXp']}")
lines.append('')
lines.append('## Gaps')
lines.append('')
for g in gaps: lines.append(f"- **{g['id']}**: {g['gap']} → {g['pilot']}")
lines.append('')
lines.append(f"Chem non-molten инвентарь: рецептов techA с не-molten fluid {chem_rec}, топ: {chem.most_common(10)}")
(OUT/'GT03_SPEC.md').write_text('\n'.join(lines),encoding='utf-8')
print('wrote gt03_spec.json GT03_SPEC.md')
print('new items',len(merged_items)-len(gt02['items']),'new recipes',len(valid))
print('carriers:',summary['carriers'])
print('stock_no_casting:',summary['stock_no_casting'])

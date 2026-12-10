import pathlib, json, collections, re, math
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
OUT=ROOT/'spec01'
exec(open(OUT/'spec01_build.py',encoding='utf-8').read())
print('\n===== SPEC01 STAGE2 =====')
# items dict by key (from build stage lists)
ITEMS={i['key']:i for i in items}
def spec_entry(e):
    """catalog entry -> spec {item,qty,chance} or None"""
    if e.get('kind')=='fluid': return ('__fluid__',e)
    if e.get('ref') and e['ref'].startswith('IL.'):
        comp=COMP_ITEMS.get(e['ref'])
        if comp: return {'item':comp[0],'qty':int(e.get('amount') or 1)}
        return {'item':None,'qty':1,'ref':e['ref']}
    if e.get('ref') and e['ref'].startswith('multiblock:'):
        return {'item':None,'qty':1,'ref':e['ref']}
    if e.get('prefix') and e.get('material'):
        return {'item':f"gt_{e['prefix'].lower()}_{canon(e['material']).lower()}",'qty':e.get('amount') if isinstance(e.get('amount'),(int,float)) else 1}
    if e.get('prefix') and e.get('material_any'):
        return {'item':f"gt_{e['prefix'].lower()}_{any_primary(e['material_any']).lower()}",'qty':e.get('amount') or 1}
    return {'item':None,'qty':1,'ref':e.get('ref')}
def out_form_key(rec):
    for e in oo(rec):
        if e.get('ref') and e['ref'].startswith('IL.'):
            comp=COMP_ITEMS.get(e['ref'])
            if comp: return comp[0]
        if e.get('prefix') and e.get('material'):
            return f"gt_{e['prefix'].lower()}_{canon(e['material']).lower()}"
    return None

recipes=[]; station_recipes=collections.defaultdict(list)
def emit_recipe(slot,station,inputs,outputs,tools,eu,dur,fluid_class,depth,form,out_key,cat_ref,byprod_unres=False,notes='',manual=False):
    slug=re.sub(r'[^a-z0-9]+','_',slot.lower()).strip('_')
    rid=f"recipe_gt_{station.lower()}_{slug}"
    assert len(rid.encode())<=61, rid
    eu_total=(eu*dur if isinstance(eu,(int,float)) and isinstance(dur,(int,float)) else None)
    # INT: AS override by output key else recal2
    if out_key in AS_OVERRIDE:
        int_tier=AS_OVERRIDE[out_key]
        int_note=f'AS override per design 6.1 tail (recal2 would give {recal_int(depth,form,eu_total,fluid_class)})'
    else:
        int_tier=recal_int(depth,form,eu_total,fluid_class); int_note='recal2'
    secs=craft_seconds(int_tier,dur,manual)
    # category by form
    cat='Module' if form>=2 else 'Material'
    rec={'recipeId':rid,'station':station,'slot':slot,'inputs':inputs,'outputs':outputs,'tools':tools,
         'eu_t':eu,'duration_ticks':dur,'eu_total':eu_total,'fluid_class':fluid_class,
         'int':int_tier,'int_note':int_note,'craftSeconds':secs,'customIntXp':xp_for(int_tier),
         'category':cat,'knowledge':None,'catalog_ref':cat_ref,'byproduct_unresolved':byprod_unres,'notes':notes}
    recipes.append(rec); station_recipes[station].append(rid)
    return rec

for s in selected:
    slot=s['slot']; station=s['station']
    if s['kind']=='synthesized':
        sp=s['synth']
        inputs=[];outputs=[]
        for (pfx,mat,amt) in sp['inputs']:
            inputs.append({'item':mat if pfx=='comp' else f"gt_{pfx.lower()}_{canon(mat).lower()}",'qty':amt})
        for (pfx,mat,amt) in sp['outputs']:
            outputs.append({'item':mat if pfx=='comp' else f"gt_{pfx.lower()}_{canon(mat).lower()}",'qty':amt,'chance':10000})
        out_key=outputs[0]['item']
        opfx=sp['outputs'][0][0]
        form=form_class(opfx if opfx!='comp' else None,'item',out_key)
        emit_recipe(slot,station,inputs,outputs,[],sp['eu_t'],sp['duration'],sp['fluid_class'],sp['depth'],form,out_key,sp['template'],notes=sp.get('note','synthesized from catalog template/liquid ratio'),manual=False)
        continue
    rec=s['rec']
    if rec is None: continue
    if s['kind']=='catalog_b2_carrier':
        # Circuit_Basic Bath with carrier adaptation (design SS5 variant A)
        inputs=[{'item':'gt_comp_circuit_board_basic','qty':1},{'item':'gt_solder_carrier_pb','qty':1}]
        outputs=[{'item':'gt_comp_circuit_basic','qty':1,'chance':10000},{'item':'gt_carrier_empty','qty':1,'chance':10000}]
        emit_recipe(slot,station,inputs,outputs,[],rec.get('eu_t'),rec.get('duration_ticks'),'F2',2,3,'gt_comp_circuit_basic',
                    f"{rec.get('id')} {rec.get('template_source')} (fluid molten.Pb 72mB -> solder carrier Pb, empty carrier returned per SS5-A)")
        continue
    inputs=[];outputs=[];byprod_unres=False;fluid_notes=[]
    for e in rec['inputs']:
        se=spec_entry(e)
        if isinstance(se,tuple): fluid_notes.append(str(se[1].get('fluid_name'))); continue
        if se.get('item') is None: fluid_notes.append('ref:'+str(se.get('ref'))); continue
        inputs.append({'item':se['item'],'qty':int(se['qty']) if isinstance(se['qty'],(int,float)) else 1})
    prod_entries=[]
    for e in rec['outputs']:
        se=spec_entry(e)
        if isinstance(se,tuple): continue
        if se.get('item') is None: continue
        ent={'item':se['item'],'qty':int(se['qty']) if isinstance(se['qty'],(int,float)) and se['qty']>=1 else 1,'chance':e.get('chance') if e.get('chance') is not None else 10000}
        prod_entries.append(ent)
        if e.get('byproduct') or (e.get('chance') is not None and e.get('chance')<10000): ent['byproduct']=True
    if not prod_entries: 
        print('SKIP no outputs',slot); continue
    outputs=prod_entries
    if 'byproducts_unparsed' in str(rec.get('unresolved_refs') or '') or 'prefix_byproducts_unparsed' in str(rec.get('unresolved_refs') or ''):
        byprod_unres=True
    out_key=out_form_key(rec)
    o0=oo(rec)[0] if oo(rec) else {}
    form=form_class(o0.get('prefix'),o0.get('kind'),o0.get('ref'))
    depth=rec.get('chain_depth') or 2
    tools=[]
    for t in rec.get('tools') or []:
        tools.append({'tool':t['tool'],'count':t['count']})
    manual = rec.get('eu_t') is None
    emit_recipe(slot,station,inputs,outputs,tools,rec.get('eu_t'),rec.get('duration_ticks'),rec.get('fluid_class') or 'F1',depth,form,out_key,
                f"{rec.get('id')} {rec.get('template_source') or ''} gen={rec.get('generation_kind') or rec.get('source_kind')}",
                byprod_unres=byprod_unres,notes=('fluid entries in catalog record: '+', '.join(fluid_notes)) if fluid_notes else '',manual=manual)
print('recipes emitted:',len(recipes))
print('by station:',dict(collections.Counter(r['station'] for r in recipes)))
# stations
STATION_CFG={
 'CR':('Дробильная мельница','Crusher',1.0,'Д crushingовая станция: руда -> crushed -> dust (аналоги Crusher/Hammer/Mortar).'),
 'SM':('Тигельная плавильня','Smelter',0.8,'Плавление пыли и сплавов в слитки (Crucible/Furnace); жидкие сплавы упрощены до пылевых миксов.'),
 'PR':('Кузнечный пресс','FormingPress',1.2,'Пластины, изгибы и печатные платы (RollingMill/Press/AnvilBend, EU96-экструдер включён в LT).'),
 'LT':('Токарно-экструзионный станок','Lathe',1.15,'Стержни, болты, винты, шестерни (Lathe + Extruder).'),
 'WM':('Проволочный стан','Wiremill',1.0,'Проволока, кабель и фольга (Wiremill/ClusterMill).'),
 'AS':('Сборочный автомат','Assembler',0.9,'Сборка узлов: мотор, поршень, конвейер, ротор, схема T1, батарея (MIT/CraftFrom/Welder в GT).'),
}
stations=[]
for code,(ru,stype,mult,desc) in STATION_CFG.items():
    stations.append({'code':code,'name':f'Station_{code}','displayName':ru,'stationType':stype,'description':desc,'craftSpeedMultiplier':mult,'recipeIds':station_recipes.get(code,[])})
gaps=[
 {'id':'steel_dust_carbon','gap':'Нет каталожного рецепта dust_WroughtIron+C->dust_Steel','pilot':'синтез SM: dust_WI+dust_C->dust_Steel (EU16/dur32), dust_C — стоковый предмет без рецепта'},
 {'id':'stainless_invar','gap':'GT-путь нержавейки идёт через Invar (нет в металлах пилота)','pilot':'синтез по жидкому соотношению Alloys (WI6+Ni1+Cr1+Mn1->9)'},
 {'id':'ore_sources','gap':'GT-руды металлов — OREMATS/Bauxite (excluded); ore_Zn/ore_Ni пар в каталоге нет (только blockRaw)','pilot':'ore_*/blockRaw_* — стоковые предметы без mining-рецептов'},
 {'id':'crushed_to_dust','gap':'Mortar-карта не генерировалась в B (пропущена как non-pilot); crushed->dust в A+B отсутствует','pilot':'синтез CR из Mortar-шаблонов Handlers (EU16/dur16)'},
 {'id':'platecurved_source','gap':'plateCurved отсутствовал в AB (form-skip фазы B)','pilot':'синтез PR из AnvilBendBig шаблона Handlers:216 (EU64/dur192)'},
 {'id':'batteryalloy_upstream','gap':'нет цепочки dust_BatteryAlloy','pilot':'plateCurved_BatteryAlloy — стоковый предмет для ячейки'},
 {'id':'solder_carrier_filling','gap':'нет Canner-рецепта наполнения носителя Pb (72mB)','pilot':'gt_solder_carrier_pb — стоковый; Circuit_Basic возвращает gt_carrier_empty (SS5-A)'},
 {'id':'circuit_plate_empty','gap':'Press-рецепт Circuit_Plate_Empty (MIT:672) отсечён по Plastic-семейству','pilot':'gt_comp_circuit_plate_empty — стоковый предмет платы'},
 {'id':'dustsmall_collapse','gap':'dustSmall-формы и их рецепты (byproduct dust tiers) не включены','pilot':'упрощение: только dustTiny_Cu (для Part_Basic); цена — потеря GT byproduct-цепочек dustSmall'},
 {'id':'galvanized_magnetic_upstream','gap':'нет dust/ingot цепочек SteelGalvanized/IronMagnetic/SteelMagnetic','pilot':'только нужные для Motor LV формы (stick/plateCurved) как стоковые предметы'},
 {'id':'sifting_centrifuge','gap':'Sifting/Centrifuge не входят в 6 станций пилота','pilot':'byproduct-сепарация руд отложена (Hammer/Crusher byproducts помечены byproduct_unresolved)'},
 {'id':'circuit_part_redstone','gap':'GT Circuit_Part требует Redstone dust (вне whitelist)','pilot':'замена Redstone dustTiny -> Cu dustTiny по решению 1c; scale x9->x1'},
]
spec={'meta':{'phase':'spec01','sources':['pilot_depth_int.jsonl (A+B 5446)','phaseB2_pilot.jsonl (960)','mats.json/prefixes.json'],'int_rule':'recal2 (form x depth) + AS overrides; craftSeconds: machine clamp(round(duration/16),4,60), manual/zero-dur clamp(6+3*INT,3,60); customIntXp=round(15*1.7^INT) cap1000'},
 'items':items,'recipes':recipes,'stations':stations,'gaps':gaps}
(OUT/'gt01_spec.json').write_text(json.dumps(spec,ensure_ascii=False,indent=1),encoding='utf-8')
print('items:',len(items),'new:',len([i for i in items if not i.get('reuse_existing')]),'recipes:',len(recipes))
# MD report
lines=[]
lines.append('# T-GT01 Spec01 — пилотный контент (сводка)')
lines.append('')
lines.append(f"Сгенерировано исполнением из каталогов A+B (5446) и B2 (960). Items: {len(items)} (новых {len([i for i in items if not i.get('reuse_existing')])}, reuse {len([i for i in items if i.get('reuse_existing')])}). Recipes: {len(recipes)}.")
lines.append('')
lines.append('## Рецепты по станциям')
lines.append('')
lines.append('| Станция | Тип | Рецептов |')
lines.append('|---|---|---|')
for st in stations:
    lines.append(f"| {st['code']} {st['displayName']} | {st['stationType']} | {len(st['recipeIds'])} |")
lines.append('')
lines.append('## INT-распределение (recal v2 + AS-override)')
lines.append('')
hist=collections.Counter(r['int'] for r in recipes)
for t in sorted(hist): lines.append(f'- INT{t}: {hist[t]}')
lines.append('')
lines.append('## 10 примеров')
lines.append('')
lines.append('| recipeId | Входы | Выходы | INT | сек | XP |')
lines.append('|---|---|---|---|---|---|')
def fmt_io(es): return ', '.join(f"{e['item']}×{e['qty']}" for e in es)
example_slots=['smelt_dust_Fe','plate_Fe','gear_Fe','wirefine_Cu','screw_Fe','motor_lv','piston_lv','conveyor_lv','rotor_welder','circuit_basic_bath']
for slot in example_slots:
    r=next((x for x in recipes if x['slot']==slot),None)
    if r: lines.append(f"| {r['recipeId']} | {fmt_io(r['inputs'])} | {fmt_io(r['outputs'])} | {r['int']} | {r['craftSeconds']} | {r['customIntXp']} |")
lines.append('')
lines.append('## Формулы')
lines.append('- craftSeconds: machine — `clamp(round(duration/16),6,60)`; manual/нулевая длительность — `clamp(6+3·INT,3,60)`. Якоря существующих 48 рецептов: 6–190с (медиана не-компаньонских ~10–16с); GT duration 16–768 тиков даёт 6–48с.')
lines.append('- INT: recal v2 (form×depth, +1 при eu_total≥50000, +1 при F2/F3); AS-узлы — override-таблица §6.1 (motor/piston/conveyor/rotor/battery=2, circuit=1).')
lines.append('- customIntXp = round(15·1.7^INT), кап 1000.')
lines.append('')
lines.append('## Gaps')
lines.append('')
for g in gaps: lines.append(f"- **{g['id']}**: {g['gap']} → пилот: {g['pilot']}")
lines.append('')
lines.append('## Reuse существующих ассетов')
for i in items:
    if i.get('reuse_existing'): lines.append(f"- `{i['key']}` → `{i['reuse_existing']}`")
lines.append('')
lines.append('MAG-D motor (`Item_Tech_Electric_Motor_MAG-D_0_5kW`) и AG-Lead battery как выходы GT-рецептов **не переиспользуются**: это готовые брендовые устройства (itemName-семантика «Electric Motor MAG-D 0.5kW», тип Tech, существующие рецепты/цена), а GT compact motor/cell — обобщённые компоненты; создан новый предмет gt_comp_motor_lv (Device-визуал).')
(OUT/'GT01_SPEC.md').write_text('\n'.join(lines),encoding='utf-8')
print('wrote gt01_spec.json GT01_SPEC.md')
for slot in example_slots:
    r=next((x for x in recipes if x['slot']==slot),None)
    if r: print(slot,r['recipeId'],'INT',r['int'],'sec',r['craftSeconds'],'xp',r['customIntXp'],'eu',r['eu_total'])

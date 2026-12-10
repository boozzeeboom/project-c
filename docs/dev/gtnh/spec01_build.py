import pathlib, json, collections, re, math
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
CAT=ROOT/'catalog'; OUT=ROOT/'spec01'
AB=[json.loads(l) for l in (CAT/'pilot_depth_int.jsonl').read_text(encoding='utf-8').splitlines() if l.strip()]
B2=[json.loads(l) for l in (CAT/'phaseB2_pilot.jsonl').read_text(encoding='utf-8').splitlines() if l.strip()]
mats=json.loads((CAT/'mats.json').read_text(encoding='utf-8'))['materials']
MAT={m['qualified']:m for m in mats}
prefs=json.loads((CAT/'prefixes.json').read_text(encoding='utf-8'))['prefixes']
PREF={p['field']:p for p in prefs}
anydata=json.loads((CAT/'any.json').read_text(encoding='utf-8'))
UNIT=648648000
CANON={'Iron':'Fe','Copper':'Cu','AnnealedCopper':'Cu','Aluminium':'Al','Aluminum':'Al','Nickel':'Ni','Chromium':'Cr','Manganese':'Mn','Lead':'Pb','Silver':'Ag','Gold':'Au','Tin':'Sn','Zinc':'Zn','Tungsten':'W','Silicon':'Si','Carbon':'C'}
def canon(m): return CANON.get(m,m) if m else m
def ii(r): return [e for e in r['inputs'] if e.get('kind')=='item']
def oo(r): return [e for e in r['outputs'] if e.get('kind')=='item']
def find(recs,out_prefix=None,out_mat=None,in_prefix=None,in_mat=None,map_fields=None):
    res=[]
    for r in recs:
        if map_fields and r.get('map_field') not in map_fields: continue
        if out_prefix and not any(e.get('prefix')==out_prefix and (not out_mat or canon(e.get('material'))==canon(out_mat)) for e in oo(r)): continue
        if in_prefix and not any(e.get('prefix')==in_prefix and (not in_mat or canon(e.get('material'))==canon(in_mat)) for e in ii(r)): continue
        res.append(r)
    return sorted(res,key=lambda r:(0 if r.get('eu_total') else 1, r.get('eu_total') or 10**18, r.get('id','')))
def find_b2(out_ref=None,out_prefix=None,out_mat=None):
    res=[]
    for r in B2:
        if out_ref and not any(e.get('ref')==out_ref for e in oo(r)): continue
        if out_prefix and not any(e.get('prefix')==out_prefix and (not out_mat or canon(e.get('material'))==canon(out_mat)) for e in oo(r)): continue
        res.append(r)
    return res

# INT recal v2 (from docs/dev/gtnh/recal2.py) + IL-ref assembly extension documented
FORM0 = {"ingot","dust","dustSmall","dustTiny","dustDiv72","nugget","blockRaw","ore","crushed","crushedCentrifuged","crushedPurified","crushedPurifiedTiny","crushedCentrifugedTiny"}
FORM1 = {"plate","stick","stickLong","ring","wireFine","wireGt01","wireGt02","plateDense"}
FORM2 = {"gearGt","gearGtSmall","screw","bolt","spring","rotor","foil"}
def form_class(out_prefix,out_kind,out_ref=None):
    if out_kind=="fluid": return 0
    if out_ref and any(k in out_ref.lower() for k in ('motor','piston','conveyor','circuit','battery','robot','emitter','sensor')): return 3
    if out_prefix is None: return 0
    p=out_prefix
    if p.startswith(("motor","piston","conveyor","circuit","battery","electric","robot","engine","hull","machine")): return 3
    if p in FORM0: return 0
    if p in FORM1: return 1
    if p in FORM2: return 2
    return 1
BASE_TABLE={0:{1:0,2:0,3:1,4:2,5:2},1:{1:1,2:1,3:2,4:2,5:3},2:{1:2,2:2,3:2,4:3,5:3},3:{1:2,2:2,3:3,4:4,5:5}}
def recal_int(depth,form,eu_total,fluid_class):
    d=max(1,min(depth or 1,5)); val=BASE_TABLE[form][d]
    if eu_total is not None and eu_total>=50000: val+=1
    if fluid_class in ('F2','F3'): val+=1
    return max(0,min(10,val))
AS_OVERRIDE={'gt_comp_motor_lv':2,'gt_comp_piston_lv':2,'gt_comp_conveyor_lv':2,'gt_rotor_fe':2,'gt_comp_battery_lead_cell_empty':2,'gt_comp_circuit_basic':1,'gt_comp_circuit_part_basic':1,'gt_comp_circuit_board_basic':1}
def craft_seconds(int_tier,duration,manual):
    if manual or not duration: return max(3,min(60,6+3*int_tier))
    return max(6,min(60,round(duration/16)))
def xp_for(t): return min(1000,round(15*(1.7**t)))

METALS={
 'Fe':('Железный','Iron',1.0,25),'WroughtIron':('Ковкое железо','Wrought Iron',1.0,30),'Cu':('Медный','Copper',1.13,30),
 'Sn':('Оловянный','Tin',0.92,35),'Zn':('Цинковый','Zinc',0.9,30),'Al':('Алюминиевый','Aluminium',0.34,40),
 'Pb':('Свинцовый','Lead',1.43,35),'Ni':('Никелевый','Nickel',1.12,60),'Cr':('Хромовый','Chromium',0.9,70),
 'Mn':('Марганцевый','Manganese',0.92,50),'Steel':('Стальной','Steel',1.0,90),'StainlessSteel':('Нержавеющий','Stainless Steel',1.0,180),
 'Bronze':('Бронзовый','Bronze',1.1,55),'Brass':('Латунный','Brass',1.06,60),'Constantan':('Константановый','Constantan',1.12,110),
 'SteelGalvanized':('Оцинкованная сталь','Galvanized Steel',1.0,100),'IronMagnetic':('Железный магнитный','Iron Magnetic',1.0,80),
 'SteelMagnetic':('Стальной магнитный','Steel Magnetic',1.0,120),'BatteryAlloy':('Аккумуляторный сплав','Battery Alloy',1.4,80),
 'C':('Углеродный','Carbon',0.28,20),'Rubber':('Резиновый','Rubber',0.15,15),'Si':('Кремниевый','Silicon',0.31,45)}
FORMS={
 'ore':('руда','Ore',0.6,'PF_Item_Ore'),'crushed':('дроблёная руда','Crushed Ore',0.75,'PF_Item_Ore'),'blockRaw':('блок руды','Raw Block',0.75,'PF_Item_Ore'),
 'dust':('пыль','Dust',0.9,'PF_Item_Sack'),'dustTiny':('мелкая пыль','Tiny Dust',0.85,'PF_Item_Sack'),'dustDiv72':('микропыль','Dust Div72',0.9,'PF_Item_Sack'),
 'ingot':('слиток','Ingot',1.0,'PF_Item_Ingot'),'plate':('пластина','Plate',1.0,'NEW:PF_Item_Plate'),
 'stick':('стержень','Rod',1.05,'PF_Item_Cylinder'),'stickLong':('длинный стержень','Long Rod',1.05,'PF_Item_Cylinder'),
 'wireFine':('тонкая проволока','Fine Wire',1.3,'NEW:PF_Item_FineCoil'),'wireGt01':('кабель 1×','Wire 1x',1.2,'NEW:PF_Item_CableCoil'),
 'cableGt01':('кабель 1×','Cable 1x',1.2,'NEW:PF_Item_CableCoil'),'foil':('фольга','Foil',1.4,'NEW:PF_Item_FoilSheet'),
 'gearGt':('шестерня','Gear',2.2,'NEW:PF_Item_Gear'),'gearGtSmall':('малая шестерня','Small Gear',2.2,'NEW:PF_Item_GearSmall'),
 'screw':('винт','Screw',1.6,'NEW:PF_Item_Screw'),'bolt':('болт','Bolt',1.6,'NEW:PF_Item_Bolt'),
 'spring':('пружина','Spring',1.8,'NEW:PF_Item_Spring'),'rotor':('ротор','Rotor',2.5,'NEW:PF_Item_Rotor'),
 'ring':('кольцо','Ring',1.2,'NEW:PF_Item_Ring'),'plateCurved':('изогнутая пластина','Curved Plate',1.1,'NEW:PF_Item_PlateCurved'),
 'plateGemTiny':('микропластина самоцвета','Gem Plate Tiny',1.5,'NEW:PF_Item_Plate')}
REUSE={
 ('ingot','Fe'):'Assets/_Project/Resources/Items/Item_Resources_Железный_слиток.asset',
 ('ingot','Cu'):'Assets/_Project/Resources/Items/Item_Resources_Медный_слиток.asset',
 ('ingot','Steel'):'Assets/_Project/Resources/Equipment/Blackstack/Forge_Material_Steel_Ingot.asset',
 ('ingot','Bronze'):'Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Bronze_Ingot.asset',
 ('wireGt01','Cu'):'Assets/_Project/Resources/Items/Item_Tech_Copper_Wire.asset',
 ('plate','Rubber'):'Assets/_Project/Resources/Items/Item_Resources_Technical_Rubber.asset'}
REUSE[('ingot','Steel')]='Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Steel_Ingot.asset'
def mat_pascal(m):
    return {'Fe':'Iron','Cu':'Copper','Sn':'Tin','Zn':'Zinc','Al':'Aluminium','Pb':'Lead','Ni':'Nickel','Cr':'Chromium','Mn':'Manganese','WroughtIron':'WroughtIron','Steel':'Steel','StainlessSteel':'StainlessSteel','Bronze':'Bronze','Brass':'Brass','Constantan':'Constantan','SteelGalvanized':'GalvanizedSteel','IronMagnetic':'IronMagnetic','SteelMagnetic':'SteelMagnetic','BatteryAlloy':'BatteryAlloy','C':'Carbon','Rubber':'Rubber','Si':'Silicon'}.get(m,m)
def form_pascal(p):
    return {'ore':'Ore','crushed':'CrushedOre','blockRaw':'BlockRaw','dust':'Dust','dustTiny':'DustTiny','ingot':'Ingot','plate':'Plate','stick':'Rod','stickLong':'RodLong','wireFine':'WireFine','wireGt01':'Wire1x','cableGt01':'Cable1x','foil':'Foil','gearGt':'Gear','gearGtSmall':'GearSmall','screw':'Screw','bolt':'Bolt','spring':'Spring','rotor':'Rotor','ring':'Ring','plateCurved':'PlateCurved','plateGemTiny':'PlateGemTiny'}.get(p,p.capitalize())

COMP_ITEMS={
 'IL.Electric_Motor_LV':('gt_comp_motor_lv','Электромотор LV','Electric Motor LV','Item_Tech_ElectricMotorLV.asset',2.5,260,'PF_Item_Device','Module'),
 'IL.Electric_Piston_LV':('gt_comp_piston_lv','Электропоршень LV','Electric Piston LV','Item_Tech_ElectricPistonLV.asset',3.0,320,'PF_Item_Device','Module'),
 'IL.Conveyor_Module_LV':('gt_comp_conveyor_lv','Конвейерный модуль LV','Conveyor Module LV','Item_Tech_ConveyorModuleLV.asset',3.5,340,'PF_Item_Device','Module'),
 'IL.Circuit_Part_Basic':('gt_comp_circuit_part_basic','Элемент схемы T1','Circuit Part Basic','Item_Tech_CircuitPartBasic.asset',0.1,60,'NEW:PF_Item_CircuitChip','Module'),
 'IL.Circuit_Board_Basic':('gt_comp_circuit_board_basic','Плата схемы T1','Circuit Board Basic','Item_Tech_CircuitBoardBasic.asset',0.3,120,'NEW:PF_Item_CircuitBoard','Module'),
 'IL.Circuit_Basic':('gt_comp_circuit_basic','Схема T1 (Basic)','Circuit T1 Basic','Item_Tech_CircuitBasic.asset',0.4,200,'NEW:PF_Item_CircuitBoard','Module'),
 'IL.Circuit_Plate_Copper':('gt_comp_circuit_plate_copper','Медная печатная плата','Copper Circuit Plate','Item_Tech_CircuitPlateCopper.asset',0.5,90,'NEW:PF_Item_CircuitBoard','Material'),
 'IL.Circuit_Plate_Empty':('gt_comp_circuit_plate_empty','Заготовка печатной платы','Empty Circuit Plate','Item_Tech_CircuitPlateEmpty.asset',0.4,40,'NEW:PF_Item_CircuitBoard','Material'),
 'IL.Circuit_Wire_Copper':('gt_comp_circuit_wire_copper','Медная печатная дорожка','Copper Circuit Wiring','Item_Tech_CircuitWireCopper.asset',0.2,50,'NEW:PF_Item_CircuitBoard','Material'),
 'IL.Battery_Lead_Acid_Cell_Empty':('gt_comp_battery_lead_cell_empty','Свинцово-кислотная ячейка (пустая)','Lead-Acid Cell Empty','Item_Tech_BatteryLeadCellEmpty.asset',1.2,140,'PF_Item_Can','Module'),
}
EXTRA_ITEMS={
 'gt_solder_carrier_pb':('Носитель припоя Pb (72 мл)','Solder Carrier Pb 72ml','Item_Tech_SolderCarrierPb.asset',1.0,60,'PF_Item_Can','Tech','Module'),
 'gt_carrier_empty':('Пустой носитель','Empty Carrier','Item_Tech_CarrierEmpty.asset',0.3,10,'PF_Item_Can','Tech','Material'),
}

selected=[]
def add_catalog(slot,station,rec,kind='catalog'):
    selected.append({'slot':slot,'station':station,'kind':kind,'rec':rec})
def add_synth(slot,station,spec):
    selected.append({'slot':slot,'station':station,'kind':'synthesized','rec':None,'synth':spec})

CRUSH_MATS=['Fe','Cu','Sn','Zn','Al','Pb','Ni']
for m in CRUSH_MATS:
    c=find(AB,out_prefix='crushed',out_mat=m,in_prefix='ore',map_fields={'Crusher','Hammer'})
    if not c: c=find(AB,out_prefix='crushed',out_mat=m,in_prefix='blockRaw',map_fields={'Crusher','Hammer'})
    if c: add_catalog(f'crush_{m}','CR',c[0])
    else: print('MISSING crush',m)
for m in CRUSH_MATS:
    add_synth(f'crushed_dust_{m}','CR',{'inputs':[('crushed',m,1)],'outputs':[('dust',m,1)],'eu_t':16,'duration':16,'fluid_class':'F0','depth':2,'template':'Loader_Recipes_Handlers.java Mortar handler (OP.crushed template family, Handlers:98-131; absent in AB because Mortar map skipped in Phase B generation)','note':'synthesized from Mortar template EU16/dur16'})
for m in ['Fe','Cu','Sn','Zn','Al','Pb','Ni','Steel','StainlessSteel','Bronze','Brass','Constantan']:
    c=find(AB,out_prefix='ingot',out_mat=m,in_prefix='dust',map_fields={'CrucibleSmelting'})
    if c: add_catalog(f'smelt_dust_{m}','SM',c[0])
    else: print('MISSING smelt dust',m)
# alloy dust syntheses (from Alloys liquid ratios in techA, solid-mix simplification)
add_synth('alloy_bronze_dust','SM',{'inputs':[('dust','Cu',3),('dust','Sn',1)],'outputs':[('dust','Bronze',4)],'eu_t':16,'duration':16,'fluid_class':'F0','depth':3,'template':'techA gt_mixer_00003 (Alloys liquid 3Cu+1Sn->Bronze4, EU16 dur4) solid-mix simplification'})
add_synth('alloy_brass_dust','SM',{'inputs':[('dust','Cu',3),('dust','Zn',1)],'outputs':[('dust','Brass',4)],'eu_t':16,'duration':16,'fluid_class':'F0','depth':3,'template':'techA gt_mixer_00005 (Alloys liquid)'})
add_synth('alloy_constantan_dust','SM',{'inputs':[('dust','Cu',1),('dust','Ni',1)],'outputs':[('dust','Constantan',2)],'eu_t':16,'duration':16,'fluid_class':'F0','depth':3,'template':'techA gt_mixer_00001 (Alloys liquid)'})
add_synth('steel_dust','SM',{'inputs':[('dust','WroughtIron',1),('dust','C',1)],'outputs':[('dust','Steel',2)],'eu_t':16,'duration':32,'fluid_class':'F0','depth':3,'template':'SYNTHESIS: no catalog recipe dust_WroughtIron+C->dust_Steel found; GT carburization simplified (see gaps)'})
add_synth('stainless_dust','SM',{'inputs':[('dust','WroughtIron',6),('dust','Ni',1),('dust','Cr',1),('dust','Mn',1)],'outputs':[('dust','StainlessSteel',9)],'eu_t':16,'duration':32,'fluid_class':'F0','depth':4,'template':'techA gt_mixer_00007 (Alloys liquid Fe6+Ni+Cr+Mn->Stainless9) solid simplifies Invar intermediate'})
for m in ['Fe','Steel','Cu']:
    c=find(AB,out_prefix='plate',out_mat=m,in_prefix='ingot',map_fields={'RollingMill'})
    if not c: c=find(AB,out_prefix='plate',out_mat=m,in_prefix='ingot',map_fields={'Extruder','Press','Anvil'})
    if c: add_catalog(f'plate_{m}','PR',c[0])
    else: print('MISSING plate',m)
add_synth('platecurved_Fe','PR',{'inputs':[('plate','Fe',1)],'outputs':[('plateCurved','Fe',1)],'eu_t':64,'duration':192,'fluid_class':'F0','depth':3,'template':'Loader_Recipes_Handlers.java:216 AnvilBendBig plate->plateCurved (EU64, getCosts dur formula units(648M,648M,64*(2+1))=192); absent in AB due Phase B form-scope'})
c=find(AB,out_prefix='stick',out_mat='Fe',in_prefix='ingot',map_fields={'Lathe','Extruder'})
if c: add_catalog('stick_Fe','LT',c[0])
c=find(AB,out_prefix='stickLong',out_mat='Fe',in_prefix='ingot',map_fields={'Extruder','Lathe'})
if c: add_catalog('sticklong_Fe','LT',c[0])
c=find(AB,out_prefix='bolt',out_mat='Fe',in_prefix='ingot',map_fields={'Extruder'})
if c: add_catalog('bolt_Fe','LT',c[0])
c=find(AB,out_prefix='screw',out_mat='Fe',in_prefix='bolt',map_fields={'Lathe'})
if c: add_catalog('screw_Fe','LT',c[0])
for m in ['Fe','Steel']:
    c=find(AB,out_prefix='gearGt',out_mat=m,in_prefix='ingot',map_fields={'Extruder'})
    if c: add_catalog(f'gear_{m}','LT',c[0])
    else: print('MISSING gear',m)
c=find(AB,out_prefix='gearGtSmall',out_mat='Fe',in_prefix='ingot',map_fields={'Extruder'})
if c: add_catalog('gearsmall_Fe','LT',c[0])
c=find(AB,out_prefix='spring',out_mat='Fe',in_prefix='stickLong',map_fields={'RollBender','AnvilBendBig'})
if c: add_catalog('spring_Fe','PR',c[0])
for m in ['Cu','Fe']:
    c=find(AB,out_prefix='wireFine',out_mat=m,in_prefix='stick',map_fields={'Wiremill'})
    if c: add_catalog(f'wirefine_{m}','WM',c[0])
    else: print('MISSING wireFine',m)
for m in ['Sn','Cu']:
    c=[r for r in find(AB,out_prefix='wireGt01',in_prefix='ingot',map_fields={'Wiremill'}) if any(canon(e.get('material'))==m or e.get('material')=='AnnealedCopper' for e in oo(r))]
    if c: add_catalog(f'wiregt01_{m}','WM',c[0])
    else: print('MISSING wireGt01',m)
c=find(AB,out_prefix='foil',out_mat='Cu',in_prefix='plate',map_fields={'ClusterMill','Extruder'})
if c: add_catalog('foil_Cu','WM',c[0])
# B2 slots
def b2slot(slot,station,out_ref=None,out_prefix=None,out_mat=None):
    cands=find_b2(out_ref,out_prefix,out_mat)
    if cands: add_catalog(slot,station,cands[0],kind='catalog_b2')
    else: print('MISSING B2',slot)
b2slot('motor_lv','AS',out_ref='IL.Electric_Motor_LV')
b2slot('piston_lv','AS',out_ref='IL.Electric_Piston_LV')
b2slot('conveyor_lv','AS',out_ref='IL.Conveyor_Module_LV')
b2slot('rotor_welder','AS',out_prefix='rotor',out_mat='Fe')
b2slot('circuit_board_basic','PR',out_ref='IL.Circuit_Board_Basic')
b2slot('circuit_wire_copper','AS',out_ref='IL.Circuit_Wire_Copper')
b2slot('circuit_plate_copper','PR',out_ref='IL.Circuit_Plate_Copper')
b2slot('battery_cell','AS',out_ref='IL.Battery_Lead_Acid_Cell_Empty')
# circuit basic via B2 Bath (carrier adaptation applied at emit time)
cb=find_b2(out_ref='IL.Circuit_Basic')
if cb: add_catalog('circuit_basic_bath','AS',cb[0],kind='catalog_b2_carrier')
else: print('MISSING circuit basic')
add_synth('circuit_part_basic','PR',{'inputs':[('wireFine','Cu',1),('dustTiny','Cu',1),('plateGemTiny','Si',1)],'outputs':[('comp','gt_comp_circuit_part_basic',1)],'eu_t':16,'duration':16,'fluid_class':'F0','depth':2,'template':'MIT:711 scaled variant (wireFine+dustTiny(Redstone->Cu dustTiny per 1c decision)+plateGemTiny(Si) -> Part x1); batch x9 variant MIT:708','note':'Redstone replaced by Cu dustTiny per design 1c; scale-down x9->x1'})
print('slots total',len(selected),collections.Counter(s['kind'] for s in selected))

# ---------- items derivation ----------
def any_primary(tok):
    exps=(anydata.get('expansions') or {}).get(tok,{})
    regs=exps.get('re_registrations') or exps.get('mToThis_factory_glowstone') or []
    for r in regs:
        if canon(r) in METALS: return canon(r)
    st=(exps.get('steal_targets') or [None])[0]
    return canon(st[3:]) if st and st.startswith('MT.') else tok
def entry_item_key(e):
    if e.get('kind')=='fluid': return None
    if e.get('ref') and e['ref'].startswith('IL.'):
        key=COMP_ITEMS.get(e['ref'],(None,))[0]
        return key
    if e.get('ref') and e['ref'].startswith('multiblock:'): return None
    if e.get('prefix') and e.get('material'):
        return f"gt_{e['prefix'].lower()}_{canon(e['material']).lower()}"
    if e.get('prefix') and e.get('material_any'):
        return f"gt_{e['prefix'].lower()}_{any_primary(e['material_any']).lower()}"
    return None
item_keys={}
def register_pair(prefix,matq):
    matq=canon(matq)
    if prefix not in FORMS or matq not in METALS: return None
    key=f"gt_{prefix.lower()}_{matq.lower()}"
    if key not in item_keys:
        item_keys[key]={'prefix':prefix,'material':matq}
    return key
def register_comp(ref):
    if ref in COMP_ITEMS:
        key=COMP_ITEMS[ref][0]
        item_keys[key]={'comp_ref':ref}
        return key
    return None
for s in selected:
    if s['kind']=='synthesized':
        for (pfx,mat,amt) in s['synth']['inputs']+s['synth']['outputs']:
            if pfx=='comp': item_keys[mat]={'comp_ref':mat}
            else: register_pair(pfx,mat)
    elif s['rec']:
        for e in s['rec']['inputs']+s['rec']['outputs']:
            if e.get('kind')=='fluid': continue
            if e.get('ref') and e['ref'].startswith('IL.'): register_comp(e['ref'])
            elif e.get('prefix') and e.get('material'): register_pair(e['prefix'],e['material'])
            elif e.get('prefix') and e.get('material_any'): register_pair(e['prefix'],any_primary(e['material_any']))
# forced items for coverage chains
for k in ['gt_comp_circuit_part_basic','gt_comp_circuit_board_basic','gt_comp_circuit_basic','gt_comp_circuit_plate_copper','gt_comp_circuit_plate_empty','gt_comp_circuit_wire_copper','gt_solder_carrier_pb','gt_carrier_empty']:
    if k not in item_keys: item_keys[k]={'extra':k}
for pf,mt in [('dust','C'),('plateGemTiny','Si'),('dustTiny','Cu'),('dustDiv72','Fe')]:
    register_pair(pf,mt)
print('item keys derived:',len(item_keys))
# build items[]
items=[]
for key,info in sorted(item_keys.items()):
    if 'comp_ref' in info and info['comp_ref'] in COMP_ITEMS:
        _,ru,en,fname,wt,price,vis,cat=COMP_ITEMS[info['comp_ref']]
        items.append({'key':key,'file':f'Assets/_Project/Resources/Items/{fname}','itemName':ru,'enGloss':en,'itemType':'Tech','itemTypeId':7,'maxStack':20,'weightKg':wt,'basePrice':price,'visual':vis,'reuse_existing':None,'component_ref':info['comp_ref']})
    elif 'extra' in info:
        ru,en,fname,wt,price,vis,typ,cat=EXTRA_ITEMS[info['extra']]
        items.append({'key':key,'file':f'Assets/_Project/Resources/Items/{fname}','itemName':ru,'enGloss':en,'itemType':typ,'itemTypeId':7 if typ=='Tech' else 0,'maxStack':20 if typ=='Tech' else 50,'weightKg':wt,'basePrice':price,'visual':vis,'reuse_existing':None})
    elif 'comp_ref' in info:
        # synthesized comp key already registered as comp item key itself
        ref=info['comp_ref']
        hit=[v for v in COMP_ITEMS.values() if v[0]==ref]
        if hit:
            _,ru,en,fname,wt,price,vis,cat=hit[0]
            items.append({'key':key,'file':f'Assets/_Project/Resources/Items/{fname}','itemName':ru,'enGloss':en,'itemType':'Tech','itemTypeId':7,'maxStack':20,'weightKg':wt,'basePrice':price,'visual':vis,'reuse_existing':None,'component_ref':ref})
    else:
        pfx=info['prefix']; matq=info['material']
        if pfx not in FORMS or matq not in METALS: continue
        adj,mat_en,dens,ingot_price=METALS[matq]
        form_ru,form_en,mult,vis=FORMS[pfx]
        pfx_amt=PREF.get(pfx,{}).get('m_amount_stats') or UNIT
        wt=round(0.7*dens*(pfx_amt/UNIT),3)
        if wt<0.01: wt=0.01
        price=max(1,round(ingot_price*mult))
        typ='Tech' if pfx in ('wireFine','wireGt01','cableGt01') else 'Resources'
        maxstack=50 if typ=='Resources' else 20
        reuse=REUSE.get((pfx,matq))
        items.append({'key':key,'file':(reuse or f'Assets/_Project/Resources/Items/Item_{"Tech" if typ=="Tech" else "Resources"}_{form_pascal(pfx)}{mat_pascal(matq)}.asset'),
                      'itemName':f"{adj} {form_ru}",'enGloss':f'{form_en} {mat_en}','itemType':typ,'itemTypeId':7 if typ=='Tech' else 0,
                      'maxStack':maxstack,'weightKg':wt,'basePrice':price,'visual':vis,'reuse_existing':reuse,'prefix':pfx,'material':matq,
                      'questionable':matq in ('SteelGalvanized','IronMagnetic','SteelMagnetic','TinAlloy','BatteryAlloy')})
new_items=[i for i in items if not i.get('reuse_existing')]
print('items total',len(items),'new',len(new_items),'reuse',len(items)-len(new_items))
print('new item keys:',[i['key'] for i in new_items])
json.dump({'items':items,'selected_slots':[{'slot':s['slot'],'station':s['station'],'kind':s['kind'],'rec_id':(s.get('rec') or {}).get('id')} for s in selected]},open(OUT/'spec01_stage_items.json','w',encoding='utf-8'),ensure_ascii=False,indent=1)
print('stage items saved')

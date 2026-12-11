import pathlib, json, collections, re, math
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
OUT=ROOT/'spec04'
exec(open(ROOT/'spec01/spec01_build.py',encoding='utf-8').read())
OUT=ROOT/'spec04'
print('\n===== SPEC04 CHEM =====')
gt03=json.loads(pathlib.Path(r'C:\Projects\ProjectC_client\docs\dev\gtnh\gt03_spec.json').read_text(encoding='utf-8'))
BASE_ITEMS={i['key']:i for i in gt03['items']}
BASE_RIDS=set(r['recipeId'] for r in gt03['recipes'])
chem_raw=json.loads((OUT/'chem_raw.json').read_text(encoding='utf-8'))
techA=[json.loads(l) for l in (ROOT/'catalog/techA.jsonl').read_text(encoding='utf-8').splitlines() if l.strip()]
print('chem_raw',len(chem_raw),'techA',len(techA),'base',len(BASE_ITEMS),len(gt03['recipes']))
# extend METALS for chem solids
METALS.update({
 'S':('Серный','Sulfur',0.26,20),'NaCl':('Соль поваренная','Salt',0.28,10),'KCl':('Калийная соль','Potassium Chloride',0.25,15),
 'MgCl2':('Хлорид магния','Magnesium Chloride',0.3,25),'NaOH':('Едкий натр','Sodium Hydroxide',0.27,30),
 'KOH':('Едкий кали','Potassium Hydroxide',0.26,35),'CaCO3':('Известняк','Limestone',0.35,15),'CaF2':('Флюорит','Fluorite',0.4,40),
 'Al2O3':('Оксид алюминия','Alumina',0.5,45),'MnO2':('Оксид марганца','Manganese Dioxide',0.64,55),'SiO2':('Диоксид кремния','Silica',0.34,20),
 'Fe2O3':('Оксид железа','Iron Oxide',0.67,30),'Na2SO4':('Сульфат натрия','Sodium Sulfate',0.34,25),'Na2CO3':('Сода','Soda Ash',0.32,25),
 'Na2S':('Сульфид натрия','Sodium Sulfide',0.36,30),'K2SO4':('Сульфат калия','Potassium Sulfate',0.34,35),'K2S':('Сульфид калия','Potassium Sulfide',0.36,35),
 'Na':('Натриевый','Sodium',0.12,60),'Ca':('Кальциевый','Calcium',0.2,50),'Mg':('Магниевый','Magnesium',0.22,55),
 'P':('Фосфорный','Phosphorus',0.23,45),'Charcoal':('Древесный уголь','Charcoal',0.2,15),'Coal':('Угольный','Coal',0.17,12),
 'Na3AlF6':('Криолит','Cryolite',0.38,60),'AlF3':('Фторид алюминия','Aluminium Fluoride',0.4,55)})
_MP_EXTRA={'S':'Sulfur','NaCl':'Salt','KCl':'PotassiumChloride','MgCl2':'MagnesiumChloride','NaOH':'SodiumHydroxide','KOH':'PotassiumHydroxide','CaCO3':'Limestone','CaF2':'Fluorite','Al2O3':'Alumina','MnO2':'ManganeseDioxide','SiO2':'Silica','Fe2O3':'IronOxide','Na2SO4':'SodiumSulfate','Na2CO3':'SodaAsh','Na2S':'SodiumSulfide','K2SO4':'PotassiumSulfate','K2S':'PotassiumSulfide','Na':'Sodium','Ca':'Calcium','Mg':'Magnesium','P':'Phosphorus','Charcoal':'Charcoal','Coal':'Coal','Na3AlF6':'Cryolite','AlF3':'AluminiumFluoride','Cupronickel':'Cupronickel','Graphite':'Graphite','SolderingAlloy':'SolderingAlloy','TinAlloy':'TinAlloy','W':'Tungsten','Ag':'Silver','Au':'Gold'}
_orig_mp=mat_pascal
def mat_pascal(m):
    return _MP_EXTRA.get(m) or _orig_mp(m)
CHEM_SOLID={'S','NaCl','KCl','MgCl2','NaOH','KOH','CaCO3','CaF2','Al2O3','MnO2','SiO2','Fe2O3','Na2SO4','Na2CO3','Na2S','K2SO4','K2S','Na','Ca','Mg','P','Charcoal','Coal','Na3AlF6','AlF3'}
ACCEPTED_Q={'SteelGalvanized','IronMagnetic','SteelMagnetic','TinAlloy','BatteryAlloy'}
PASS_SOLID=(set(canon(m['qualified']) for m in mats if m['status'] in ('real','neutral_real')))|ACCEPTED_Q|CHEM_SOLID
# fluid whitelist: key -> (RU, EN, Pascal, price, gas?)
CHEM_FLUIDS={
 'water':('Вода','Water','Water',5,False),'distilledwater':('Дистиллированная вода','Distilled Water','DistilledWater',8,False),
 'steam':('Пар','Steam','Steam',6,True),'oxygen':('Кислород','Oxygen','Oxygen',25,True),'hydrogen':('Водород','Hydrogen','Hydrogen',30,True),
 'nitrogen':('Азот','Nitrogen','Nitrogen',15,True),'chlorine':('Хлор','Chlorine','Chlorine',60,True),'fluorine':('Фтор','Fluorine','Fluorine',90,True),
 'air':('Воздух','Air','Air',2,True),'hydrochloricacid':('Соляная кислота','Hydrochloric Acid','HydrochloricAcid',70,False),
 'sulfuricacid':('Серная кислота','Sulfuric Acid','SulfuricAcid',80,False),'nitricacid':('Азотная кислота','Nitric Acid','NitricAcid',75,False),
 'hydrofluoricacid':('Плавиковая кислота','Hydrofluoric Acid','HydrofluoricAcid',110,False),
 'saltwater':('Солёная вода','Salt Water','SaltWater',6,False),'saltedwater':('Рассол','Salted Water','SaltedWater',6,False),'brine':('Рассол','Brine','Brine',6,False),
 'carbondioxide':('Углекислый газ','Carbon Dioxide','CarbonDioxide',20,True),'carbonmonoxide':('Угарный газ','Carbon Monoxide','CarbonMonoxide',25,True),
 'sulfurdioxide':('Сернистый газ','Sulfur Dioxide','SulfurDioxide',35,True),'sulfurtrioxide':('Серный ангидрид','Sulfur Trioxide','SulfurTrioxide',45,True),
 'nitricoxide':('Оксид азота','Nitric Oxide','NitricOxide',40,True),'nitrogendioxide':('Диоксид азота','Nitrogen Dioxide','NitrogenDioxide',45,True),
 'hydrogensulfide':('Сероводород','Hydrogen Sulfide','HydrogenSulfide',40,True),'hydrogenperoxide':('Перекись водорода','Hydrogen Peroxide','HydrogenPeroxide',85,False),
 'fuel':('Топливо','Fuel','Fuel',45,False),'petrol':('Бензин','Petrol','Petrol',70,False),'diesel':('Дизель','Diesel','Diesel',65,False),
 'kerosine':('Керосин','Kerosine','Kerosine',60,False),'ethylene':('Этилен','Ethylene','Ethylene',80,True),'propylene':('Пропилен','Propylene','Propylene',85,True),
 'methane':('Метан','Methane','Methane',35,True),'propane':('Пропан','Propane','Propane',40,True),'butane':('Бутан','Butane','Butane',40,True),
 'benzene':('Бензол','Benzene','Benzene',120,False),'toluene':('Толуол','Toluene','Toluene',110,False),
 'oil_normal':('Нефть','Crude Oil','OilNormal',55,False),'oil_medium':('Нефть средняя','Medium Oil','OilMedium',50,False),
 'oil_heavy':('Тяжёлая нефть','Heavy Oil','OilHeavy',55,False),'oil_extraheavy':('Сверхтяжёлая нефть','Extra Heavy Oil','OilExtraHeavy',60,False),
 'oil_light':('Лёгкая нефть','Light Oil','OilLight',50,False),'oil_hotcrude':('Горячая сырая нефть','Hot Crude Oil','OilHotCrude',60,False),
 'glycerol':('Глицерин','Glycerol','Glycerol',70,False),'h2sif6':('Кремнефтористая кислота','Hydrofluorosilicic Acid','H2SiF6',90,False),
 'na3alf6':('Криолит расплав','Cryolite Melt','Na3AlF6',95,False),'glue':('Клей','Glue','Glue',35,False),
 'creosote':('Креозотное масло','Creosote Oil','Creosote',40,False),}
FL_FIELD_MAP={'water':'water','distw':'distilledwater','steam':'steam','fuel':'fuel','petrol':'petrol','diesel':'diesel','kerosine':'kerosine',
 'ethylene':'ethylene','propylene':'propylene','methane':'methane','propane':'propane','butane':'butane','hydrogen':'hydrogen','oxygen':'oxygen',
 'water_geothermal':'water','water_boiling':'water','water_hot':'water','hot_water':'water','cold_water':'water',
 'oil_normal':'oil_normal','oil_medium':'oil_medium','oil_heavy':'oil_heavy','oil_heavy2':'oil_heavy','oil_extraheavy':'oil_extraheavy','oil_light':'oil_light','oil_light2':'oil_light','oil_hotcrude':'oil_hotcrude'}
MT_FLUID_KEY={'H':'hydrogen','O':'oxygen','N':'nitrogen','Cl':'chlorine','F':'fluorine','H2O':'water','HCl':'hydrochloricacid','H2SO4':'sulfuricacid','HNO3':'nitricacid','HF':'hydrofluoricacid','CO2':'carbondioxide','CO':'carbonmonoxide','SO2':'sulfurdioxide','SO3':'sulfurtrioxide','NO':'nitricoxide','NO2':'nitrogendioxide','H2S':'hydrogensulfide','H2O2':'hydrogenperoxide','SaltWater':'saltwater','SaltedWater':'saltedwater','Glycerol':'glycerol','H2SiF6':'h2sif6','Na3AlF6':'na3alf6','AlF3':'na3alf6'}
MOLTEN_GROUPS={'Fe','WroughtIron','Cu','AnnealedCopper','Sn','Zn','Al','Pb','Ni','Cr','Mn','W','Ag','Au','Si','C','Steel','StainlessSteel','Bronze','Brass','Constantan','SolderingAlloy'}
def fluid_group_name(fname):
    # reuse spec03 logic inline: normalize molten.X
    if not fname: return None
    s=str(fname).lower().replace(' ','').replace('_','')
    if not s.startswith('molten.'): return None
    suf=s[7:]
    mp={'fe':'Fe','iron':'Fe','wroughtiron':'WroughtIron','cu':'Cu','copper':'Cu','annealedcopper':'AnnealedCopper','sn':'Sn','tin':'Sn','zn':'Zn','zinc':'Zn','al':'Al','aluminium':'Al','pb':'Pb','lead':'Pb','ni':'Ni','nickel':'Ni','cr':'Cr','chromium':'Cr','mn':'Mn','manganese':'Mn','w':'W','tungsten':'W','ag':'Ag','silver':'Ag','au':'Au','gold':'Au','si':'Si','silicon':'Si','c':'C','carbon':'C','steel':'Steel','stainlesssteel':'StainlessSteel','bronze':'Bronze','brass':'Brass','constantan':'Constantan','solderingalloy':'SolderingAlloy'}
    return mp.get(suf)
def parse_amt_expr(e):
    if e is None: return None
    v=eval_int(str(e)) if 'eval_int' in dir() else None
    if v is not None: return v
    m=re.search(r'(\d+)L?$',str(e).strip())
    return int(m.group(1)) if m else None
def chem_fluid_of(entry):
    """return (kind,key,group_or_None,amount_mb_or_None) kind: molten|chem_bottle|excluded|unresolved"""
    fname=entry.get('fluid_name'); ref=entry.get('ref') or ''
    # FL field form
    m=re.match(r'FL\.(\w+)$',ref.strip())
    if m and not fname:
        field=m.group(1).lower()
        if field in FL_FIELD_MAP:
            key=FL_FIELD_MAP[field]
            return ('chem',key,entry.get('amount_mb') if entry.get('amount_mb') is not None else entry.get('amount'))
        return ('excluded',field,entry.get('amount_mb'))
    # MT.<mat>.fluid/liquid/gas form (ref carries the expr) takes precedence over molten.* fname
    mm=re.search(r'MT\.((?:\w+\.)?\w+)\.(fluid|liquid|gas|plasma)\(',ref)
    if mm:
        mat=mm.group(1); kind=mm.group(2)
        raw=parse_amt_expr(entry.get('amount_expr'))
        if mat in MOLTEN_GROUPS and kind in ('fluid','liquid'):
            amb=(raw*144//UNIT) if raw is not None else entry.get('amount_mb')
            return ('molten',canon(mat),amb)
        key=MT_FLUID_KEY.get(mat)
        if key:
            amb=(raw*1000//UNIT) if raw is not None else entry.get('amount_mb')
            return ('chem',key,amb)
        return ('excluded',mat.lower(),(raw*1000//UNIT) if raw is not None else entry.get('amount_mb'))
    if fname and str(fname).startswith('liquid.'):
        g=fluid_group_name('molten.'+str(fname)[7:])
        if g in MOLTEN_GROUPS:
            return ('molten',g,entry.get('amount_mb') if entry.get('amount_mb') is not None else entry.get('amount'))
    if fname and str(fname).startswith('molten.'):
        g=fluid_group_name(fname)
        if g in MOLTEN_GROUPS:
            amb=entry.get('amount_mb') if entry.get('amount_mb') is not None else entry.get('amount')
            if amb is None:
                raw=parse_amt_expr(entry.get('amount_expr'))
                amb=(raw*144//UNIT) if raw is not None else None
            return ('molten',g,amb)
        return ('excluded',str(fname),entry.get('amount_mb'))
    # MT fluid form: ref contains .fluid/.liquid/.gas(
    mm=re.search(r'MT\.((?:\w+\.)?\w+)\.(fluid|liquid|gas|plasma)\(',ref)
    if mm:
        mat=mm.group(1); kind=mm.group(2)
        raw=parse_amt_expr(entry.get('amount_expr'))
        if mat in MOLTEN_GROUPS and kind in ('fluid','liquid'):
            amb=(raw*144//UNIT) if raw is not None else None
            return ('molten',canon(mat),amb)
        key=MT_FLUID_KEY.get(mat)
        if key:
            amb=(raw*1000//UNIT) if raw is not None else None
            return ('chem',key,amb)
        return ('excluded',mat.lower(),amb if raw is None else raw*1000//UNIT)
    if fname:
        # literal names from techA parser (molten handled above; others unresolved refs mostly)
        s=str(fname).lower().replace(' ','').replace('_','')
        if s in CHEM_FLUIDS: return ('chem',s,entry.get('amount_mb') if entry.get('amount_mb') is not None else entry.get('amount'))
        if 'FL.' in s:
            field=s.split('.')[1].split('.')[0] if '.' in s else s
            if field in FL_FIELD_MAP: return ('chem',FL_FIELD_MAP[field],entry.get('amount_mb'))
        return ('excluded',s,entry.get('amount_mb'))
    if entry.get('material'):
        # MT fluid entry without ref kind info: treat by material
        mat=entry['material']
        if mat in MOLTEN_GROUPS:
            raw=parse_amt_expr(entry.get('amount_expr'))
            amb=(raw*144//UNIT) if raw is not None else entry.get('amount_mb')
            return ('molten',canon(mat),amb)
        key=MT_FLUID_KEY.get(mat)
        if key:
            raw=parse_amt_expr(entry.get('amount_expr'))
            amb=(raw*1000//UNIT) if raw is not None else entry.get('amount_mb')
            return ('chem',key,amb)
    return ('unresolved',ref[:60] or '?',entry.get('amount_mb') if entry.get('amount_mb') is not None else entry.get('amount'))

stats=collections.Counter(); new_items={}; recipes_new=[]
def ensure_comp(ref):
    if ref in COMP_ITEMS:
        key,ru,en,fname,wt,price,vis,cat=COMP_ITEMS[ref]
        if key not in BASE_ITEMS and key not in new_items:
            new_items[key]={'key':key,'file':f'Assets/_Project/Resources/Items/{fname}','itemName':ru,'enGloss':en,'itemType':'Tech','itemTypeId':7,'maxStack':20,'weightKg':wt,'basePrice':price,'visual':vis,'reuse_existing':None,'component_ref':ref}
        return key
    const=ref[3:] if ref.startswith('IL.') else ref
    key='gt_comp_'+re.sub(r'[^a-z0-9]+','_',const.lower()).strip('_')
    if key in BASE_ITEMS or key in new_items: return key
    pascal=''.join(w.capitalize() for w in re.split(r'[^A-Za-z0-9]+',const) if w)
    new_items[key]={'key':key,'file':f'Assets/_Project/Resources/Items/Item_Tech_{pascal}.asset','itemName':const.replace('_',' '),'enGloss':const.replace('_',' '),'itemType':'Tech','itemTypeId':7,'maxStack':20,'weightKg':1.0,'basePrice':120,'visual':'PF_Item_Device','reuse_existing':None,'component_ref':ref}
    return key
def ensure_fluid_item(key):
    ikey=f'gt_fluid_{key}'
    if ikey in BASE_ITEMS or ikey in new_items: return ikey
    # reuse existing sulfuric acid asset
    if key=='sulfuricacid':
        new_items[ikey]={'key':ikey,'file':'Assets/_Project/Resources/Items/Item_Resources_Sulfuric_Acid.asset','itemName':'Серная кислота (бутыль 1000 мл)','enGloss':'Sulfuric Acid Bottle 1000ml','itemType':'Resources','itemTypeId':0,'maxStack':50,'weightKg':1.0,'basePrice':80,'visual':'PF_Item_Bottle','reuse_existing':'Assets/_Project/Resources/Items/Item_Resources_Sulfuric_Acid.asset','prefix':'fluid','material':key,'reuse_note':'existing bulk asset reused as bottle item (stack50 in asset vs bottle rule stack10 for others)'}
        return ikey
    ru,en,pascal,price,isgas=CHEM_FLUIDS[key]
    new_items[ikey]={'key':ikey,'file':f'Assets/_Project/Resources/Items/Item_Tech_Bottle_{pascal}.asset','itemName':f'{ru} (бутыль 1000 мл)','enGloss':f'{en} Bottle 1000ml','itemType':'Tech','itemTypeId':7,'maxStack':10,'weightKg':0.3 if isgas else 1.0,'basePrice':price,'visual':'PF_Item_Bottle','reuse_existing':None,'prefix':'fluid','material':key}
    return ikey
def ensure_pair(prefix,matq):
    matq=canon(matq); key=f"gt_{prefix.lower()}_{matq.lower()}"
    if key in BASE_ITEMS or key in new_items: return key
    if prefix not in FORMS or matq not in METALS: return None
    adj,mat_en,dens,ingot_price=METALS[matq]
    form_ru,form_en,mult,vis=FORMS[prefix]
    pfx_amt=PREF.get(prefix,{}).get('m_amount_stats') or UNIT
    wt=round(0.7*dens*(pfx_amt/UNIT),3)
    if wt<0.01: wt=0.01
    typ='Tech' if prefix in ('wireFine','wireGt01','wireGt02','cableGt01') else 'Resources'
    reuse=REUSE.get((prefix,matq))
    new_items[key]={'key':key,'file':(reuse or f"Assets/_Project/Resources/Items/Item_{'Tech' if typ=='Tech' else 'Resources'}_{form_pascal(prefix)}{mat_pascal(matq)}.asset"),
        'itemName':f"{adj} {form_ru}",'enGloss':f'{form_en} {mat_en}','itemType':typ,'itemTypeId':7 if typ=='Tech' else 0,
        'maxStack':50 if typ=='Resources' else 20,'weightKg':wt,'basePrice':max(1,round(ingot_price*mult)),'visual':vis,'reuse_existing':reuse,'prefix':prefix,'material':matq,'questionable':matq in ACCEPTED_Q}
    return key
def ensure_comp(ref):
    if ref in COMP_ITEMS:
        key,ru,en,fname,wt,price,vis,cat=COMP_ITEMS[ref]
        if key not in BASE_ITEMS and key not in new_items:
            new_items[key]={'key':key,'file':f'Assets/_Project/Resources/Items/{fname}','itemName':ru,'enGloss':en,'itemType':'Tech','itemTypeId':7,'maxStack':20,'weightKg':wt,'basePrice':price,'visual':vis,'reuse_existing':None,'component_ref':ref}
        return key
    return None
def ceil_div(a,b): return -(-int(a)//b)
def round_half_up_div(a,b): return int(math.floor(a/b+0.5)) if a else 0
def solid_qty(e,itemkey,solid_orig):
    amt=e.get('amount')
    if isinstance(amt,(int,float)) and amt>=100000:
        solid_orig[itemkey]=amt
        return max(1,int(math.floor(amt/UNIT+0.5)))
    return int(amt or 1)
def convert_entries(entries,is_input):
    """return (spec_entries, fluid_originals{}, solid_originals{}) or None if excluded/unresolved"""
    out=[]; orig={}; solid_orig={}
    for e in entries:
        if e.get('kind')=='item':
            if e.get('prefix') and e.get('material'):
                matq=canon(e['material'])
                if matq not in PASS_SOLID and e['material'] not in PASS_SOLID:
                    return None
                k=ensure_pair(e['prefix'],e['material'])
                if not k: return None
                out.append({'item':k,'qty':solid_qty(e,k,solid_orig)})
            elif e.get('prefix') and e.get('material_any'):
                pm=any_primary(e['material_any'])
                if canon(pm) not in PASS_SOLID: return None
                k=ensure_pair(e['prefix'],pm)
                if not k: return None
                out.append({'item':k,'qty':solid_qty(e,k,solid_orig)})
            elif e.get('ref'):
                # IL refs / catalysts: drop from inputs (recorded in tools by caller for amount0), keep IL comp if known
                if e['ref'].startswith('IL.'):
                    k=ensure_comp(e['ref'])
                    if k: out.append({'item':k,'qty':int(e.get('amount') or 1)})
                    else: return None
                else:
                    return None
            else: return None
        elif e.get('kind')=='fluid':
            kind,key,amb=chem_fluid_of(e)
            if kind=='excluded': stats[f'excluded_fluid_{key}']+=1; return None
            if kind=='unresolved': stats['unresolved_fluid']+=1; return None
            if amb is None: stats['fluid_amount_unresolved']+=1; return None
            orig[key]=orig.get(key,0)+amb
            if kind=='molten':
                ikey=f'gt_fluid_molten_{key.lower()}'
                if ikey not in BASE_ITEMS and ikey not in new_items:
                    # carrier should exist from batch3 (gt03 base); if missing create like batch3
                    adj,mat_en,dens,ingot_price=METALS.get(key,('','','1.0',50))
                    new_items[ikey]={'key':ikey,'file':f'Assets/_Project/Resources/Items/Item_Tech_FluidMolten{mat_pascal(key)}.asset','itemName':f'Тигель: расплав {mat_en} (144 мл)','enGloss':f'Molten {mat_en} Carrier 144ml','itemType':'Tech','itemTypeId':7,'maxStack':5,'weightKg':1.2,'basePrice':round(ingot_price*1.5),'visual':'PF_Item_Can','reuse_existing':None,'material':key,'prefix':'fluid_molten'}
                qty=max(1,ceil_div(amb,144)) if is_input else max(1,round_half_up_div(amb,144))
                out.append({'item':ikey,'qty':qty,'amount_mb_original':amb})
            else:
                ikey=ensure_fluid_item(key)
                qty=max(1,ceil_div(amb,1000)) if is_input else max(1,round_half_up_div(amb,1000))
                out.append({'item':ikey,'qty':qty,'amount_mb_original':amb})
    return out,orig,solid_orig

def process_rec(r,src_label):
    mf=r.get('map_field') or r.get('field')
    if mf=='Canner': stats['excluded_canner']+=1; return
    ins_all=list(r.get('inputs') or [])+list(r.get('fluid_inputs') or [])
    outs_all=list(r.get('outputs') or [])+list(r.get('fluid_outputs') or [])
    # tool/catalyst entries amount0 -> tools
    tools=[]
    for e in ins_all:
        if e.get('kind')=='item' and e.get('amount')==0 and e.get('ref'):
            tools.append({'tool':e['ref'],'count':1})
    ins_all=[e for e in ins_all if not (e.get('kind')=='item' and e.get('amount')==0)]
    cin=convert_entries(ins_all,True)
    if cin is None: return
    cout=convert_entries(outs_all,False)
    if cout is None: return
    inputs,orig_in,solid_in=cin; outputs,orig_out,solid_out=cout
    if not outputs: stats['no_item_output']+=1; return
    # dedup vs base + already emitted (by inputs/outputs item tuples)
    recipes_new.append({'src':src_label,'rec':r,'inputs':inputs,'outputs':outputs,'tools':tools,'orig_in':orig_in,'orig_out':orig_out,'orig_solid_in':solid_in,'orig_solid_out':solid_out,'map_field':mf})
for r in chem_raw: process_rec(r,'Chem')
for r in techA:
    if r.get('map_field') in ('Mixer','Bath','Distillery','Autoclave','Electrolyzer','Roasting','Calciner','Coagulator','CrystallisationCrucible','Drying','Injector','Polarizer','Centrifuge','Freezer','SteamCracking','CatalyticCracking','DistillationTower','CryoDistillationTower','HeatMixer','BurnMixer','CryoMixer','Pyrolyse','Canner'):
        process_rec(r,'techA')
print('candidates:',len(recipes_new),dict(stats))
json.dump({'stats':dict(stats)},open(OUT/'spec04_stage1_stats.json','w',encoding='utf-8'),indent=1)
json.dump(recipes_new,open(OUT/'spec04_stage1.json','w',encoding='utf-8'),ensure_ascii=False)
print('stage1 saved')

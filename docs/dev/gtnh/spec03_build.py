import pathlib, json, collections, re, math
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
CAT=ROOT/'catalog'; OUT=ROOT/'spec03'
# reuse spec01 naming/dicts via exec of spec01_build (also loads AB/B2/mats/prefs)
exec(open(ROOT/'spec01/spec01_build.py',encoding='utf-8').read())
print('\n===== SPEC03 =====')
gt02=json.loads(pathlib.Path(r'C:\Projects\ProjectC_client\docs\dev\gtnh\gt02_spec.json').read_text(encoding='utf-8'))
print('base gt02 items',len(gt02['items']),'recipes',len(gt02['recipes']))
BASE_ITEMS={i['key']:i for i in gt02['items']}
BASE_RIDS=set(r['recipeId'] for r in gt02['recipes'])
techA=[json.loads(l) for l in (CAT/'techA.jsonl').read_text(encoding='utf-8').splitlines() if l.strip()]
METALS.update({'W':('Вольфрамовый','Tungsten',2.45,150),'Ag':('Серебряный','Silver',1.33,120),'Au':('Золотой','Gold',2.45,160),
 'Cupronickel':('Медно-никелевый','Cupronickel',1.12,100),'Graphite':('Графитовый','Graphite',0.28,35),
 'SolderingAlloy':('Припойный','Soldering Alloy',1.1,65),'TinAlloy':('Оловянный сплав','Tin Alloy',0.95,45)})
FORMS.update({'plateDense':('плотная пластина','Dense Plate',9.0,'NEW:PF_Item_Plate'),
 'wireGt02':('кабель 2×','Wire 2x',2.2,'NEW:PF_Item_CableCoil'),'nugget':('самородок','Nugget',0.15,'PF_Item_Crystal'),
 'blockRaw':('блок руды','Raw Block',9.0,'PF_Item_Ore'),'gem':('самоцвет','Gem',1.2,'PF_Item_Crystal'),
 'plateGem':('пластина самоцвета','Gem Plate',1.0,'NEW:PF_Item_Plate'),'lens':('линза','Lens',1.5,'NEW:PF_Item_Lens')})
_orig_mp=mat_pascal
_MP_EXTRA={'Cupronickel':'Cupronickel','Graphite':'Graphite','SolderingAlloy':'SolderingAlloy','TinAlloy':'TinAlloy','W':'Tungsten','Ag':'Silver','Au':'Gold'}
def mat_pascal(m):
    return _MP_EXTRA.get(m) or _orig_mp(m)
ACCEPTED_Q={'SteelGalvanized','IronMagnetic','SteelMagnetic','TinAlloy','BatteryAlloy'}
REAL_CANON=set(canon(m['qualified']) for m in mats if m['status']=='real')
NEUTRAL_CANON=set(canon(m['qualified']) for m in mats if m['status']=='neutral_real')
PASS_SET=REAL_CANON|ACCEPTED_Q|NEUTRAL_CANON
def fluid_group(fname):
    if not fname: return None
    s=str(fname).lower().replace(' ','').replace('_','')
    if not s.startswith('molten.'): return None
    suf=s[7:]
    mp={'fe':'Fe','iron':'Fe','wroughtiron':'WroughtIron','cu':'Cu','copper':'Cu','annealedcopper':'AnnealedCopper','sn':'Sn','tin':'Sn','zn':'Zn','zinc':'Zn','al':'Al','aluminium':'Al','pb':'Pb','lead':'Pb','ni':'Ni','nickel':'Ni','cr':'Cr','chromium':'Cr','mn':'Mn','manganese':'Mn','w':'W','tungsten':'W','ag':'Ag','silver':'Ag','au':'Au','gold':'Au','si':'Si','silicon':'Si','c':'C','carbon':'C','steel':'Steel','stainlesssteel':'StainlessSteel','bronze':'Bronze','brass':'Brass','constantan':'Constantan','solderingalloy':'SolderingAlloy','cupronickel':'Cupronickel'}
    return mp.get(suf)
def fluid_entries(r):
    fi=list(r.get('fluid_inputs') or [])+[e for e in r.get('inputs',[]) if e.get('kind')=='fluid']
    fo=list(r.get('fluid_outputs') or [])+[e for e in r.get('outputs',[]) if e.get('kind')=='fluid']
    return fi,fo
def item_entries(r):
    ii=[e for e in r.get('inputs',[]) if e.get('kind')=='item']
    oo=[e for e in r.get('outputs',[]) if e.get('kind')=='item']
    return ii,oo
stats=collections.Counter()
# carrier groups present in catalogs
groups_present=set()
for recs in (AB,B2,techA):
    for r in recs:
        fi,fo=fluid_entries(r)
        for e in fi+fo:
            g=fluid_group(e.get('fluid_name'))
            if g: groups_present.add(g)
print('molten groups present:',sorted(groups_present))
CARRIER_GROUPS=['Fe','WroughtIron','Cu','AnnealedCopper','Sn','Zn','Al','Pb','Ni','Cr','Mn','W','Ag','Au','Si','C','Steel','StainlessSteel','Bronze','Brass','Constantan','SolderingAlloy']
new_items={}
def carrier_key(g): return f'gt_fluid_molten_{g.lower()}'
def add_carrier(g):
    key=carrier_key(g)
    if key in BASE_ITEMS or key in new_items: return key
    adj,mat_en,dens,ingot_price=METALS.get(g,('','','1.0',50))
    new_items[key]={'key':key,'file':f'Assets/_Project/Resources/Items/Item_Tech_FluidMolten{mat_pascal(g)}.asset',
        'itemName':f'Тигель: расплав {mat_en} (144 мл)','enGloss':f'Molten {mat_en} Carrier 144ml','itemType':'Tech','itemTypeId':7,
        'maxStack':5,'weightKg':1.2,'basePrice':round(ingot_price*1.5),'visual':'PF_Item_Can','reuse_existing':None,
        'material':g,'prefix':'fluid_molten','stock_no_casting':False}
    return key
for g in CARRIER_GROUPS:
    if g in groups_present: add_carrier(g)
print('carriers created:',sorted(new_items.keys()))
# solder 72mL carriers (pilot pattern gt_solder_carrier_pb exists in base)
for g,lab in [('Sn','Sn'),('SolderingAlloy','SolderingAlloy')]:
    key=f'gt_solder_carrier_{g.lower()}'
    if key not in BASE_ITEMS and key not in new_items:
        adj,mat_en,dens,ingot_price=METALS[g]
        new_items[key]={'key':key,'file':f'Assets/_Project/Resources/Items/Item_Tech_SolderCarrier{mat_pascal(g)}.asset',
            'itemName':f'Носитель припоя {mat_en} (72 мл)','enGloss':f'Solder Carrier {mat_en} 72ml','itemType':'Tech','itemTypeId':7,
            'maxStack':5,'weightKg':1.0,'basePrice':round(ingot_price*0.75),'visual':'PF_Item_Can','reuse_existing':None,'material':g,'prefix':'solder_carrier'}
recipes_new=[]
seq=collections.Counter()
used_rids=set(BASE_RIDS)
def emit(station,rid_slug,inputs,outputs,tools,eu,dur,fluid_class,depth,form,out_key,cat_ref,notes='',manual=False):
    rid=f"recipe_gt_{station.lower()}_{rid_slug}"
    base=rid; n=2
    while rid in used_rids:
        rid=f"{base}_{n}"; n+=1
    used_rids.add(rid)
    if len(rid.encode())>61: rid=rid[:61]
    eu_total=(eu*dur if isinstance(eu,(int,float)) and isinstance(dur,(int,float)) else None)
    # INT
    if out_key in AS_OVERRIDE: int_tier=AS_OVERRIDE[out_key]
    elif out_key and 'circuit' in out_key:
        int_tier={'basic':1,'good':2,'advanced':3,'elite':4,'master':4,'ultimate':5}.get(out_key.rsplit('_',1)[-1],2)
    elif out_key and any(x in out_key for x in ('motor','piston','conveyor','robot','emitter','sensor','battery','pump')): int_tier=2
    else: int_tier=recal_int(depth,form,eu_total,fluid_class)
    secs=craft_seconds(int_tier,dur,manual)
    cat='Module' if form>=2 or (out_key or '').startswith('gt_comp') or (out_key or '').startswith('gt_fluid') else 'Material'
    if (out_key or '').startswith('gt_fluid'): cat='Material'
    rec={'recipeId':rid,'station':station,'inputs':inputs,'outputs':outputs,'tools':tools,'eu_t':eu,'duration_ticks':dur,'eu_total':eu_total,
         'fluid_class':fluid_class,'int':int_tier,'craftSeconds':secs,'customIntXp':xp_for(int_tier),'category':cat,'knowledge':None,
         'catalog_ref':cat_ref,'byproduct_unresolved':False,'notes':notes}
    recipes_new.append(rec)
    return rec
def key_of_entry(e):
    if e.get('ref') and e['ref'].startswith('IL.'):
        comp=COMP_ITEMS.get(e['ref'])
        return comp[0] if comp else None
    if e.get('prefix') and e.get('material'):
        return f"gt_{e['prefix'].lower()}_{canon(e['material']).lower()}"
    if e.get('prefix') and e.get('material_any'):
        return f"gt_{e['prefix'].lower()}_{any_primary(e['material_any']).lower()}"
    return None
def register_pair(prefix,matq):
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
        'maxStack':50 if typ=='Resources' else 20,'weightKg':wt,'basePrice':max(1,round(ingot_price*mult)),'visual':vis,'reuse_existing':reuse,'prefix':prefix,'material':matq,
        'questionable':matq in ACCEPTED_Q}
    return key
def register_comp(ref):
    if ref in COMP_ITEMS:
        key,ru,en,fname,wt,price,vis,cat=COMP_ITEMS[ref]
        if key not in BASE_ITEMS and key not in new_items:
            new_items[key]={'key':key,'file':f'Assets/_Project/Resources/Items/{fname}','itemName':ru,'enGloss':en,'itemType':'Tech','itemTypeId':7,'maxStack':20,'weightKg':wt,'basePrice':price,'visual':vis,'reuse_existing':None,'component_ref':ref}
        return key
    # generic IL const comp item
    const=ref[3:] if ref.startswith('IL.') else ref
    key='gt_comp_'+re.sub(r'[^a-z0-9]+','_',const.lower()).strip('_')
    if key in BASE_ITEMS or key in new_items: return key
    pascal=''.join(w.capitalize() for w in re.split(r'[^A-Za-z0-9]+',const) if w)
    new_items[key]={'key':key,'file':f'Assets/_Project/Resources/Items/Item_Tech_{pascal}.asset','itemName':const.replace('_',' '),'enGloss':const.replace('_',' '),'itemType':'Tech','itemTypeId':7,'maxStack':20,'weightKg':1.0,'basePrice':120,'visual':'PF_Item_Device','reuse_existing':None,'component_ref':ref}
    return key

# (a) Recycling solid -> carrier (AB Smelter/Melter fluid-out recipes)
for r in AB:
    if r.get('map_field') not in ('Smelter','Melter'): continue
    fi,fo=fluid_entries(r)
    if not fo: continue
    ii,oo=item_entries(r)
    if oo: continue  # pure fluid-out recycling only here
    fe=fo[0]; g=fluid_group(fe.get('fluid_name'))
    if not g or g not in CARRIER_GROUPS: stats['recycling_group_skip']+=1; continue
    amb=fe.get('amount_mb')
    if amb is None or amb%144!=0:
        stats['recycling_notdiv144_deferred']+=1; continue
    qty=int(amb//144)
    # input item key must exist (base or derivable pair in FORMS)
    if len(ii)!=1: stats['recycling_input_arity']+=1; continue
    e=ii[0]
    if e.get('prefix') and e.get('material'):
        ikey=register_pair(e['prefix'],e['material'])
    elif e.get('prefix') and e.get('material_any'):
        ikey=register_pair(e['prefix'],any_primary(e['material_any']))
    else: ikey=None
    if not ikey or (ikey not in BASE_ITEMS and ikey not in new_items):
        stats['recycling_input_item_missing']+=1; continue
    ckey=add_carrier(g) if g!='WroughtIron' else add_carrier('WroughtIron')
    if g=='Fe': ckey=carrier_key('Fe')
    emit('SM',f"melt_{g.lower()}_{e.get('prefix','x').lower()}_{seq['melt']+1}",
         [{'item':ikey,'qty':int(e.get('amount') or 1)}],[{'item':ckey,'qty':qty,'chance':10000}],[],
         16,None,'F2',2,0,ckey,f"{r.get('id')} {r.get('template_source')} RecyclingProcessing",
         notes=f"amount_mb={amb} -> carriers x{qty}; duration formula unresolved in catalog",manual=False)
    seq['melt']+=1
print('after recycling:',len(recipes_new),dict(stats))
json.dump({'stats':dict(stats),'carriers':sorted(new_items.keys())},open(OUT/'spec03_stage1_stats.json','w',encoding='utf-8'),indent=1)
json.dump({'new_items_stage1':new_items,'recipes_stage1':recipes_new},open(OUT/'spec03_stage1.json','w',encoding='utf-8'),ensure_ascii=False)
print('stage1 saved')

import pathlib, re, json, collections, csv, math
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
OUT=ROOT/'catalog'
SUB=ROOT/'decompiled-subset'
D2=ROOT/'decompiled2/gregapi/data'
UNIT=648648000
def units(a,b,c,up=True):
    if a is None or c is None: return None
    v=a*c/b
    return int(math.ceil(v)) if up else int(math.floor(v))
def bindstack(x):
    if x is None: return None
    return max(1,min(64,int(x)))

mats=json.loads((OUT/'mats.json').read_text(encoding='utf-8'))['materials']
MAT={m['qualified']:m for m in mats}
prefixes=json.loads((OUT/'prefixes.json').read_text(encoding='utf-8'))['prefixes']
PREF={p['field']:p for p in prefixes}
pairs_data=json.loads((OUT/'pairs_loaderitemdata.json').read_text(encoding='utf-8'))
LID_PAIRS=set((p['prefix'],p['material']) for p in pairs_data['pairs'])
rm_rows=list(csv.DictReader(open(ROOT/'rm_maps.csv',encoding='utf-8')))
MAPINFO={}
for r in rm_rows:
    inn,outt,minf=int(r['inFluids'] or 0),int(r['outFluids'] or 0),int(r['minInFluids'] or 0)
    fc='F0' if inn==0 and outt==0 else ('F2' if minf>=1 else 'F1')
    if r['field'] in ('Canner','Replicator'): fc='F3'
    MAPINFO[r['field']]={'internal':r['internal'],'local':r['local'],'fluid_class':fc}
def mapinfo(f): return MAPINFO.get(f,{'internal':f'gt.recipe.{f.lower()}','local':f,'fluid_class':'F1'})

REAL_Q=[m for m in mats if m['status'] in ('real','questionable')]
PILOT_MATS=[m['qualified'] for m in REAL_Q]
ELEMENT_ALIAS={'Iron':'Fe','Copper':'Cu','AnnealedCopper':'Cu','Aluminium':'Al','Aluminum':'Al','Nickel':'Ni','Chromium':'Cr','Manganese':'Mn','Lead':'Pb','Silver':'Ag','Gold':'Au','Tin':'Sn','Zinc':'Zn','Tungsten':'W','Silicon':'Si','Carbon':'C','Platinum':'Pt','Iridium':'Ir','Rhodium':'Rh'}
def canon(m): return ELEMENT_ALIAS.get(m,m) if m else m
def norm_mat(ref,ns='MT'):
    if not ref: return None
    ref=ref.strip()
    ref=re.sub(r'^MT\.','',ref)
    if ref in MAT: return ref
    if '.' not in ref and f'{ns}.{ref}' in MAT: return f'{ns}.{ref}'
    return ref

# ---------- MT targets/stats ----------
targets={}  # qual -> dict targetKind -> (mat,amount)
stats_extra={}
for fn in ['MT.java','MT$TECH.java','MT$STONES.java','MT$WOODS.java','MT$OREMATS.java','MT$UNUSED.java']:
    ns='MT' if fn=='MT.java' else fn.split('$')[1].replace('.java','')
    path=D2/fn
    if not path.exists(): continue
    for line in path.read_text(errors='ignore').splitlines():
        # assignment start (possibly chained A = B = MT...)
        am=re.match(r'\s*(\w+(?:\s*=\s*\w+)*)\s*=\s*(MT\.[\w.]+\(|[\w.]+;?\s*$)',line)
        fields=[]
        if am and ('MT.' in line or re.fullmatch(r'[\w.]+;?',am.group(2).strip())):
            fields=[x.strip() for x in am.group(1).split('=')]
        elif '.setSmelting(' in line or '.qual(' in line:
            continue
        if not fields: continue
        for field in fields:
            qual=field if field in MAT else (f'{ns}.{field}' if f'{ns}.{field}' in MAT else field)
            e=stats_extra.setdefault(qual,{})
            for kind in ['Smelting','Pulver','Forging','Crushing','Generifying','Solidifying','Cutting','Working','Bending','Compressing','Burning','Smashing']:
                for mm in re.finditer(r'\.set'+kind+r'\((MT\.[\w.]+|[\w.]+),\s*(0x[0-9A-Fa-f]+|\d+)L\)',line):
                    amt=int(mm.group(2),16) if mm.group(2).startswith('0x') else int(mm.group(2))
                    tq=norm_mat(mm.group(1),ns)
                    e.setdefault('targets',{})[kind.lower()]=(tq,amt)
            qm=re.findall(r'\.qual\(([^)]*)\)',line)
            if qm:
                args=[a.strip() for a in qm[-1].split(',')]
                try:
                    if len(args)>=4: e['quality']=int(float(args[3].rstrip('L')))
                    elif len(args)==3: e['quality']=int(float(args[2].rstrip('L')))
                    elif len(args)==1: e['quality']=int(float(args[0].rstrip('L')))
                except Exception: pass
            hm=re.search(r'\.heat\((\d+)L',line)
            if hm: e['melting']=int(hm.group(1))
            om=re.search(r'setOreMultiplier\((\d+)\)',line)
            if om: e['ore_mult']=int(om.group(1))
            opm=re.search(r'OreProcessingMultiplier\((\d+)\)',line)
            if opm: e['oreproc_mult']=int(opm.group(1))
            st=re.search(r'\.(steal|stealStatsElement|stealLooks)\((MT\.[\w.]+|[\w.]+)\)',line)
            if st: e['steal_'+st.group(1)]=norm_mat(st.group(2),ns)
            # components setMcfg/uumMcfg/setAloy/uumAloy
            for cm in re.finditer(r'\.(setMcfg|uumMcfg|setAloy|uumAloy)\((\d+)L,\s*(.*?)\)\.(?:set|uum|heat|qual|steal|aspects|put|\w+\()',line+')'):
                pass
            # simpler: find all such calls with balanced-ish capture up to ').' following pairs pattern
            for cm in re.finditer(r'\.(setMcfg|uumMcfg|setAloy|uumAloy)\((\d+)L((?:,\s*(?:MT\.[\w.]+|[\w.]+),\s*(?:0x[0-9A-Fa-f]+|\d+)L)+)\)',line):
                comps=[]
                for pm in re.finditer(r'(?:MT\.((?:\w+\.)?\w+)|(?<![\w.])(\w+(?:\.\w+)?)),\s*(0x[0-9A-Fa-f]+|\d+)L',cm.group(3)):
                    mq=pm.group(1) or pm.group(2)
                    amt=int(pm.group(3),16) if pm.group(3).startswith('0x') else int(pm.group(3))
                    comps.append((norm_mat(mq,ns),amt))
                if comps: e['components']={'divider':int(cm.group(2)),'parts':comps,'kind':cm.group(1)}
            ob=re.search(r'\.ores\(([^)]*)\)',line)
            if ob:
                e['byproducts']=[norm_mat(x,ns) for x in re.findall(r'(?:MT\.)?((?:\w+\.)?\w+)',ob.group(1))]
print('MT parsed materials with targets/stats:',len(stats_extra))
print(' with components:',sum(1 for v in stats_extra.values() if 'components' in v))
def get_extra(q):
    return stats_extra.get(q,{})
def target_of(q,kind):
    e=get_extra(q)
    t=e.get('targets',{}).get(kind.lower())
    if t: return t
    return (q,UNIT)  # OreDictMaterial ctor defaults: self x 648648000
def quality_of(q,seen=None):
    e=get_extra(q)
    if 'quality' in e: return e['quality']
    seen=seen or set()
    if q in seen: return 0
    seen.add(q)
    for src in ('steal_stealStatsElement','steal_steal','steal_stealLooks'):
        t=e.get(src)
        if t and t in MAT:
            v=quality_of(t,seen)
            if v is not None: return v
    return 0
def melting_of(q,seen=None):
    e=get_extra(q)
    if 'melting' in e: return e['melting']
    seen=seen or set()
    if q in seen: return None
    seen.add(q)
    for src in ('steal_stealStatsElement','steal_steal'):
        t=e.get(src)
        if t and t in MAT:
            v=melting_of(t,seen)
            if v is not None: return v
    return None

# factory implied tags
mt_text=(D2/'MT.java').read_text(errors='ignore')
factories={}
for m in re.finditer(r'static OreDictMaterial (\w+)\(',mt_text):
    name=m.group(1); brace=mt_text.index('{',m.end())
    depth=0;end=None
    for i in range(brace,len(mt_text)):
        if mt_text[i]=='{': depth+=1
        elif mt_text[i]=='}':
            depth-=1
            if depth==0: end=i;break
    if end is None: continue
    body=mt_text[brace:end]
    factories[name]={'tags':set(re.findall(r'TD\.(\w+\.\w+)',body)),'calls':[c for c in re.findall(r'MT\.(\w+)\(',body) if c!=name]}
def factory_tags(name,depth=0):
    if name not in factories or depth>8: return set()
    out=set(factories[name]['tags'])
    for c in factories[name]['calls']: out|=factory_tags(c,depth+1)
    return out
EFF_TAGS={}
for m in mats:
    q=m['qualified']; tags=set(m.get('tags') or [])
    fac=m.get('factory')
    if fac: tags|=factory_tags(fac)
    e=get_extra(q)
    if 'targets' in e and 'smelting' in e['targets']: tags.add('Processing.MELTING')
    st=e.get('steal_steal')
    EFF_TAGS[q]=tags
# steal tags one hop after
for m in mats:
    q=m['qualified']; e=get_extra(q)
    st=e.get('steal_steal')
    if st and st in EFF_TAGS: EFF_TAGS[q]|=EFF_TAGS[st]
# expand TD.ItemGenerator.G_* group arrays (varargs put() expands them at runtime)
tdig=(ROOT/'decompiled2/gregapi/data/TD$ItemGenerator.java').read_text(errors='ignore')
GMAP={}
for gm in re.finditer(r'(G_\w+) = new TagData\[\]\{([^}]*)\}',tdig):
    members=[]
    for tok in gm.group(2).split(','):
        tok=tok.strip()
        mm=re.fullmatch(r'TD\.(\w+\.\w+)',tok)
        if mm: members.append(mm.group(1)); continue
        if re.fullmatch(r'[A-Z_0-9]+',tok): members.append('ItemGenerator.'+tok)
    GMAP[gm.group(1)]=members
for q in EFF_TAGS:
    changed=True
    while changed:
        changed=False
        for t in list(EFF_TAGS[q]):
            if t.startswith('ItemGenerator.G_'):
                gname=t.split('.',1)[1]
                for mem in GMAP.get(gname,[]):
                    if mem not in EFF_TAGS[q]: EFF_TAGS[q].add(mem); changed=True
for q in ['Fe','Cu','Steel','Sn','Bronze']:
    inter=sorted(EFF_TAGS.get(q,set()) & {'Processing.SMITHABLE','ItemGenerator.INGOTS','ItemGenerator.PLATES','ItemGenerator.ORES','ItemGenerator.PARTS','Processing.MELTING','Processing.EXTRUDER','Processing.FURNACE','Processing.MORTAR','ItemGenerator.STICKS','ItemGenerator.DUSTS'})
    print('EFF',q,inter,'quality',quality_of(q),'melt',melting_of(q))
print('factories parsed:',len(factories),'GMAP groups:',len(GMAP))

# ---------- OP conditions ----------
op_text=(D2/'OP.java').read_text(errors='ignore')
OP_COND={}
for line in op_text.splitlines():
    m=re.search(r'OreDictPrefix\s+(?:\[\]\s*)?(\w+)',line)
    if not m: continue
    cm=re.search(r'setCondition\(',line)
    if cm:
        start=line.index('(',cm.start()); depth=0;end=None
        for i in range(start,len(line)):
            if line[i]=='(': depth+=1
            elif line[i]==')':
                depth-=1
                if depth==0: end=i;break
        if end: OP_COND[m.group(1)]=line[start+1:end]
def split_top_commas(s):
    out=[];depth=0;cur='';instr=False
    for ch in s:
        if ch=='"': instr=not instr
        if not instr:
            if ch in '([{': depth+=1
            elif ch in ')]}': depth-=1
            elif ch==',' and depth==0: out.append(cur.strip());cur='';continue
        cur+=ch
    if cur.strip(): out.append(cur.strip())
    return out
def eval_tag_expr(expr,tags):
    """returns (bool, unresolved) for condition exprs over tags; used for OP conditions"""
    expr=expr.strip()
    expr=re.sub(r'^\(\s*ICondition[^)]*\)\s*','',expr); expr=re.sub(r'^\(ICondition<OreDictMaterial>\)\s*','',expr)
    expr=re.sub(r'^new ICondition\.','',expr)
    unres=False
    if expr.startswith('And(') or expr.startswith('Nor(') or expr.startswith('Or('):
        kind=expr.split('(')[0]
        inner=expr[len(kind)+1:]
        inner=re.sub(r'^new ICondition\[\]\{','',inner); inner=re.sub(r'^\{','',inner)
        if inner.endswith('})'): inner=inner[:-2]
        elif inner.endswith('}'): inner=inner[:-1]
        elif inner.endswith(')'): inner=inner[:-1]
        vals=[]
        for part in split_top_commas(inner):
            v,u=eval_tag_expr(part,tags); vals.append(v); unres=unres or u
        if kind=='And': return all(vals),unres
        if kind=='Nor': return (not any(vals)),unres
        return any(vals),unres
    m=re.fullmatch(r'TD\.(\w+\.\w+)(\.NOT)?',expr)
    if m:
        v=(m.group(1) in tags)
        return ((not v) if m.group(2) else v),False
    if re.fullmatch(r'OP\.\w+(?:\.\w+)?',expr):
        return True,True
    if 'OreDictMaterialCondition' in expr:
        return True,True
    return True,True

pair_source={}
for p in LID_PAIRS: pair_source[p]='loaderitemdata'
def pair_exists(prefix,matq):
    if (prefix,matq) in pair_source: return pair_source[(prefix,matq)]
    # generator via OP condition
    cond=OP_COND.get(prefix)
    if cond:
        if prefix=='plate':
            # GT: And[Or(ingot, gem.NOT), ItemGenerator.PLATES]
            plates_ok=any(t=='ItemGenerator.PLATES' for t in EFF_TAGS.get(matq,set()))
            ingot_ok=pair_exists('ingot',matq) in ('loaderitemdata','generator') if False else (( 'ingot',matq) in pair_source)
            # avoid recursion: check ingot via its own condition directly
            return None  # handled below in generator_pairs precompute
        v,u=eval_tag_expr(cond,EFF_TAGS.get(matq,set()))
        if v: return 'generator'
    return None
# precompute generator pairs for chain-relevant prefixes only (all prefixes x pilot mats is 460x42 fine)
GEN_PAIRS=set()
for p in PREF:
    if p in ('oreHee',): continue
    for mq in PILOT_MATS:
        cond=OP_COND.get(p)
        if not cond: continue
        if p=='plate':
            if 'ItemGenerator.PLATES' in EFF_TAGS.get(mq,set()):
                GEN_PAIRS.add((p,mq))
            continue
        v,u=eval_tag_expr(cond,EFF_TAGS.get(mq,set()))
        if v: GEN_PAIRS.add((p,mq))
for pr in GEN_PAIRS: pair_source.setdefault(pr,'generator')
# plate second pass: ingot pair exists (loader or generator)
for mq in PILOT_MATS:
    if ('plate',mq) not in pair_source and 'ItemGenerator.PLATES' in EFF_TAGS.get(mq,set()) and (('ingot',mq) in pair_source):
        pair_source[('plate',mq)]='generator'
def pair_src(prefix,matq):
    return pair_source.get((prefix,matq))

# ---------- condition evaluator for Mat conditions ----------
def eval_mat_condition(expr,matq):
    tags=EFF_TAGS.get(matq,set())
    expr=expr.strip()
    expr=re.sub(r'^\(\s*ICondition<OreDictMaterial>\)\s*','',expr); expr=re.sub(r'^\(ICondition\)\s*','',expr)
    if expr in ('TD.Atomic.ANTIMATTER.NOT','ICondition.TRUE'): return True,False
    if expr=='tEasyWorkable': return (('Processing.FURNACE' in tags) or ('Properties.SOFT' in tags)),False
    if expr=='tEasyWorkable.NOT': return (not (('Processing.FURNACE' in tags) or ('Properties.SOFT' in tags))),False
    if expr=='tEasyHeatable': return ('Processing.FURNACE' in tags),False
    if expr=='tEasyHeatable.NOT': return ('Processing.FURNACE' not in tags),False
    if expr in ('sExtruderSimple',):
        sub='new ICondition.And(new ICondition[]{TD.Atomic.ANTIMATTER.NOT, TD.Processing.EXTRUDER_SIMPLE, TD.Processing.EXTRUDER, OreDictMaterialCondition.fullforge()})'
        return eval_mat_condition(sub,matq)
    if expr in ('sExtruderNormal',):
        sub='new ICondition.And(new ICondition[]{TD.Atomic.ANTIMATTER.NOT, TD.Processing.EXTRUDER_SIMPLE.NOT, TD.Processing.EXTRUDER, OreDictMaterialCondition.fullforge()})'
        return eval_mat_condition(sub,matq)
    if expr.startswith('new ICondition.'):
        kind=re.match(r'new ICondition\.(\w+)\(',expr).group(1)
        inner=expr[expr.index('{')+1:expr.rindex('}')]
        vals=[];unres=False
        for part in split_top_commas(inner):
            v,u=eval_mat_condition(part,matq); vals.append(v); unres=unres or u
        if kind=='And': return all(vals),unres
        if kind=='Nor': return (not any(vals)),unres
        if kind=='Or': return any(vals),unres
        return True,True
    m=re.fullmatch(r'TD\.(\w+\.\w+)(\.NOT)?',expr)
    if m:
        v=(m.group(1) in tags); return ((not v) if m.group(2) else v),False
    m=re.fullmatch(r'MT\.((?:\w+\.)?\w+)(\.NOT)?',expr)
    if m:
        v=(matq==m.group(1) or matq.split('.')[-1]==m.group(1).split('.')[-1] and '.' not in m.group(1))
        return ((not v) if m.group(2) else v),False
    if 'selfforge()' in expr:
        t,_=target_of(matq,'forging'); return (t==matq),False
    if 'fullforge()' in expr:
        _,amt=target_of(matq,'forging'); return (amt>=UNIT),False
    if 'selfcrush()' in expr:
        t,_=target_of(matq,'crushing'); return (t==matq),False
    if 'fullpulver()' in expr:
        _,amt=target_of(matq,'pulver'); return (amt>=UNIT),False
    if 'OreDictMaterialCondition' in expr:
        return True,True
    if re.fullmatch(r'OP\.\w+(\.NOT)?',expr):
        return True,True
    if expr in ('null',''): return True,False
    return True,True

# ---------- fluid expr parse ----------
def parse_fluid_str(expr):
    """return (fluid_name, amount_or_None, material_units_flag)"""
    e=expr.strip(); e=re.sub(r'^\(FluidStack\)\s*','',e); e=re.sub(r'^\(\s*FluidStack\s*\)\s*','',e)
    if e in ('CS.NF','null','CS.ZL_FS'): return None
    m=re.search(r'FL\.(?:make_|make)\("([^"]+)",\s*(0x[0-9A-Fa-f]+|\d+)L\)',e)
    if m:
        amt=int(m.group(2),16) if m.group(2).startswith('0x') else int(m.group(2))
        return (m.group(1),amt,False)
    m=re.search(r'FL\.(\w+)\.(?:make_|make)\((0x[0-9A-Fa-f]+|\d+)L\)',e)
    if m:
        amt=int(m.group(2),16) if m.group(2).startswith('0x') else int(m.group(2))
        return (f'FL.{m.group(1)}',amt,False)
    m=re.search(r'MT\.((?:\w+\.)?\w+)\.(liquid|gas|plasma|fluid)\((0x[0-9A-Fa-f]+|\d+)L',e)
    if m:
        amt=int(m.group(3),16) if m.group(3).startswith('0x') else int(m.group(3))
        mm=MAT.get(m.group(1)); iname=(mm.get('internal') or m.group(1).split('.')[-1]).lower() if mm else m.group(1).split('.')[-1].lower()
        pre={'liquid':'molten','gas':'gas','plasma':'plasma','fluid':'molten'}[m.group(2)]
        return (f'{pre}.{iname}',amt,True)
    m=re.search(r'FL\.mul\((.*)\)$',e,re.S)
    if m:
        parts=split_top_commas(m.group(1))
        if parts:
            r=parse_fluid_str(parts[0])
            if r and len(parts)>1:
                mult=re.search(r'(\d+)L',parts[1])
                if mult: return (r[0],r[1]*int(mult.group(1)),r[2])
            return r
    return ('unresolved:'+e[:80],None,False)

def fluid_entry(expr, mode, matq, prefix_amount):
    """mode: 'prefix' (HandlerPrefix: mul by quality+1 unless flat handled by caller) handled outside; here return base parse"""
    return parse_fluid_str(expr)

# ---------- forms & maps scope ----------
FORM_SET={'ore','oreRaw','oreVanillastone','blockRaw','oreDense','orePoor','crushed','crushedTiny','crushedPurified','crushedPurifiedTiny','crushedCentrifuged','crushedCentrifugedTiny','dust','dustSmall','dustTiny','ingot','ingotHot','plate','plateDense','gearGt','gearGtSmall','wireFine','wireGt01','wireGt02','foil','screw','bolt','rotor','spring','stick','stickLong','nugget','ring','cell','lens'}
PILOT_MAPS={'Crusher','Hammer','Sifting','Centrifuge','Furnace','CrucibleSmelting','Smelter','Melter','Press','Anvil','AnvilBendSmall','AnvilBendBig','Lathe','Extruder','Wiremill','ClusterMill','RollBender','RollingMill','Assembler','Compressor','Mixer'}
stats=collections.Counter()
recipes=[]
def add_recipe(field,gen_kind,template_source,inputs,outputs,eu_t,duration,fluid_in,fluid_out,chances=None,cond_unres=False,extra=None):
    mi=mapinfo(field)
    rec={'map_field':field,'map_internal':mi['internal'],'map_local':mi['local'],'category':None,'fluid_class':mi['fluid_class'],
         'generation_kind':gen_kind,'template_source':template_source,'source_file':template_source.split(':')[0] if ':' in template_source else template_source,
         'inputs':inputs,'fluid_inputs':fluid_in,'outputs':outputs,'fluid_outputs':fluid_out,
         'eu_t':eu_t,'duration_ticks':duration,'eu_total':(eu_t*duration if isinstance(eu_t,(int,float)) and isinstance(duration,(int,float)) else None),
         'chances':chances,'condition_unresolved':cond_unres}
    if extra: rec.update(extra)
    recipes.append(rec)
    return rec
def item_entry(prefix,matq,amt,pair_src_val=None):
    return {'kind':'item','prefix':prefix,'material':matq,'ore_name':f"{prefix}{(MAT.get(matq,{}).get('internal') or matq.split('.')[-1]) if matq else ''}",'amount':amt,'amount_mb':None,'chance':None,'pair_source':pair_src_val}
def ref_entry(ref,amt=1):
    return {'kind':'item','prefix':None,'material':None,'ore_name':None,'ref':ref,'amount':amt,'amount_mb':None,'chance':None}

# ---------- parse Handlers templates ----------
h_lines=(SUB/'gregtech/loaders/c/Loader_Recipes_Handlers.java').read_text(errors='ignore').splitlines()
tmpl_stats=collections.Counter()
def extract_balanced(s,start):
    depth=0;instr=False;esc=False
    for i in range(start,len(s)):
        ch=s[i]
        if esc: esc=False;continue
        if ch=='\\' and instr: esc=True;continue
        if ch=='"': instr=not instr;continue
        if not instr:
            if ch=='(': depth+=1
            elif ch==')':
                depth-=1
                if depth==0: return s[start+1:i],i+1
    return None,len(s)
def parse_prefix_arg(e):
    m=re.fullmatch(r'OP\.(\w+)(\[[^\]]*\])?',e.strip())
    return m.group(1) if m else None
def parse_int_arg(e):
    e=e.strip()
    m=re.fullmatch(r'(0x[0-9A-Fa-f]+|\d+)L?$',e)
    if m: return int(m.group(1),16) if m.group(1).startswith('0x') else int(m.group(1))
    return None
def parse_array_prefixes(e):
    return re.findall(r'OP\.(\w+)',e)
def parse_array_longs(e):
    if 'CS.L12_LONG_1' in e: return [1]*12
    return [parse_int_arg(x) for x in split_top_commas(e.strip('{}')) if x.strip()]
def additional_entry(expr):
    expr=expr.strip()
    if expr in ('CS.NI','null'): return None
    if expr.startswith('ST.tag') or expr.startswith('ST.emptySlot'):
        return ref_entry(expr,0)
    m=re.search(r'(IL\.\w+|MD\.[\w.]+|CS\.[\w.]+)',expr)
    if m: return ref_entry(m.group(1),1)
    m=re.search(r'OP\.(\w+)\.mat\(MT\.((?:\w+\.)?\w+),\s*(\d+)L\)',expr)
    if m: return item_entry(m.group(1),m.group(2),int(m.group(3)))
    return ref_entry(expr[:80],1)

for lineno,line in enumerate(h_lines,1):
    if 'new RecipeMapHandler' not in line: continue
    tm=re.search(r'RM\.(\w+)\.add\(\(IRecipeMapHandler\)new (RecipeMapHandler\w+)\(',line)
    if not tm:
        tmpl_stats['unparsed_attach']+=1; continue
    mapfield=tm.group(1); htype=tm.group(2)
    if mapfield not in PILOT_MAPS:
        tmpl_stats[f'skip_map_{mapfield}']+=1; continue
    start=line.index('(',tm.start(2)+len(htype)-1) if False else line.index('(',line.index(htype))
    # find '(' belonging to handler ctor: first '(' after htype
    start=line.index('(',line.index(htype)+len(htype))
    inside,endpos=extract_balanced(line,start)
    if inside is None:
        tmpl_stats['unbalanced']+=1; continue
    suffix=line[endpos:]
    chances=None
    cm=re.search(r'\.chances\(new long\[\]\{([^}]*)\}\)',suffix)
    if cm: chances=[parse_int_arg(x) for x in cm.group(1).split(',') if x.strip()]
    args=split_top_commas(inside)
    template_source=f'Loader_Recipes_Handlers.java:{lineno}'
    if htype=='RecipeMapHandlerCrushing':
        tmpl_stats['crushing_handler_queued']+=1
        continue  # generated separately below
    if htype=='RecipeMapHandlerMaterial':
        tmpl_stats[f'material_handler_pilotmap_{mapfield}']+=1
        continue  # no pilot-map Material handlers expected; handled generically below if any
    # Prefix family (incl Shredding/Forging subclasses)
    # determine form by args
    in_prefs=[];in_amts=[];out_prefs=[];out_amts=[];fluid_in_expr=None;fluid_out_expr=None;eu=None;dur=None;mult=0;add_in=None;add_out=None;pulv=False;flat=False;cond_expr='null'
    def is_array_arg(a): return a.strip().startswith('new OreDictPrefix[]') or a.strip().startswith('new long[]') or 'CS.L12_LONG_1' in a or a.strip().startswith('CS.ZL_')
    try:
        if is_array_arg(args[0]):
            in_prefs=parse_array_prefixes(args[0]); in_amts=parse_array_longs(args[1])
            fluid_in_expr=args[2]; eu=parse_int_arg(args[3]); dur=parse_int_arg(args[4]); mult=parse_int_arg(args[5]) or 0; fluid_out_expr=args[6]
            out_prefs=parse_array_prefixes(args[7]); out_amts=parse_array_longs(args[8])
            add_in,add_out=args[9],args[10]; pulv=(args[12]=='true'); flat=(args[13]=='true'); cond_expr=args[14] if len(args)>14 else 'null'
        elif len(args)==19:
            in_prefs=[parse_prefix_arg(args[0])]; in_amts=[parse_int_arg(args[1])]
            if args[2]!='null': in_prefs.append(parse_prefix_arg(args[2])); in_amts.append(parse_int_arg(args[3]))
            fluid_in_expr=args[4]; eu=parse_int_arg(args[5]); dur=parse_int_arg(args[6]); mult=parse_int_arg(args[7]) or 0; fluid_out_expr=args[8]
            out_prefs=[parse_prefix_arg(args[9])]; out_amts=[parse_int_arg(args[10])]
            if args[11]!='null': out_prefs.append(parse_prefix_arg(args[11])); out_amts.append(parse_int_arg(args[12]))
            add_in,add_out=args[13],args[14]; pulv=(args[16]=='true'); flat=(args[17]=='true'); cond_expr=args[18]
        elif len(args)==15:
            in_prefs=[parse_prefix_arg(args[0])]; in_amts=[parse_int_arg(args[1])]
            fluid_in_expr=args[2]; eu=parse_int_arg(args[3]); dur=parse_int_arg(args[4]); mult=parse_int_arg(args[5]) or 0; fluid_out_expr=args[6]
            out_prefs=[parse_prefix_arg(args[8])] if args[8]!='null' else []; out_amts=[parse_int_arg(args[9])]
            if args[10]!='null' and parse_prefix_arg(args[10]): out_prefs.append(parse_prefix_arg(args[10])); out_amts.append(parse_int_arg(args[11]))
            add_in,add_out=args[12],args[13]; pulv=(args[14]=='true') if False else None
            # 15-arg single form actual layout: [inP,inAmt,fluidIn,EUt,dur,mult,fluidOut,outP,outAmt,addIn,addOut,allowAll,pulv,flat,cond] -> remap below
            in_prefs=[parse_prefix_arg(args[0])]; in_amts=[parse_int_arg(args[1])]; fluid_in_expr=args[2]; eu=parse_int_arg(args[3]); dur=parse_int_arg(args[4]); mult=parse_int_arg(args[5]) or 0; fluid_out_expr=args[6]
            out_prefs=[parse_prefix_arg(args[7])] if args[7]!='null' else []; out_amts=[parse_int_arg(args[8])]
            add_in,add_out=args[9],args[10]; pulv=(args[12]=='true'); flat=(args[13]=='true'); cond_expr=args[14]
        else:
            tmpl_stats[f'args_{len(args)}_unparsed']+=1; continue
    except Exception as ex:
        tmpl_stats['parse_error']+=1; continue
    if any(p is None for p in in_prefs+out_prefs):
        tmpl_stats['variable_prefix_template']+=1; continue
    # form scope
    if any(p not in FORM_SET for p in in_prefs+out_prefs):
        tmpl_stats[f'form_scope_skip_{mapfield}']+=1; continue
    for matq in PILOT_MATS:
        ok,unres=eval_mat_condition(cond_expr,matq)
        if not ok:
            tmpl_stats['cond_fail']+=1; continue
        # output material
        if htype=='RecipeMapHandlerPrefixShredding':
            out_mat,_=target_of(matq,'pulver')
        elif htype=='RecipeMapHandlerPrefixForging':
            out_mat,_=target_of(matq,'forging')
        else:
            out_mat=matq
        if out_mat not in MAT or STATUS_OK(out_mat) if False else False:
            pass
        if MAT.get(out_mat,{}).get('status') not in ('real','questionable'):
            tmpl_stats['outmat_not_pilot']+=1; continue
        # pairs
        pair_ok=True; psrcs=[]
        for p in in_prefs:
            s=pair_src(p,matq)
            if not s: pair_ok=False; tmpl_stats['pair_not_registered_in']+=1; break
            psrcs.append(s)
        if not pair_ok: continue
        for p in out_prefs:
            s=pair_src(p,out_mat)
            if not s: pair_ok=False; tmpl_stats['pair_not_registered_out']+=1; break
            psrcs.append(s)
        if not pair_ok: continue
        # Mixer solid filter
        fin=parse_fluid_str(fluid_in_expr) if fluid_in_expr else None
        fout=parse_fluid_str(fluid_out_expr) if fluid_out_expr else None
        if mapfield=='Mixer' and (fin or fout):
            tmpl_stats['mixer_fluid_skip']+=1; continue
        quality=quality_of(matq)
        inputs=[item_entry(p,matq,in_amts[i] if i<len(in_amts) else 1,psrcs[i]) for i,p in enumerate(in_prefs)]
        ae=additional_entry(add_in) if add_in else None
        if ae: inputs.append(ae)
        outputs=[]
        for i,p in enumerate(out_prefs):
            outputs.append(item_entry(p,out_mat,out_amts[i] if i<len(out_amts) else 1,psrcs[len(in_prefs)+i]))
        # pulverized remains byproduct
        byproducts=[]
        units_in=sum((PREF.get(p,{}).get('m_amount_stats') or UNIT)*a for p,a in zip(in_prefs,in_amts))
        units_out=sum((PREF.get(p,{}).get('m_amount_stats') or UNIT)*a for p,a in zip(out_prefs,out_amts))
        dustdiv_amt=(PREF.get('dustDiv72',{}).get('m_amount_stats') or 8994000)
        if pulv and (units_in-units_out)>=dustdiv_amt:
            bp=item_entry('dustDiv72',matq,round((units_in-units_out)/UNIT,4))
            bp['byproduct']=True; byproducts.append(bp)
        ao=additional_entry(add_out) if add_out else None
        if ao: outputs.append(ao)
        # duration
        if dur is not None and dur>0:
            duration=dur; dur_formula=f'template_duration={dur}'
        elif htype=='RecipeMapHandlerPrefixForging':
            melt=melting_of(out_mat)
            if melt is not None and eu:
                weight=units_in/UNIT  # approx getWeight(unitsIn) in ingot units; GT getWeight returns kg-ish; flag formula
                duration=max(16,1+int(abs(melt-293)*max(units_in,1)/UNIT/(75*eu)))
                dur_formula=f'Forging getCosts: max(16,1+|melt({out_mat})-293|*weight/(75*EUt)) melt={melt}'
            else:
                duration=None; dur_formula='Forging getCosts (melting point unresolved)'
        else:
            duration=max(1,units(max(units_in,units_out),UNIT,(mult*(quality+1)) if mult else (quality+1),True) or 1)
            dur_formula=f'Prefix getCosts units(max(unitsIn,unitsOut),648648000,{mult}*(toolQuality({matq})={quality}+1))'
        # apply chances
        all_out=outputs+byproducts
        if chances:
            for i,e in enumerate(all_out):
                if i<len(chances) and chances[i] is not None: e['chance']=chances[i]
        for e in all_out:
            if e.get('chance') is None: e['chance']=10000
        fluid_in=[];fluid_out=[]
        def mkfluid(parsed,expr,is_in):
            if not parsed: return None
            fname,amt,matunits=parsed
            if amt is None: amb=None
            elif flat: amb=amt
            else: amb=amt*(quality+1)
            formula=(f'flat {expr}' if flat else f'FL.mul({expr}, toolQuality({matq})+1)')
            return {'kind':'fluid','fluid_name':fname,'material':matq if matunits else None,'prefix':None,'ore_name':fname,'amount':amb,'amount_mb':amb,'amount_expr':expr,'fluid_formula':formula,'chance':None,'ref':None}
        if fin: 
            fe=mkfluid(fin,fluid_in_expr,True)
            if fe: fluid_in.append(fe)
        if fout:
            fe=mkfluid(fout,fluid_out_expr,False)
            if fe: fluid_out.append(fe)
        ps=('loaderitemdata' if 'loaderitemdata' in psrcs else ('generator' if 'generator' in psrcs else 'mt_target'))
        add_recipe(mapfield,'handler',template_source,inputs,all_out,eu,duration,fluid_in,fluid_out,chances=chances,cond_unres=unres,
                   extra={'pair_source':ps,'duration_formula':dur_formula,'byproducts':byproducts,'materials':sorted(set([matq,out_mat])),'questionable_materials':[m for m in (matq,out_mat) if MAT.get(m,{}).get('status')=='questionable'],'unresolved_refs':(['condition_unresolved'] if unres else [])})
        tmpl_stats['generated']+=1
print('handler templates stats:',dict(tmpl_stats))
print('recipes so far:',len(recipes))
json.dump({'tmpl_stats':dict(tmpl_stats)},open(ROOT/'catalog/phaseB_stage1_stats.json','w',encoding='utf-8'),indent=1)
# save intermediate
json.dump(recipes,open(ROOT/'catalog/phaseB_stage1.json','w',encoding='utf-8'),ensure_ascii=False)
print('stage1 saved')

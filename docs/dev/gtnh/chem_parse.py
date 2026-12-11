import pathlib, re, json, collections, sys, csv, hashlib
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
SUB=ROOT/'decompiled-subset'
OUT=ROOT/'catalog'
ONLY=sys.argv[1] if len(sys.argv)>1 else None

mats=json.loads((OUT/'mats.json').read_text(encoding='utf-8'))['materials']
MAT={m['qualified']:m for m in mats}
MAT_BY_FIELD={}
for m in mats: MAT_BY_FIELD.setdefault(m['field'],[]).append(m)
STATUS={m['qualified']:m['status'] for m in mats}
any_data=json.loads((OUT/'any.json').read_text(encoding='utf-8'))
ANY_EXP=any_data['expansions']
# fluid name -> qualified material candidates
fluid_to_mat={}
for m in mats:
    cand=set()
    for base in [m.get('internal'),m['field'],m.get('local')]:
        if base:
            cand.add(base.lower()); cand.add(base.lower().replace(' ','').replace('_',''))
    for c in cand:
        for pre in ('molten.','liquid.','gas.','plasma.'):
            fluid_to_mat.setdefault(pre+c,m['qualified'])
# known fluids from Loader_Fluids literals
known_fluids=set(fluid_to_mat)
lf=(SUB/'gregtech/loaders/a/Loader_Fluids.java').read_text(errors='ignore')
for s in re.findall(r'"([a-zA-Z][\w.-]{2,60})"',lf):
    if re.match(r'^(molten|liquid|gas|plasma)\.',s): known_fluids.add(s)
for s in re.findall(r'FL\.create\w*\("([^"]+)"',lf): known_fluids.add(s)
for s in re.findall(r'createMolten\("([^"]+)"',lf): known_fluids.add('molten.'+s)

# RM maps
rm_rows=list(csv.DictReader(open(ROOT/'rm_maps.csv',encoding='utf-8')))
MAPINFO={}
for r in rm_rows:
    inn,outt,minf=int(r['inFluids'] or 0),int(r['outFluids'] or 0),int(r['minInFluids'] or 0)
    fc='F0' if inn==0 and outt==0 else ('F2' if minf>=1 else 'F1')
    if r['field'] in ('Canner','Replicator'): fc='F3'
    MAPINFO[r['field']]={'field':r['field'],'internal':r['internal'],'local':r['local'],'class':r['class'],'in_items':r['inItems'],'out_items':r['outItems'],'min_in_items':r['minInItems'],'in_fluids':inn,'out_fluids':outt,'min_in_fluids':minf,'fluid_class':fc}
# deprecated aliases sXRecipes = RM.Y
recmap=(ROOT/'decompiled/gregapi/recipes/Recipe$RecipeMap.java').read_text(errors='ignore')
for a,b in re.findall(r's(\w+)Recipes\s*=\s*RM\.(\w+)',recmap):
    if b in MAPINFO: MAPINFO[a]=MAPINFO[b]
MAPINFO.setdefault('Autocrafter',MAPINFO.get('Autocrafter',{}))

def mapinfo_for(field):
    if field in MAPINFO: return MAPINFO[field]
    return {'field':field,'internal':f'gt.recipe.{field.lower()}','local':field,'in_fluids':0,'out_fluids':0,'min_in_fluids':0,'fluid_class':'F1'}

CAT_GROUPS={
 'ore_processing':{'Crusher','Mortar','Sifting','Sluice','MagneticSeparator'},
 'smelting_alloy':{'Furnace','Smelter','Melter','CrucibleSmelting','CrucibleAlloying','BlastFurnace','CokeOven','Microwave'},
 'forming_machining':{'Press','Extruder','Wiremill','ClusterMill','RollingMill','RollBender','RollFormer','Lathe','Slicer','LaserEngraver','Anvil','AnvilBendSmall','AnvilBendBig','Sharpening','Laminator','Loom','Debarker','PressureWasher'},
 'chem_fluids':{'Mixer','HeatMixer','BurnMixer','CryoMixer','Bath','Distillery','DistillationTower','CryoDistillationTower','SteamCracking','CatalyticCracking','Autoclave','Freezer','VacuumFreezer','Electrolyzer','Roasting','Calciner','Coagulator','CrystallisationCrucible','Drying','Injector','Polarizer','Centrifuge','Cooking'},
 'components_machines':{'Assembler','Autocrafter','CNC','Welder','Compressor','ImplosionCompressor','Boxinator','Unboxinator','Canner','Shredder','ToolHeads'},
 'scanning_science':{'ScannerVisuals','ScannerMolecular','Replicator','Massfab','Nanofab','Printer','Generifier','Fusion','Lightning','Plantalyzer','Bumblelyzer'},
}
def category(field,src):
    if src=='Ores' and field in ('Bath','Centrifuge','Sifting','Crusher','Hammer'): return 'ore_processing'
    if field=='Hammer': return 'ore_processing'
    if field=='Cutter': return 'forming_machining'
    for c,s in CAT_GROUPS.items():
        if field in s: return c
    return 'components_machines'

FILES=[
 ('Chem','gregtech/loaders/c/Loader_Recipes_Chem.java',{}),
]
TOKEN_EXCLUDE=re.compile(r'(?i)bee|honey|plant|crop|fruit|berry|sapling|thaum|mana|essentia|botania|food|bread|cake|cookie|stew|soup|\bwax\b',re.I)
TOKEN_EXCLUDE_FILES={'Other','Vanilla'}

def strip_comments(text):
    text=re.sub(r'/\*.*?\*/',lambda m: '\n'*m.group(0).count('\n'),text,flags=re.S)
    return text
def strip_strings(s):
    return re.sub(r'"(?:\\.|[^"\\])*"','""',s)
def split_top(s):
    args=[];depth=0;cur='';instr=False;esc=False
    for ch in s:
        if esc: cur+=ch;esc=False;continue
        if ch=='\\' and instr: cur+=ch;esc=True;continue
        if ch=='"': instr=not instr;cur+=ch;continue
        if not instr:
            if ch in '([{': depth+=1
            elif ch in ')]}': depth-=1
            elif ch==',' and depth==0:
                args.append(cur.strip());cur='';continue
        cur+=ch
    if cur.strip() or s.strip().endswith(','): args.append(cur.strip())
    return [a for a in args]
def extract_call(s,start):
    """start index of '(' -> (inner, end_index_exclusive)"""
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
def eval_int(expr):
    if expr is None: return None
    e=expr.strip()
    e=re.sub(r'\(\s*long\s*\)','',e); e=re.sub(r'\(\s*int\s*\)','',e)
    e=re.sub(r'(\d+)L\b',r'\1',e); e=re.sub(r'(\d+)l\b',r'\1',e)
    if re.fullmatch(r'-?\d+',e): return int(e)
    m=re.fullmatch(r'Math\.(max|min)\((.*)\)',e,re.S)
    if m:
        parts=split_top(m.group(2))
        vals=[eval_int(p) for p in parts]
        if all(v is not None for v in vals): return max(vals) if m.group(1)=='max' else min(vals)
        return None
    if re.fullmatch(r'[\d\s+\-*/%()]+',e):
        try:
            v=eval(e,{'__builtins__':{}}, {})
            return int(v)
        except Exception: return None
    return None

def ore_name(prefix,matq):
    if prefix and matq:
        short=matq.split('.')[-1]
        m=MAT.get(matq)
        internal=(m.get('internal') or short) if m else short
        return prefix+internal[:1].upper()+internal[1:] if internal else prefix
    return None

def clean_expr(e):
    e=e.strip()
    e=re.sub(r'^\(\s*(?:long|int|ItemStack|FluidStack\[\]|Object\[\]|OreDictPrefix|OreDictMaterial|String|Block|Item|Fluid|Object)\s*\)\s*','',e)
    e=re.sub(r'^\(\s*(?:long|int)\s*\)\s*','',e)
    return e.strip()

def parse_item_expr(expr):
    e=clean_expr(expr)
    if e in ('null','CS.NI','CS.ZL_IS','CS.NF'): return []
    # array handled by caller
    m=re.fullmatch(r'ST\.amount\((.+)\)',e,re.S)
    if m:
        parts=split_top(m.group(1)); amt=eval_int(parts[0]) if parts else None
        inner=parse_item_expr(parts[1]) if len(parts)>1 else []
        for it in inner: it['amount']=amt if amt is not None else it.get('amount')
        return inner
    m=re.search(r'(OP|MT)\.((?:\w+\.)?\w+)\.(mat|dat)\((.*)\)$',e,re.S)
    if m and e.startswith('OP.'):
        prefix=m.group(2).split('.')[-1]; inside=m.group(4)
        parts=split_top(inside)
        matq=None; amt=1
        if parts:
            mm=re.search(r'MT\.((?:\w+\.)?\w+)',parts[0])
            if mm: matq=mm.group(1)
            else: matq=parts[0].strip()
        if len(parts)>1: amt=eval_int(parts[1])
        return [{'kind':'item','prefix':prefix,'material':matq if matq and re.fullmatch(r'(?:\w+\.)?\w+',matq) else None,'ore_name':ore_name(prefix,matq),'ref':e if not (matq and re.fullmatch(r'(?:\w+\.)?\w+',matq)) else None,'amount':amt,'amount_expr':parts[1] if len(parts)>1 and amt is None else None}]
    m=re.search(r'OM\.(dust|ingot|stack|data|dat2)\((.*)\)$',e,re.S)
    if m:
        parts=split_top(m.group(2)); matq=None
        for p in parts:
            mm=re.search(r'MT\.((?:\w+\.)?\w+)',p)
            if mm: matq=mm.group(1);break
        amt=eval_int(parts[-1]) if len(parts)>1 else 1
        pref={'dust':'dust','ingot':'ingot'}.get(m.group(1))
        return [{'kind':'item','prefix':pref,'material':matq,'ore_name':ore_name(pref,matq) if pref else matq,'ref':e if not matq else None,'amount':amt}]
    m=re.search(r'ST\.(?:make|mkic|item)\((.*)\)$',e,re.S)
    if m:
        parts=split_top(m.group(1)); amt=1; ref=parts[0] if parts else e
        if len(parts)>1 and eval_int(parts[1]) is not None: amt=eval_int(parts[1])
        return [{'kind':'item','prefix':None,'material':None,'ore_name':None,'ref':clean_expr(ref),'amount':amt}]
    m=re.search(r'(IL|MD|CS)\.(\w+)(?:\.\w+)?$',e)
    if m: return [{'kind':'item','prefix':None,'material':None,'ore_name':None,'ref':f'{m.group(1)}.{m.group(2)}','amount':1}]
    m=re.search(r'(IL\.\w+|MD\.\w+(?:\.\w+)?)\.(?:get|getWildcard)\((.*)\)$',e,re.S)
    if m:
        parts=split_top(m.group(2)); amt=eval_int(parts[0]) if parts else 1
        return [{'kind':'item','prefix':None,'material':None,'ore_name':None,'ref':m.group(1),'amount':amt if amt is not None else 1}]
    # tokens fallback: extract first OP/MT/IL ref inside
    mm=re.search(r'(OP\.(\w+))',e)
    mq=re.search(r'(MT\.((?:\w+\.)?\w+))',e)
    if mm or mq:
        return [{'kind':'item','prefix':mm.group(2) if mm else None,'material':mq.group(2) if mq else None,'ore_name':ore_name(mm.group(2) if mm else None,mq.group(2) if mq else None),'ref':e,'amount':1}]
    return [{'kind':'item','prefix':None,'material':None,'ore_name':None,'ref':e,'amount':1,'unresolved_var':True}]

def eval_fluid_name(expr):
    e=expr.strip()
    e=re.sub(r'^\(\s*String\s*\)\s*','',e)
    # concat: "a"+MT.X.mNameInternal.toLowerCase()+...
    if '+' in e and ('"' in e or 'mNameInternal' in e):
        parts=[];ok=True
        for tok in split_top_plus(e):
            tok=tok.strip()
            sm=re.fullmatch(r'"((?:\\.|[^"\\])*)"',tok)
            if sm: parts.append(sm.group(1)); continue
            mm=re.fullmatch(r'MT\.((?:STONES|WOODS|OREMATS|UNUSED|TECH|DATA)\.\w+|\w+)(?:\.mNameInternal)?(?:\.toLowerCase\(\))?',tok)
            if mm:
                m=MAT.get(mm.group(1)); name=(m.get('internal') or mm.group(1).split('.')[-1]) if m else mm.group(1).split('.')[-1]
                if 'toLowerCase' in tok: name=name.lower()
                parts.append(name); continue
            if re.fullmatch(r'\w+',tok): parts.append(tok); continue
            ok=False;parts.append(tok)
        return ''.join(parts) if ok else None
    sm=re.fullmatch(r'"((?:\\.|[^"\\])*)"',e)
    return sm.group(1) if sm else None
def split_top_plus(s):
    out=[];depth=0;cur='';instr=False
    for ch in s:
        if ch=='"': instr=not instr
        if not instr:
            if ch in '(': depth+=1
            elif ch in ')': depth-=1
            elif ch=='+' and depth==0:
                out.append(cur);cur='';continue
        cur+=ch
    if cur: out.append(cur)
    return out

def parse_fluid_expr(expr):
    e=clean_expr(expr)
    if e in ('null','CS.NF','CS.ZL_FS'): return []
    m=re.search(r'FL\.(?:make_|make)\((.*)\)$',e,re.S)
    if m:
        parts=split_top(m.group(1))
        if not parts: return []
        name=eval_fluid_name(parts[0])
        amt=eval_int(parts[1]) if len(parts)>1 else None
        matq=fluid_to_mat.get(name.lower()) if name else None
        return [{'kind':'fluid','fluid_name':name,'material':matq,'prefix':None,'ore_name':name,'amount':amt,'amount_mb':amt,'amount_expr':parts[1] if len(parts)>1 and amt is None else None,'ref':None if name else e}]
    m=re.search(r'MT\.((?:\w+\.)?\w+)\.(fluid|liquid|gas|plasma)\((.*)\)$',e,re.S)
    if m:
        matq=m.group(1); parts=split_top(m.group(3))
        amt_raw=parts[0] if parts else None
        kindmap={'fluid':'molten','liquid':'liquid','gas':'gas','plasma':'plasma'}
        mm=MAT.get(matq); internal=(mm.get('internal') or matq.split('.')[-1]).lower() if mm else matq.split('.')[-1].lower()
        fname=f"{kindmap[m.group(2)]}.{internal}"
        return [{'kind':'fluid','fluid_name':fname,'material':matq,'prefix':None,'ore_name':fname,'amount':None,'amount_mb':None,'amount_expr':amt_raw,'ref':e,'material_units':True}]
    m=re.search(r'FL\.mul\((.*)\)$',e,re.S)
    if m:
        _parts=split_top(m.group(1))
        inner=parse_fluid_expr(_parts[0]) if _parts else []
        if inner and len(_parts)>=2:
            _n=eval_int(_parts[1])
            _d=eval_int(_parts[2]) if len(_parts)>=3 else None
            for _e in inner:
                if _e.get('amount') is not None and _n is not None:
                    _e['amount']=int(_e['amount']*_n/_d) if _d else _e['amount']*_n
                    _e['amount_mb']=_e['amount']
                    _e['amount_expr']=f"FL.mul({_parts[0]},{_parts[1]},{_parts[2] if _d else ''})"
        return inner
    m=re.search(r'FL\.(\w+)\.(?:make_|make)\((.*)\)$',e,re.S)
    if m:
        parts=split_top(m.group(2)); amt=eval_int(parts[0].rstrip(')')) if parts else None
        return [{'kind':'fluid','fluid_name':None,'material':None,'prefix':None,'ore_name':None,'amount':amt,'amount_mb':amt,'ref':f'FL.{m.group(1)}','amount_expr':parts[0] if parts and amt is None else None}]
    if 'Fluid' in e or 'FL.' in e or 'fluid' in e.lower():
        return [{'kind':'fluid','fluid_name':eval_fluid_name(e),'material':None,'prefix':None,'ore_name':None,'amount':None,'amount_mb':None,'ref':e,'unresolved_var':True}]
    return [{'kind':'fluid','fluid_name':None,'material':None,'prefix':None,'ore_name':None,'amount':None,'amount_mb':None,'ref':e,'unresolved_var':True}]

def classify(expr):
    e=clean_expr(expr)
    if e in ('CS.NI',): return 'null_items'
    if e in ('CS.NF','CS.ZL_FS','null'): return 'null_fluid'
    if re.match(r'new long\[\]',e) or e=='CS.ZL_LONG' or re.match(r'new long\[\]\s*\{',e): return 'long_array'
    if re.match(r'FL\.array\(',e) or re.match(r'new FluidStack\[\]',e): return 'fluid_array'
    if re.match(r'new ItemStack\[\]',e) or re.match(r'ST\.array\(',e) or e=='CS.ZL_IS': return 'item_array'
    if re.match(r'FL\.(make_|make|mul)\(',e) or re.match(r'MT\.((?:\w+\.)?\w+)\.(fluid|liquid|gas|plasma)\(',e) or re.match(r'FL\.\w+\.(make_|make)\(',e): return 'fluid'
    if re.fullmatch(r'-?[\dL\s+\-*/%().a-zA-Z]*',e) and eval_int(e) is not None: return 'number'
    if re.match(r'ST\.tag\(',e): return 'special'
    return 'item'

def expand_array_arg(expr,kind):
    e=clean_expr(expr)
    if kind=='item_array':
        if e=='CS.ZL_IS': return []
        m=re.match(r'ST\.array\((.*)\)$',e,re.S)
        if m:
            inner=clean_expr(m.group(1))
            if re.match(r'\s*new ItemStack\[\]',inner):
                return expand_array_arg(inner,'item_array')
            out=[]
            for a in split_top(inner): out+=parse_item_expr(a) if classify(a)!='item_array' else expand_array_arg(a,'item_array')
            return out
        m=re.match(r'new ItemStack\[\]\s*(?:\{\s*(.*)\s*\})?$',e,re.S)
        if m and m.group(1) is not None:
            out=[]
            for a in split_top(m.group(1)):
                if a: out+=parse_item_expr(a)
            return out
        return parse_item_expr(e)
    if kind=='fluid_array':
        if e in ('CS.NF','CS.ZL_FS'): return []
        m=re.match(r'FL\.array\((.*)\)$',e,re.S)
        if m:
            inner=clean_expr(m.group(1))
            if re.match(r'\s*new FluidStack\[\]',inner): return expand_array_arg(inner,'fluid_array')
            out=[]
            for a in split_top(inner): out+=parse_fluid_expr(a)
            return out
        m=re.match(r'new FluidStack\[\]\s*(?:\{\s*(.*)\s*\})?$',e,re.S)
        if m and m.group(1) is not None:
            out=[]
            for a in split_top(m.group(1)):
                if a: out+=parse_fluid_expr(a)
            return out
        return parse_fluid_expr(e)
    return []

def parse_addrecipe_stmt(stmt, srcfile, lineno):
    """return list of recipe dicts (0/1)"""
    m=re.search(r'\b(?:RM\.(\w+)|(tRecipeMap))\.addRecipe(\w*)\(',stmt)
    manual=False; field=None; suffix=None; call_inside=None
    if m:
        field=m.group(1) or 'DecompTemplate'; suffix=m.group(3)
        # find '(' after addRecipeX
        mm=re.search(r'addRecipe\w*\(',stmt); start=stmt.index('(',mm.start())
        call_inside,used=extract_call(stmt,start)
        if call_inside is None: return []
    else:
        gm=re.search(r'GameRegistry\.addRecipe\(\s*(?:\(\s*\w+\s*\)\s*)?new (AdvancedCrafting\w+)\((.*)\)\s*\)\s*\)?',stmt,re.S)
        if gm:
            kind=gm.group(1); args=split_top(gm.group(2))
            inputs=[];outputs=[]
            # array groups
            groups=[a for a in args if 'OreDictPrefix[]' in a or a.strip().startswith('{')]
            optoks=[re.findall(r'OP\.(\w+)',a) for a in args]
            if len(groups)>=2:
                gi=[re.findall(r'OP\.(\w+)',groups[0])]; go=[re.findall(r'OP\.(\w+)',groups[1])]
                inputs=[{'kind':'item','prefix':p,'material':None,'ore_name':p,'ref':None,'amount':1} for p in gi[0]]
                outputs=[{'kind':'item','prefix':p,'material':None,'ore_name':p,'ref':None,'amount':1} for p in go[0]]
                nums=[eval_int(a) for a in args if eval_int(a) is not None]
                if len(nums)>=2 and outputs: outputs[0]['amount']=nums[-1]
            else:
                toks=[]
                for a in args: toks+=re.findall(r'OP\.(\w+)',a)
                if len(toks)>=2:
                    inputs=[{'kind':'item','prefix':toks[0],'material':None,'ore_name':toks[0],'ref':None,'amount':1}]
                    outputs=[{'kind':'item','prefix':toks[1],'material':None,'ore_name':toks[1],'ref':None,'amount':eval_int(args[2]) or 1}]
            return [{'field':'ManualCrafting','map_internal':'minecraft:crafting_manual','suffix':'Manual','inputs':inputs,'fluid_inputs':[],'outputs':outputs,'fluid_outputs':[],'eu_t':None,'eu_expr':None,'duration':None,'dur_expr':None,'chances':None,'source':f'{srcfile}:{lineno}','manual_kind':kind}]
        return []
    args=split_top(call_inside)
    if not args: return []
    idx=0
    # optimize bool
    idx=1
    # extended bools form: (optimize, checkCollisions, fake, hidden, logErrors, EUt, duration, ...)
    if len(args)>=7 and all(re.fullmatch(r'(true|false)',a.strip()) for a in args[1:5]):
        idx=5
    if suffix=='' and not m.group(3):
        # full form: opt, inputs, outputs, special, chances, fluidIn, fluidOut, duration, EUt, specialVal
        if len(args)>=10:
            inputs=expand_array_arg(args[1],'item_array') if classify(args[1])=='item_array' else parse_item_expr(args[1])
            outputs=expand_array_arg(args[2],'item_array') if classify(args[2])=='item_array' else parse_item_expr(args[2])
            chances=None
            if classify(args[4])=='long_array':
                mm=re.search(r'\{([^}]*)\}',args[4]); chances=[eval_int(x) for x in mm.group(1).split(',')] if mm else None
            fin=expand_array_arg(args[5],'fluid_array') if classify(args[5]) in ('fluid_array','null_fluid') else parse_fluid_expr(args[5])
            fout=expand_array_arg(args[6],'fluid_array') if classify(args[6]) in ('fluid_array','null_fluid') else parse_fluid_expr(args[6])
            return [{'field':field,'suffix':'','inputs':inputs,'fluid_inputs':fin,'outputs':outputs,'fluid_outputs':fout,'eu_t':eval_int(args[8]),'eu_expr':args[8] if eval_int(args[8]) is None else None,'duration':eval_int(args[7]),'dur_expr':args[7] if eval_int(args[7]) is None else None,'chances':chances,'source':f'{srcfile}:{lineno}'}]
        return []
    if idx>=len(args): return []
    eu_expr=args[idx]; dur_expr=args[idx+1] if idx+1<len(args) else None; idx+=2
    chances=None
    rest=args[idx:]
    if rest and classify(rest[0])=='long_array':
        mm=re.search(r'\{([^}]*)\}',rest[0]); chances=[eval_int(x) for x in mm.group(1).split(',') if x.strip()] if mm else None; rest=rest[1:]
    elif rest and classify(rest[0]) in ('number','special') and suffix!='0':
        chances=[eval_int(rest[0]) if classify(rest[0])=='number' else None]; rest=rest[1:]
    elif rest and classify(rest[0])=='special':
        rest=rest[1:]
    # item inputs by suffix (but fluid-array overloads named addRecipe1/2 take fluids first)
    inputs=[]; fluid_inputs=[]; outputs=[]; fluid_outputs=[]
    if rest and classify(rest[0]) in ('fluid','fluid_array','null_fluid'):
        suffix_eff='0'
    else:
        suffix_eff=suffix
    if suffix_eff=='1' and rest:
        inputs=parse_item_expr(rest[0]); rest=rest[1:]
    elif suffix_eff=='2' and rest:
        inputs=parse_item_expr(rest[0]);
        if len(rest)>1: inputs+=parse_item_expr(rest[1])
        rest=rest[2:]
    elif suffix_eff=='X' and rest:
        inputs=expand_array_arg(rest[0],'item_array') if classify(rest[0])=='item_array' else parse_item_expr(rest[0]); rest=rest[1:]
    elif suffix_eff=='0':
        pass
    # remaining: fluids segment then item outputs
    if rest and classify(rest[0]) in ('fluid','fluid_array','null_fluid'):
        if classify(rest[0])=='fluid_array': fluid_inputs=expand_array_arg(rest[0],'fluid_array')
        elif classify(rest[0])=='null_fluid': fluid_inputs=[]
        else: fluid_inputs=parse_fluid_expr(rest[0])
        rest=rest[1:]
        # consecutive fluids are fluid outputs until first item
        while rest and classify(rest[0]) in ('fluid','fluid_array'):
            if classify(rest[0])=='fluid_array': fluid_outputs+=expand_array_arg(rest[0],'fluid_array')
            else: fluid_outputs+=parse_fluid_expr(rest[0])
            rest=rest[1:]
    for a in rest:
        c=classify(a)
        if c=='item_array': outputs+=expand_array_arg(a,'item_array')
        elif c=='fluid_array': fluid_outputs+=expand_array_arg(a,'fluid_array')
        elif c=='fluid': fluid_outputs+=parse_fluid_expr(a)
        elif c in ('null_items','null_fluid'): continue
        else: outputs+=parse_item_expr(a)
    return [{'field':field,'suffix':suffix,'inputs':inputs,'fluid_inputs':fluid_inputs,'outputs':outputs,'fluid_outputs':fluid_outputs,'eu_t':eval_int(eu_expr) if eu_expr else None,'eu_expr':eu_expr if eu_expr and eval_int(eu_expr) is None else None,'duration':eval_int(dur_expr) if dur_expr else None,'dur_expr':dur_expr if dur_expr and eval_int(dur_expr) is None else None,'chances':chances,'source':f'{srcfile}:{lineno}'}]

# helpers per file
def find_helpers(text):
    helpers={}
    for m in re.finditer(r'(?:private|protected|public)(?:\s+static)?\s+[\w<>\[\].]+\s+(\w+)\s*\(([^)]*)\)\s*\{',text):
        name=m.group(1); params=m.group(2)
        if name in ('run','main','onOreRegistration'): continue
        brace=text.index('{',m.start())
        depth=0;instr=False;esc=False;end=None
        for i in range(brace,len(text)):
            ch=text[i]
            if esc: esc=False;continue
            if ch=='\\' and instr: esc=True;continue
            if ch=='"': instr=not instr;continue
            if not instr:
                if ch=='{': depth+=1
                elif ch=='}':
                    depth-=1
                    if depth==0: end=i;break
        if end is None: continue
        body=text[brace+1:end]
        if 'addRecipe' not in body and 'GameRegistry.addRecipe' not in body: continue
        if 'onOreRegistration' in body or 'IOreDictListener' in body: continue
        plist=[]
        for p in split_top(params):
            toks=p.strip().split()
            if toks: plist.append(toks[-1].replace('...',''))
        helpers.setdefault(name,[]).append({'params':plist,'body':body,'line':text.count('\n',0,m.start())+1})
    return helpers

def split_statements_simple(body):
    stmts=[];buf='';depth=0;instr=False
    for ch in body:
        buf+=ch
        if ch=='"': instr=not instr
        if not instr:
            if ch=='(': depth+=1
            elif ch==')': depth-=1
            elif ch==';' and depth==0:
                stmts.append(buf);buf=''
    if buf.strip(): stmts.append(buf)
    return stmts

def loop_values(iter_expr, assigns):
    it=iter_expr.strip()
    am=re.search(r'\{\s*(.*)\s*\}$',it,re.S)
    if am and ('[]' in it or 'MT.' in it or 'OP.' in it or it.strip().startswith('{')):
        inner=am.group(1)
        # split by comma at top
        toks=[t.strip() for t in split_top(inner) if t.strip()]
        # keep only MT/OP/string literals
        vals=[t for t in toks if re.match(r'^(MT\.|OP\.|")',t)]
        if vals: return vals
    m=re.fullmatch(r'ANY\.(\w+)\.mToThis',it)
    if m:
        regs=ANY_EXP.get(m.group(1),{}).get('re_registrations',[])
        return ['MT.'+r for r in regs]
    wm=re.fullmatch(r'FL\.waters\((?:\(long\))?(\d+)L?\)',it)
    if wm:
        n=wm.group(1)
        return [f'FL.Water.make({n}L)',f'FL.DistW.make({n}L)']
    if it=='CS.FluidsGT.OXYGEN': return ['"oxygen"']
    if it=='CS.FluidsGT.AIR': return ['"air"']
    m=re.fullmatch(r'MT\.(STONES|WOODS|OREMATS)',it)
    if m:
        ns=m.group(1); return [mm['qualified'] if False else f"MT.{mm['qualified']}" for mm in mats if mm['namespace']==ns]
    if re.fullmatch(r'\w+',it) and it in assigns and isinstance(assigns[it],list):
        return assigns[it]
    return None

stats=collections.Counter()
all_recipes=[]
per_file_stats={}
for tag,rel,opts in FILES:
    if ONLY and ONLY!=tag: continue
    path=SUB/rel
    raw=path.read_text(errors='ignore')
    text=strip_comments(raw)
    lines=text.splitlines()
    helpers=find_helpers(text)
    fstats=collections.Counter()
    fstats['helpers_found']=len(helpers)
    depth=0; stack=[]; assigns={}; assigns_list={}; pending_reg=None
    buf=''; buf_line=None; paren=0
    pending_loop=None
    def current_ctx():
        ctx=[]
        for fr in stack:
            if fr.get('var'): ctx.append(fr)
        return ctx
    def process_stmt(stmt,lineno,in_listener):
        if any(fr.get('skip_direct') for fr in stack):
            return
        # assignments tracking (simple)
        am=re.match(r'\s*(?:[\w<>\[\].]+\s+)?(\w+)\s*=\s*(.+);\s*$',stmt,re.S)
        if am and '==' not in stmt.split('=')[0]:
            var=am.group(1); rhs=am.group(2).strip()
            arr=re.search(r'\{\s*(.*)\s*\}$',rhs,re.S)
            if arr and ('MT.' in rhs or 'OP.' in rhs or rhs.startswith('"')):
                assigns_list[var]=[t.strip() for t in split_top(arr.group(1)) if t.strip()]
            elif re.match(r'^(MT\.|OP\.|FL\.|")',rhs):
                assigns[var]=rhs
            elif re.fullmatch(r'\w+',rhs) and rhs in assigns:
                assigns[var]=assigns[rhs]
        if 'RecipeMapHandler' in stmt and '.add(' in stmt:
            fstats['excluded_handler_definition']+=1; return
        if 'addListener' in stmt and 'Loader_OreProcessing' in stmt:
            fstats['excluded_listener_definition']+=1; return
        # helper inline (local call statement, possibly class-qualified)
        hm=re.match(r'\s*(?:\w+\.)?(\w+)\((.*)\);\s*$',stmt,re.S)
        stmts_to_parse=[stmt]
        helper_names=[]
        if hm and hm.group(1) in helpers and hm.group(1) not in ('addRecipe',):
            actual_pre=split_top(hm.group(2))
            cands=[h for h in helpers[hm.group(1)] if len(h['params'])==len(actual_pre)]
            h=(cands[0] if cands else helpers[hm.group(1)][0])
            # skip helpers whose body mainly defines handlers
            if 'RecipeMapHandler' in h['body']:
                fstats['excluded_handler_helper_call']+=1; return
            actual=split_top(hm.group(2))
            stmts_to_parse=[]
            for sub in split_statements_simple(h['body']):
                if 'addRecipe' not in sub: continue
                s2=sub
                for pname,pval in zip(h['params'],actual):
                    s2=re.sub(r'\b'+re.escape(pname)+r'\b',pval,s2)
                stmts_to_parse.append(s2); helper_names.append(hm.group(1))
            fstats['helper_inlined_calls']+=1
        ctx=current_ctx()
        # cartesian loop values
        combos=[{}]
        loop_unres=False
        for fr in ctx:
            vals=fr.get('values')
            if vals is None:
                loop_unres=True; continue
            new=[]
            for c in combos:
                for v in vals:
                    c2=dict(c); c2[fr['var']]=v; new.append(c2)
                    if len(new)>2000: break
            combos=new
            if len(combos)>2000: break
        for st in stmts_to_parse:
            for combo in combos:
                s3=st
                # loop var substitution (skip inside string literals approximately by simple sub)
                for var,val in combo.items():
                    s3=re.sub(r'\b'+re.escape(var)+r'\b',val,s3)
                for fr in stack:
                    if fr.get('reg_expr'):
                        s3=s3.replace('aEvent.mStack',fr['reg_expr'])
                # assignments substitution for fluid/material vars (only if token is whole var and rhs is literal expr)
                for var,rhs in assigns.items():
                    if var in combo: continue
                    if re.match(r'^(MT\.|OP\.|FL\.|")',rhs):
                        s3=re.sub(r'\b'+re.escape(var)+r'\b',rhs,s3)
                parsed=parse_addrecipe_stmt(s3,rel,lineno)
                for r in parsed:
                    r['src_tag']=tag; r['generation']='loop' if ctx else 'literal'
                    if loop_unres: r['loop_unresolved']=True
                    if helper_names: r['helper']=helper_names[0]
                    if in_listener: r['listener_template']=True
                    if r.get('field')=='DecompTemplate': r['template_phaseB']=True
                    r['loop_vars']={k:v for k,v in combo.items()}
                    all_recipes.append(r)
                    fstats['parsed']+=1
    for idx,rawline in enumerate(lines,1):
        line=rawline
        nostr=strip_strings(line)
        if buf.strip().strip('{}').strip()=='' and buf.strip():
            buf=''; buf_line=None; paren=0
        # loop header detection at statement start
        if not buf.strip():
            fm=re.search(r'for\s*\(\s*(?:[\w<>\[\].]+\s+)?(\w+)\s*:\s*(.+?)\)\s*(\{)?\s*$',line)
            if fm:
                vals=loop_values(fm.group(2),assigns_list)
                if '{' in line:
                    stack.append({'var':fm.group(1),'values':vals,'exit_depth':depth,'header':fm.group(0)[:160]})
                else:
                    pending_loop={'var':fm.group(1),'values':vals}
                depth+=line.count('{')-line.count('}')
                continue
            # index for header: track as unresolved loop frame (no var values) to flag
            if re.search(r'for\s*\(\s*(?:int\s+)?\w+\s*=',line) and '{' in line:
                stack.append({'var':None,'values':None,'exit_depth':depth,'header':line.strip()[:160],'index_loop':True})
                depth+=line.count('{')-line.count('}')
                continue
            if 'addListener(' in line and 'IOreDictListenerEvent' in line:
                dm=re.search(r'(OP\.\w+)\.dat\((MT\.[\w.]+)\)',line)
                pending_reg=f"{dm.group(1)}.mat({dm.group(2)}, 1L)" if dm else None
            # listener callback before generic method detection
            if 'onOreRegistration' in line and '{' in line:
                stack.append({'var':None,'values':None,'exit_depth':depth,'header':'listener','listener':True,'reg_expr':pending_reg})
                pending_reg=None
                depth+=line.count('{')-line.count('}')
                continue
            # method start: clear assigns
            mmeth=re.search(r'(?:public|private|protected)\s+(?:static\s+)?[\w<>\[\].]+\s+(\w+)\s*\(',line)
            if mmeth and '{' in line:
                assigns={}; assigns_list={}
                stack.append({'var':None,'values':None,'exit_depth':depth,'header':'method','method':mmeth.group(1),'skip_direct':mmeth.group(1) in helpers})
                depth+=line.count('{')-line.count('}')
                continue
        if buf_line is None and line.strip(): buf_line=idx
        buf+=line+'\n'
        paren+=nostr.count('(')-nostr.count(')')
        opens=nostr.count('{'); closes=nostr.count('}')
        depth+=opens-closes
        in_listener=any(fr.get('listener') for fr in stack)
        if pending_loop is not None and buf.strip():
            stack.append({'var':pending_loop['var'],'values':pending_loop['values'],'exit_depth':depth-1,'header':'pending','pending':True})
            pending_loop=None
        if paren<=0 and '{' in nostr and not buf.rstrip().endswith(';') and '=' not in buf and 'addRecipe' not in buf and 'GameRegistry' not in buf:
            buf=''; buf_line=None
        if paren<=0 and buf.rstrip().rstrip().endswith(';'):
            stmt=buf; buf=''; ln=buf_line or idx; buf_line=None; paren=0
            # if statement is a guard continue inside loop: flag via counter only
            process_stmt(stmt,ln,in_listener)
            # pop pending single-statement loop frame
            stack=[fr for fr in stack if not fr.get('pending')]
        # pop frames whose exit_depth >= depth (block closed)
        stack=[fr for fr in stack if depth>fr.get('exit_depth',-999)]
    per_file_stats[tag]=dict(fstats)
    print(tag,'parsed',fstats.get('parsed',0),'helpers',len(helpers),'excl_listener',fstats.get('excluded_listener_template',0),'excl_handlerdef',fstats.get('excluded_handler_definition',0))

print('TOTAL parsed recipes pre-filter:',len(all_recipes))
json.dump({'per_file':per_file_stats,'total_parsed':len(all_recipes)},open(ROOT/'spec04/chem_parse_stats.json','w',encoding='utf-8'),ensure_ascii=False,indent=1)
# save raw parsed for filter stage
json.dump(all_recipes,open(ROOT/'spec04/chem_raw.json','w',encoding='utf-8'),ensure_ascii=False)
print('raw saved')

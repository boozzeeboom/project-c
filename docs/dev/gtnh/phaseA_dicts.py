import pathlib, re, json, collections
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
D2=ROOT/'decompiled2/gregapi/data'
SUB=ROOT/'decompiled-subset'
OUT=ROOT/'catalog'; OUT.mkdir(exist_ok=True)

REAL={'Fe','WroughtIron','Cu','Sn','Zn','Al','Pb','Ni','Cr','Mn','W','Ag','Au','Si','C','Graphite',
 'Steel','StainlessSteel','Bronze','Brass','Constantan','Cupronickel','SolderingAlloy'}
REAL_RARE={'Pt','Ir','Rh'}
QUESTIONABLE={'IronCast','PigIron','BlackSteel','DamascusSteel','HSLA','Os','Osmium'}
PILOT_PREVIEW={'Fe','WroughtIron','Steel','Cu','Sn','Zn','Al','Pb','Ni','Bronze','Brass','StainlessSteel','Rubber'}
ELEMENT_ALIAS={'Iron':'Fe','Copper':'Cu','AnnealedCopper':'Cu','Aluminium':'Al','Aluminum':'Al','Nickel':'Ni','Chromium':'Cr','Manganese':'Mn','Lead':'Pb','Silver':'Ag','Gold':'Au','Tin':'Sn','Zinc':'Zn','Tungsten':'W','Silicon':'Si','Carbon':'C','Platinum':'Pt','Iridium':'Ir','Rhodium':'Rh'}
def status(field, qual):
    if qual.startswith('STONES.'): return 'neutral_real'
    if qual.startswith('WOODS.'): return 'neutral_real'
    if qual.startswith('UNUSED.') or qual.startswith('DATA.'): return 'excluded_invalid'
    canon=ELEMENT_ALIAS.get(field)
    if canon in REAL: return 'real'
    if canon in REAL_RARE: return 'real_rare'
    if field in REAL: return 'real'
    if field in REAL_RARE: return 'real_rare'
    if field in QUESTIONABLE or 'Osmium' in field: return 'questionable'
    if field=='Rubber': return 'neutral_real'
    NEUTRAL_PREFIX=('Wood','Stone')
    NEUTRAL={'Coal','Coke','Charcoal','Flint','Sand','RedSand','Clay','Glass','Ice','Paper','Leather','Wax','Salt','NaCl','Ash','Calcite','Marble','Limestone','Dolomite','Chalk','Obsidian','Netherrack','Endstone','Bedrock','Gravel','Dirt','Water','Lava','Snow','Soil','Peat','Moss','Bones','Bone','Empty','NULL'}
    if field in NEUTRAL or field.startswith(NEUTRAL_PREFIX): return 'neutral_real'
    if qual.startswith('OREMATS.'): return 'excluded_oremat'
    return 'excluded'

def first_strings(s):
    return re.findall(r'"([^"]*)"',s)

def parse_assignment_rhs(rhs):
    """return dict factory,id,internal,local,tags,alias"""
    rhs=rhs.strip().rstrip(';')
    tags=sorted(set(re.findall(r'TD\.(\w+\.\w+)',rhs)))
    sl=re.search(r'\.setLocal\("([^"]*)"\)',rhs)
    local=sl.group(1) if sl else None
    # alias: bare identifier or MT.xxx
    m=re.match(r'^(?:MT\.)?(\w+(?:\.\w+)?)$',rhs)
    if m and 'MT.' not in rhs.split('(')[0] and '(' not in rhs:
        return {'alias_of':m.group(1),'factory':None,'tags':tags,'local':local,'internal':None,'id':None}
    fm=re.search(r'MT\.(\w+)\((.*)$',rhs)
    if fm:
        fac=fm.group(1); args=fm.group(2)
        strs=first_strings(args.split(')')[0] if False else args)
        # id: first numeric arg
        idm=re.match(r'\s*(-?\d+)\s*,',args)
        internal=strs[0] if strs else None
        return {'alias_of':None,'factory':fac,'tags':tags,'local':local or internal,'internal':internal,'id':int(idm.group(1)) if idm else None}
    return {'alias_of':None,'factory':None,'tags':tags,'local':local,'internal':None,'id':None}

mt_files={'MT':'MT.java','STONES':'MT$STONES.java','WOODS':'MT$WOODS.java','OREMATS':'MT$OREMATS.java','UNUSED':'MT$UNUSED.java','TECH':'MT$TECH.java','DATA':'MT$DATA.java'}
materials={}
for qualname,fn in mt_files.items():
    p=D2/fn
    if not p.exists(): print('missing',fn); continue
    lines=p.read_text(errors='ignore').splitlines()
    lines_decl={}
    for i,line in enumerate(lines,1):
        dm=re.search(r'public static final OreDictMaterial (\w+)\s*(?:=\s*(.+?);?\s*)?$',line.strip())
        # chained assignments like "Cupronickel = Constantan = MT.x(...)" appear in init, not decl
        if 'public static final OreDictMaterial' in line:
            mm=re.search(r'OreDictMaterial\s+(?:\[\]\s*)?(\w+)',line)
            if mm:
                field=mm.group(1)
                qual=f'{qualname}.{field}' if qualname!='MT' else field
                entry={'qualified':qual,'field':field,'namespace':qualname,'source_file':fn,'decl_line':i}
                eq=line.split('=',1)
                if len(eq)>1 and eq[1].strip():
                    entry.update(parse_assignment_rhs(eq[1]))
                lines_decl[field]=entry
        # static-init assignments (not decl):  X = MT.factory(...);  or X = Y;  or A = B = MT...
        am=re.match(r'\s*(\w+(?:\s*=\s*\w+)*)\s*=\s*(.+);\s*$',line)
        if am and 'public static' not in line and ('MT.' in line or re.match(r'\s*\w+(\s*=\s*\w+)+\s*=',line)):
            lhs=[x.strip() for x in am.group(1).split('=')]
            rhs=am.group(2)
            parsed=parse_assignment_rhs(rhs)
            for field in lhs:
                if field in lines_decl:
                    e=lines_decl[field]
                    for k,v in parsed.items():
                        if v not in (None,[],''): e[k]=v
                    if len(lhs)>1: e['chain']=lhs
                elif re.match(r'^\w+$',field):
                    # assignment to undeclared here (may be nested class field declared elsewhere) - create stub
                    qual=f'{qualname}.{field}' if qualname!='MT' else field
                    e={'qualified':qual,'field':field,'namespace':qualname,'source_file':fn,'decl_line':None,'assign_line':i}
                    e.update(parsed); lines_decl[field]=e
    for field,e in lines_decl.items():
        qual=e['qualified']
        if qual in materials:
            # merge: keep first, fill empties
            old=materials[qual]
            for k,v in e.items():
                if old.get(k) in (None,[],'') and v not in (None,[],''): old[k]=v
            continue
        e.setdefault('alias_of',None); e.setdefault('factory',None); e.setdefault('internal',e['field']); e.setdefault('local',e.get('internal') or e['field']); e.setdefault('tags',[]); e.setdefault('id',None)
        e['status']=status(e['field'],qual)
        e['pilot_candidate']= (e['field'] in PILOT_PREVIEW and qualname=='MT')
        materials[qual]=e
print('materials total',len(materials))
print('by status',collections.Counter(m['status'] for m in materials.values()))
print('by namespace',collections.Counter(m['namespace'] for m in materials.values()))

# OP
op_text=(D2/'OP.java').read_text(errors='ignore')
prefixes=[]
for i,line in enumerate(op_text.splitlines(),1):
    m=re.search(r'public static final OreDictPrefix\s+(?:\[\]\s*)?(\w+)',line)
    if not m: continue
    field=m.group(1)
    is_array='OreDictPrefix[]' in line
    tags=sorted(set(re.findall(r'TD\.(\w+\.\w+)',line)))
    cm=re.search(r'OP\.create\("([^"]*)"(?:\s*,\s*"([^"]*)"(?:\s*,\s*"([^"]*)"(?:\s*,\s*"([^"]*)")?)?)?',line)
    um=re.search(r'OP\.unused\("([^"]*)"\)',line)
    am=re.search(r'=\s*(\w+)\s*;\s*$',line.strip())
    ms=re.search(r'\.(?:setMaterialStats|setOreStats)\((0x[0-9A-Fa-f]+|\d+)L\)',line)
    amt=None
    if ms:
        v=ms.group(1); amt=int(v,16) if v.startswith('0x') else int(v)
    cond=re.findall(r'setCondition\((?:TD\.(\w+\.\w+))',line)
    e={'field':field,'is_array':is_array,'source_line':i,'tags':tags,'condition_tags':cond,'m_amount_stats':amt,'alias_of':None,'internal':None,'local':None}
    if is_array:
        members=re.findall(r'\{([^}]*)\}',line)
        e['members']=members[0].split(',') if members else []
        e['internal']=field
    elif cm:
        e['internal']=cm.group(1); e['local']=cm.group(2); e['material_pre']=cm.group(3); e['material_post']=cm.group(4)
    elif um:
        e['internal']=um.group(1); cat=re.search(r'setCategoryName\("([^"]*)"\)',line); e['local']=cat.group(1) if cat else um.group(1); e['unused']=True
    elif am:
        e['alias_of']=am.group(1); e['internal']=field
    else:
        e['internal']=field
    prefixes.append(e)
print('prefixes total',len(prefixes),'arrays',sum(1 for p in prefixes if p['is_array']),'unused',sum(1 for p in prefixes if p.get('unused')),'create',sum(1 for p in prefixes if p.get('internal') and not p.get('unused') and not p['is_array']))

# ANY
any_text=(D2/'ANY.java').read_text(errors='ignore')
any_fields=[]
for line in any_text.splitlines():
    m=re.search(r'public static final OreDictMaterial (\w+)',line)
    if m: any_fields.append(m.group(1))
any_exp={}
for line in any_text.splitlines():
    m=re.match(r'\s*(\w+)\.',line)
    if not m: continue
    f=m.group(1)
    if f not in any_fields: continue
    e=any_exp.setdefault(f,{'field':f,'re_registrations':[],'steal_targets':[]})
    rr=re.search(r'addReRegistrationToThis\(([^)]*)\)',line)
    if rr:
        e['re_registrations']+=re.findall(r'MT\.((?:\w+\.)?\w+)',rr.group(1))
    st=re.findall(r'\.steal\((MT\.(?:\w+\.)?\w+)',line)
    e['steal_targets']+=st
# mToThis via MT.glowstone() factory: factory body does .put(..., ANY.Glowstone, ...) -> put(Object) calls addReRegistrations(ANY.Glowstone) -> ANY.Glowstone.mToThis.add(material)
mt_main=(D2/'MT.java').read_text(errors='ignore')
glow_fields=[]
for line in mt_main.splitlines():
    gm=re.match(r'\s*(\w+)\s*=\s*MT\.glowstone\(',line)
    if gm: glow_fields.append(gm.group(1))
if 'Glowstone' in any_exp:
    cur=any_exp['Glowstone']['re_registrations']
    for f in glow_fields:
        if f not in cur: cur.append(f)
    any_exp['Glowstone']['mToThis_factory_glowstone']=glow_fields
print('ANY.Glowstone mToThis via MT.glowstone factory:',glow_fields)
print('ANY fields',len(any_fields),'with re_registrations',sum(1 for v in any_exp.values() if v['re_registrations']))

# IL enum
il_text=(D2/'IL.java').read_text(errors='ignore')
mm=re.search(r'public enum IL[^{]*\{(.*?);',il_text,re.S)
il_consts=[]
if mm:
    il_consts=[c.strip().split('(')[0].strip() for c in mm.group(1).split(',') if c.strip()]
print('IL enum constants',len(il_consts))

def write_json(name,obj):
    (OUT/name).write_text(json.dumps(obj,ensure_ascii=False,indent=1),encoding='utf-8')
    print('wrote',name)
write_json('mats.json',{'count':len(materials),'materials':sorted(materials.values(),key=lambda x:x['qualified'])})
write_json('prefixes.json',{'count':len(prefixes),'prefixes':prefixes})
write_json('any.json',{'count':len(any_fields),'fields':any_fields,'expansions':any_exp})
write_json('il.json',{'count':len(il_consts),'constants':il_consts})
excluded=[m for m in materials.values() if m['status'].startswith('excluded')]
write_json('excluded_materials.json',{'count':len(excluded),'by_status':collections.Counter(m['status'] for m in excluded),'by_namespace':collections.Counter(m['namespace'] for m in excluded),
 'questionable':[m['qualified'] for m in materials.values() if m['status']=='questionable'],
 'real_rare':[m['qualified'] for m in materials.values() if m['status']=='real_rare'],
 'real':[m['qualified'] for m in materials.values() if m['status']=='real'],
 'neutral_real_count':sum(1 for m in materials.values() if m['status']=='neutral_real')})

# LoaderItemData pairs with simple loop expansion
lid=(SUB/'gregapi/load/LoaderItemData.java').read_text(errors='ignore').splitlines()
# nested material lists from MT files for STONES.values()-style loops: use field lists per namespace
ns_fields=collections.defaultdict(list)
for m in materials.values(): ns_fields[m['namespace']].append(m['qualified'])
pairs=[]; unresolved=collections.Counter()
def split_args(s):
    args=[];depth=0;cur='';instr=False
    for ch in s:
        if ch=='"' and (not cur or cur[-1]!='\\'): instr=not instr
        if not instr:
            if ch in '([{': depth+=1
            elif ch in ')]}': depth-=1
            elif ch==',' and depth==0:
                args.append(cur.strip());cur='';continue
        cur+=ch
    if cur.strip(): args.append(cur.strip())
    return args
def resolve_expr(expr, ctx, want):
    """returns list of resolved names or None"""
    expr=expr.strip()
    expr=re.sub(r'\(\w+(?:\.\w+)*\)\s*','',expr)  # casts at start-ish
    m=re.fullmatch(r'OP\.(\w+)',expr)
    if m and want=='prefix': return [m.group(1)]
    m=re.fullmatch(r'MT\.((?:\w+\.)?\w+)',expr)
    if m and want=='material': return [m.group(1)]
    m=re.fullmatch(r'(\w+)',expr)
    if m and expr in ctx: return ctx[expr]
    return None
depth=0
stack=[]  # (depth_after_open, {var:[values]}, header)
for idx,line in enumerate(lid,1):
    # loop headers (enhanced for)
    fm=re.search(r'for\s*\(\s*(?:[\w<>\[\].]+\s+)?(\w+)\s*:\s*(.+?)\)\s*\{',line)
    ctx={}
    for _,c,_ in stack: ctx.update(c)
    if fm:
        var=fm.group(1); it=fm.group(2).strip()
        vals=None
        am=re.search(r'\{([^}]*)\}',it)
        if am and ('MT.' in am.group(1) or 'OP.' in am.group(1)):
            toks=re.findall(r'(?:MT|OP)\.((?:\w+\.)?\w+)',am.group(1)); vals=toks
        elif 'MT.STONES' in it: vals=ns_fields['STONES']
        elif 'MT.WOODS' in it: vals=ns_fields['WOODS']
        elif 'MT.OREMATS' in it: vals=ns_fields['OREMATS']
        elif '.mToThis' in it or 'VALUES' in it: vals=None
        stack.append((depth+line.count('{')-line.count('}'), {var:vals} if vals else {}, fm.group(0)[:120]))
    # update depth after processing loops later; uses ctx from enclosing
    if 'OM.reg(' in line:
        # extract outermost call args
        start=line.index('OM.reg(')+len('OM.reg(')
        d=0;end=None;instr=False
        for j in range(start,len(line)):
            ch=line[j]
            if ch=='"': instr=not instr
            if not instr:
                if ch=='(': d+=1
                elif ch==')':
                    if d==0: end=j;break
                    d-=1
        if end is None: unresolved['unclosed']+=1
        else:
            args=split_args(line[start:end])
            if len(args)>=2:
                prefs=resolve_expr(args[0],ctx,'prefix')
                mats=resolve_expr(args[1],ctx,'material')
                gen='loop' if stack else 'literal'
                if prefs and mats:
                    for p in prefs:
                        for mt_ in mats:
                            hint=re.search(r'ST\.mkic\("([^"]+)"',args[2]) if len(args)>2 else None
                            pairs.append({'prefix':p,'material':mt_,'source_file':'LoaderItemData.java','source_line':idx,'item_hint':hint.group(1) if hint else None,'generation':gen})
                else:
                    unresolved['prefix' if not prefs else 'material']+=1
    depth+=line.count('{')-line.count('}')
    while stack and depth<stack[-1][0]:
        stack.pop()
print('pairs expanded',len(pairs),'distinct',len(set((p['prefix'],p['material']) for p in pairs)),'unresolved lines',dict(unresolved))
write_json('pairs_loaderitemdata.json',{'count':len(pairs),'distinct':len(set((p['prefix'],p['material']) for p in pairs)),'unresolved':dict(unresolved),'pairs':pairs})
summary={'materials':len(materials),'by_status':dict(collections.Counter(m['status'] for m in materials.values())),
 'prefixes':len(prefixes),'any_fields':len(any_fields),'il_constants':len(il_consts),
 'pairs_expanded':len(pairs),'pairs_distinct':len(set((p['prefix'],p['material']) for p in pairs)),'pairs_unresolved_lines':dict(unresolved)}
write_json('dict_summary.json',summary)
print(json.dumps(summary,ensure_ascii=False,indent=1))

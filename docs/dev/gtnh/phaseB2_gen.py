import pathlib, re, json, collections, csv, math
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
OUT=ROOT/'catalog'
SUB=ROOT/'decompiled-subset'
B2DIR=ROOT/'decompiledB2'
# --- execute Phase B stage1 generator namespace (dicts/tags/pairs/evaluators) ---
exec(open(ROOT/'phaseB_gen.py',encoding='utf-8').read())
print('\n===== PHASE B2 =====')
ANY_EXP=json.loads((OUT/'any.json').read_text(encoding='utf-8'))['expansions']
S2=collections.Counter()
B2EXT_QUEST={'SteelGalvanized','IronMagnetic','SteelMagnetic','TinAlloy','BatteryAlloy'}
def b2_status(q):
    if q in B2EXT_QUEST: return 'questionable'
    return MAT.get(q,{}).get('status','excluded_unknown')
PILOT_ALL=list(PILOT_MATS)+[q for q in B2EXT_QUEST if q in MAT and q not in PILOT_MATS]
TIER_TOKENS={'Basic','Good','Advanced','Elite','Master','Ultimate','Quantum','Primitive','Empty'}
def pair_src2(prefix,matq):
    s=pair_src(prefix,matq)
    if s: return s
    cond=OP_COND.get(prefix)
    if cond:
        v,u=eval_tag_expr(cond,EFF_TAGS.get(matq,set()))
        if v: return 'generator'
    return None
TOOL_CHARS={'a':'craftingToolAxe','b':'craftingToolBlade','c':'craftingToolCrowbar','d':'craftingToolScrewdriver','e':'craftingToolDrill','f':'craftingToolFile','g':'craftingToolHandDrill','h':'craftingToolHardHammer','i':'craftingToolSolderingIron','j':'craftingToolSolderingMetal','k':'craftingToolKnife','l':'craftingToolMagnifyingGlass','n':'craftingToolMonkeyWrench','o':'craftingToolBendingCylinderSmall','p':'craftingToolDrawplate','q':'craftingToolScissors','r':'craftingToolSoftHammer','s':'craftingToolSaw','v':'craftingToolSawAxe','w':'craftingToolWrench','x':'craftingToolWireCutter','y':'craftingToolChisel','z':'craftingToolBendingCylinder'}
def any_expansions(tok):
    e=ANY_EXP.get(tok,{})
    regs=e.get('re_registrations',[])
    out=[]
    for r in regs:
        out.append(r if r in MAT else r)
    return out
def mat_pass(q):
    if q is None: return True
    if q in TIER_TOKENS: return True
    return b2_status(q) in ('real','questionable','neutral_real','real_rare') and q not in ('Pt','Ir','Rh','Platinum','Iridium','Rhodium')
def collect_materials(entries):
    ms=set()
    for e in entries:
        if e.get('material'): ms.add(e['material'])
        if e.get('material_any'):
            for x in any_expansions(e['material_any']): ms.add(x)
    return ms

B2=[]
def emit(source_kind,map_field,map_internal,template_source,inputs,outputs,tools,eu=None,dur=None,extra=None):
    mats=collect_materials(inputs+outputs)
    any_exp_mats=set()
    for e in inputs+outputs:
        if e.get('material_any'): any_exp_mats.update(any_expansions(e['material_any']))
    bad=[m for m in mats if not mat_pass(m) and m not in any_exp_mats]
    # ANY tokens: pass if at least one expansion is pilot-ok (token recorded, not expanded materials)
    for e in inputs+outputs:
        if e.get('material_any'):
            exps=any_expansions(e['material_any'])
            if exps and not any(mat_pass(x) for x in exps):
                bad.append('ANY.'+e['material_any'])
    if bad:
        S2[f'dropped_material_{source_kind}']+=1
        for b in bad: S2[f'dropped_mat_{b}']+=1
        return None
    quest=[m for m in mats if b2_status(m)=='questionable']
    mi=MAPINFO.get(map_field) if map_field else None
    fluid_class=(mi['fluid_class'] if mi else ('F2' if map_field=='Bath' else 'F0'))
    rec={'map_field':map_field,'map_internal':map_internal,'category':None,'fluid_class':fluid_class,
         'generation_kind':('handler' if source_kind=='welder_handler' else 'listener' if source_kind=='craftfrom' else 'literal'),
         'source_kind':source_kind,'template_source':template_source,
         'source_file':template_source.split(':')[0],'source_line':(int(re.search(r':(\d+)',template_source).group(1)) if re.search(r':(\d+)',template_source) else None),
         'pair_source':(extra or {}).get('pair_source'),'inputs':inputs,'fluid_inputs':(extra or {}).get('fluid_inputs',[]),
         'outputs':outputs,'fluid_outputs':(extra or {}).get('fluid_outputs',[]),
         'tools':tools,'eu_t':eu,'duration_ticks':dur,'eu_total':(eu*dur if isinstance(eu,(int,float)) and isinstance(dur,(int,float)) else None),
         'manual':source_kind in ('craftfrom','advanced_literal') and eu is None,
         'materials':sorted(mats),'questionable_materials':quest,
         'byproducts':[],'unresolved_refs':(extra or {}).get('unresolved_refs',[])}
    if (extra or {}).get('pattern'): rec['pattern']=(extra or {})['pattern']
    B2.append(rec)
    S2[f'generated_{source_kind}']+=1
    return rec
def ientry(prefix,matq,amt=1,psrc=None,ref=None,any_tok=None):
    e={'kind':'item','prefix':prefix,'material':matq,'ore_name':(f"{prefix}{(MAT.get(matq,{}).get('internal') or matq.split('.')[-1]) if matq else ''}" if prefix else None),'amount':amt,'amount_mb':None,'chance':None}
    if psrc: e['pair_source']=psrc
    if ref: e['ref']=ref
    if any_tok: e['material_any']=any_tok; e['material']=None
    return e
def rentry(ref,amt=1):
    return {'kind':'item','prefix':None,'material':None,'ore_name':None,'ref':ref,'amount':amt,'amount_mb':None,'chance':None}

# ---------- Welder handlers ----------
WELDER_FORMS={'rotor','casingMachine','casingMachineDouble','casingMachineQuadruple','casingMachineDense','plate','stick','stickLong','ingotDouble','ingotTriple','ingotQuadruple','ingotQuintuple','blockSolid'}
for lineno,line in enumerate(h_lines,1):
    if 'RM.Welder.add(' not in line: continue
    hm=re.search(r'new (RecipeMapHandler\w+)\(',line)
    if not hm: continue
    start=line.index('(',hm.start())
    inside,endpos=extract_balanced(line,start)
    if inside is None: continue
    args=split_top_commas(inside)
    # parse Prefix forms (15 single / 19 double)
    in_prefs=[];in_amts=[];out_prefs=[];out_amts=[];eu=None;dur=None;mult=0;fluid_in_expr=None;cond_expr='null';add_in=None
    if len(args)==19:
        in_prefs=[parse_prefix_arg(args[0]),parse_prefix_arg(args[2]) if args[2]!='null' else None]; in_amts=[parse_int_arg(args[1]),parse_int_arg(args[3])]
        fluid_in_expr=args[4]; eu=parse_int_arg(args[5]); dur=parse_int_arg(args[6]); mult=parse_int_arg(args[7]) or 0
        out_prefs=[parse_prefix_arg(args[9])]; out_amts=[parse_int_arg(args[10])]
        if args[11]!='null': out_prefs.append(parse_prefix_arg(args[11])); out_amts.append(parse_int_arg(args[12]))
        add_in=args[13]; cond_expr=args[18]
    elif len(args)==15:
        in_prefs=[parse_prefix_arg(args[0])]; in_amts=[parse_int_arg(args[1])]
        fluid_in_expr=args[2]; eu=parse_int_arg(args[3]); dur=parse_int_arg(args[4]); mult=parse_int_arg(args[5]) or 0
        out_prefs=[parse_prefix_arg(args[7])] if args[7]!='null' else []; out_amts=[parse_int_arg(args[8])]
        add_in=args[9]; cond_expr=args[14]
    else:
        S2[f'welder_args_{len(args)}']+=1; continue
    in_prefs=[p for p in in_prefs if p]; 
    if not out_prefs or out_prefs[0] not in WELDER_FORMS:
        S2['welder_form_skip']+=1; continue
    if fluid_in_expr not in ('CS.NF','null',None):
        S2['welder_fluid_nonempty']+=1
    for matq in PILOT_ALL:
        ok,unres=eval_mat_condition(cond_expr,matq)
        if not ok: S2['welder_cond_fail']+=1; continue
        ps=[]
        good=True
        for p in in_prefs:
            s=pair_src2(p,matq)
            if not s: good=False; S2['welder_pair_in']+=1; break
            ps.append(s)
        if not good: continue
        for p in out_prefs:
            s=pair_src2(p,matq)
            if not s: good=False; S2['welder_pair_out']+=1; break
            ps.append(s)
        if not good: continue
        units_in=sum((PREF.get(p,{}).get('m_amount_stats') or UNIT)*a for p,a in zip(in_prefs,in_amts))
        units_out=sum((PREF.get(p,{}).get('m_amount_stats') or UNIT)*a for p,a in zip(out_prefs,out_amts))
        duration=dur if (dur and dur>0) else max(1,units(max(units_in,units_out),UNIT,(mult*(quality_of(matq)+1)) if mult else (quality_of(matq)+1),True) or 1)
        inputs=[ientry(p,matq,a,pair_src2(p,matq)) for p,a in zip(in_prefs,in_amts)]
        if add_in and add_in not in ('CS.NI','null'):
            inputs.append(rentry(add_in[:70],0))
        outputs=[ientry(p,matq,a,pair_src2(p,matq)) for p,a in zip(out_prefs,out_amts)]
        for e in outputs: e['chance']=10000
        emit('welder_handler','Welder','gt.recipe.welder',f'Loader_Recipes_Handlers.java:{lineno}',inputs,outputs,[],eu=eu,dur=duration,
             extra={'pair_source':'generator','unresolved_refs':(['condition_unresolved'] if unres else [])})
print('welder done:',{k:v for k,v in S2.items() if 'welder' in k})

# ---------- shared shaped-pattern helpers ----------
MIT_PATH=B2DIR/'gregtech/items/MultiItemTechnological.java'
mit_lines=MIT_PATH.read_text(errors='ignore').splitlines()
# IL arrays
il_text=(ROOT/'decompiled2/gregapi/data/IL.java').read_text(errors='ignore')
IL_ARRAYS={}
for arr in ['MOTORS','CONVEYERS','PISTONS','ROBOT_ARMS','EMITTERS','SENSORS','PUMPS','FIELD_GENERATORS']:
    mm=re.search(arr+r'\s*=\s*new IL\[\]\{([^}]*)\}',il_text)
    if mm: IL_ARRAYS[arr]=[x.strip() for x in mm.group(1).split(',') if x.strip()]
print('IL arrays:',{k:len(v) for k,v in IL_ARRAYS.items()})
# MT.DATA arrays
data_text=(ROOT/'decompiled2/gregapi/data/MT$DATA.java').read_text(errors='ignore')
def data_array(name):
    mm=re.search(name+r'\s*=\s*new OreDict\w+\[\]\{([^}]*)\}',data_text)
    if not mm: return []
    out=[]
    for tok in mm.group(1).split(','):
        tok=tok.strip()
        m2=re.search(r'\.dat\((?:MT\.)?((?:\w+\.)?\w+)\)',tok) or re.search(r'\.dat\((ANY\.\w+)\)',tok)
        pref=re.search(r'OP\.(\w+)\.dat',tok)
        if m2: out.append((pref.group(1) if pref else None,m2.group(1)))
        elif 'ANY.Cu' in tok: out.append((pref.group(1) if pref else None,'ANY.Cu'))
    return out
DATA_CABLES01=data_array('CABLES_01'); DATA_CABLES04=data_array('CABLES_04'); DATA_WIRES01=data_array('WIRES_01'); DATA_WIRES04=data_array('WIRES_04'); DATA_CIRCUITS=data_array('CIRCUITS')
ELECTRIC_T=[x.strip() for x in re.search(r'Electric_T = new OreDictMaterial\[\]\{([^}]*)\}',data_text).group(1).split(',')]
FLUX_T=[x.strip() for x in re.search(r'Flux_T = new OreDictMaterial\[\]\{([^}]*)\}',data_text).group(1).split(',')]
print('Electric_T:',ELECTRIC_T)
print('CABLES_01 first:',DATA_CABLES01[:6])

def resolve_ingredient(expr,ctx):
    """ctx: {'i':tier_or_None,'aMat':matq_or_None,'tMat':matq_or_None} returns entry or None to skip"""
    e=expr.strip()
    for _ in range(4):
        e2=re.sub(r'^\(\s*(?:Object|ItemStack|OreDictItemData)\s*\)\s*','',e)
        e2=re.sub(r'^\(\((?:Object|ItemStack|OreDictItemData)\)(.+)\)$','\\1',e2.strip()) if e2.strip().startswith('((') else e2
        if e2==e: break
        e=e2.strip()
    if e in ('null','CS.NI'): return None
    # MT.DATA arrays with index
    m=re.fullmatch(r'MT\.DATA\.(CABLES_01|CABLES_04|WIRES_01|WIRES_04|CIRCUITS)\[(\d+|i)\]',e)
    if m:
        arr={'CABLES_01':DATA_CABLES01,'CABLES_04':DATA_CABLES04,'WIRES_01':DATA_WIRES01,'WIRES_04':DATA_WIRES04,'CIRCUITS':DATA_CIRCUITS}[m.group(1)]
        idx=ctx.get('i') if m.group(2)=='i' else int(m.group(2))
        if idx is None or idx>=len(arr): return rentry(e,1)
        pref,matq=arr[idx]
        if matq and matq.startswith('ANY.'):
            return ientry(pref,None,1,any_tok=matq[4:])
        return ientry(pref,matq,1)
    m=re.fullmatch(r'CS\.OD_CIRCUITS\[(\d+|i)\]',e)
    if m:
        idx=ctx.get('i') if m.group(1)=='i' else int(m.group(1))
        tierm=DATA_CIRCUITS[idx][1] if idx is not None and idx<len(DATA_CIRCUITS) else '?'
        ent=ientry('circuit',tierm,1); ent['ref']=f'CS.OD_CIRCUITS[{idx}]'; ent['tier_token']=True
        return ent
    m=re.fullmatch(r'MT\.DATA\.Electric_T\[(\d+|i)\]',e)
    if m:
        idx=ctx.get('i') if m.group(1)=='i' else int(m.group(1))
        return ientry(None,ELECTRIC_T[idx] if idx is not None and idx<len(ELECTRIC_T) else None,1)
    m=re.fullmatch(r'MT\.DATA\.Flux_T\[(\d+|i)\]',e)
    if m:
        idx=ctx.get('i') if m.group(1)=='i' else int(m.group(1))
        return ientry(None,FLUX_T[idx] if idx is not None and idx<len(FLUX_T) else None,1)
    # OP.dat / OP.mat
    m=re.match(r'OP\.(\w+)\.(?:dat|mat)\((.*)\)$',e,re.S)
    if m:
        pref=m.group(1); inner=m.group(2); parts=split_top_commas(inner)
        mat_e=parts[0].strip() if parts else ''
        amt=1
        if len(parts)>1:
            av=parse_int_arg(parts[1]); amt=av if av is not None else 1
        dm=re.fullmatch(r'MT\.DATA\.(Electric_T|Flux_T)\[(\d+|i)\]',mat_e)
        if dm:
            idx=ctx.get('i') if dm.group(2)=='i' else int(dm.group(2))
            arr=ELECTRIC_T if dm.group(1)=='Electric_T' else FLUX_T
            return ientry(pref,arr[idx] if idx is not None and idx<len(arr) else None,amt)
        if mat_e=='aMat' and ctx.get('aMat'):
            return ientry(pref,ctx['aMat'],amt)
        if mat_e=='tMat' and ctx.get('tMat'):
            return ientry(pref,ctx['tMat'],amt)
        if mat_e in ctx and ctx.get(mat_e):
            return ientry(pref,ctx[mat_e],amt)
        mm=re.fullmatch(r'MT\.((?:\w+\.)?\w+)',mat_e)
        if mm: return ientry(pref,mm.group(1),amt)
        mm=re.fullmatch(r'ANY\.(\w+)',mat_e)
        if mm: return ientry(pref,None,amt,any_tok=mm.group(1))
        if re.fullmatch(r'\w+',mat_e): return ientry(pref,mat_e,amt)
        return rentry(e[:80],amt)
    # bare MT.x
    m=re.fullmatch(r'MT\.((?:\w+\.)?\w+)',e)
    if m: return ientry(None,m.group(1),1)
    # aMat bare
    if e=='aMat' and ctx.get('aMat'): return ientry(None,ctx['aMat'],1)
    # IL refs (amount form first)
    m=re.match(r'IL\.(\w+)\.get\((\d+)L',e)
    if m: return rentry('IL.'+m.group(1),int(m.group(2)))
    m=re.match(r'IL\.(\w+)(?:\[(\d+|i)\])?(?:\.\w+\(.*\))?$',e,re.S)
    if m:
        arr=m.group(1); idxraw=m.group(2)
        if idxraw is not None and arr in IL_ARRAYS:
            idx=ctx.get('i') if idxraw=='i' else int(idxraw)
            const=IL_ARRAYS[arr][idx] if idx is not None and idx<len(IL_ARRAYS[arr]) else f'{arr}[{idxraw}]'
            return rentry('IL.'+const,1)
        return rentry('IL.'+arr,1)
    m=re.match(r'IL\.(\w+)\.get\((\d+)L',e)
    if m: return rentry('IL.'+m.group(1),int(m.group(2)))
    # aRegistry.getItem(id)
    m=re.search(r'aRegistry\.getItem\((\d+)\)',e)
    if m: return rentry(f'multiblock_{m.group(1)}',1)
    if e=='aRegistry.getItem()': return rentry('multiblock_current',1)
    # OD names / strings / items / blocks
    return rentry(e[:80],1)

def decode_shaped(rows,charmap,ctx):
    counts={}; tools=collections.Counter(); unres=[]
    for row in rows:
        for ch in row:
            if ch==' ': continue
            if ch in TOOL_CHARS: tools[TOOL_CHARS[ch]]+=1; continue
            if ch in charmap:
                ent=charmap[ch]
                key=json.dumps(ent,sort_keys=True)
                if key in counts: counts[key]['amount']+=1
                else: counts[key]=dict(ent); counts[key]['amount']=counts[key].get('amount',1)
            else: unres.append('char:'+ch)
    return list(counts.values()),[{'tool':t,'count':n} for t,n in tools.items()],unres

def parse_shaped_args(args):
    """args after output/bits: rows strings then pairs char,expr"""
    rows=[]; idx=0
    while idx<len(args) and re.fullmatch(r'(?:\(String\))?"[^"]*"',args[idx].strip()):
        rows.append(re.findall(r'"([^"]*)"',args[idx])[0]); idx+=1
    charmap_raw={}
    while idx+1<len(args)+0 and idx<len(args):
        cm=re.fullmatch(r"\(char\)'(.)'",args[idx].strip()) or re.fullmatch(r"Character\.valueOf\('(.)'\)",args[idx].strip())
        if cm and idx+1<len(args):
            charmap_raw[cm.group(1)]=args[idx+1]; idx+=2
        else: idx+=1
    return rows,charmap_raw

# ---------- CraftFrom ----------
CRAFT_FORMS={'rotor','gearGt','gearGtSmall','casingMachine','casingMachineDouble','casingMachineQuadruple','casingMachineDense','stick','stickLong','bolt','screw','ring','wireFine','wireGt01'}
def craftfrom_generate(lines,srcname):
    for lineno,line in enumerate(lines,1):
        if 'new OreProcessing_CraftFrom(' not in line: continue
        om=re.search(r'OP\.(\w+)\.addListener\(new OreProcessing_CraftFrom\(',line)
        if not om: om=re.search(r'(\w+)\.addListener\(new OreProcessing_CraftFrom\(',line)
        if not om: continue
        out_pref=om.group(1)
        start=line.index('new OreProcessing_CraftFrom(')+len('new OreProcessing_CraftFrom')
        inside,endpos=extract_balanced(line,line.index('(',line.index('new OreProcessing_CraftFrom')))
        if inside is None: continue
        args=split_top_commas(inside)
        if len(args)<9: continue
        out_amt=parse_int_arg(args[0]) or 1
        patterns=[]
        for grp in re.findall(r'\{((?:"[^"]*"(?:\s*,\s*"[^"]*")*))\}',args[2]):
            patterns.append(re.findall(r'"([^"]*)"',grp))
        specs=[]
        for a in args[3:6]:
            pm=re.search(r'OP\.(\w+)',a); specs.append(pm.group(1) if pm else 'plate')
        spec_objs=[args[6],args[7]]
        cond_expr=args[8] if len(args)>8 else 'null'
        if out_pref not in CRAFT_FORMS:
            S2[f'craftfrom_form_skip_{out_pref}']+=1; continue
        for matq in PILOT_ALL:
            ok,unres=eval_mat_condition(cond_expr,matq)
            if not ok: S2['craftfrom_cond_fail']+=1; continue
            if not pair_src2(out_pref,matq): S2['craftfrom_pair_out']+=1; continue
            # ingredient mapping per CraftFrom code
            def ing(pref): return ientry(pref,matq,1,pair_src2(pref,matq))
            cmap={'G':ing('gem'),'I':ing('ingot'),'P':ing('plate'),'C':ing('plateGem'),'S':ing('stick'),'T':ing('screw'),'N':ing('nugget'),
                  'V':ing('plate'),'W':ing('plate'),'X':ing(specs[0]),'Y':ing(specs[1]),'Z':ing(specs[2])}
            # specObj overrides for V/W if OP.dat exprs
            for key,sobj in (('V',spec_objs[0]),('W',spec_objs[1])):
                mm=re.search(r'OP\.(\w+)\.dat\(ANY\.(\w+)\)',sobj or '')
                if mm: cmap[key]=ientry(mm.group(1),None,1,any_tok=mm.group(2))
            if specs[0]=='plateDense' and matq=='Pb': cmap['X']=ing('plateDense')
            for pat in patterns:
                inputs,tools,unres2=decode_shaped(pat,cmap,{})
                # pair existence for ingredient entries with prefix+material
                bad=False
                for e in inputs:
                    if e.get('prefix') and e.get('material') and not pair_src2(e['prefix'],e['material']): bad=True; break
                if bad: S2['craftfrom_pair_in']+=1; continue
                outputs=[ientry(out_pref,matq,out_amt,pair_src2(out_pref,matq))]; outputs[0]['chance']=10000
                emit('craftfrom','ManualCrafting','minecraft:crafting_manual',f'{srcname}:{lineno}',inputs,outputs,tools,
                     extra={'pair_source':'generator','pattern':pat,'unresolved_refs':unres2+(['condition_unresolved'] if unres else [])})
op_lines=(SUB/'gregtech/loaders/b/Loader_OreProcessing.java').read_text(errors='ignore').splitlines()
craftfrom_generate(op_lines,'Loader_OreProcessing.java')
craftfrom_generate(h_lines,'Loader_Recipes_Handlers.java')
print('craftfrom done:',{k:v for k,v in S2.items() if 'craftfrom' in k})

# ---------- MIT literals ----------
# local names from addItem
LOCAL_NAMES={}
for lineno,line in enumerate(mit_lines,1):
    m=re.search(r'IL\.(\w+)(?:\[i\])?\.set\(this\.addItem\((\d+)(?:\s*\+\s*i)?,\s*"([^"]*)"',line)
    if m:
        LOCAL_NAMES[m.group(1)]=m.group(3)
        if '[i]' in line and m.group(1) in IL_ARRAYS:
            for idx,const in enumerate(IL_ARRAYS[m.group(1)]):
                LOCAL_NAMES[const]=m.group(3)+f' [tier{idx}]'
TARGET_ARRAYS={'MOTORS','CONVEYERS','PISTONS','ROBOT_ARMS','EMITTERS','SENSORS'}
def out_family_target(out_expr):
    m=re.search(r'IL\.(\w+)(?:\[(\d+|i)\])?',out_expr)
    if not m: return None
    name,idx=m.group(1),m.group(2)
    if name in TARGET_ARRAYS: return ('array',name,idx)
    if name.startswith(('Circuit_','Battery_')): return ('const',name,idx)
    return None

def parse_mit_shaped_line(line,lineno,ctx):
    """returns recipe or None"""
    om=re.search(r'CR\.shaped\(\(ItemStack\)(.+?),\s*\(long\)CR\.\w+(?:\s*\|\s*CR\.\w+)*\s*,',line)
    if not om: return None
    out_expr=om.group(1)
    fam=out_family_target(out_expr)
    if not fam: return None
    kind,name,idxraw=fam
    tier=ctx.get('i') if idxraw=='i' else (int(idxraw) if idxraw and idxraw.isdigit() else None)
    if kind=='array':
        const=IL_ARRAYS[name][tier] if tier is not None and tier<len(IL_ARRAYS[name]) else None
        if not const: return None
    else:
        const=name
    start=line.index('(',line.index('CR.shaped')) if False else None
    # args: balanced from CR.shaped(
    p=line.index('(',line.index('CR.shaped'))
    inside,endpos=extract_balanced(line,p)
    if inside is None: return None
    args=split_top_commas(inside)
    # args[0]=output, args[1]=bits, rest rows+pairs
    rows,charmap_raw=parse_shaped_args(args[2:])
    charmap={}
    for ch,expr in charmap_raw.items():
        ent=resolve_ingredient(expr,ctx)
        if ent is not None: charmap[ch]=ent
    inputs,tools,unres=decode_shaped(rows,charmap,ctx)
    outputs=[rentry('IL.'+const,1)]; outputs[0]['chance']=10000
    return emit('advanced_literal','ManualCrafting','minecraft:crafting_manual',f'MultiItemTechnological.java:{lineno}',inputs,outputs,tools,
                extra={'pattern':rows,'unresolved_refs':unres,'output_const':const})

# loop tracking for MIT (for i<10 block and ANY.Cu.mToThis loop)
mit_depth=0; mit_stack=[]
for lineno,line in enumerate(mit_lines,1):
    stripped=line.strip()
    ctx={}
    # loop headers
    lm=re.search(r'for\s*\(\s*(?:int\s+)?i\s*=\s*0;\s*i\s*<\s*(\d+);',line)
    loop_vals=None
    if lm:
        loop_vals=[{'i':v} for v in range(int(lm.group(1)))]
        mit_stack.append({'var':'i','values':loop_vals,'exit_depth':mit_depth})
        mit_depth+=line.count('{')-line.count('}')
        continue
    tm=re.search(r'for\s*\(\s*OreDictMaterial\s+(\w+)\s*:\s*ANY\.(\w+)\.mToThis\s*\)',line)
    if tm:
        vals=any_expansions(tm.group(2))
        mit_stack.append({'var':tm.group(1),'values':vals,'exit_depth':mit_depth,'tmat_loop':True})
        mit_depth+=line.count('{')-line.count('}')
        continue
    active=[fr for fr in mit_stack if fr.get('var')]
    combos=[{}]
    for fr in active:
        vals=fr['values']
        if isinstance(vals,list) and vals and isinstance(vals[0],dict):
            combos=[{**c,'i':v['i']} for c in combos for v in vals]
        elif isinstance(vals,list):
            combos=[{**c,fr['var']:v} for c in combos for v in vals]
    if 'CR.shaped(' in line:
        for combo in combos:
            c2=dict(ctx); c2.update(combo)
            # tMat ctx key expected 'tMat'
            if 'tMat' in c2: c2['tMat']=c2['tMat']
            parse_mit_shaped_line(line,lineno,c2)
    mit_depth+=line.count('{')-line.count('}')
    mit_stack=[fr for fr in mit_stack if mit_depth>fr.get('exit_depth',-999)]
print('MIT shaped done:',{k:v for k,v in S2.items() if 'advanced_literal' in k})
json.dump({'S2':dict(S2),'LOCAL_NAMES':LOCAL_NAMES},open(ROOT/'catalog/phaseB2_stage_stats.json','w',encoding='utf-8'),ensure_ascii=False,indent=1)
json.dump(B2,open(ROOT/'catalog/phaseB2_stage_raw.json','w',encoding='utf-8'),ensure_ascii=False)
print('B2 stage raw:',len(B2))

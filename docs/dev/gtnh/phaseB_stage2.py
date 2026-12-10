import pathlib, re, json, collections, csv, math
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
# --- execute stage1 generator in this namespace ---
exec(open(ROOT/'phaseB_gen.py',encoding='utf-8').read())
print('\n===== STAGE 2 =====')
S2=collections.Counter()

# ---------- melting point v2 via factory signatures ----------
fac_sig={}; fac_body={}
for name in factories:
    m=re.search(r'static OreDictMaterial '+re.escape(name)+r'\(([^)]*)\)\s*\{',mt_text)
    if not m: continue
    params=[p.strip().split()[-1] for p in m.group(1).split(',') if p.strip()]
    fac_sig[name]=params
    brace=mt_text.index('{',m.end()-1); depth=0;end=None
    for i in range(brace,len(mt_text)):
        if mt_text[i]=='{': depth+=1
        elif mt_text[i]=='}':
            depth-=1
            if depth==0: end=i;break
    fac_body[name]=mt_text[brace:end] if end else ''
def resolve_melt_factory(name,known,depth=0):
    if depth>8 or name not in fac_sig: return None
    params=fac_sig[name]
    midx=[i for i,p in enumerate(params) if 'Melting' in p]
    if midx and params[midx[0]] in known: return known[params[midx[0]]]
    body=fac_body.get(name,'')
    cm=re.search(r'MT\.(\w+)\(([^)]*)\)',body)
    if not cm: return None
    nfac=cm.group(1); actuals=[a.strip() for a in cm.group(2).split(',')]
    if nfac not in fac_sig: return None
    known2={}
    for i,p in enumerate(fac_sig[nfac]):
        if i>=len(actuals): break
        a=actuals[i]
        if re.fullmatch(r'\d+L?',a): known2[p]=int(a.rstrip('L'))
        elif a in known: known2[p]=known[a]
    return resolve_melt_factory(nfac,known2,depth+1)
def melting2(q):
    v=melting_of(q)
    if v is not None: return v
    m=MAT.get(q)
    if not m or not m.get('factory'): return None
    fac=m['factory']
    # assignment call literals
    known={}
    for fn in ['MT.java']:
        txt=(D2/fn).read_text(errors='ignore')
        mm=re.search(r'(?:^|\n)\s*'+re.escape(q.split('.')[-1])+r'\s*=\s*MT\.'+re.escape(fac)+r'\(([^)]*)\)',txt)
        if mm and fac in fac_sig:
            actuals=[a.strip() for a in mm.group(1).split(',')]
            for i,p in enumerate(fac_sig[fac]):
                if i<len(actuals) and re.fullmatch(r'\d+L?',actuals[i]): known[p]=int(actuals[i].rstrip('L'))
            break
    return resolve_melt_factory(fac,known)

# ---------- Extruder helper templates ----------
GUARD_TAGS=None
for lineno,line in enumerate(h_lines,1):
    gm=re.search(r'containsAny\(([^)]*)\)',line)
    if gm and 'continue' in line:
        GUARD_TAGS=re.findall(r'TD\.Prefix\.(\w+)',gm.group(1))
    if 'addExtruderRecipe(' not in line or 'private static' in line: continue
    start=line.index('addExtruderRecipe(')+len('addExtruderRecipe(')
    inside,endpos=extract_balanced(line,start-1) if line[start-1]=='(' else (None,0)
    if inside is None:
        # extract_balanced expects index of '('
        p=line.index('(',line.index('addExtruderRecipe'))
        inside,endpos=extract_balanced(line,p)
    args=split_top_commas(inside)
    if len(args)<4: continue
    out_pref=parse_prefix_arg(args[1]); hot=(args[2].strip()=='true'); shape_expr=args[3]
    cond_extra=args[4] if len(args)>4 else None
    if out_pref is None or out_pref not in FORM_SET:
        S2['extruder_calls_form_skip']+=1; continue
    guard=set(GUARD_TAGS or [])
    in_prefs=[p for p,info in PREF.items() if not info.get('is_array') and (set(x.replace('Prefix.','') for x in (info.get('tags') or [])) & guard)]
    out_amt_pref=PREF.get(out_pref,{}).get('m_amount_stats')
    shape_ref=(re.search(r'(IL\.\w+)',shape_expr).group(1) if re.search(r'(IL\.\w+)',shape_expr) else shape_expr[:60])
    for in_pref in in_prefs:
        if in_pref not in FORM_SET:
            S2['extruder_inpref_form_skip']+=1; continue
        in_amt_pref=PREF.get(in_pref,{}).get('m_amount_stats')
        if not in_amt_pref or not out_amt_pref:
            S2['extruder_amt_unresolved']+=1; continue
        if out_amt_pref>in_amt_pref: t_in=int(math.ceil(out_amt_pref/in_amt_pref)); t_out=1
        else: t_in=1; t_out=in_amt_pref//out_amt_pref
        if t_in>64 or t_out<1: continue
        out_amts=[64,t_out-64] if t_out>64 else [t_out]
        variants=[]
        if hot: variants.append(('Normal',96,None,'sExtruderNormal'))
        variants.append(('Simple',16,units(out_amt_pref*t_out,UNIT,64,True),'sExtruderSimple'))
        for vname,eu_v,dur_v,cond_base in variants:
            cond_parts=[]
            if cond_extra: cond_parts.append(cond_extra)
            cond_parts.append(cond_base)
            cond_expr='new ICondition.And(new ICondition[]{'+', '.join(cond_parts)+'})'
            for matq in PILOT_MATS:
                ok,unres=eval_mat_condition(cond_expr,matq)
                if not ok: S2['extruder_cond_fail']+=1; continue
                out_mat,_=target_of(matq,'forging')
                if MAT.get(out_mat,{}).get('status') not in ('real','questionable'):
                    S2['extruder_outmat_skip']+=1; continue
                s_in=pair_src(in_pref,matq); s_out=pair_src(out_pref,out_mat)
                if not s_in or not s_out:
                    S2['extruder_pair_skip']+=1; continue
                if dur_v is None:
                    melt=melting2(out_mat)
                    if melt is not None:
                        duration=max(16,1+int(abs(melt-293)*max(in_amt_pref*t_in,1)/UNIT/(75*96)))
                        dur_f=f'Forging getCosts(EUt=96, melt={melt})'
                    else:
                        duration=None; dur_f='Forging getCosts (melting unresolved)'
                else:
                    duration=dur_v; dur_f=f'Simple duration units(outAmt*{t_out},648648000,64,ceil)={dur_v}'
                inputs=[item_entry(in_pref,matq,t_in,s_in),ref_entry(shape_ref,0)]
                outputs=[item_entry(out_pref,out_mat,a,s_out) for a in out_amts]
                for e in outputs: e['chance']=10000
                ps='loaderitemdata' if 'loaderitemdata' in (s_in,s_out) else 'generator'
                add_recipe('Extruder','handler',f'Loader_Recipes_Handlers.java:{lineno} addExtruderRecipe({vname})',inputs,outputs,eu_v,duration,[],[],
                           cond_unres=unres,extra={'pair_source':ps,'duration_formula':dur_f,'byproducts':[],'materials':sorted(set([matq,out_mat])),'questionable_materials':[m for m in (matq,out_mat) if MAT.get(m,{}).get('status')=='questionable'],'unresolved_refs':(['condition_unresolved'] if unres else []),'extruder_variant':vname,'shape':shape_ref})
                S2['extruder_generated']+=1
print('extruder stage2:',dict(S2))

# ---------- shared ore generation (Crushing handler / Hammer subclass / Furnace / Sifting dust-ore) ----------
ORE_PREFIXES=[p for p in PREF if p not in ('oreBedrock','oreSmall','oreRich','oreNormal') and (('Prefix.ORE' in (PREF[p].get('tags') or [])) or p in ('ore','oreRaw','oreVanillastone','blockRaw'))]
def ore_mult(matq,prefix):
    e=get_extra(matq)
    om=e.get('ore_mult',1); opm=e.get('oreproc_mult',1)
    mult=opm*om
    if prefix=='blockRaw': mult*=2
    if 'Prefix.DENSE_ORE' in (PREF.get(prefix,{}).get('tags') or []): mult*=2
    return mult
def ore_count(matq,prefix):
    tgt,amt=target_of(matq,'crushing')
    return tgt,bindstack(units(amt,UNIT,ore_mult(matq,prefix),False) or 1)
for prefix in ORE_PREFIXES:
    if prefix not in FORM_SET and not prefix.startswith('ore'):
        continue
    for matq in PILOT_MATS:
        if not pair_src(prefix,matq): continue
        if 'Prefix.DUST_ORE' in (PREF.get(prefix,{}).get('tags') or []) or 'DUST_ORE' in str(PREF.get(prefix,{}).get('tags')):
            pass
        tgt,cnt=ore_count(matq,prefix)
        if MAT.get(tgt,{}).get('status') not in ('real','questionable'): continue
        q=quality_of(matq)
        # Hammer (RecipeMapHammer.getRecipeFor)
        if prefix=='orePoor':
            hin=[item_entry(prefix,matq,1,pair_src(prefix,matq))]
            hout=[item_entry('crushedTiny',tgt,bindstack(units(target_of(matq,'crushing')[1],UNIT,2*ore_mult(matq,prefix),False) or 1),pair_src('crushedTiny',tgt))]
            hd=max(1,16*(hout[0]['amount'] or 1)*max(1,q+1))
            for e in hout: e['chance']=10000
            add_recipe('Hammer','mt_target','RecipeMapHammer.java:getRecipeFor',hin,hout,16,hd,[],[],cond_unres=False,extra={'pair_source':pair_src(prefix,matq) or 'generator','duration_formula':'16*count*(toolQuality+1)','byproducts':[],'byproducts_unparsed':True,'materials':sorted(set([matq,tgt])),'questionable_materials':[m for m in (matq,tgt) if MAT.get(m,{}).get('status')=='questionable'],'unresolved_refs':['prefix_byproducts_unparsed']})
            S2['hammer_orepoor']+=1
        else:
            hin=[item_entry(prefix,matq,1,pair_src(prefix,matq))]
            hout=[item_entry('crushed',tgt,cnt,pair_src('crushed',tgt))]
            hd=max(1,32*(cnt or 1)*max(1,q+1))
            for e in hout: e['chance']=10000
            add_recipe('Hammer','mt_target','RecipeMapHammer.java:getRecipeFor',hin,hout,16,hd,[],[],extra={'pair_source':pair_src(prefix,matq) or 'generator','duration_formula':'32*count*(toolQuality+1)','byproducts':[],'byproducts_unparsed':True,'materials':sorted(set([matq,tgt])),'questionable_materials':[m for m in (matq,tgt) if MAT.get(m,{}).get('status')=='questionable'],'unresolved_refs':['prefix_byproducts_unparsed']})
            S2['hammer_generated']+=1
            # Crushing handler (RecipeMapHandlerCrushing on Crusher)
            entries=1
            if True: entries+=1
            if prefix=='blockRaw': entries+=7
            if 'Prefix.DENSE_ORE' in (PREF.get(prefix,{}).get('tags') or []): entries+=2
            cd=128*(cnt or 1)*max(1,q+1)
            if prefix=='blockRaw': cd=cd*9//2
            if 'Prefix.DENSE_ORE' in (PREF.get(prefix,{}).get('tags') or []): cd*=2
            cout=[item_entry('crushed',tgt,cnt,pair_src('crushed',tgt)) for _ in range(entries)]
            for e in cout: e['chance']=10000
            add_recipe('Crusher','handler','Loader_Recipes_Handlers.java:97 RecipeMapHandlerCrushing',hin,cout,16,max(1,cd),[],[],extra={'pair_source':pair_src(prefix,matq) or 'generator','duration_formula':'128*count*(toolQuality+1) [*9/2 blockRaw, *2 dense]','byproducts':[],'byproducts_unparsed':True,'materials':sorted(set([matq,tgt])),'questionable_materials':[m for m in (matq,tgt) if MAT.get(m,{}).get('status')=='questionable'],'unresolved_refs':['prefix_byproducts_unparsed']})
            S2['crusher_generated']+=1
        # Furnace via OreProcessing_Ore add_smelting (targetCrushing material must contain FURNACE)
        if 'Processing.FURNACE' in EFF_TAGS.get(tgt,set()):
            sm_tgt,sm_amt=target_of(tgt,'smelting')
            if MAT.get(sm_tgt,{}).get('status') in ('real','questionable'):
                outp='ingot' if pair_src('ingot',sm_tgt) else 'dust'
                fam=bindstack(units(sm_amt,UNIT,1,False)/UNIT if units(sm_amt,UNIT,1,False) else 0)
                fo=[item_entry(outp,sm_tgt,fam,pair_src(outp,sm_tgt))]; fo[0]['chance']=10000
                add_recipe('Furnace','mt_target','Loader_OreProcessing.java:494 add_smelting',[item_entry(prefix,matq,1,pair_src(prefix,matq))],fo,16,16,[],[],extra={'pair_source':pair_src(prefix,matq) or 'generator','duration_formula':'RecipeMapFurnace.findRecipe duration=16 EUt=16','byproducts':[],'materials':sorted(set([matq,sm_tgt])),'questionable_materials':[m for m in (matq,sm_tgt) if MAT.get(m,{}).get('status')=='questionable'],'unresolved_refs':[]})
                S2['furnace_generated']+=1
        # Sifting dust-ore (OreProcessing_Ore line499)
        if 'DUST_ORE' in str(PREF.get(prefix,{}).get('tags')):
            mult=ore_mult(matq,prefix)
            cp=[item_entry('crushedPurified',tgt,bindstack(mult) or 1,pair_src('crushedPurified',tgt)) for _ in range(2)]
            tiny=item_entry('dustTiny',tgt,bindstack(mult) or 1,pair_src('dustTiny',tgt))
            outs=cp+[dict(tiny,chance=1500,byproduct=True),dict(tiny,chance=1000,byproduct=True),dict(tiny,chance=500,byproduct=True)]
            for e in outs[:2]: e['chance']=10000
            add_recipe('Sifting','listener','Loader_OreProcessing.java:499 OreProcessing_Ore',[item_entry(prefix,matq,1,pair_src(prefix,matq))],outs,16,256,[],[],extra={'pair_source':pair_src(prefix,matq) or 'generator','duration_formula':'template 256','byproducts':outs[2:],'materials':sorted(set([matq,tgt])),'questionable_materials':[m for m in (matq,tgt) if MAT.get(m,{}).get('status')=='questionable'],'unresolved_refs':['byproduct_tiny_simplified']})
            S2['sifting_generated']+=1

# ---------- Crucible mt_target ----------
for matq in PILOT_MATS:
    sm_tgt,sm_amt=target_of(matq,'smelting')
    if sm_amt<=0: continue
    if 'Processing.MELTING' not in EFF_TAGS.get(matq,set()): continue
    if MAT.get(sm_tgt,{}).get('status') not in ('real','questionable'): continue
    for prefix in ('dust','ingot','crushed'):
        if not pair_src(prefix,matq): continue
        pamt=PREF.get(prefix,{}).get('m_amount_stats') or UNIT
        _u=units(pamt,UNIT,sm_amt,False)
        fam=bindstack(_u/UNIT if _u else 0)
        outp='ingot' if pair_src('ingot',sm_tgt) else 'dust'
        fo=[item_entry(outp,sm_tgt,fam,pair_src(outp,sm_tgt))]; fo[0]['chance']=10000
        add_recipe('CrucibleSmelting','mt_target','RecipeMapCrucible.java:getRecipeFor',[item_entry(prefix,matq,1,pair_src(prefix,matq))],fo,0,0,[],[],extra={'pair_source':pair_src(prefix,matq) or 'generator','duration_formula':'getRecipeFor: EUt=0 dur=0 special=meltingPoint','special_value':melting2(matq),'byproducts':[],'materials':sorted(set([matq,sm_tgt])),'questionable_materials':[m for m in (matq,sm_tgt) if MAT.get(m,{}).get('status')=='questionable'],'unresolved_refs':[]})
        S2['crucible_generated']+=1

# ---------- Recycling listener (Melter/Smelter) ----------
for (prefix,matq),psrc in list(pair_source.items()):
    if prefix not in FORM_SET: continue
    ptags=PREF.get(prefix,{}).get('tags') or []
    if 'Prefix.ORE' in ptags or 'Prefix.ORE_PROCESSING_DIRTY' in ptags: continue
    if 'Processing.BLACKLISTED_SMELTER' in EFF_TAGS.get(matq,set()): continue
    sm_tgt,sm_amt=target_of(matq,'smelting')
    if sm_amt<=0 or MAT.get(sm_tgt,{}).get('status') not in ('real','questionable'): continue
    if 'Processing.MELTING' not in EFF_TAGS.get(matq,set()): continue
    pamt=PREF.get(prefix,{}).get('m_amount_stats')
    if not pamt: continue
    units_out=units(pamt,UNIT,sm_amt,False)
    amb=(units_out*144//UNIT) if units_out is not None else None
    mm=MAT.get(sm_tgt,{}); fname='molten.'+((mm.get('internal') or sm_tgt.split('.')[-1]).lower())
    fout=[{'kind':'fluid','fluid_name':fname,'material':sm_tgt,'prefix':None,'ore_name':fname,'amount':amb,'amount_mb':amb,'amount_expr':f'units({pamt},648648000,{sm_amt})*144','fluid_formula':'RecyclingProcessing: liquid(units(stackAmt,648648000,targetSmeltingAmt)) [144mB/unit assumed]','chance':None,'ref':None}]
    fin=[]
    extra={'pair_source':psrc,'duration_formula':'RecyclingProcessing max(lavaEU, weight*(melt-293)/1600)','byproducts':[],'materials':sorted(set([matq,sm_tgt])),'questionable_materials':[m for m in (matq,sm_tgt) if MAT.get(m,{}).get('status')=='questionable'],'unresolved_refs':['duration_formula_unresolved','mb_conversion_assumed_144']}
    add_recipe('Smelter','listener','Loader_OreProcessing.java:564 RecyclingProcessing',[item_entry(prefix,matq,1,psrc)],[],16,None,fin,fout,extra=extra)
    S2['recycling_smelter']+=1
    if 'Processing.FURNACE' in EFF_TAGS.get(matq,set()):
        add_recipe('Melter','listener','Loader_OreProcessing.java:562 RecyclingProcessing',[item_entry(prefix,matq,1,psrc)],[],16,None,fin,fout,extra=dict(extra))
        S2['recycling_melter']+=1

# ---------- Decomposition -> Centrifuge (MT mComponents) ----------
for matq in PILOT_MATS:
    e=get_extra(matq)
    comp=e.get('components')
    if not comp: continue
    if 'Processing.CENTRIFUGE' not in EFF_TAGS.get(matq,set()) and comp.get('kind') not in ('setMcfg','uumMcfg'):
        S2['decomp_skip_no_centrifuge_tag']+=1; continue
    parts=[(m,a) for m,a in comp['parts'] if MAT.get(m,{}).get('status') in ('real','questionable') and m!=matq]
    if not parts: continue
    divider=comp['divider'] or 1
    if not pair_src('dust',matq): continue
    tamount=sum(a for _,a in comp['parts'])
    eu=int(tamount*16/UNIT) if tamount else 0
    dur=units(tamount,UNIT,256,True)
    outs=[]
    for m,a in parts:
        if not pair_src('dust',m): continue
        en=item_entry('dust',m,bindstack(units(a,UNIT,1,False)/UNIT if units(a,UNIT,1,False) else 0),pair_src('dust',m)); en['chance']=10000; outs.append(en)
    if not outs: continue
    add_recipe('Centrifuge','listener','Loader_Recipes_Decomp.java (tRecipeMap=RM.Centrifuge branch)',[item_entry('dust',matq,int(divider),pair_src('dust',matq))],outs,eu,dur,[],[],extra={'pair_source':pair_src('dust',matq) or 'generator','duration_formula':'units(tAmount,648648000,256) EUt=tAmount*16/648648000','byproducts':[],'materials':sorted(set([matq]+[m for m,_ in parts])),'questionable_materials':[m for m in ([matq]+[m for m,_ in parts]) if MAT.get(m,{}).get('status')=='questionable'],'unresolved_refs':['components_from_mcfg_heuristic']})
    S2['decomp_generated']+=1

print('stage2 totals:',dict(S2))
print('recipes after stage2:',len(recipes))
json.dump({'stage2_stats':dict(S2),'tmpl_stats_stage1':json.load(open(OUT/'phaseB_stage1_stats.json',encoding='utf-8'))},open(OUT/'phaseB_stage2_stats.json','w',encoding='utf-8'),indent=1)
json.dump(recipes,open(ROOT/'catalog/phaseB_stage2_raw.json','w',encoding='utf-8'),ensure_ascii=False)
print('stage2 raw saved')

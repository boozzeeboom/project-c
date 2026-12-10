import pathlib, re, json, collections, csv
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
exec(open(ROOT/'phaseB2_gen.py',encoding='utf-8').read())
print('\n===== B2 STAGE2 =====')

# ---------- MIT RM.Press / RM.Bath circuit literals ----------
def parse_il_get(expr):
    m=re.search(r'IL\.(\w+)\.get\((\d+)L',expr)
    if m: return rentry('IL.'+m.group(1),int(m.group(2)))
    m=re.search(r'IL\.(\w+)',expr)
    return rentry('IL.'+m.group(1),1) if m else None
def resolve_any_ingredient(expr,ctx):
    ent=resolve_ingredient(expr,ctx)
    return ent
depth=0; stack=[]  # frames: {'var','values','exit_depth'}
for lineno,line in enumerate(mit_lines,1):
    tm=re.search(r'for\s*\(\s*OreDictMaterial\s+(\w+)\s*:\s*ANY\.(\w+)\.mToThis\s*\)',line)
    if tm:
        stack.append({'var':tm.group(1),'values':any_expansions(tm.group(2)),'exit_depth':depth})
        depth+=line.count('{')-line.count('}')
        continue
    active=[fr for fr in stack if fr.get('var')]
    combos=[{}]
    for fr in active:
        combos=[{**c,fr['var']:v} for c in combos for v in fr['values']]
    if ('RM.Press.addRecipe' in line or 'RM.Bath.addRecipe' in line) and 'IL.Circuit' in line:
        is_bath='RM.Bath' in line
        for combo in combos:
            ctx=dict(combo)
            if 'tMat' in ctx: ctx['tMat']=ctx['tMat']
            pm=re.search(r'(RM\.\w+\.addRecipe\w*)\(',line)
            if not pm: continue
            p=line.index('(',pm.start())
            inside,endpos=extract_balanced(line,p)
            if inside is None: continue
            args=split_top_commas(inside)
            # extended bool form: [true,false,false,false,true, EU, dur, ...]
            idx=0
            if len(args)>=7 and all(re.fullmatch(r'(true|false)',a.strip()) for a in args[1:5]):
                eu=parse_int_arg(args[5]); dur=parse_int_arg(args[6]); rest=args[7:]
            else:
                eu=parse_int_arg(args[1]) if len(args)>1 else None; dur=parse_int_arg(args[2]) if len(args)>2 else None; rest=args[3:]
            if not rest: continue
            out_ent=parse_il_get(rest[-1])
            if not out_ent: continue
            out_ent['chance']=10000
            fluid_ins=[];fluid_outs=[]
            if is_bath:
                # rest: [boardIL, fluidExpr, CS.NF, outIL]
                board=parse_il_get(rest[0])
                inputs=[board] if board else []
                parsed=parse_fluid_str(rest[1]) if len(rest)>1 else None
                if parsed:
                    fname,amt,matunits=parsed
                    amb=(amt*144//UNIT) if (amt is not None and matunits) else amt
                    fluid_ins=[{'kind':'fluid','fluid_name':fname,'material':(re.search(r'MT\.(\w+)',rest[1]).group(1) if re.search(r'MT\.(\w+)',rest[1]) else None),'prefix':None,'ore_name':fname,'amount':amb,'amount_mb':amb,'amount_expr':rest[1],'fluid_formula':'MT.<mat>.liquid(amount,true): amount material-units -> mB = amount/648648000*144','chance':None,'ref':None}]
                emit('advanced_literal','Bath','gt.recipe.bath',f'MultiItemTechnological.java:{lineno}',inputs,[out_ent],[],eu=eu,dur=dur,
                     extra={'pair_source':'generator','fluid_inputs':fluid_ins,'fluid_outputs':[],'output_const':out_ent.get('ref','')[3:] if out_ent.get('ref','').startswith('IL.') else None})
            else:
                # Press: inputs = rest[:-1] (may be ST.array(...) single arg or two args)
                in_args=rest[:-1]
                inputs=[]
                for a in in_args:
                    if a.strip().startswith('ST.array('):
                        inner=a[a.index('(')+1:a.rindex(')')]
                        for sub in split_top_commas(inner):
                            ent=resolve_any_ingredient(sub,ctx)
                            if ent: inputs.append(ent)
                    else:
                        ent=resolve_any_ingredient(a,ctx)
                        if ent: inputs.append(ent)
                emit('advanced_literal','Press','gt.recipe.press',f'MultiItemTechnological.java:{lineno}',inputs,[out_ent],[],eu=eu,dur=dur,
                     extra={'pair_source':'generator','output_const':out_ent.get('ref','')[3:] if out_ent.get('ref','').startswith('IL.') else None})
    depth+=line.count('{')-line.count('}')
    stack=[fr for fr in stack if depth>fr.get('exit_depth',-999)]
print('after MIT RM literals:',len(B2),{k:v for k,v in S2.items() if 'dropped' in k or 'generated' in k})

# ---------- MultiTileEntities aRegistry.add (Motors / Batteries / Battery Boxes) ----------
mte_lines=(SUB/'gregtech/loaders/b/Loader_MultiTileEntities.java').read_text(errors='ignore').splitlines()
aMat=None; depth2=0; stack2=[]
for lineno,line in enumerate(mte_lines,1):
    am=re.match(r'\s*aMat\s*=\s*(MT\.DATA\.(Electric_T|Flux_T)\[(\d+)\]|MT\.(\w+)|ANY\.(\w+))\s*;',line)
    if am:
        if am.group(2):
            arr=ELECTRIC_T if am.group(2)=='Electric_T' else FLUX_T
            aMat=arr[int(am.group(3))] if int(am.group(3))<len(arr) else None
        elif am.group(4): aMat=am.group(4)
        elif am.group(5): aMat='ANY.'+am.group(5)
    lm=re.search(r'for\s*\(\s*(?:int\s+)?i\s*=\s*0;\s*i\s*<\s*(\d+);',line)
    if lm:
        stack2.append({'var':'i','values':[{'i':v} for v in range(int(lm.group(1)))],'exit_depth':depth2})
        depth2+=line.count('{')-line.count('}')
        continue
    if 'aRegistry.add(' in line and ('"Motors"' in line or '"Batteries"' in line or '"Battery Boxes"' in line):
        combos=[{}]
        for fr in stack2:
            if fr.get('var')=='i': combos=[{**c,'i':v['i']} for c in combos for v in fr['values']]
        # name template
        nm=re.search(r'aRegistry\.add\("([^"]*)"(?:\s*\+\s*CS\.VN\[(\d+|i)\](?:\s*\+\s*"([^"]*)")?)?',line)
        # pattern: last new Object[]{...}
        pos=line.rfind('new Object[]{')
        if pos>=0:
            p=line.index('{',pos)
            # balanced braces
            d=0;end=None;instr=False
            for i2 in range(p,len(line)):
                ch=line[i2]
                if ch=='"': instr=not instr
                if not instr:
                    if ch=='{': d+=1
                    elif ch=='}':
                        d-=1
                        if d==0: end=i2;break
            pat_inner=line[p+1:end] if end else ''
            pat_args=split_top_commas(pat_inner)
            rows,charmap_raw=parse_shaped_args(pat_args)
            const_m=re.search(r'IL\.(\w+)\.set\(aRegistry\.add\(',line)
            out_const=const_m.group(1) if const_m else None
            for combo in combos:
                ctx={'aMat':aMat}; ctx.update(combo)
                charmap={}
                for ch,expr in charmap_raw.items():
                    ent=resolve_ingredient(expr,ctx)
                    if ent is not None: charmap[ch]=ent
                inputs,tools,unres=decode_shaped(rows,charmap,ctx)
                vn_idx=combo.get('i')
                if nm and nm.group(2):
                    vn_idx=int(nm.group(2)) if nm.group(2).isdigit() else combo.get('i')
                VN=['ULV','LV','MV','HV','EV','IV','LuV','ZPM','UV','PUV1','PUV2','PUV3','PUV4','PUV5','PUV6']
                dispname=(nm.group(1) if nm else '?')+((VN[vn_idx] if vn_idx is not None and vn_idx<len(VN) else '') if nm and nm.group(2) else '')+((nm.group(3) or '') if nm else '')
                out_ref=out_const or ('multiblock:'+dispname)
                outputs=[rentry('IL.'+out_const if out_const else out_ref,1)]; outputs[0]['chance']=10000
                emit('advanced_literal','ManualCrafting','minecraft:crafting_manual',f'Loader_MultiTileEntities.java:{lineno}',inputs,outputs,tools,
                     extra={'pattern':rows,'unresolved_refs':unres,'output_const':out_const,'multiblock_name':dispname})
    depth2+=line.count('{')-line.count('}')
    stack2=[fr for fr in stack2 if depth2>fr.get('exit_depth',-999)]
print('after MultiTileEntities:',len(B2))

# ---------- scan Other/Vanilla/Tools CR.shaped for target outputs (expected 0) ----------
scan_files=['gregtech/loaders/c/Loader_Recipes_Other.java','gregtech/loaders/c/Loader_Recipes_Vanilla.java','gregtech/loaders/a/Loader_Tools.java']
scan_hits=0
for rel in scan_files:
    txt=(SUB/rel).read_text(errors='ignore')
    for i,l in enumerate(txt.splitlines(),1):
        if 'CR.shaped' in l or 'CR.shapeless' in l:
            if re.search(r'IL\.(MOTORS|CONVEYERS|PISTONS|ROBOT_ARMS|EMITTERS|SENSORS|Circuit_|Battery_|Electric_)',l):
                scan_hits+=1; print('SCAN HIT',rel,i,l.strip()[:240])
print('Other/Vanilla/Tools target-output CR.shaped hits:',scan_hits)
S2['other_vanilla_tools_target_hits']=scan_hits

# ---------- dedup + ids + outputs ----------
def canon_key(r):
    def ce(e):
        return (e.get('kind'),e.get('prefix'),canon(e.get('material')) if e.get('material') else e.get('material_any'),e.get('amount'),e.get('ref'),(e.get('fluid_name') or '').lower() if e.get('kind')=='fluid' else None)
    ins=tuple(sorted(str(ce(e)) for e in r['inputs']+r.get('fluid_inputs',[])))
    outs=tuple(sorted(str(ce(e)) for e in r['outputs']+r.get('fluid_outputs',[])))
    tools=tuple(sorted((t['tool'],t['count']) for t in r.get('tools',[])))
    return (r.get('map_internal'),ins,outs,tools)
seen=set(); final=[]; dups=0
for r in B2:
    k=canon_key(r)
    if k in seen: dups+=1; continue
    seen.add(k); final.append(r)
seq=collections.Counter()
for r in final:
    slug=re.sub(r'[^a-z0-9]+','_',(r.get('map_field') or 'manual').lower()).strip('_')
    seq[(r.get('source_kind'),slug)]+=1
    r['id']=f"gt_{slug}_b2_{seq[(r.get('source_kind'),slug)]:05d}"
    # merge fluids into inputs/outputs views (keep separate lists too)
    r['inputs']=list(r['inputs'])+list(r.get('fluid_inputs') or [])
    r['outputs']=list(r['outputs'])+list(r.get('fluid_outputs') or [])
    # category
    r['category']=category(r['map_field']) if 'category' in dir() else 'components_machines'
print('final B2:',len(final),'dups dropped:',dups)
with open(OUT/'phaseB2_pilot.jsonl','w',encoding='utf-8') as f:
    for r in final: f.write(json.dumps(r,ensure_ascii=False)+'\n')
# outputs.csv
out_counter=collections.Counter(); examples={}
for r in final:
    for e in r['outputs']:
        key=e.get('ref') or (f"{e.get('prefix')}.{e.get('material')}" if e.get('prefix') else '?')
        out_counter[key]+=1
        examples.setdefault(key,r)
# local names fallback from LoaderItemList
lil=(SUB/'gregapi/load/LoaderItemList.java').read_text(errors='ignore')
lil_names={}
for line in lil.splitlines():
    m=re.search(r'IL\.(\w+)\b.*?(?:ST\.mkic\(|ST\.make\([^,]+,\s*")([^"]+)"',line)
    if m: lil_names[m.group(1)]=m.group(2)
with open(OUT/'phaseB2_outputs.csv','w',newline='',encoding='utf-8') as f:
    w=csv.writer(f); w.writerow(['output','local_name','recipe_count','example_inputs'])
    for key,cnt in out_counter.most_common():
        const=key[3:] if key.startswith('IL.') else key
        lname=LOCAL_NAMES.get(const) or lil_names.get(const) or (examples[key].get('multiblock_name') or '')
        if not lname and '.' in key:
            _pfx,_mat=key.split('.',1)
            _pinfo=PREF.get(_pfx) or {}
            _minfo=MAT.get(_mat) or {}
            lname=f"{_pinfo.get('local') or _pfx} ({_minfo.get('local') or _mat})"
        ex=examples[key]
        exs='; '.join(f"{e.get('prefix') or e.get('ref') or e.get('fluid_name')}({e.get('material') or ''})x{e.get('amount')}" for e in ex['inputs'][:8])
        w.writerow([key,lname,cnt,exs])
summary={'count':len(final),'dups_dropped':dups,
 'by_source_kind':dict(collections.Counter(r['source_kind'] for r in final)),
 'by_map_internal':dict(collections.Counter(r['map_internal'] for r in final).most_common()),
 'by_output':dict(collections.Counter((r['outputs'][0].get('ref') if r['outputs'] else '?') for r in final).most_common(40)),
 'stats':dict(S2),
 'welder_fluid_note':'fluid_in args all CS.NF unless counted welder_fluid_nonempty',
 'b2_questionable_extensions':sorted(B2EXT_QUEST)}
(OUT/'phaseB2_summary.json').write_text(json.dumps(summary,ensure_ascii=False,indent=1),encoding='utf-8')
print(json.dumps({'count':len(final),'by_source':summary['by_source_kind'],'by_map':summary['by_map_internal'],'top_outputs':summary['by_output']},ensure_ascii=False,indent=1))
print('wrote phaseB2_pilot.jsonl phaseB2_summary.json phaseB2_outputs.csv')

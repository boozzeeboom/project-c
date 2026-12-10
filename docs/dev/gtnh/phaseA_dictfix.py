import pathlib, re, json, collections
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
OUT=ROOT/'catalog'
op_text=(ROOT/'decompiled2/gregapi/data/OP.java').read_text(errors='ignore')
data=json.loads((OUT/'prefixes.json').read_text(encoding='utf-8'))
prefixes=data['prefixes']; have={p['field'] for p in prefixes}
added=0
for i,line in enumerate(op_text.splitlines(),1):
    m=re.search(r'OreDictPrefix\[\]\s*(\w+)',line)
    if m and m.group(1) not in have:
        members=re.findall(r'\{([^}]*)\}',line)
        prefixes.append({'field':m.group(1),'is_array':True,'source_line':i,'tags':sorted(set(re.findall(r'TD\.(\w+\.\w+)',line))),'condition_tags':[],'m_amount_stats':None,'alias_of':None,'internal':m.group(1),'local':None,'members':members[0].split(',') if members else []})
        added+=1
print('added array prefixes',added,'total now',len(prefixes))
data['count']=len(prefixes); data['prefixes']=prefixes
(OUT/'prefixes.json').write_text(json.dumps(data,ensure_ascii=False,indent=1),encoding='utf-8')
# LoaderItemData OD registrations count
lid=(ROOT/'decompiled-subset/gregapi/load/LoaderItemData.java').read_text(errors='ignore')
od_regs=len(re.findall(r'OM\.reg\(\(Object\)',lid))
str_regs=len(re.findall(r'OM\.reg\(\(Object\)"',lid))
print('OM.reg((Object)...) total',od_regs,'of which string-name first arg',str_regs)
pj=json.loads((OUT/'pairs_loaderitemdata.json').read_text(encoding='utf-8'))
pj['od_name_registrations']=od_regs; pj['note']='Only OM.reg(OP,MT)-shaped calls are pairs; OM.reg((Object)OD.x/string,...) are OreDict-name registrations of foreign/vanilla items, counted separately.'
(OUT/'pairs_loaderitemdata.json').write_text(json.dumps(pj,ensure_ascii=False,indent=1),encoding='utf-8')
sj=json.loads((OUT/'dict_summary.json').read_text(encoding='utf-8'))
sj['prefixes']=len(prefixes); sj['prefix_arrays']=added; sj['loaderitemdata_od_registrations']=od_regs
sj['materials_note']='1657 = MT 1248 + STONES 68 + WOODS 110 + OREMATS 87 + UNUSED 123 + TECH 21 (DATA has no OreDictMaterial fields).'
(OUT/'dict_summary.json').write_text(json.dumps(sj,ensure_ascii=False,indent=1),encoding='utf-8')
print(json.dumps(sj,ensure_ascii=False,indent=1))

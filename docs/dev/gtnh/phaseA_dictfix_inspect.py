import pathlib, re, json, collections
ROOT=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh')
mats=json.loads((ROOT/'catalog/mats.json').read_text(encoding='utf-8'))['materials']
print('real:',[m['qualified'] for m in mats if m['status']=='real'])
print('real_rare:',[m['qualified'] for m in mats if m['status']=='real_rare'])
print('questionable:',[m['qualified'] for m in mats if m['status']=='questionable'])
print('TECH fields:',[m['qualified'] for m in mats if m['namespace']=='TECH'][:30])
tech=(ROOT/'decompiled2/gregapi/data/MT$TECH.java').read_text(errors='ignore')
print('TECH decl count',tech.count('public static final OreDictMaterial'),'lines sample:')
for i,l in enumerate(tech.splitlines()[:40],1):
    if l.strip(): print(i,l.strip()[:200])
op=json.loads((ROOT/'catalog/prefixes.json').read_text(encoding='utf-8'))['prefixes']
print('OP arrays in json:',[p['field'] for p in op if p['is_array']])
print('OP wireGt entry:',[p for p in op if p['field']=='wireGt'][:1])
lid=(ROOT/'decompiled-subset/gregapi/load/LoaderItemData.java').read_text(errors='ignore').splitlines()
n=0
print('\nLoaderItemData OM.reg samples (first 25):')
for i,l in enumerate(lid,1):
    if 'OM.reg(' in l and n<25:
        print(i,l.strip()[:260]); n+=1
print('\narg1 patterns counter:')
c=collections.Counter()
for l in lid:
    if 'OM.reg(' in l:
        m=re.search(r'OM\.reg\(([^,]+),',l)
        if m: c[m.group(1).strip()[:60]]+=1
for k,v in c.most_common(20): print(v,k)

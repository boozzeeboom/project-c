import pathlib, re
sub=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh\decompiled-subset')
d2=pathlib.Path(r'C:\Users\leon7\AppData\Local\Temp\opencode\gtnh\decompiled2')
mt=(d2/'gregapi/data/MT.java').read_text(errors='ignore')
print('MT inner class decls:')
for m in re.finditer(r'(?:public\s+)?(?:static\s+)?class\s+(\w+)',mt): print(' ',m.group(1), mt[max(0,m.start()-40):m.start()+40].replace('\n',' '))
print('MT.STONES refs sample:', re.findall(r'MT\.STONES\.(\w+)',mt)[:10])
print('MT.WOODS refs sample:', re.findall(r'MT\.WOODS\.(\w+)',mt)[:10])
print('MT.OREMATS refs sample:', re.findall(r'MT\.OREMATS\.(\w+)',mt)[:10])
# field decls with nested qualifiers?
decls=[l.strip() for l in mt.splitlines() if 'public static final OreDictMaterial' in l]
print('MT decl lines',len(decls)); print(decls[:5]); print([d for d in decls if 'STONES' in d or 'WOODS' in d][:10])
# assignment samples
assign=[l.strip() for l in mt.splitlines() if re.search(r'\w+\s*=\s*MT\.\w+\(',l)]
print('MT assignments',len(assign))
for a in assign[:3]: print(a[:300])
op=(d2/'gregapi/data/OP.java').read_text(errors='ignore')
oplines=[l.strip() for l in op.splitlines() if 'OreDictPrefix' in l and 'OP.create' in l]
print('\nOP create lines',len(oplines))
for a in oplines[:3]: print(a[:400])
print('OP non-create fields sample:')
for l in op.splitlines():
    if 'public static final OreDictPrefix' in l and 'OP.create' not in l:
        print(l.strip()[:200])
        if 'array_' in l: break
lf=(sub/'gregtech/loaders/a/Loader_Fluids.java').read_text(errors='ignore')
print('\nLoader_Fluids lines',lf.count(chr(10)))
for i,l in enumerate(lf.splitlines()[:60],1): print(i,l.strip()[:220])
h=(sub/'gregtech/loaders/c/Loader_Recipes_Handlers.java').read_text(errors='ignore')
print('\nHandlers literal addRecipe sample lines:')
n=0
for i,l in enumerate(h.splitlines(),1):
    if 'addRecipe' in l and n<8: print(i,l.strip()[:300]); n+=1
od=(sub/'gregtech/loaders/c/Loader_Recipes_OreDict.java').read_text(errors='ignore')
print('\nOreDict sample lines with addRecipe/for:')
n=0
for i,l in enumerate(od.splitlines(),1):
    if ('addRecipe' in l or 'for (' in l) and n<15: print(i,l.strip()[:300]); n+=1
oth=(sub/'gregtech/loaders/c/Loader_Recipes_Other.java').read_text(errors='ignore')
print('\nOther maps used:')
import collections
print(collections.Counter(re.findall(r'RM\.(\w+)\.addRecipe',oth)).most_common(25))
van=(sub/'gregtech/loaders/c/Loader_Recipes_Vanilla.java').read_text(errors='ignore')
print('\nVanilla maps:')
print(collections.Counter(re.findall(r'RM\.(\w+)\.addRecipe',van)).most_common(25))
ex=(sub/'gregtech/loaders/c/Loader_Recipes_Extruder.java').read_text(errors='ignore')
print('\nExtruder first add lines:')
n=0
for i,l in enumerate(ex.splitlines(),1):
    if 'addRecipe' in l and n<5: print(i,l.strip()[:350]); n+=1

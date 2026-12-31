# Joins the Latin and Devanagari parts of Anek (Ek Type, OFL licence) into plain font files for Windows and Android.
import sys, os
sys.path.insert(0, os.path.abspath('build/pytools'))
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont
from fontTools.merge import Merger
base='archive/hush-web/node_modules/@fontsource-variable/'
parts=[base+'anek-latin/files/anek-latin-latin-standard-normal.woff2',base+'anek-latin/files/anek-latin-latin-ext-standard-normal.woff2',base+'anek-devanagari/files/anek-devanagari-devanagari-standard-normal.woff2']
os.makedirs('build/tmp',exist_ok=True); os.makedirs('android/app/src/main/res/font',exist_ok=True)
# Wide is the stretched cut, for titles and numbers
for weight,width,name in ((400,100,'Regular'),(600,100,'SemiBold'),(600,125,'Wide')):
    files=[]
    for i,p in enumerate(parts):
        f=TTFont(p); f.flavor=None
        f=instantiateVariableFont(f,{'wght':weight,'wdth':width},inplace=False)
        for t in ('MVAR','HVAR','STAT','avar','DSIG'):
            if t in f: del f[t]
        out=f'build/tmp/f{i}.ttf'; f.save(out); files.append(out); print(name,i,f['head'].unitsPerEm,len(f.getGlyphOrder()),sorted(f.keys()))
    m=Merger().merge(files)
    fam='Lanora Anek'
    for rec in list(m['name'].names):
        if rec.nameID in (16,17,21,22,25): m['name'].removeNames(nameID=rec.nameID)
    sub='Regular'; family={'Regular':fam,'SemiBold':fam+' SemiBold','Wide':'Lanora Wide'}[name]
    for nid,val in ((1,family),(2,sub),(3,f'{fam} {name}'),(4,f'{family} {sub}'),(6,f'LanoraAnek-{name}')): m['name'].setName(val,nid,3,1,0x409); m['name'].setName(val,nid,1,0,0)
    if name=='SemiBold':
        m['name'].setName(fam,16,3,1,0x409); m['name'].setName('SemiBold',17,3,1,0x409)
    m['OS/2'].usWeightClass=400 if name=='Wide' else weight; m['OS/2'].fsSelection=(m['OS/2'].fsSelection&~0x61)|0x40; m['head'].macStyle=0
    m['hhea'].ascent=2136; m['hhea'].descent=-1000; m['hhea'].lineGap=0
    o=m['OS/2']; o.sTypoAscender=2136; o.sTypoDescender=-1000; o.sTypoLineGap=0; o.usWinAscent=2136; o.usWinDescent=1000   # so words sit in the middle of a button
    m.save(f'laptop/assets/LanoraAnek-{name}.ttf'); m.save(f'android/app/src/main/res/font/anek_{name.lower()}.ttf')
    cm=m.getBestCmap(); print(name,len(cm),'A' in map(chr,cm),'“' in map(chr,cm),'अ' in map(chr,cm),'→' in map(chr,cm),'·' in map(chr,cm))

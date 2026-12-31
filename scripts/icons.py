# Turns Lucide icons (ISC licence, https://lucide.dev) into plain paths that both Windows and Android can draw.
import re, os, json
src='archive/hush-web/node_modules/lucide-static/icons/'
names={'spark':'zap','power':'power','plug':'plug','link':'link','download':'download','folder':'folder','image':'image','film':'film','music':'music','mail':'mail','print':'printer','globe':'globe','code':'code-xml','game':'gamepad-2','note':'file-text','book':'book-open','heart':'heart','star':'star','camera':'camera','house':'house','coffee':'coffee','calendar':'calendar','cloud':'cloud-sun','news':'newspaper','bag':'shopping-bag',
 'phone':'smartphone','tv':'tv','laptop':'laptop','settings':'settings-2','plus':'plus','x':'x','check':'check','trash':'trash-2','pencil':'pencil','undo':'undo-2','stop':'square','play':'play','pointer':'mouse-pointer-2','keyboard':'keyboard','back':'chevron-left','next':'chevron-right','up':'chevron-up','down':'chevron-down','sound':'volume-2','mute':'volume-x','lock':'lock','eye':'eye','sun':'sun','moon':'moon','more':'ellipsis','wifi':'wifi','hand':'hand','zoom':'scan-search','full':'maximize-2','minus':'minus','circle':'circle','menu':'square-menu','key':'key-round','search':'search','cast':'cast','scroll':'arrow-up-down','enter':'corner-down-left','shield':'shield-check','clock':'clock',
 'pad':'touchpad','mouse':'mouse','arrange':'layout-dashboard','prev':'skip-back','skip':'skip-forward','quieter':'volume-1','blend':'blend','reset':'rotate-ccw','speed':'gauge','monitor':'monitor','hide':'eye-off','keys':'command'}
num=re.compile(r'[-+]?(?:\d+\.?\d*|\.\d+)(?:e[-+]?\d+)?')
def n(v): return ('%.3f'%float(v)).rstrip('0').rstrip('.')
def clean(d):
    out=[]; i=0; cmd=''; arg=0; count={'a':7}
    while i<len(d):
        c=d[i]
        if c.isalpha():
            cmd=c; arg=0; first=c=='m' and not out; out.append('M' if first else c); i+=1   # every piece starts from its own place
            continue
        if c in ' ,\n\t': i+=1; continue
        if cmd in 'aA' and arg%7 in (3,4): out.append(c); i+=1; arg+=1; continue   # arc flags may be glued together
        if cmd=='m' and arg==2 and out[0]=='M' and len(out)==3: out.append('l')
        m=num.match(d,i); out.append(n(m.group())); i=m.end(); arg+=1
    return ' '.join(out)
def shape(tag,a):
    f=lambda k,o=0: float(a.get(k,o))
    if tag=='path': return clean(a['d'])
    if tag=='line': return f"M {n(f('x1'))} {n(f('y1'))} L {n(f('x2'))} {n(f('y2'))}"
    if tag=='circle' or tag=='ellipse':
        rx=f('r') or f('rx'); ry=f('r') or f('ry'); x=f('cx'); y=f('cy')
        return f"M {n(x-rx)} {n(y)} A {n(rx)} {n(ry)} 0 1 0 {n(x+rx)} {n(y)} A {n(rx)} {n(ry)} 0 1 0 {n(x-rx)} {n(y)} Z"
    if tag=='rect':
        x,y,w,h=f('x'),f('y'),f('width'),f('height'); r=float(a.get('rx',a.get('ry',0)))
        if not r: return f"M {n(x)} {n(y)} H {n(x+w)} V {n(y+h)} H {n(x)} Z"
        return f"M {n(x+r)} {n(y)} H {n(x+w-r)} A {n(r)} {n(r)} 0 0 1 {n(x+w)} {n(y+r)} V {n(y+h-r)} A {n(r)} {n(r)} 0 0 1 {n(x+w-r)} {n(y+h)} H {n(x+r)} A {n(r)} {n(r)} 0 0 1 {n(x)} {n(y+h-r)} V {n(y+r)} A {n(r)} {n(r)} 0 0 1 {n(x+r)} {n(y)} Z"
    if tag in('polyline','polygon'):
        p=num.findall(a['points']); return 'M '+' L '.join(f'{p[i]} {p[i+1]}' for i in range(0,len(p),2))+(' Z' if tag=='polygon' else '')
paths={}
for mine,theirs in names.items():
    f=src+theirs+'.svg'
    if not os.path.exists(f): print('missing',theirs); continue
    body=open(f,encoding='utf8').read().split('>',2)[2] if '<!--' in open(f,encoding='utf8').read()[:9] else open(f,encoding='utf8').read().split('>',1)[1]
    paths[mine]=' '.join(shape(t,dict(re.findall(r'([\w-]+)="([^"]*)"',a))) for t,a in re.findall(r'<(path|line|circle|ellipse|rect|polyline|polygon)\b([^>]*)>',body))
with open('laptop/UiIcons.cs','w',encoding='utf8',newline='\n') as o:
    o.write('// Made by scripts/icons.py from Lucide (ISC licence, https://lucide.dev). 24 by 24, drawn as lines.\nusing System.Collections.Generic;\nnamespace Lanora {\n  public static class Icons {\n    public static readonly Dictionary<string, string> All = new Dictionary<string, string> {\n')
    for k,v in paths.items(): o.write(f'      {{ "{k}", "{v}" }},\n')
    o.write('    };\n  }\n}\n')
k='android/app/src/main/java/app/lanora/ui/IconPaths.kt'; os.makedirs(os.path.dirname(k),exist_ok=True)
with open(k,'w',encoding='utf8',newline='\n') as o:
    o.write('// Made by scripts/icons.py from Lucide (ISC licence, https://lucide.dev). 24 by 24, drawn as lines.\npackage app.lanora.ui\n\nval IconPaths: Map<String, String> = mapOf(\n')
    for a,v in paths.items(): o.write(f'    "{a}" to "{v}",\n')
    o.write(')\n')
print(len(paths),'icons')

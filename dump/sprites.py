# Read-only: finds sprites by regex in an asset file and locates them in their atlas texture.
import sys,re,struct,os
sys.path.insert(0,os.path.dirname(os.path.abspath(sys.argv[0])))
from assets import load,name
g=sys.argv[1]; d,objs,ext=load(g+"/"+sys.argv[2]); rx=re.compile(sys.argv[3],re.I)
at=[(p,o,s) for p,(o,s,c) in objs.items() if c==687078895]
print("atlases",[(name(d,o),s) for p,o,s in at])
tex={p:(o,s) for p,(o,s,c) in objs.items() if c==28}
used=set()
for p,(o,s,c) in objs.items():
    if c!=213: continue
    n=name(d,o)
    if not rx.search(n): continue
    b=d[o:o+s]; q=4+((len(n)+3)&~3)
    key=b[q+8*4+8+4+8+4+1+3-0:]  # rect16 offset8 border16 ppu4 pivot8 extrude4 poly1+3
    q2=q+16+8+16+4+8+4+4; key=b[q2:q2+24]
    hit=None
    for ap,ao,as_ in at:
        i=d.find(key,ao,ao+as_)
        while i>=0:
            v=d[i+24:i+24+72]; fid,pid=struct.unpack("<iq",v[:12]); r=struct.unpack("<4f",v[24:40])
            if fid in range(0,9) and 0<r[2]<5000: hit=(name(d,ao),fid,pid,tuple(map(round,r))); break
            i=d.find(key,i+1,ao+as_)
        if hit: break
    print(n,p,hit)
    if hit: used.add((hit[1],hit[2]))
for f,t in used:
    print("tex",f,t, (name(d,tex[t][0]), d[tex[t][0]:tex[t][0]+tex[t][1]].hex()) if f==0 and t in tex else ext[f-1] if f else "?")

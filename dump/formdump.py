# Read-only: banner formations (units per divine item, mount groups). args: dataDir file...
import os
import sys,struct
sys.path.insert(0,os.path.dirname(os.path.abspath(sys.argv[0])))
from assets import load,name
g=sys.argv[1]; dd,oo,_=load(g+"/globalgamemanagers.assets")
ids={p for p,(o,s,c) in oo.items() if c==115 and name(dd,o)=="Formations"}
U="Archer Knight Squire Pikemen Bomb Gap Player Catapult Ninja Worker AnyShielded FleetBoat Javelin".split()
def rs(d,i):
    n,=struct.unpack("<i",d[i:i+4]); s=d[i+4:i+4+n].decode('utf-8','replace'); i+=4+n; return s,(i+3)&~3
def ri(d,i): return struct.unpack("<i",d[i:i+4])[0],i+4
for f in sys.argv[2:]:
    d,objs,_=load(g+"/"+f)
    for p,(o,s,c) in objs.items():
        if c!=114 or struct.unpack("<q",d[o+20:o+28])[0] not in ids: continue
        i=o+28; nm,i=rs(d,i); print("==",f,nm)
        n,i=ri(d,i)
        for _ in range(n):
            w,i=rs(d,i); it,i=ri(d,i); k,i=ri(d,i); u=[]
            for _ in range(k): x,i=ri(d,i); u.append(U[x] if 0<=x<len(U) else x)
            print(" item",it,w,u)
        n,i=ri(d,i)
        for _ in range(n):
            w,i=rs(d,i); k,i=ri(d,i); st=[]
            for _ in range(k): x,i=ri(d,i); st.append(x)
            inc,i=ri(d,i); k,i=ri(d,i); i+=12*k
            print(" steed",w,st,"+",inc,"buffs",k)

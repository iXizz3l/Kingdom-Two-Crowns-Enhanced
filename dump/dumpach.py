# Read-only: achievement requirements (stat, comparison, value). args: dataDir file...
import os
import sys,struct
sys.path.insert(0,os.path.dirname(os.path.abspath(sys.argv[0])))
from assets import load,name
g=sys.argv[1]; dd,oo,_=load(g+"/globalgamemanagers.assets")
ids={p for p,(o,s,c) in oo.items() if c==115 and name(dd,o)=="Achievement"}
def rs(d,i):
    n,=struct.unpack("<i",d[i:i+4]); s=d[i+4:i+4+n].decode('utf-8','replace'); i+=4+n; i=(i+3)&~3; return s,i
for f in sys.argv[2:]:
    d,objs,_=load(g+"/"+f)
    for p,(o,s,c) in objs.items():
        if c!=114 or struct.unpack("<q",d[o+20:o+28])[0] not in ids: continue
        i=o+28; nm,i=rs(d,i); strs=[]
        for _ in range(6): x,i=rs(d,i); strs.append(x)
        i+=4
        out=[]
        for _ in range(2):
            n,=struct.unpack("<i",d[i:i+4]); i+=4; L=[]
            for _ in range(n):
                st,cp=struct.unpack("<ii",d[i:i+8]); v,=struct.unpack("<f",d[i+8:i+12]); i+=12; L.append((st,cp,v))
            out.append(L)
        print(nm,"|",strs[0],"| req",out[0],"| pre",out[1])

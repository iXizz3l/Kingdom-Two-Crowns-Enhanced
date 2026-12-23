# Read-only: int view of every serialized MonoBehaviour of one class, with its object name. args: dataDir Class file...
import sys,struct,os
sys.path.insert(0,os.path.dirname(os.path.abspath(sys.argv[0])))
from assets import load,name
T=sys.argv.pop(2); g=sys.argv[1]; dd,oo,_=load(g+"/globalgamemanagers.assets"); ids={p for p,(o,s,c) in oo.items() if c==115 and name(dd,o)==T}; seen={}
for f in sys.argv[2:]:
    d,objs,_=load(g+"/"+f)
    for p,(o,s,c) in objs.items():
        if c!=114 or struct.unpack("<q",d[o+20:o+28])[0] not in ids: continue
        gp=struct.unpack("<q",d[o+4:o+12])[0]; go=objs[gp][0]; n,=struct.unpack("<i",d[go:go+4]); q=go+4+12*n+4
        b=d[o+32:o+s]; seen[f+":"+name(d,q)]=(s,[struct.unpack("<i",b[i:i+4])[0] for i in range(0,len(b)-3,4)])
for k,v in sorted(seen.items()): print(k,v[0],v[1])

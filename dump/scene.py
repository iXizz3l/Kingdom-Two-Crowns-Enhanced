# Read-only: prints the object tree below objects with a given name. args: dataDir file name maxDepth
import sys,struct,os
sys.path.insert(0,os.path.dirname(os.path.abspath(sys.argv[0])))
from assets import load,name
g=sys.argv[1]; d,objs,ext=load(g+"/"+sys.argv[2]); U=struct.unpack
def scripts():
    r={}
    dd,oo,_=load(g+"/globalgamemanagers.assets")
    for p,(o,s,c) in oo.items():
        if c==115: r[p]=name(dd,o)
    return r
S=scripts(); go={}; 
for p,(o,s,c) in objs.items():
    if c==1:
        n,=U("<i",d[o:o+4]); comps=[U("<iq",d[o+4+12*i:o+16+12*i])[1] for i in range(n)]
        q=o+4+12*n+4; l,=U("<i",d[q:q+4]); go[p]=(d[q+4:q+4+l].decode("utf8","replace"),comps,d[q+4+((l+3)&~3)+2])
def tr(p):
    o,s,c=objs[p]; b=d[o:o+s]; g0=U("<q",b[4:12])[0]; q=12+16+12+12; n,=U("<i",b[q:q+4]); ch=[U("<iq",b[q+4+12*i:q+16+12*i])[1] for i in range(n)]
    q+=4+12*n+12; rect=tuple(round(x,2) for x in U("<10f",b[q:q+40])) if c==224 else ()
    return g0,ch,rect
def show(gp,dep,mx):
    n,comps,act=go[gp]; ks=[]; t=None
    for c in comps:
        if c not in objs: continue
        o,s,k=objs[c]
        if k in(4,224): t=tr(c)
        elif k==114: ks.append(S.get(U("<q",d[o+20:o+28])[0],"?")+text(o,s))
        else: ks.append({225:"CanvasGroup",222:"",223:"Canvas",95:"Animator"}.get(k,str(k)))
    print("  "*dep+("" if act else "(off) ")+n,[k for k in ks if k],t[2] if t else "")
    if dep<mx and t:
        for c in t[1]:
            if c in objs: show(tr(c)[0],dep+1,mx)
def text(o,s): return ""
if __name__=="__main__":
    for p,(n,c,a) in go.items():
        if n.lower()==sys.argv[3].lower(): print("#",p); show(p,0,int(sys.argv[4]))

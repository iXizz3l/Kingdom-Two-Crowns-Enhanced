# Read-only: renders atlas sprites on a sky-coloured contact sheet. args: dataDir file regex out.png [scale]
import sys,re,struct,os,zlib
sys.path.insert(0,os.path.dirname(os.path.abspath(sys.argv[0])))
from assets import load,name
g=sys.argv[1]; d,objs,ext=load(g+"/"+sys.argv[2]); rx=re.compile(sys.argv[3],re.I); S=int(sys.argv[5]) if len(sys.argv)>5 else 4
res=open(g+"/"+sys.argv[2]+".resS","rb")
at=[(o,s) for o,s,c in objs.values() if c==687078895]; it=[]
for p,(o,s,c) in objs.items():
    if c!=213: continue
    n=name(d,o)
    if not rx.search(n): continue
    q=o+4+((len(n)+3)&~3)+60; key=d[q:q+24]
    for ao,as_ in at:
        i=d.find(key,ao,ao+as_)
        if i<0: continue
        fid,pid=struct.unpack("<iq",d[i+24:i+36]); r=[round(x) for x in struct.unpack("<4f",d[i+48:i+64])]
        if fid==0 and pid in objs and 0<r[2]<=200 and 0<r[3]<=160: it.append((n,pid,r)); break
it.sort()
def tx(p):
    o,s,_=objs[p]; n=name(d,o); b=d[o:o+s]; q=4+((len(n)+3)&~3); w,h=struct.unpack("<ii",b[q+4:q+12])
    k=b.rfind(sys.argv[2].encode())
    off,size=struct.unpack("<QI",b[k-16:k-4]); return w,h,off,size
W=1400; X=Y=8; rowh=0; place=[]
for n,p,r in it:
    w,h=r[2]*S,r[3]*S
    if X+w>W-8: X=8; Y+=rowh+10; rowh=0
    place.append((X,Y,p,r,n)); X+=w+12; rowh=max(rowh,h)
H=min(Y+rowh+8,3000); img=bytearray(bytes((70,90,110))*(W*H)); T={}
for X,Y,p,r,n in place:
    w,h,off,size=T.setdefault(p,tx(p))
    print(n,r,"at",X,Y,"tex",w,h)
    for y in range(r[3]):
        res.seek(off+((r[1]+y)*w+r[0])*4); row=res.read(r[2]*4)
        for x in range(r[2]):
            R,G,B,A=row[x*4:x*4+4]
            if A<20: continue
            for sy in range(S):
                yy=Y+(r[3]-1-y)*S+sy
                if yy<H:
                    k=(yy*W+X+x*S)*3; img[k:k+3*S]=bytes((R,G,B))*S
raw=b"".join(b"\0"+img[y*W*3:(y+1)*W*3] for y in range(H))
ch=lambda t,b: struct.pack(">I",len(b))+t+b+struct.pack(">I",zlib.crc32(t+b))
open(sys.argv[4],"wb").write(b"\x89PNG\r\n\x1a\n"+ch(b"IHDR",struct.pack(">IIBBBBB",W,H,8,2,0,0,0))+ch(b"IDAT",zlib.compress(raw))+ch(b"IEND",b""))

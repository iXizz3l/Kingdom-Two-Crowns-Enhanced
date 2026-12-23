# Read-only: lists objects (class, size, texture format) whose name matches a regex. args: dataDir file regex
import sys,struct,re,mmap
def load(path):
    d=open(path,"rb").read(); ver=struct.unpack(">I",d[8:12])[0]
    meta,fsize,off=struct.unpack(">IQQ",d[20:40]); p=48
    e=d.index(b"\0",p); p=e+1; p+=4; tree=d[p]; p+=1
    n,=struct.unpack("<i",d[p:p+4]); p+=4; types=[]
    for _ in range(n):
        cid,strip,sidx=struct.unpack("<ibh",d[p:p+7]); p+=7
        if cid==114 or sidx>=0: p+=16
        p+=16
        if tree:
            nc,ss=struct.unpack("<ii",d[p:p+8]); p+=8+nc*32+ss; k,=struct.unpack("<i",d[p:p+4]); p+=4+4*k
        types.append(cid)
    c,=struct.unpack("<i",d[p:p+4]); p+=4; objs={}
    for _ in range(c):
        p=(p+3)&~3; pid,bs,sz,t=struct.unpack("<qqIi",d[p:p+24]); p+=24; objs[pid]=(off+bs,sz,types[t])
    k,=struct.unpack("<i",d[p:p+4]); p+=4
    for _ in range(k): p+=4; p=(p+3)&~3; p+=8
    k,=struct.unpack("<i",d[p:p+4]); p+=4; ext=[]
    for _ in range(k):
        e=d.index(b"\0",p); p=e+1+20; e=d.index(b"\0",p); ext.append(d[p:e].decode()); p=e+1
    return d,objs,ext
def name(d,o):
    l,=struct.unpack("<I",d[o:o+4]); return d[o+4:o+4+l].decode("utf8","replace") if l<100 else ""
if __name__=="__main__":
    d,objs,ext=load(sys.argv[1]+"/"+sys.argv[2]); rx=re.compile(sys.argv[3],re.I); print(sys.argv[2],len(objs),ext)
    for pid,(o,s,c) in objs.items():
        if c in(28,213,21):
            n=name(d,o)
            if rx.search(n): print({28:"Tex",213:"Sprite",21:"Mat"}[c],n,"pid",pid,"size",s, d[o+4+((len(n)+3)&~3):][:120 if c==213 else 72].hex() if c!=21 else "")

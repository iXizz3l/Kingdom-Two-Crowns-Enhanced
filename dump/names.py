# Read-only: lists length-prefixed names in the game's asset files that contain one of the given words.
import re,sys,glob,struct
g=sys.argv[1]; pat=re.compile(rb"[A-Za-z0-9_ .()\-]*(?:"+sys.argv[2].encode()+rb")[A-Za-z0-9_ .()\-]*",re.I)
out={}
for f in glob.glob(g+"/*.assets")+glob.glob(g+"/level*"):
    d=open(f,"rb").read()
    for m in pat.finditer(d):
        s=m.start()
        if s>=4 and struct.unpack("<I",d[s-4:s])[0]==m.end()-s and m.end()-s<64: out.setdefault(m.group().decode(),set()).add(f.replace("\\","/").split("/")[-1])
for k in sorted(out): print(k,sorted(out[k]))

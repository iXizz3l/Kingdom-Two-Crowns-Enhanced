# Read-only: looks up shader names in the game's files. arg: KingdomTwoCrowns_Data folder
import re,sys
import sys
g=sys.argv[1].rstrip("/\\")+"/"  # the game's KingdomTwoCrowns_Data folder
m=open(g+"il2cpp_data/Metadata/global-metadata.dat","rb").read()
print(sorted({x.decode() for x in re.findall(rb"_(?:Recolor|Recolour|Ambient|Overlay|Outline|Alpha|Glow|Skin|Outfit|Color)[A-Za-z0-9_]*",m)})[:80])
for f in ("globalgamemanagers.assets","resources.assets","sharedassets0.assets","sharedassets1.assets"):
    d=open(g+f,"rb").read()
    for x in re.finditer(rb"_Recolor[A-Za-z]*",d):
        pass
    seen=set()
    for x in re.finditer(rb"_RecolorA",d):
        s=d[max(0,x.start()-900):x.start()+900]
        props=tuple(dict.fromkeys(y.decode() for y in re.findall(rb"_[A-Za-z][A-Za-z0-9_]{2,40}",s)))
        if props not in seen and len(seen)<6:
            seen.add(props); print(f,x.start(),props)
    names=sorted({y.decode() for y in re.findall(rb"(?:Kingdom|Sprites|Custom|Noio|UI|Haglet)/[A-Za-z0-9 _/\-]{3,50}",d)})
    print(f,names[:70])

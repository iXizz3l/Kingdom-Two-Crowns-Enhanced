# Read-only: looks up shader names in the game's files. arg: KingdomTwoCrowns_Data folder
import re
import sys
g=sys.argv[1].rstrip("/\\")+"/"  # the game's KingdomTwoCrowns_Data folder
d=open(g+"sharedassets0.assets","rb").read()
for name in (b"Custom/UI/Recolor",b"Custom/PowerSprite2",b"Custom/PowerSpritePerPixel"):
    for x in re.finditer(re.escape(name)+rb"[\0-\x20]",d):
        s=d[max(0,x.start()-6000):x.start()+300]
        print("==",name.decode(),x.start()); print([y.decode() for y in re.findall(rb"[A-Za-z_][A-Za-z0-9_ ()/.,\-]{3,60}",s)][-150:])

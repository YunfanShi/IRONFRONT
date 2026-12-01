"""Bake one opaque surface atlas for both Unity meshes. Run before model.py."""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

OUT = Path(__file__).resolve().parents[3] / 'UnityProject/Assets/Resources/Equipment/RailSupply'
OUT.mkdir(parents=True, exist_ok=True)
rng = np.random.default_rng(2407)
S = 1024
canvas = Image.new('RGB', (S, S))
mask = Image.new('RGBA', (S, S), (35, 0, 0, 100))
# Left to right: enamel body, reinforced rim, rubber, steel, amber, ivory, recess, edge.
surfaces = [(72,86,78),(48,60,59),(36,41,40),(149,154,146),
            (203,146,59),(224,222,197),(41,48,47),(100,114,104)]
for i, color in enumerate(surfaces):
    left, top = (i%4)*256, (i//4)*256
    grain = rng.normal(0,2.4,(256,256))
    coarse = Image.fromarray(rng.integers(85,165,(12,12),dtype=np.uint8)).resize((256,256), Image.Resampling.BICUBIC)
    grain += (np.asarray(coarse,dtype=float)-125)*.12
    swatch = Image.fromarray(np.uint8(np.clip(np.array(color)+grain[:,:,None],0,255)))
    canvas.paste(swatch,(left,top))
    metal = [42,68,0,174,20,10,20,72][i]
    gloss = [92,85,48,163,95,90,66,109][i]
    ImageDraw.Draw(mask).rectangle((left,top,left+255,top+255), fill=(metal,0,0,gloss))

d=ImageDraw.Draw(canvas)
cream=(239,234,208); amber=(236,174,70); navy=(35,53,53)
cjk='/System/Library/Fonts/Hiragino Sans GB.ttc'
din='/System/Library/Fonts/Supplemental/DIN Condensed Bold.ttf'
def lettering(x,y,txt,face,size,color):
    f=ImageFont.truetype(face,size,index=1 if face==cjk else 0)
    d.text((x,y),txt,font=f,fill=color,anchor='lm')
def icon(x,y,size,color):
    # A lid and three upright cartridges, drawn as a supply pictogram.
    for i in range(3):
        px=x+size*(.15+.25*i)
        d.polygon([(px,y+size*.59),(px,y+size*.31),(px+size*.07,y+size*.14),
                   (px+size*.14,y+size*.31),(px+size*.14,y+size*.59)],fill=color)
    d.line([(x+size*.08,y+size*.68),(x+size*.08,y+size*.84),
            (x+size*.88,y+size*.84),(x+size*.88,y+size*.68)],fill=color,width=max(4,int(.07*size)))
# Translucent world text is replaced by these bounded, opaque panels.
d.rectangle((0,512,1023,822),fill=navy)
d.rounded_rectangle((9,521,1014,813),radius=12,outline=(126,145,130),width=5)
d.rounded_rectangle((31,555,235,777),radius=8,fill=amber)
icon(49,579,174,navy)
lettering(273,626,'弹药补给',cjk,151,cream)
lettering(285,755,'A M M O   S U P P L Y',din,65,amber)
d.rectangle((0,832,639,1023),fill=(205,199,166))
icon(15,865,127,navy)
d.line((157,850,157,1005),fill=(86,96,84),width=5)
lettering(184,900,'弹药箱',cjk,91,navy)
lettering(192,987,'A M M U N I T I O N',din,36,navy)
d.rectangle((650,832,1023,1023),fill=navy)
lettering(690,934,'AMMO',din,113,cream)
d.rectangle((664,858,675,999),fill=amber)
canvas.save(OUT/'SupplyFinish.png',optimize=True)
mask.save(OUT/'SupplySurface.png',optimize=True)

# Reflective ink stays legible in shade while the case shell still follows the scene light.
ink = Image.new('RGB', (S, S))
ink.paste(canvas.crop((0, 512, S, S)), (0, 512))
ink.save(OUT/'SupplyInk.png',optimize=True)

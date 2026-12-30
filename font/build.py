from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen
from PIL import Image,ImageFont,ImageDraw
import json,string,random
from pathlib import Path
import os
os.chdir(Path(__file__).resolve().parent)
chars=sorted(set(chr(n) for a,b in [(33,127),(161,256),(0x400,0x530),(0x2000+16,0x2028),(0x2030,0x2060),(0x2190,0x2200),(0x2500,0x2600)] for n in range(a,b))|set('∞№₽€₴™✓★☆♥'))
assert len(chars)<2048
chars.extend([' ',chr(160)])
chars.extend(chr(i) for i in range(0x180,0x2b0) if chr(i) not in chars)
names=['.notdef']+['uni%04X'%ord(c) for c in chars]
codes={c:i+1 for i,c in enumerate(chars)}
Path('codes.json').write_text(json.dumps(codes,ensure_ascii=False,indent=1),encoding='utf8')
def glyph(k):
 p=TTGlyphPen(None)
 def box(x,y,w,h):
  a,b=x*100,1100-y*100
  p.moveTo((a,b));p.lineTo((a+w*100,b));p.lineTo((a+w*100,b-h*100));p.lineTo((a,b-h*100));p.closePath()
 if k:

  box(0,0,8,2)
  bits=[0]*16
  for j,i in enumerate([3,5,6,7,9,10,11,12,13,14,15]): bits[i]=(k>>j)&1
  for m in [1,2,4,8]:bits[m]=sum(bits[i] for i in range(16) if i&m)%2
  bits[0]=sum(bits)%2
  for i,b in enumerate(bits):
   if b^((0x69a5>>i)&1):box(i%4*2,3+i//4*2,2,2)
 return p.glyph()
fb=FontBuilder(1200,isTTF=True)
fb.setupGlyphOrder(names)
fb.setupCharacterMap({**{ord(c):n for c,n in zip(chars,names[1:])}})
fb.setupGlyf({n:glyph(2047 if i==0 else i) for i,n in enumerate(names)})
fb.setupHorizontalMetrics({n:(1000,0) for n in names})
fb.setupHorizontalHeader(ascent=1100,descent=-100,lineGap=0)
fb.setupNameTable(dict(familyName='Area74 Codec',styleName='Regular',uniqueFontIdentifier='Area74Codec-Regular-1.4',fullName='Area74 Codec Regular',psName='Area74Codec-Regular',version='Version 1.4'))
fb.setupOS2(sTypoAscender=1100,sTypoDescender=-100,sTypoLineGap=0,usWinAscent=1100,usWinDescent=100,usWeightClass=400)
fb.setupPost(isFixedPitch=1)
fb.setupMaxp()
fb.save('Area74Codec.ttf')
print(len(chars))

from fontTools.ttLib import TTFont
f=TTFont('Area74Codec.ttf')
for n in f['name'].names:
 if n.nameID in (1,3,4,6):
  n.string={1:'Area74Mini',3:'Area74Mini Regular 1.4',4:'Area74Mini Regular',6:'Area74Mini-Regular'}[n.nameID].encode(n.getEncoding())
f['OS/2'].ulCodePageRange1=5
f['OS/2'].fsSelection=64
f.save('Area74Mini.ttf')
from fontTools.ttLib import TTFont,newTable
from fontTools.ttLib.tables.ttProgram import Program
p='Area74Mini.ttf'
f=TTFont(p)
f['prep']=newTable('prep')
f['prep'].program=Program()
f['prep'].program.fromBytecode([0xb1,1,1,0x8e])
f['maxp'].maxStackElements=2
f['maxp'].maxSizeOfInstructions=4
f.save(p)
for name in f.getGlyphOrder():
 g=f['glyf'][name]
 g.program=Program()
 g.program.fromBytecode([0xb0,0,0x21])
f['fpgm']=newTable('fpgm')
f['fpgm'].program=Program()
f['fpgm'].program.fromBytecode([0xb0,0,0x21])
f.save(p)


# Give the expanded, backward-compatible font its installed VGUI family name.
f=TTFont('Area74Mini.ttf')
labels={1:'Area74Mini63',3:'Area74Mini63 Regular 1.4',4:'Area74Mini63 Regular',6:'Area74Mini63-Regular'}
for record in f['name'].names:
 if record.nameID in labels: record.string=labels[record.nameID].encode(record.getEncoding())
f.save('Area74Mini63.ttf')

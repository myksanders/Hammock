"""Draws the pictures of card 8 of the print test (print-test/): one scene at five resolutions. Run: python3 tools/draw-print-test-pictures.py print-test/project/assets"""
from PIL import Image, ImageDraw; import math, sys
out=sys.argv[1]
art=Image.open('layouts/art/Saltmarket Harbour.jpg').convert('RGB')
w=1181; h=round(w*17/25); big=art.crop((170,96,170+w,96+h)).copy()
S=4; star=Image.new('L',(300*S,300*S),0); d=ImageDraw.Draw(star); c=150*S
n=40
for i in range(n): a=2*math.pi*i/n; b=a+math.pi/n; d.polygon([(c,c),(c+140*S*math.cos(a),c+140*S*math.sin(a)),(c+140*S*math.cos(b),c+140*S*math.sin(b))],fill=255)
disc=Image.new('L',star.size,0); ImageDraw.Draw(disc).ellipse((4*S,4*S,296*S,296*S),fill=255)
x,y=w-320,h-320
big.paste('#fffaf0',(x,y),disc.resize((300,300),Image.LANCZOS)); big.paste('#14161f',(x,y),star.resize((300,300),Image.LANCZOS))
for ppi in (100,150,200,300,600):
    s=(math.ceil(25/25.4*ppi),math.ceil(17/25.4*ppi)); big.resize(s,Image.LANCZOS).save(f'{out}/{ppi} ppi.png',dpi=(ppi,ppi),optimize=True); print(ppi,s)

"""Draws the sample art for the starting layouts: flat, layered scenes with grain. Nothing here comes from anyone's files."""
import math, random, sys, asyncio, os
out = sys.argv[1]
def ridge(rng, w, y, amp, n=7, rough=.5):
    pts=[(0,y+rng.uniform(-amp,amp)),(w,y+rng.uniform(-amp,amp))]
    for _ in range(n):
        q=[]
        for a,b in zip(pts,pts[1:]): q+= [a,((a[0]+b[0])/2,(a[1]+b[1])/2+rng.uniform(-amp,amp))]
        pts=q+[pts[-1]]; amp*=rough
    return pts
def poly(pts, w, h, fill, extra=''):
    return f'<path d="M{pts[0][0]:.1f},{pts[0][1]:.1f}'+''.join(f'L{x:.1f},{y:.1f}' for x,y in pts[1:])+f'L{w},{h}L0,{h}Z" fill="{fill}" {extra}/>'
def grad(i, stops, x2=0, y2=1): return f'<linearGradient id="{i}" x1="0" y1="0" x2="{x2}" y2="{y2}">'+''.join(f'<stop offset="{o}" stop-color="{c}" stop-opacity="{a}"/>' for o,c,a in stops)+'</linearGradient>'
def rad(i, stops): return f'<radialGradient id="{i}">'+''.join(f'<stop offset="{o}" stop-color="{c}" stop-opacity="{a}"/>' for o,c,a in stops)+'</radialGradient>'
def stars(rng,w,h,n,c='#fff'): return ''.join(f'<circle cx="{rng.uniform(0,w):.0f}" cy="{h*rng.random()**1.5:.0f}" r="{rng.choice([1.2,1.6,2.2,3.4])}" fill="{c}" opacity="{rng.uniform(.35,.95):.2f}"/>' for _ in range(n))
def pine(x,y,s,c):
    return f'<path fill="{c}" d="M{x},{y-s}'+''.join(f'l{s*.16*k:.1f},{s*.27:.1f}l{-s*.07*k:.1f},0' for k in (1,1.5,2))+f'l{-s*.2},0l0,{s*.2}l{-s*.05},0l0,{-s*.2}H{x-s*.4:.1f}Z"/><path fill="{c}" d="M{x},{y-s}L{x-s*.4:.1f},{y-s*.19:.1f}H{x+2}Z"/>'
def svg(w,h,defs,body,grain=.16):
    return f'''<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}"><defs>{defs}
<filter id="grain" x="0" y="0" width="100%" height="100%"><feTurbulence type="fractalNoise" baseFrequency=".9" numOctaves="2" seed="4"/><feColorMatrix values="0 0 0 0 .5  0 0 0 0 .5  0 0 0 0 .5  1.6 0 0 0 -.45"/></filter>
<filter id="gr2" x="0" y="0" width="100%" height="100%"><feTurbulence type="fractalNoise" baseFrequency=".9" numOctaves="2" seed="4"/><feColorMatrix type="saturate" values="0"/></filter>
<filter id="b8"><feGaussianBlur stdDeviation="8"/></filter><filter id="b30" x="-50%" y="-50%" width="200%" height="200%"><feGaussianBlur stdDeviation="30"/></filter></defs>{body}
<rect width="{w}" height="{h}" filter="url(#gr2)" opacity="{grain}" style="mix-blend-mode:overlay"/></svg>'''
S={}
def scene(name): return lambda f: S.__setitem__(name,f)

@scene('The Last Keeper')
def lighthouse():
    w,h=1100,800; r=random.Random(3)
    d=grad('sky',[(0,'#0d2437',1),(.55,'#24596b',1),(.85,'#e09a5c',1),(1,'#f3c987',1)])+grad('beam',[(0,'#ffe9b0',.85),(1,'#ffe9b0',0)],1,0)+grad('beaml',[(0,'#ffe9b0',0),(1,'#ffe9b0',.6)],1,0)+rad('glow',[(0,'#fff2c4',1),(.3,'#ffe09a',.7),(1,'#ffd27a',0)])
    b=f'<rect width="{w}" height="{h}" fill="url(#sky)"/>'+stars(r,w,330,70)
    for x,y,s in ((150,470,1.1),(560,520,.8),(900,440,1.2)): b+=f'<g fill="#f6c48a" opacity=".35" transform="translate({x},{y}) scale({s})"><ellipse rx="190" ry="14"/><ellipse cx="50" cy="-16" rx="110" ry="12"/><ellipse cx="-80" cy="18" rx="120" ry="9"/></g>'
    b+=f'<rect y="590" width="{w}" height="220" fill="#16394a"/>'
    for i in range(46):
        y=596+i*4.6; L=r.uniform(30,240)*(1+i/30); x=r.uniform(-60,w); b+=f'<rect x="{x:.0f}" y="{y:.0f}" width="{L:.0f}" height="{1.6+i*.07:.1f}" rx="2" fill="{"#f0b577" if r.random()<.45 else "#2c6072"}" opacity="{.75 if i<20 else .5}"/>'
    b+='<path d="M0,556C90,540 150,548 220,566C300,584 360,588 440,604L0,650Z" fill="#1d4556"/><path d="M0,592C70,586 130,598 210,618L0,650Z" fill="#153647"/>'
    b+='<path d="M760,206L-80,20V330Z" fill="url(#beaml)"/><path d="M760,206L1180,120V300Z" fill="url(#beam)"/>'
    b+='<path d="M470,800C500,700 560,640 610,600C640,560 690,552 735,548L830,552C880,570 900,600 960,640C1010,680 1060,700 1100,712V800Z" fill="#0a1a26"/><path d="M735,548L830,552C880,570 900,600 960,640L900,628C860,610 800,600 735,548Z" fill="#17384a"/>'
    b+='<path d="M722,552L738,250H792L812,552Z" fill="#f3e6cf"/><path d="M765,250H792L812,552H775Z" fill="#c9ab8d"/>'
    for t in (0,2,4): 
        y0,y1=290+t*52,290+t*52+52; f=lambda y:(722+(552-y)*16/302, 812-(552-y)*20/302)
        b+=f'<path d="M{f(y0)[0]},{y0}H{f(y0)[1]}L{f(y1)[1]},{y1}H{f(y1)[0]}Z" fill="#b3402f"/><path d="M{766+t*2},{y0}H{f(y0)[1]}L{f(y1)[1]},{y1}H{769+t*2}Z" fill="#7c2a26"/>'
    b+='<circle cx="765" cy="208" r="170" fill="url(#glow)"/><rect x="726" y="240" width="78" height="12" fill="#0a1a26"/><rect x="744" y="180" width="42" height="60" fill="#fff3cd"/><path d="M744,180h4v60h-4zM763,180h4v60h-4zM782,180h4v60h-4z" fill="#0a1a26"/><path d="M734,180L765,142L796,180Z" fill="#7c2a26"/><rect x="763" y="126" width="4" height="20" fill="#0a1a26"/><rect x="756" y="502" width="22" height="50" rx="11" fill="#0a1a26"/><rect x="758" y="380" width="14" height="24" rx="7" fill="#ffd98f"/>'
    b+='<path d="M828,552V514L858,490L888,514V575Z" fill="#0a1a26"/><rect x="850" y="522" width="14" height="16" fill="#ffd98f"/>'
    for x,y,s in ((330,250,1),(385,285,.7),(270,300,.6)): b+=f'<path d="M{x-26*s},{y-9*s}q{14*s},{-8*s} {26*s},{9*s}q{12*s},{-17*s} {26*s},{-9*s}q{-16*s},{-2*s} {-26*s},{16*s}q{-10*s},{-18*s} {-26*s},{-16*s}Z" fill="#0d2437"/>'
    return svg(w,h,d,b)

@scene('Bottled Storm')
def bottle():
    w,h=1100,800; r=random.Random(8)
    d=grad('bg',[(0,'#3a1420',1),(.6,'#8a2f2b',1),(1,'#d9723c',1)])+grad('in',[(0,'#1c1f3d',1),(.6,'#3b4577',1),(1,'#7f86b5',1)])+rad('glow',[(0,'#ffd9a0',.9),(1,'#ff9a4a',0)])+'<clipPath id="g"><path id="gp" d="M500,170H600V300C600,340 760,370 760,520C760,630 680,690 550,690C420,690 340,630 340,520C340,370 500,340 500,300Z"/></clipPath>'
    b=f'<rect width="{w}" height="{h}" fill="url(#bg)"/><ellipse cx="550" cy="470" rx="560" ry="420" fill="url(#glow)"/>'
    for i in range(18):
        a=i*math.pi/9; b+=f'<path d="M550,470L{550+900*math.cos(a-.05):.0f},{470+900*math.sin(a-.05):.0f}L{550+900*math.cos(a+.05):.0f},{470+900*math.sin(a+.05):.0f}Z" fill="#ffcf8a" opacity=".13"/>'
    b+='<rect y="660" width="1100" height="140" fill="#2a0f18"/><rect y="660" width="1100" height="8" fill="#5a2224"/>'
    b+='<ellipse cx="550" cy="694" rx="270" ry="20" fill="#12060b" opacity=".7"/><g clip-path="url(#g)"><rect x="330" y="160" width="440" height="540" fill="url(#in)"/>'
    for x,y,s in ((420,380,1),(520,340,1.25),(640,372,1.1),(720,420,.9),(470,420,.9),(590,425,1.2)): b+=f'<g fill="{r.choice(["#565f96","#454d82","#6a73a8"])}" transform="translate({x},{y}) scale({s})"><circle r="46"/><circle cx="42" cy="12" r="34"/><circle cx="-42" cy="14" r="32"/></g>'
    b+='<path d="M560,420L506,520H548L516,612L612,492H566L600,420Z" fill="#ffe48a"/><path d="M560,420L506,520H548L516,612L612,492H566L600,420Z" fill="#ffe48a" filter="url(#b30)" opacity=".8"/>'
    b+='<path d="M330,600q35,-44 74,-8q38,-46 78,0q38,-40 76,2q38,-46 78,-2q36,-40 72,2q30,-30 62,-6V700H330Z" fill="#1f7f86"/><path d="M330,636q40,-32 80,0q40,-34 82,0q40,-30 80,0q40,-32 78,0q40,-30 110,-4V700H330Z" fill="#12555f"/>'
    b+='<path d="M428,590l64,8q-6,20 -24,22h-24q-14,-8 -16,-30Z" fill="#2a0f18"/><path d="M458,592V540l30,44Z" fill="#f3e6cf"/><path d="M453,592V548l-18,38Z" fill="#d9c3a5"/>'
    for i in range(34): x=r.uniform(350,750); y=r.uniform(430,570); b+=f'<path d="M{x:.0f},{y:.0f}l-8,24" stroke="#c9d3f5" stroke-width="2.4" opacity=".55"/>'
    b+='</g><use href="#gp" fill="none" stroke="#ffe9cf" stroke-width="9" opacity=".95"/><path d="M372,520C372,430 440,392 490,366" stroke="#fff" stroke-width="13" stroke-linecap="round" fill="none" opacity=".75"/><path d="M380,572q6,20 18,36" stroke="#fff" stroke-width="13" stroke-linecap="round" fill="none" opacity=".6"/>'
    b+='<path d="M512,110H588L594,190H506Z" fill="#c98a4f"/><path d="M552,110H588L594,190H556Z" fill="#96592f"/><rect x="488" y="184" width="124" height="22" rx="9" fill="#ffe9cf"/><path d="M500,262h100" stroke="#e8b45c" stroke-width="9"/><path d="M585,262l34,60l22,-10l-34,-52Z" fill="#e8b45c"/>'
    return svg(w,h,d,b)

@scene('Song of the Deep')
def whale():
    w,h=1100,1500; r=random.Random(12)
    d=grad('sky',[(0,'#0b1236',1),(.45,'#2b2f73',1),(.7,'#8a5a9c',1),(.82,'#f0a58c',1)])+grad('sea',[(0,'#5a4a8c',1),(.25,'#23306a',1),(1,'#070d26',1)])+rad('halo',[(0,'#fff1cf',.75),(.55,'#ffd9b0',.22),(1,'#ffd9b0',0)])+grad('wh',[(0,'#3b4a8a',1),(1,'#0c1335',1)],.2,1)
    b=f'<rect width="{w}" height="{h}" fill="url(#sky)"/>'+stars(r,w,800,190)
    b+='<circle cx="610" cy="520" r="620" fill="url(#halo)"/><circle cx="610" cy="520" r="318" fill="#fff0d2"/>'
    for x,y,q in ((500,410,58),(700,360,34),(770,520,72),(560,650,46),(680,690,26),(430,560,28),(620,480,22)): b+=f'<circle cx="{x}" cy="{y}" r="{q}" fill="#ecd0ac" opacity=".75"/><circle cx="{x+q*.14}" cy="{y+q*.14}" r="{q*.8}" fill="#f5debd" opacity=".8"/>'
    for x,y,s in ((90,640,1.2),(1000,700,1.3),(240,770,1.4),(870,820,1.5)): b+=f'<g fill="#f7bfa5" opacity=".5" transform="translate({x},{y}) scale({s})"><ellipse rx="210" ry="13"/><ellipse cx="60" cy="-17" rx="110" ry="11"/></g>'
    b+=f'<rect y="905" width="{w}" height="600" fill="url(#sea)"/>'
    for i in range(80):
        t=i/80; y=912+t*t*560; L=r.uniform(20,160)*(1+t*2); x=610+r.gauss(0,130+t*260)-L/2; b+=f'<rect x="{x:.0f}" y="{y:.0f}" width="{L:.0f}" height="{2+t*6:.1f}" rx="3" fill="#ffd9b0" opacity="{.7-.6*t:.2f}"/>'
    # the whale, leaping left to right in an arc
    b+='<g transform="translate(20,20)"><path d="M250,960C250,760 330,560 520,455C600,412 700,402 752,440C790,470 770,510 720,540C640,590 575,680 560,800C552,860 552,910 560,960Z" fill="url(#wh)"/>'
    b+='<path d="M752,440C790,470 770,510 720,540C640,590 575,680 560,800C552,860 552,910 560,960H462C452,840 500,690 600,590C660,530 730,490 752,440Z" fill="#c9c6e6"/>'
    for k in range(6): b+=f'<path d="M{738-k*24},{478+k*7}C{640-k*22},{560+k*14} {545-k*10},{690+k*22} {528-k*11},960" stroke="#7d7fb5" stroke-width="4" fill="none" opacity=".75"/>'
    b+='<path d="M520,640C600,690 690,700 760,668C730,740 620,770 505,730Z" fill="#101944"/><path d="M345,650C270,640 215,600 190,545C260,560 335,575 388,590Z" fill="#101944"/><circle cx="662" cy="492" r="9" fill="#070d26"/><circle cx="665" cy="489" r="3" fill="#fff"/></g>'
    for i in range(60):
        a=r.uniform(math.pi*1.02,math.pi*1.98); q=r.uniform(120,330); b+=f'<circle cx="{430+q*1.15*math.cos(a):.0f}" cy="{975+q*.62*math.sin(a):.0f}" r="{r.uniform(3,13):.1f}" fill="#fff4e4" opacity="{r.uniform(.5,1):.2f}"/>'
    b+='<path d="M140,985C190,930 235,958 262,900C292,950 330,925 352,960C392,905 450,935 470,960C500,920 555,935 580,895C612,950 670,935 730,985C640,1025 230,1030 140,985Z" fill="#fff4e4"/><path d="M190,990C250,955 300,975 350,972C420,965 520,975 680,990C560,1016 300,1016 190,990Z" fill="#b9b3dd"/>'
    for y,c,o in ((1100,'#1a2458',.9),(1220,'#111a45',.95),(1360,'#0a1130',1)):
        p=[(x,y+18*math.sin(x/90+y)+9*math.sin(x/37)) for x in range(0,w+20,14)]; b+=poly(p,w,h,c,f'opacity="{o}"')
    return svg(w,h,d,b)

@scene('The Lantern Tree')
def tree():
    w,h=1100,1500; r=random.Random(21)
    d=grad('sky',[(0,'#0c2a2b',1),(.5,'#1f5a4c',1),(.8,'#8fae5e',1),(1,'#f0d883',1)])+rad('gl',[(0,'#fff4c2',1),(.25,'#ffd56e',.75),(1,'#ffb84a',0)])+rad('back',[(0,'#fff0b0',.85),(1,'#d6d977',0)])
    b=f'<rect width="{w}" height="{h}" fill="url(#sky)"/>'+stars(r,w,500,60,'#eaffd8')+'<ellipse cx="550" cy="860" rx="640" ry="520" fill="url(#back)"/>'
    for y,c in ((900,'#6f9a5a'),(985,'#477a4e')):
        b+=poly(ridge(r,w,y,40,6),w,h,c)
        for i in range(34): b+=pine(r.uniform(0,w),y+r.uniform(20,60),r.uniform(60,130),c)
    # crown
    blobs=[(550+430*math.cos(a)*q,470+270*math.sin(a)*q,r.uniform(95,165)) for a,q in ((r.uniform(0,2*math.pi),r.random()**.5) for _ in range(46))]
    b+=''.join(f'<circle cx="{x:.0f}" cy="{y+34:.0f}" r="{s:.0f}" fill="#0c2f2a"/>' for x,y,s in blobs)
    b+='<path d="M430,1240C500,1130 500,1010 490,900C480,800 400,730 300,690L330,660C420,690 480,730 520,790C520,700 500,620 440,560L480,545C540,610 560,680 570,760C600,680 640,620 720,570L745,600C670,660 640,740 636,830C700,770 770,740 850,730L858,765C750,790 660,850 632,930C625,1040 640,1140 710,1240Z" fill="#0b1f1e"/><path d="M585,1240C560,1120 566,1000 572,900C580,1010 590,1120 640,1240Z" fill="#234a3c" opacity=".8"/>'
    for x,y,s in sorted(blobs,key=lambda v:v[1]):
        if r.random()<.72: b+=f'<circle cx="{x-10:.0f}" cy="{y-30:.0f}" r="{s*.72:.0f}" fill="{r.choice(["#16483d","#1d5a47","#266b4d"])}"/><circle cx="{x-26:.0f}" cy="{y-52:.0f}" r="{s*.42:.0f}" fill="{r.choice(["#2f7a50","#3f8c55"])}" opacity=".8"/>'
    for i in range(170):
        a=r.uniform(0,2*math.pi);q=r.random()**.5; x=550+500*math.cos(a)*q;y=440+300*math.sin(a)*q; b+=f'<ellipse cx="{x:.0f}" cy="{y:.0f}" rx="15" ry="6" transform="rotate({r.uniform(-60,60):.0f},{x:.0f},{y:.0f})" fill="{r.choice(["#6fae5f","#9cc768","#1b5342"])}" opacity=".85"/>'
    for x,y,L,s in ((210,640,120,1),(340,700,190,1.2),(452,640,120,.8),(690,660,170,1.05),(800,700,120,1.25),(905,600,130,.95),(600,560,110,.75),(130,560,90,.8),(985,520,90,.8)):
        yy=y+L; b+=f'<path d="M{x},{y-60}V{yy}" stroke="#0b1f1e" stroke-width="4"/><circle cx="{x}" cy="{yy+28*s}" r="{120*s}" fill="url(#gl)"/><path d="M{x-20*s},{yy}h{40*s}l{9*s},{16*s}v{28*s}l{-9*s},{16*s}h{-40*s}l{-9*s},{-16*s}v{-28*s}Z" fill="#fff0b8"/><path d="M{x-24*s},{yy-6*s}h{48*s}v{9*s}h{-48*s}zM{x-24*s},{yy+56*s}h{48*s}v{9*s}h{-48*s}zM{x-3*s},{yy}h{6*s}v{58*s}h{-6*s}z" fill="#5a3218"/>'
    b+=poly([(x,1190-60*math.exp(-((x-560)/260)**2)+8*math.sin(x/40)) for x in range(0,w+20,14)],w,h,'#0c2822')
    b+='<g fill="#061512"><path d="M296,1236l12,-74q-10,-34 14,-38q24,4 14,38l14,74Z"/><circle cx="323" cy="1112" r="15"/><path d="M344,1160l34,20l-3,6l-36,-14Z"/></g><circle cx="384" cy="1196" r="60" fill="url(#gl)"/><rect x="376" y="1184" width="16" height="22" rx="4" fill="#fff0b8"/>'
    for i in range(70): x=r.uniform(0,w); y=r.uniform(1180,1500); b+=f'<path d="M{x:.0f},{y+30:.0f}q-6,-24 {r.uniform(-14,14):.0f},-46" stroke="{r.choice(["#1c4a38","#2a6146"])}" stroke-width="5" fill="none" stroke-linecap="round"/>'
    for i in range(40): b+=f'<circle cx="{r.uniform(0,w):.0f}" cy="{r.uniform(760,1400):.0f}" r="{r.uniform(2,5):.1f}" fill="#fff0a8" opacity="{r.uniform(.5,1):.2f}"/>'
    return svg(w,h,d,b)

def mirror(s,cx): return s+f'<g transform="translate({2*cx},0) scale(-1,1)">{s}</g>'
def rays(cx,cy,n,c,o,R=1600,ph=0): return ''.join(f'<path d="M{cx},{cy}L{cx+R*math.cos(a-w_):.0f},{cy+R*math.sin(a-w_):.0f}L{cx+R*math.cos(a+w_):.0f},{cy+R*math.sin(a+w_):.0f}Z" fill="{c}" opacity="{o}"/>' for w_ in (math.pi/n/2,) for a in (ph+2*math.pi*i/n for i in range(n)))

@scene('Forge Beetle')
def beetle():
    w,h=1100,1100; r=random.Random(5); c=550
    d=grad('bg',[(0,'#2a0d12',1),(.55,'#a3301f',1),(1,'#f2913a',1)])+rad('gl',[(0,'#ffe2a0',.95),(.5,'#ff9b3d',.4),(1,'#ff7a2a',0)])+grad('sh',[(0,'#3c4653',1),(1,'#11161d',1)],1,1)+grad('br',[(0,'#ffd98a',1),(.5,'#d98a35',1),(1,'#7a3a18',1)])
    b=f'<rect width="{w}" height="{h}" fill="url(#bg)"/>'+rays(c,560,22,'#ffc36b',.12)+'<circle cx="550" cy="520" r="560" fill="url(#gl)"/>'
    leg=''
    for (x1,y1,x2,y2,x3,y3) in ((400,560,215,470,150,330),(380,680,170,690,70,850),(410,800,250,900,215,1090)):
        leg+=f'<path d="M{x1},{y1}L{x2},{y2}L{x3},{y3}" stroke="#0f141a" stroke-width="40" fill="none" stroke-linejoin="round" stroke-linecap="round"/><path d="M{x1},{y1-6}L{x2},{y2-8}L{x3},{y3}" stroke="#4a5665" stroke-width="10" fill="none" stroke-linejoin="round"/><circle cx="{x2}" cy="{y2}" r="25" fill="url(#br)"/><circle cx="{x2}" cy="{y2}" r="9" fill="#2a0d12"/>'
    b+=mirror(leg,c)
    hor='<path d="M505,372C430,340 330,290 300,190C284,132 310,70 362,40C336,96 348,140 384,168L372,96L424,196C452,236 500,262 540,280L545,372Z" fill="#11161d"/><path d="M362,40C336,96 348,140 384,168C420,230 480,262 540,284V304C460,282 380,232 350,168C336,124 340,76 362,40Z" fill="url(#br)"/>'
    b+=mirror(hor,c)
    half='<path d="M550,470C440,470 350,560 345,700C340,850 420,980 550,1030Z" fill="url(#sh)"/><path d="M534,520C450,530 392,610 388,710C386,830 440,930 534,980Z" fill="none" stroke="url(#br)" stroke-width="11"/><path d="M520,560C470,580 436,640 432,712H520ZM432,748C438,830 472,890 520,925V748Z" fill="#a3301f"/><path d="M520,560C470,580 436,640 432,712H520Z" fill="#ff8a3a"/><path d="M400,600C372,650 364,720 372,780" stroke="#8fa0b3" stroke-width="12" fill="none" stroke-linecap="round" opacity=".7"/>'
    b+=mirror(half,c)+'<path d="M550,470V1030" stroke="#0b0e13" stroke-width="10"/>'
    th='<path d="M550,350C450,346 372,390 356,450C360,500 430,520 550,516Z" fill="#1b222c"/><path d="M550,372C470,370 410,400 394,446C410,482 470,494 550,492Z" fill="none" stroke="url(#br)" stroke-width="9"/><path d="M400,424C420,392 460,376 500,370" stroke="#8fa0b3" stroke-width="9" fill="none" stroke-linecap="round" opacity=".6"/>'
    b+=mirror(th,c)
    hd='<path d="M550,270C492,268 452,300 450,352C480,378 520,384 550,384Z" fill="#232c38"/><ellipse cx="478" cy="334" rx="19" ry="25" fill="#ffd36b"/><ellipse cx="482" cy="336" rx="8" ry="15" fill="#fff6d2"/><path d="M500,292q24,-14 50,-14" stroke="#8fa0b3" stroke-width="7" fill="none"/>'
    b+=mirror(hd,c)+'<path d="M550,410L580,442L550,474L520,442Z" fill="#ffe2a0"/><path d="M550,410L580,442L550,474Z" fill="#ff9b3d"/>'
    for i in range(80): b+=f'<circle cx="{r.uniform(0,w):.0f}" cy="{r.uniform(0,h):.0f}" r="{r.uniform(1.5,6):.1f}" fill="#ffe2a0" opacity="{r.uniform(.3,.95):.2f}"/>'
    return svg(w,h,d,b)

@scene('Eclipse Moth')
def moth():
    w,h=1100,1100; r=random.Random(9); c=550
    d=grad('bg',[(0,'#0f0b2b',1),(.6,'#3c2a78',1),(1,'#a45fa8',1)])+rad('gl',[(0,'#ffe9ff',.9),(.4,'#c58af0',.45),(1,'#8a5ae0',0)])+grad('w1',[(0,'#f3e3ff',1),(.4,'#a77be0',1),(1,'#3b2476',1)],-.6,1)+grad('w2',[(0,'#7f5bd0',1),(1,'#24144f',1)])
    b=f'<rect width="{w}" height="{h}" fill="url(#bg)"/>'+stars(r,w,h,110)+rays(c,470,30,'#e6b8ff',.07)+'<circle cx="550" cy="430" r="600" fill="url(#gl)"/><circle cx="550" cy="420" r="262" fill="#ffeccf"/><circle cx="550" cy="420" r="232" fill="#160d38"/>'
    wing='<path d="M532,610C470,640 340,650 260,760C220,820 236,900 280,930C300,980 340,1000 372,1060C390,1000 420,980 446,940C500,900 536,800 540,690Z" fill="url(#w2)"/><path d="M536,520C470,420 320,280 60,250C40,300 110,360 96,430C90,480 140,520 150,580C180,640 260,660 330,664C420,668 500,640 540,612Z" fill="url(#w1)"/>'
    wing+='<path d="M60,250C40,300 110,360 96,430C90,480 140,520 150,580C180,640 260,660 330,664C240,630 200,590 190,540C186,490 140,460 146,410C150,350 110,310 60,250Z" fill="#1c1145"/>'
    wing+=''.join(f'<path d="M530,560Q{x},{y} {x2},{y2}" stroke="#3b2476" stroke-width="5" fill="none" opacity=".7"/>' for x,y,x2,y2 in ((380,420,150,320),(380,480,150,440),(400,540,190,545),(420,590,270,630)))
    wing+='<g transform="rotate(-18,310,470)"><ellipse cx="310" cy="470" rx="88" ry="74" fill="#1c1145"/><ellipse cx="310" cy="470" rx="68" ry="56" fill="#ffd36b"/><ellipse cx="310" cy="470" rx="46" ry="44" fill="#e0567a"/><circle cx="310" cy="470" r="28" fill="#0f0b2b"/><circle cx="300" cy="458" r="9" fill="#fff"/></g>'
    wing+='<circle cx="380" cy="800" r="50" fill="#ffd36b"/><circle cx="380" cy="800" r="34" fill="#e0567a"/><circle cx="380" cy="800" r="18" fill="#0f0b2b"/>'
    wing+=''.join(f'<circle cx="{x}" cy="{y}" r="7" fill="#ffeccf"/>' for x,y in ((92,300),(122,372),(122,440),(160,500),(172,560),(230,616),(262,850),(286,905),(336,960)))
    wing+='<path d="M538,452C500,400 470,372 400,344" stroke="#ffeccf" stroke-width="7" fill="none"/>'+''.join(f'<path d="M{528-i*13},{440-i*10.5:.0f}l{-24+i},{4}M{528-i*13},{440-i*10.5:.0f}l{2},{-26+i}" stroke="#ffeccf" stroke-width="4"/>' for i in range(9))
    b+=mirror(wing,c)
    b+='<path d="M550,440C590,440 600,480 592,520C612,580 600,640 590,700C584,800 570,880 550,930C530,880 516,800 510,700C500,640 488,580 508,520C500,480 510,440 550,440Z" fill="#ffeccf"/><path d="M550,440C590,440 600,480 592,520C612,580 600,640 590,700C584,800 570,880 550,930Z" fill="#c79ad6"/>'
    for y,q in ((660,41),(712,38),(764,33),(814,27),(860,19)): b+=f'<path d="M{550-q},{y}Q550,{y+24} {550+q},{y}" stroke="#3b2476" stroke-width="11" fill="none"/>'
    b+='<circle cx="530" cy="478" r="11" fill="#0f0b2b"/><circle cx="570" cy="478" r="11" fill="#0f0b2b"/>'
    return svg(w,h,d,b)

@scene('The River Remembers')
def river():
    w,h=520,1400; r=random.Random(31)
    d=grad('sky',[(0,'#1d1240',1),(.22,'#5d3a7a',1),(.42,'#e2836a',1),(.55,'#ffd79a',1)])+grad('rv',[(0,'#ffe3b0',1),(.5,'#e2937a',1),(1,'#5d3a7a',1)])
    b=f'<rect width="{w}" height="{h}" fill="url(#sky)"/>'+stars(r,w,420,60)
    b+='<circle cx="260" cy="170" r="52" fill="none" stroke="#ffe9c0" stroke-width="5"/><path d="M260,118a52,52 0 0 1 0,104a70,70 0 0 0 0,-104Z" fill="#ffe9c0"/><circle cx="260" cy="372" r="66" fill="#ffe9c0"/><path d="M260,306a66,66 0 0 1 0,132Z" fill="#fff7e2"/><circle cx="260" cy="600" r="92" fill="#fff2cc"/>'
    b+='<path d="M0,760L90,650L140,700L215,560L262,640L300,590L380,720L430,660L520,760V900H0Z" fill="#8c4f86"/><path d="M215,560L262,640L240,650L222,622L200,652L180,640ZM300,590L340,655L318,650L300,630L285,640L280,618Z" fill="#ffe3c8"/>'
    for y,c,a in ((760,'#6d3f7c',26),(850,'#54306d',26),(960,'#3e245c',28)): b+=poly(ridge(r,w,y,a,5),w,h,c)
    b+='<path d="M262,770C300,800 330,820 300,850C250,890 130,900 150,960C175,1030 400,1010 420,1100C440,1190 200,1220 90,1400H470C500,1300 560,1200 500,1080C450,980 250,1000 235,950C230,915 345,900 345,850C345,810 300,790 270,770Z" fill="url(#rv)"/>'
    for i in range(30):
        t=r.random(); y=880+t*500; x=r.choice([r.uniform(-10,110-t*60),r.uniform(480,540)]); b+=pine(x,y+40,60+t*110,'#1d1240' if t>.4 else '#2b1a4a')
    b+='<path d="M300,1150q60,16 120,0q-16,34 -60,34t-60,-34Z" fill="#1d1240"/><path d="M358,1150V1062l46,74Z" fill="#ffe9c0"/><path d="M352,1150V1080l-32,60Z" fill="#e2b08a"/><circle cx="330" cy="1138" r="9" fill="#1d1240"/>'
    return svg(w,h,d,b)

@scene('Three Nights of the Comet')
def comet():
    w,h=520,1400; r=random.Random(44)
    d=grad('sky',[(0,'#071c2c',1),(.5,'#0f5661',1),(.8,'#6fb59a',1),(1,'#f3e2a2',1)])+grad('tl',[(0,'#fff6d2',0),(1,'#fff6d2',.95)],0,1)+rad('gl',[(0,'#fff',1),(.3,'#fff0b8',.8),(1,'#ffe48a',0)])
    b=f'<rect width="{w}" height="{h}" fill="url(#sky)"/>'+stars(r,w,900,130)
    for i,(o,dx) in enumerate(((.9,0),(.55,26),(.4,-24))): b+=f'<path d="M{400+dx},-40C{350+dx},140 {280+dx*.5},280 206,392L182,378C{230+dx*.4},260 {300+dx},120 {330+dx},-40Z" fill="url(#tl)" opacity="{o}"/>'
    b+='<circle cx="194" cy="386" r="120" fill="url(#gl)"/><circle cx="194" cy="386" r="24" fill="#fffbe8"/>'
    b+='<path d="M0,1010L120,880L190,950L330,820L430,930L520,860V1200H0Z" fill="#3d8a80"/><path d="M330,820L372,866L340,872L322,856L300,872L292,856Z" fill="#f3f7dc"/>'
    b+=poly(ridge(r,w,1050,24,5),w,h,'#1f6a68')
    b+='<path d="M262,1180L276,690H352L372,1180Z" fill="#0c3440"/><path d="M314,690H352L372,1180H322Z" fill="#072530"/><path d="M258,690V640h22v22h22v-22h24v22h22v-22h22v50Z" fill="#0c3440"/><path d="M288,642L314,540L340,642Z" fill="#c9563c"/><path d="M314,540L340,642H316Z" fill="#8c3428"/><path d="M314,540V506l34,10l-34,12" fill="#f3e2a2" stroke="#072530" stroke-width="3"/>'
    for x,y in ((302,740),(324,830),(300,930),(326,1030)): b+=f'<rect x="{x}" y="{y}" width="15" height="32" rx="7" fill="#ffe48a"/>'
    b+='<path d="M364,872h70v22h-70z" fill="#072530"/><path d="M418,872l4,-36q-4,-14 8,-15q12,1 8,15l4,36Z" fill="#072530"/><path d="M436,838l22,-30" stroke="#072530" stroke-width="6"/>'
    b+=poly(ridge(r,w,1170,20,5),w,h,'#0f4a50')
    for i in range(18): b+=pine(r.uniform(0,w),1200+r.uniform(0,30),r.uniform(60,120),'#0c3a42')
    b+=poly(ridge(r,w,1240,16,5),w,h,'#08303a')
    for i in range(12): x=30+i*42+r.uniform(-8,8); y=1262+r.uniform(-6,20); b+=f'<path d="M{x-17:.0f},{y+26:.0f}v-26l17,-17l17,17v26Z" fill="#04212a"/><rect x="{x-4:.0f}" y="{y+4:.0f}" width="8" height="10" fill="#ffd36b"/>'
    b+=poly(ridge(r,w,1330,12,5),w,h,'#041a22')
    return svg(w,h,d,b)

@scene('Hollow Pass Viaduct')
def viaduct():
    w,h=1700,900; r=random.Random(17)
    d=grad('sky',[(0,'#f7c76a',1),(.6,'#fbe3ad',1),(1,'#fff2d2',1)])+grad('mist',[(0,'#fff2d2',0),(1,'#fff2d2',.9)])
    b=f'<rect width="{w}" height="{h}" fill="url(#sky)"/>'+rays(1220,250,40,'#fff',.16,2200)+'<circle cx="1220" cy="250" r="118" fill="#fff7df"/>'
    for x,y,s in ((300,150,1.5),(820,110,1.1),(1530,170,1.3)): b+=f'<g fill="#fff7df" opacity=".9" transform="translate({x},{y}) scale({s})"><ellipse rx="150" ry="18"/><ellipse cx="-30" cy="-18" rx="80" ry="22"/><ellipse cx="46" cy="-13" rx="60" ry="18"/></g>'
    b+=poly([(0,430),(180,300),(300,390),(470,240),(640,410),(820,330),(1010,440),(1200,350),(1400,450),(1560,360),(1700,440)],w,h,'#e8a76c')
    b+='<path d="M470,240L560,330L520,326L486,300L452,330L420,284Z" fill="#fff7df"/>'
    b+=poly([(0,520),(140,440),(330,520),(560,470),(760,560),(980,520),(1160,570),(1390,490),(1700,560)],w,h,'#cf7650')+f'<rect y="430" width="{w}" height="280" fill="url(#mist)" opacity=".75"/>'
    y0=470
    arches=''.join(f'M{x},{h}V{y0+150}a62,72 0 0 1 124,0V{h}Z' for x in range(-20,1700,170))
    b+=f'<path fill-rule="evenodd" d="M0,{y0}H{w}V{h}H0Z{arches}" fill="#7c3b3f"/>'
    b+=''.join(f'<path d="M{x+124},{h}V{y0+150}a62,72 0 0 0 -30,-62V{y0+96}a62,72 0 0 1 14,54V{h}Z" fill="#4a2333"/>' for x in range(-20,1700,170))
    b+=f'<rect y="{y0-14}" width="{w}" height="24" fill="#a85748"/><rect y="{y0+10}" width="{w}" height="8" fill="#4a2333"/>'
    # train
    b+='<g transform="translate(520,470)">'
    for i in range(4): b+=f'<g transform="translate({-190*i-20},0)"><rect x="0" y="-86" width="176" height="62" rx="7" fill="{"#1f5a5c" if i%2==0 else "#24696a"}"/><rect x="-5" y="-95" width="186" height="13" rx="5" fill="#123a40"/>'+''.join(f'<rect x="{16+k*39}" y="-72" width="26" height="24" rx="3" fill="#ffe9ad"/>' for k in range(4))+'<g fill="#1b1626"><circle cx="34" cy="-20" r="14"/><circle cx="68" cy="-20" r="14"/><circle cx="110" cy="-20" r="14"/><circle cx="144" cy="-20" r="14"/></g></g>'
    b+='<g transform="translate(186,0)"><rect x="0" y="-108" width="70" height="86" fill="#1b1626"/><rect x="-8" y="-118" width="88" height="13" rx="4" fill="#b3402f"/><rect x="14" y="-94" width="34" height="28" fill="#ffe9ad"/><rect x="68" y="-84" width="150" height="54" rx="22" fill="#123a40"/><rect x="180" y="-124" width="24" height="44" fill="#1b1626"/><path d="M174,-124h36l-6,-14h-24Z" fill="#b3402f"/><rect x="112" y="-100" width="24" height="18" rx="8" fill="#d99a3c"/><path d="M218,-34L262,-14H200Z" fill="#b3402f"/><g fill="#1b1626" stroke="#b3402f" stroke-width="5"><circle cx="36" cy="-26" r="22"/><circle cx="92" cy="-26" r="22"/><circle cx="148" cy="-24" r="20"/><circle cx="194" cy="-18" r="14"/></g></g></g>'
    for i in range(13): b+=f'<circle cx="{890-i*56}" cy="{306-i*9+10*math.sin(i*1.7):.0f}" r="{22+i*4.3:.0f}" fill="#fff7df" opacity="{.95-.055*i:.2f}"/>'
    b+=f'<rect y="700" width="{w}" height="200" fill="url(#mist)" opacity=".55"/>'
    b+='<path d="M0,640C120,650 200,720 260,900H0ZM1700,600C1560,630 1480,720 1430,900H1700Z" fill="#2b1a2b"/>'
    for x,y,s in ((40,680,150),(120,730,130),(190,800,120),(1500,800,130),(1580,720,150),(1660,650,170)): b+=pine(x,y,s,'#2b1a2b')
    return svg(w,h,d,b,.13)

@scene('Saltmarket Harbour')
def harbour():
    w,h=1700,900; r=random.Random(23)
    d=grad('sky',[(0,'#3aa3a0',1),(.7,'#bfe3c4',1),(1,'#fdf1cd',1)])+grad('sea',[(0,'#2f9a9a',1),(1,'#0e4a5c',1)])
    b=f'<rect width="{w}" height="{h}" fill="url(#sky)"/><circle cx="360" cy="220" r="96" fill="#fff6dc"/>'
    for x,y,s in ((620,150,1.6),(1050,240,1),(130,330,1.2)): b+=f'<g fill="#fff6dc" opacity=".85" transform="translate({x},{y}) scale({s})"><ellipse rx="150" ry="17"/><ellipse cx="-30" cy="-17" rx="80" ry="21"/><ellipse cx="46" cy="-13" rx="60" ry="17"/></g>'
    b+='<path d="M0,560C120,500 240,520 330,470C430,430 520,520 640,560Z" fill="#6bb39a"/>'
    b+=f'<rect y="556" width="{w}" height="350" fill="url(#sea)"/>'
    b+='<path d="M820,640C850,540 930,470 1010,430C1080,330 1190,250 1310,240C1440,200 1590,190 1700,150V700H820Z" fill="#2f7d5c"/><path d="M820,640C850,540 930,470 1010,430C1080,330 1190,250 1310,240C1260,340 1160,420 1120,520C1090,590 1000,640 820,640Z" fill="#3f956a"/>'
    cols=['#fff2d6','#f3c9a0','#e8825c','#f6dd9a','#d9f0df','#f0a07c']; roofs=['#b3402f','#8c3428','#2b5a6b']
    rows=[(300,1330,5),(385,1210,7),(470,1090,9),(555,985,11),(640,900,13)]
    for y,x0,n in rows:
        x=x0
        while x<1720:
            ww=r.uniform(52,84); hh=r.uniform(62,104); c=r.choice(cols); rf=r.choice(roofs); top=y-hh
            b+=f'<rect x="{x:.0f}" y="{top:.0f}" width="{ww:.0f}" height="{hh+30:.0f}" fill="{c}"/><rect x="{x+ww*.66:.0f}" y="{top:.0f}" width="{ww*.34:.0f}" height="{hh+30:.0f}" fill="#5a3a4a" opacity=".22"/>'
            if r.random()<.75: b+=f'<path d="M{x-5:.0f},{top:.0f}L{x+ww/2:.0f},{top-r.uniform(24,38):.0f}L{x+ww+5:.0f},{top:.0f}Z" fill="{rf}"/>'
            else: b+=f'<path d="M{x+4:.0f},{top:.0f}a{ww/2-4:.0f},{ww/2-6:.0f} 0 0 1 {ww-8:.0f},0Z" fill="#2f9a9a"/>'
            for k in range(2):
                for q in range(2): b+=f'<rect x="{x+ww*(.16+.36*k):.0f}" y="{top+16+q*32:.0f}" width="{ww*.17:.0f}" height="17" rx="{ww*.08:.0f}" fill="{"#ffd36b" if r.random()<.3 else "#2b4a5a"}"/>'
            x+=ww+r.uniform(-2,9)
    b+=f'<rect x="850" y="640" width="860" height="34" fill="#f0dcb4"/><rect x="850" y="668" width="860" height="26" fill="#8c6a5a"/>'+''.join(f'<path d="M{x},694v-34a16,16 0 0 1 32,0v34Z" fill="#4a3440"/>' for x in range(880,1700,74))
    for i in range(70):
        t=i/70; y=570+t*320; L=r.uniform(30,150)*(1+t); b+=f'<rect x="{r.uniform(-50,w):.0f}" y="{y+(130 if False else 0):.0f}" width="{L:.0f}" height="{2.5+t*4:.1f}" rx="3" fill="#d9f0df" opacity="{.28}"/>' if y>700 or True else ''
    b+=f'<rect x="850" y="640" width="860" height="34" fill="#f0dcb4"/>'
    def ship(x,y,s,c1,c2): return f'<g transform="translate({x},{y}) scale({s})"><path d="M-190,0H200C190,60 150,92 110,96H-120C-160,88 -184,50 -190,0Z" fill="#4a2333"/><path d="M-190,0H200L196,18H-187Z" fill="#e8825c"/><path d="M-6,0V-330M-120,0V-230M112,0V-250" stroke="#4a2333" stroke-width="11"/><path d="M4,-318C120,-280 130,-120 100,-40H4Z" fill="{c1}"/><path d="M4,-318C120,-280 130,-120 100,-40H70C96,-130 80,-250 4,-318Z" fill="{c2}"/><path d="M-16,-300C-96,-250 -110,-130 -92,-40H-16Z" fill="{c1}"/><path d="M122,-240C200,-200 206,-100 186,-36H122Z" fill="{c1}"/><path d="M-128,-220C-196,-180 -204,-90 -186,-36H-128Z" fill="{c2}"/><path d="M-6,-330l52,-16l-52,-18Z" fill="#b3402f"/><path d="M-170,110q180,26 340,0" stroke="#d9f0df" stroke-width="7" fill="none" opacity=".7"/></g>'
    b+=ship(620,560,.42,'#fff2d6','#e6c8a0')+ship(180,600,.5,'#f3c9a0','#d99a70')+ship(430,730,1.02,'#fff6dc','#e8b98c')
    for x,y,s in ((760,330,1),(820,300,.8),(700,370,.7),(560,300,.6)): b+=f'<path d="M{x-30*s},{y-10*s}q{16*s},{-9*s} {30*s},{10*s}q{14*s},{-19*s} {30*s},{-10*s}q{-18*s},{-2*s} {-30*s},{18*s}q{-12*s},{-20*s} {-30*s},{-18*s}Z" fill="#fff"/>'
    return svg(w,h,d,b,.13)

for n,f in S.items(): open(f'{out}/{n}.svg','w').write(f())
print(len(S))

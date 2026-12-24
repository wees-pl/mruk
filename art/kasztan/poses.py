import math
# Every clip is (frames, function of 0..1). Loops start and end on their first pose; "in" clips lead there from HUB.
TAU = 2*math.pi
def w(t, n=1, s=0): return math.sin(TAU*(t*n+s))
def ease(t): t=min(1,max(0,t)); return t*t*(3-2*t)
def back(t): t=min(1,max(0,t))-1; return 1+2.3*t**3+1.3*t**2   # settles with a small overshoot
def part(t,a,b): return min(1,max(0,(t-a)/(b-a)))
TEAL=(.12,.85,.75); DIM=(.35,.62,.55); AMBER=(1,.5,.06); GREEN=(.2,1,.22); RED=(1,.07,.04)
STAND=[(1.45,-1.25,.05),(-1.55,-1.15,.05),(-1.72,.95,.05),(1.62,1.05,.05)]
def leg(at,pinch=0,local=0): return dict(at=at,pinch=pinch,local=local)
def base(**k):
    p=dict(x=0,z=1.72,roll=0,pitch=0,turn=0,open=1,flap=[0,0,0,0],gx=0,gy=0,lid=38,low=70,glow=5,seam=0,color=TEAL,ext=1,legs=[leg(a) for a in STAND],gear=None)
    p.update(k); return p
def mix(a,b,t):
    if isinstance(a,dict): return {k:mix(a[k],b[k],t) for k in a}
    if isinstance(a,(list,tuple)): return type(a)(mix(x,y,t) for x,y in zip(a,b))
    if a is None or b is None: return a if t<.5 else b
    return a+(b-a)*t
HUB=base()
CZ=1.10
def closed(**k): return base(**{**dict(z=CZ,open=0,ext=0,lid=-18,low=30,seam=4,glow=2,color=DIM),**k})
def idle(t): r=w(t)*5; return closed(roll=r,x=-r*.018,seam=3.2+1.8*w(t,1,-.25))
def peek(t):
    # The shell opens a crack, he checks both ways and shuts it again.
    o=ease(part(t,.08,.26))-ease(part(t,.80,.92)); a=ease(part(t,.30,.40))-2*ease(part(t,.50,.60))+ease(part(t,.70,.78))
    snap=math.exp(-part(t,.92,1)*5)*w(part(t,.92,1),1.5)*(1 if t>.92 else 0)*(1-part(t,.92,1))
    return closed(open=.40*o,gx=26*a,gy=-2,lid=-18+44*o-(30 if .44<t<.47 else 0),low=30+36*o,glow=2+3*o,seam=3.2-1.8*o-1.8*(1-o)*0,z=CZ+.05*o+.03*snap,color=mix(DIM,TEAL,o))
def unfold(t):
    o=back(part(t,.05,.62)); e=ease(part(t,.28,.80)); l=back(part(t,.45,1))
    crouch=-.05*math.sin(math.pi*part(t,0,.2))
    p=base(open=max(0,o),ext=e,z=CZ+crouch+(1.72-CZ)*l,lid=-18+56*ease(part(t,.55,.85)),low=30+40*ease(part(t,.55,.85)),glow=2+3*t,seam=4*(1-part(t,.2,.5))+2*math.sin(math.pi*part(t,0,.4)),color=mix(DIM,TEAL,ease(t)))
    p["flap"]=[6*math.sin(math.pi*part(t,.1+.05*i,.6+.05*i)) for i in range(4)]
    return p
def work(t):
    # Sits on his petals and fits a turning gear with both front feet.
    tap=max(0,w(t,4))*.10; s=360*t
    p=base(z=1.50+.02*w(t,2),pitch=7+1.5*w(t,2),open=1.04,gx=7*w(t),gy=-17,lid=22-(34 if .62<t<.68 else 0),low=62,x=.02*w(t))
    g=(-.04,1.62,.72+.03*w(t,2))
    p["gear"]=dict(at=g,spin=s,s=1.25,tilt=.35)
    p["legs"]=[leg(STAND[0]),leg(STAND[1]),leg((g[0]-.40-.04*w(t,2),g[1]+.05,g[2]+.05+.05*w(t,2)),1),leg((g[0]+.42+tap,g[1]+.05,g[2]+.10+tap*1.2),1)]
    p["flap"]=[1.5*w(t,2,.1*i) for i in range(4)]
    return p
def wait(t):
    # Stands tall, wide-eyed, and waves; two short waves, then a glance.
    h=.13*abs(w(t,1)); wave=w(t,3)
    p=base(z=2.05+h*.5,roll=4*w(t,1),open=.92,gx=4*w(t,1),gy=3,lid=66,low=80,glow=7+3*w(t,2),color=AMBER,pitch=-4)
    p["legs"]=[leg(STAND[0]),leg(STAND[1]),leg((-1.60,.95,.05)),leg((1.55+.24*wave,1.15,3.02-.08*abs(wave)),1)]
    p["flap"]=[4*w(t,2,.12*i) for i in range(4)]
    return p
def done(t):
    # Holds the finished gear over his head and bounces.
    b=abs(w(t,1)); j=b**.8*.34; sq=(1-b)**4*.10
    p=base(z=1.80+j-sq,open=1+.05*b,roll=3*w(t,1),gy=5,lid=30,low=8,glow=6,color=GREEN)
    f=max(0,j-.10)
    top=(-.02,.35,3.10+j-sq)
    p["legs"]=[leg((STAND[0][0],STAND[0][1],.05+f)),leg((STAND[1][0],STAND[1][1],.05+f)),leg((top[0]-.40,top[1]+.1,top[2]-.08),1),leg((top[0]+.40,top[1]+.1,top[2]-.08),1)]
    p["gear"]=dict(at=top,spin=36*t,s=1.25,tilt=.1); p["flap"]=[-7*b]*4
    return p
def fail(t):
    # On his back, feet in the air, twitching now and then.
    k=math.exp(-((t-.35)/.05)**2)*w(t,10)*.10; r=5*w(t)
    p=base(z=1.0,roll=168+r,x=-.02*r,open=1.0,ext=.8,lid=14,low=52,gx=0,gy=-6,glow=3+2.2*(1 if math.sin(t*61)>-.3 else -.9)*(1 if .3<t<.5 else .4),color=RED)
    c=[(.95,-.85),(-1.0,-.8),(-1.15,.6),(1.1,.65)]
    p["legs"]=[leg((x+k*(1 if i%2 else -1),y,-1.45+.05*w(t,1,.25*i)+k),0,1) for i,(x,y) in enumerate(c)]
    p["flap"]=[-10+3*w(t,1,.25*i) for i in range(4)]
    return p
def enter(loop,arc=0,rise=0):
    def f(t):
        e=back(t) if rise==0 else ease(t); p=mix(HUB,loop(0),e); p["z"]+=arc*math.sin(math.pi*min(1,t)); 
        a,b=HUB["gear"],loop(0)["gear"]
        if b: p["gear"]={**b,"s":b["s"]*max(.02,ease(part(t,.35,1)))} if t>.35 else None
        for i,L in enumerate(p["legs"]): L["pinch"]=min(1,max(0,L["pinch"])); L["local"]=min(1,max(0,L["local"]))
        p["ext"]=min(1,p["ext"]); return p
    return f
CLIPS=dict(idle=(40,idle),peek=(56,peek),unfold=(26,unfold),work_in=(11,enter(work)),work=(48,work),wait_in=(10,enter(wait)),wait=(48,wait),
    done_in=(11,enter(done)),done=(40,done),fail_in=(16,enter(fail,.55,1)),fail=(48,fail))
LOOPS={'idle','peek','work','wait','done','fail'}

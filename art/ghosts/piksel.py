# Piksel: a lacquered pixel imp, always slightly coming apart. "Politely Indicates Killed Sessions, Errors, Loops"
import random
from mathutils import noise
S = .155; SHADES = [(.055,.010,.14),(.085,.014,.17),(.15,.018,.17),(.30,.030,.13),(.55,.075,.075)]; TIP, VISOR, LIT, OFF = 5, 6, 7, 8
def pose(**k):
    p = dict(x=0, z=.48, roll=0, turn=-20, pitch=0, crumble=0, face="open", dx=0, col=TEAL, glow=1.1, left=(-10,0,6), right=(8,0,6), phase=0, block=0, beat=0, party=0, throw=0, twitch=0); p.update(k); return p
HUB = pose()
def idle(t): b = w(t); return pose(z=.28+.05*b, roll=2*w(t,1,.25), turn=-20+3*w(t,1,.25), face="shut", col=DIM, glow=.62+.14*b, left=(-10,0,6+.35*w(t,1,.15)), right=(8,0,6+.35*w(t,1,.35)), phase=t)
def peek(t):
    # The screen wakes, the eyes slide both ways, and it goes back to sleep.
    o = ease(part(t,.10,.24))-ease(part(t,.80,.92)); a = ease(part(t,.32,.40))-2*ease(part(t,.52,.60))+ease(part(t,.70,.78)); p = mix(idle(t), pose(z=.40, phase=t), o); p["phase"] = t
    p["dx"] = round(2*a); p["turn"] += 16*a; p["face"] = "open" if o > .5 and not .46 < t < .49 else "shut"; return p
def unfold(t):   # a full turn while it wakes up
    p = mix(idle(0), HUB, back(t)); p["turn"] += 360*ease(part(t,.12,.85)); p["z"] += .22*bump(t,.1,.8); return p
def work(t):
    # Sets one pixel after another, and starts again.
    n = t*6; u = n%1; tap = max(0, math.sin(math.pi*u))
    return pose(z=.52+.04*w(t,2), pitch=6+1.5*w(t,2), roll=1.5*w(t), face="shut" if .62 < t < .66 else "low", dx=round(1.2*w(t)), left=(-6,-8,4+.5*w(t,2)), right=(4,-8,5.4+1.6*tap), phase=t, block=1, beat=t)
def wait(t):
    v = w(t,3); h = abs(w(t,1))
    return pose(z=.55+.16*h, roll=5+3*w(t), face="call" if (t*6)%1 < .72 else "wide", col=AMBER, glow=.78+.22*w(t,3), right=(9+1.2*v,-1,14-.4*abs(v)), left=(-10,0,6+.4*w(t,2)), phase=t)
def done(t):
    u = (t*2)%1; f = 4*u*(1-u)
    return pose(z=.46+.26*f, roll=-6*w(t), turn=-20+6*w(t), face="happy", col=GREEN, left=(-10,-1,12.5+2*f), right=(9,-1,12.5+2*f), phase=t, party=1, throw=t)
def fail(t):
    k = math.exp(-((t-.35)/.05)**2)+math.exp(-((t-.78)/.04)**2)
    return pose(z=0, turn=-20, crumble=1, face="dead" if not .30 < t < .34 else "off", col=RED, glow=1.0+.12*w(t,2)-.35*(math.sin(t*61) > .3 and .3 < t < .5), twitch=k*w(t,10), phase=t, left=(-10,-3,.0), right=(8,-5,.0))
MOVES = dict(idle=idle, peek=peek, unfold=unfold, work_in=entering(work), work=work, wait_in=entering(wait), wait=wait, done_in=entering(done), done=done, fail_in=entering(fail,.25), fail=fail)

def lit(name, dx):
    both = lambda q: [(g*x+dx, z) for g in (-1,1) for x, z in q]
    return set(dict(shut=both([(2,0),(3,0)]), open=both([(2,0),(3,0),(2,1),(3,1)]), low=both([(2,0),(3,0),(2,-1),(3,-1)]), off=[],
        wide=both([(x,z) for x in (2,3) for z in (0,1,2)]), call=both([(x,z) for x in (2,3) for z in (0,1,2)])+[(x,z) for x in (-1,0,1) for z in (-1,-2)],
        happy=both([(2,0),(3,1),(4,0),(1,-1)])+[(0,-2)], dead=[(g*3+x,z) for g in (-1,1) for x,z in ((-1,2),(1,2),(0,1),(-1,0),(1,0))]+[(-1,-2),(0,-2),(1,-2)])[name])
def shape():
    """Every voxel: what it belongs to, where, its colour, and where it lands when he falls apart."""
    r = random.Random(5); out = []
    def add(kind, at, m, size=1, **k): out.append(dict(kind=kind, at=V(at), m=m, size=size, **k))
    def rubble(): a = r.uniform(0,TAU); d = r.uniform(.7,1.55); return V((d*math.cos(a)*1.15, d*math.sin(a)*.75-.1, r.choice((.08,.08,.1,.24)))), V((r.uniform(-1,1),r.uniform(-1,1),r.uniform(-1,1))).normalized(), rad(r.uniform(-180,180))
    for z in range(20):
        for x in range(-7,8):
            for y in range(-5,6):
                h = (z-10)/6.2; f = (abs(x)/6.4)**3.2+(abs(y)/4.6)**3.2+abs(h)**3.6 if z >= 6 else (abs(x)/(2.2+z*.68))**2.4+(abs(y)/(1.6+z*.50))**2.4+.05; ax = abs(x)
                ear = (z in (16,17) and 3 <= ax <= 5 and abs(y) <= 1) or (z == 18 and 4 <= ax <= 5 and 0 <= y <= 1) or (z == 19 and ax == 5 and y == 0)
                if f > 1 and not ear or max(ax/5.4, abs(y)/3.5, abs(z-10)/5) < .75 and z > 7 or y <= -4 and ax <= 5 and 7 <= z <= 13 and f <= 1: continue
                if z < 6 and r.random() < (6-z)*.10: continue   # the lower edge falls apart
                g = (z+.9*noise.noise((x*.5,y*.5,z*.5)))/14; m = TIP if z >= 18 else min(4, max(0, int((1-g)*5)))
                loose = r.random() < .38 or z < 5 or z > 16; at, ax_, an = rubble() if loose else (V(((x+r.uniform(-.1,.1))*S, y*S, (z-5+.6*(x/7))*S)), V((r.uniform(-1,1),r.uniform(-1,1),r.uniform(-1,1))).normalized(), rad(r.uniform(-9,9)))
                add("body", (x*S,y*S,z*S), m, to=at, ax=ax_, an=an, wait=r.uniform(0,.30)+.25*(z/19), hop=r.random() if loose else 0)
    for x in range(-5,6):
        for z in range(7,14):
            edge = abs(x) == 5 or z in (7,13)
            if abs(x) == 5 and z in (7,13): continue
            at = (x*S, (-4 if edge else -3.7)*S, z*S); add("body" if edge else "pixel", at, VISOR if edge else OFF, 1 if edge else .93, to=V((at[0],at[1],(z-5+.6*(x/7))*S)), ax=V((0,0,1)), an=0, wait=.22, hop=0, px=(x,z-10))
    for side in ("left","right"):
        for i in range(8): q = (i&1, -(i>>1&1), i>>2); at, ax_, an = rubble(); add(side, V(q)*S, 3 if q[2] else 4, to=at, ax=ax_, an=an, wait=.1)
    for i in range(18): a = r.uniform(0,TAU); d = r.uniform(.1,.55); add("drift", (d*math.cos(a), d*math.sin(a)*.7, 0), r.choice((2,3,4,TIP)), r.uniform(.45,.9), ax=V((r.uniform(-1,1),r.uniform(-1,1),r.uniform(-1,1))).normalized(), off=i/18)
    for i, (x,z) in enumerate(((-1,0),(0,0),(1,0),(-1,1),(0,1),(1,1))): add("block", (x*S*.99,-8.6*S,(3.2+z)*S), LIT, order=i)
    for i in range(16): a = i*TAU/16+r.uniform(-.2,.2); add("party", (math.cos(a),math.sin(a)*.7,0), r.choice((3,4,TIP,LIT)), r.uniform(.5,.85), ax=V((r.uniform(-1,1),r.uniform(-1,1),r.uniform(-1,1))).normalized(), off=(i%2)*.5, far=r.uniform(.7,1.05), up=r.uniform(.5,.95))
    return out
VOX = None; CUBE = None
def cube():
    """One bevelled cube, as corner points and faces."""
    import bmesh
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=S*.985); bmesh.ops.bevel(bm, geom=list(bm.edges), offset=.018, segments=3, profile=.5, affect='EDGES')
    P = np.array([v.co for v in bm.verts]); F = [[v.index for v in f.verts] for f in bm.faces]; bm.free(); return P, F
def build(p, clip, i):
    global VOX, CUBE
    if VOX is None: VOX, CUBE = shape(), cube()
    c = p["crumble"]; on = lit(p["face"], p["dx"]); at = []; rot = []; size = []; ms = []
    for v in VOX:
        k = v["kind"]; a = v["at"]; q = Q(); s = v["size"]; m = v["m"]
        if k in ("body","pixel","left","right"):
            if k in ("left","right"): a = a+V(p[k])*S
            if k == "pixel" and v["px"] in on: m = LIT
            if c > 0:
                u = part(c, v["wait"], v["wait"]+.42); e = u*u if u < 1 else 1; a = a.lerp(v["to"], e)+V((0,0,.18*math.sin(math.pi*u))); q = Q(v["ax"], v["an"]*e)
                if v.get("hop",0) > .93: a = a+V((0,0,.10*abs(p["twitch"])))
                elif k != "left" and k != "right" and not v.get("hop"): a = a+V((.012*p["twitch"],0,0))
        elif k == "drift":
            u = (v["off"]+p["phase"])%1; s *= min(1, 6*u, 3*(1-u))*(1-c); a = a+V((0,0,.12-.52*u)); q = Q(v["ax"], TAU*u*.25)
        elif k == "block":
            u = p["beat"]*6-v["order"]*.75; s *= p["block"]*back(part(u,.3,.8))*(1-ease(part(p["beat"],.88,.97))); a = a+V((0,0,.22*(1-ease(part(u,.3,.8)))))
        else:
            u = (p["throw"]*2+v["off"])%1; s *= p["party"]*min(1, 5*u, 4*(1-u)); a = V((a.x*(.95+v["far"]*u), a.y*(.95+v["far"]*u), 1.55+v["up"]*4*u*(1-u)-.9*u)); q = Q(v["ax"], TAU*u)
        at.append(a); rot.append(np.array(q.to_matrix())); size.append(max(s, 0)); ms.append(m)
    keep = [j for j, s in enumerate(size) if s > .02]; P, F = CUBE; n = len(keep); nv = len(P)
    co_ = np.einsum('nij,vj->nvi', np.array([rot[j] for j in keep]), P)*np.array([size[j] for j in keep])[:,None,None]+np.array([at[j] for j in keep])[:,None,:]
    loops = np.array([x for f in F for x in f]); lens = np.array([len(f) for f in F]); me = bpy.data.meshes.new("m"); me.vertices.add(n*nv); me.vertices.foreach_set("co", co_.astype(np.float32).ravel())
    L = (loops[None]+np.arange(n)[:,None]*nv).ravel(); T = np.tile(lens, n); me.loops.add(len(L)); me.loops.foreach_set("vertex_index", L.astype(np.int32)); me.polygons.add(len(T)); me.polygons.foreach_set("loop_start", np.concatenate(([0], np.cumsum(T)[:-1])).astype(np.int32))
    for j, k in enumerate(SHADES): me.materials.append(mat(f"v{j}", k, .2, 0, 1))
    for k in (mat("tip",(.75,.17,.07),.2,0,1), mat("visor",(.006,.006,.012),.12,0,1), mat("px",p["col"],.4,0,0,p["glow"]), mat("pxoff",(.018,.018,.03),.3,0,1)): me.materials.append(k)
    me.polygons.foreach_set("material_index", np.repeat([ms[j] for j in keep], len(F)).astype(np.int32)); me.polygons.foreach_set("use_smooth", [True]*len(T)); me.update(calc_edges=True)
    b = put(bpy.data.objects.new("vox", me), root, (p["x"],0,p["z"])); b.rotation_quaternion = tilt(p["roll"], p["turn"], p["pitch"])
    return dict(x=p["x"], high=max(0,p["z"]-.1), wide=70+48*c)

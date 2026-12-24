# Ognik: a will-o'-the-wisp of milk glass under a brass candle snuffer. "Occasionally Grumpy, Nonetheless Incredibly Kind"
REST = [(.72,-.2,-.12),(.78,-.32,-.36)]   # elbow and hand, from the shoulder height; the left arm is mirrored
def pose(**k):
    p = dict(x=0, z=.30, roll=0, turn=-14, pitch=-2, H=1, swish=0, droop=0, col=TEAL, lamp=62, eye="ring", open=1, look=(0,0), glow=1.3,
             hat=(.03,.02,-.04), tip=(-5,6), left=REST, right=REST, gear=0, spin=0, smoke=0, puff=0); p.update(k); return p
HUB = pose()
def idle(t): b = w(t); return pose(z=.12+.05*b, roll=5+2*w(t,1,.25), H=.93+.014*b, swish=.09*w(t,1,.1), col=DIM, lamp=14+4*b, eye="line", glow=1, hat=(-.02,-.10,-.18+.01*b), tip=(13,-4))
def peek(t):
    # Lifts his hat, looks both ways and lets it drop again.
    o = ease(part(t,.10,.26))-ease(part(t,.80,.90)); a = ease(part(t,.32,.42))-2*ease(part(t,.52,.62))+ease(part(t,.70,.78)); s = math.exp(-part(t,.88,1)*4)*bump(t,.88,1)
    p = mix(idle(t), pose(z=.22, turn=-14, lamp=40, swish=.05*w(t,2)), o); p["look"] = (.055*a,0); p["turn"] += 16*a
    p["eye"] = "ring" if o > .5 else "line"; p["open"] = min(1, .12+abs(o-.5)*2.4)-(.85 if .46 < t < .49 else 0); p["H"] -= .05*s
    p["right"] = mix(REST, [(.92,-.25,.30),(.62,-.50,.80)], o); return p
def unfold(t):
    p = mix(idle(0), HUB, back(t)); p["H"] += .10*bump(t,.15,.75)-.06*bump(t,0,.2); p["hat"] = tuple(a+b for a, b in zip(p["hat"], (0,0,.30*bump(t,.2,.9)))); p["tip"] = (p["tip"][0]-10*bump(t,.2,.9), p["tip"][1])
    p["lamp"] = 14+48*ease(t)+30*bump(t,.2,.8); p["open"] = min(1, .12+abs(t-.5)*2.6); p["swish"] = .25*bump(t,.1,.9); return p
def work(t):
    n = .02*w(t,2)
    return pose(z=.38+.05*w(t,2), roll=-3+2*w(t), pitch=9+1.5*w(t,2), swish=.13*w(t), look=(.02*w(t),-.05), open=.12 if .62 < t < .66 else 1, lamp=68+8*w(t,2), hat=(.05,.03,-.03+.012*w(t,2,.3)), tip=(-8,7),
        left=[(.72,-.58,-.12+n),(.42,-.92,-.08+2*n)], right=[(.72,-.58,-.10-n),(.42,-.92,-.04-2*n)], gear=1.3, spin=360*t)
def wait(t):
    v = w(t,3); h = abs(w(t,1))
    return pose(z=.32+.14*h, roll=6+3*w(t), H=1.09+.03*h, swish=.12*w(t,2), col=(1,.36,.03), lamp=84+22*w(t,3), eye="wide", glow=1, look=(0,.02), hat=(.07,.08,.03+.03*h), tip=(-13,12),
        right=[(.98,-.2,.22),(1.12+.16*v,-.25,.80-.06*abs(v))], open=.12 if .80 < t < .84 else 1)
def done(t):
    # Throws his hat up and catches it, twice.
    u = (t*2)%1; f = 4*u*(1-u); b = .10*f
    return pose(z=.20+b, roll=-7*w(t), H=1.03+.05*f-.05*math.exp(-(min(u,1-u)/.08)**2), swish=.15*w(t,2), col=GREEN, lamp=66+12*f, eye="arc", hat=(.10*w(t)*f,0,-.03+.32*f), tip=(-6,6+20*w(t)*f),
        left=[(.92,-.15,.20+.06*f),(1.04,-.2,.62+.14*f)], right=[(.92,-.15,.20+.06*f),(1.04,-.2,.62+.14*f)])
def fail(t):
    k = math.exp(-((t-.35)/.05)**2)*w(t,12); flick = .55 if math.sin(t*61) > .2 and .28 < t < .5 else 1
    return pose(z=-.02, roll=-16+.8*w(t)+2*k, pitch=6, H=.74+.012*w(t), droop=1, col=RED, lamp=(38+8*w(t))*flick, eye="cross", hat=(-.12,-.16,-.16), tip=(20+3*k,-15),
        left=[(.78,-.25,-.22),(.92,-.35,-.50)], right=[(.76,-.25,-.20),(.84,-.35,-.48)], smoke=1, puff=t)
MOVES = dict(idle=idle, peek=peek, unfold=unfold, work_in=entering(work), work=work, wait_in=entering(wait), wait=wait, done_in=entering(done), done=done, fail_in=entering(fail,.35), fail=fail)

def milk(c):
    m = bpy.data.materials.get("milk")
    if not m:
        m = bpy.data.materials.new("milk"); m.use_nodes = True; T = m.node_tree; N = T.nodes; p = N["Principled BSDF"].inputs
        p["Base Color"].default_value = (.24,.30,.31,1); p["Roughness"].default_value = .14; p["Coat Weight"].default_value = 1
        t = N.new("ShaderNodeBsdfTranslucent"); t.name = "glow"; x = N.new("ShaderNodeMixShader"); x.inputs[0].default_value = .55
        T.links.new(N["Principled BSDF"].outputs[0], x.inputs[1]); T.links.new(t.outputs[0], x.inputs[2]); T.links.new(x.outputs[0], N["Material Output"].inputs[0])
    m.node_tree.nodes["glow"].inputs[0].default_value = (*[.30+.65*k for k in c],1); return m
def build(p, clip, i):
    brass, dark, glass = BRASS(), DARK(), milk(p["col"]); hh = p["H"]; fat = 1/math.sqrt(hh); d = p["droop"]; s = p["swish"]
    b = empty((p["x"],0,p["z"]), root); b.rotation_quaternion = tilt(p["roll"], p["turn"], p["pitch"])
    tail = mix([(.95,.1,.42),(.86,.06,.16),(.50,0,.10),(.12,0,.40)], [(1.25,-.1,.14),(1.0,-.05,.10),(.6,0,.16),(.18,0,.42)], d)
    tail = [(x+s*k, y+.5*s*k, z+.35*s*k) for (x,y,z), k in zip(tail, (1.5,.9,.4,.1))]+[(0,0,.95),(0,0,1.55),(0,0,2.22)]
    def R(q):
        if q > .80: k = (q-.80)/.2; return .80*fat*math.sqrt(max(0,1-k*k))
        k = q/.80; return fat*(.035+.765*(k**1.55)*(1+.18*math.sin(math.pi*k)))
    body = sweep([(x,y,z*hh) for x,y,z in tail], R, glass, b, 72, 110)
    l = bpy.data.lights.new("in","POINT"); l.color = [.05+.95*k for k in p["col"]]; l.energy = p["lamp"]; l.shadow_soft_size = .18; put(bpy.data.objects.new("in", l), b, (0,.05,1.15*hh))
    bpy.context.view_layer.update(); tree = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    for e in (-1,1):
        at, n, _, _ = tree.ray_cast(V((e*.29,-9,1.52*hh)), V((0,1,0))); eye(b, at, n, p["eye"], p["col"] if p["eye"] != "wide" else AMBER, .185, .25, p["glow"], look=p["look"], open=p["open"])
    hat = empty((p["hat"][0], p["hat"][1], 2*hh+p["hat"][2]), b); hat.rotation_quaternion = Q((0,1,0), rad(p["tip"][1])) @ Q((1,0,0), rad(p["tip"][0])); hat.scale = (1.02,)*3
    bell = [(.002,.93),(.035,.93),(.05,.86),(.09,.80),(.20,.66),(.33,.42),(.43,.18),(.52,.05),(.64,0),(.655,.025),(.63,.055)]
    k = lathe([circle(r,z,72) for r,z in bell], brass, hat)
    import bmesh   # the bell is hollow: take the two end caps away
    bm = bmesh.new(); bm.from_mesh(k.data); bmesh.ops.delete(bm, geom=[f for f in bm.faces if len(f.verts) > 4], context='FACES_ONLY'); bm.to_mesh(k.data); bm.free()
    q = k.modifiers.new("s","SUBSURF"); q.levels = q.render_levels = 2; k.modifiers.new("t","SOLIDIFY").thickness = .02
    torus(.545, .034, dark, hat, (0,0,.085)); torus(.10, .026, brass, hat, (0,0,1.03)).rotation_quaternion = Q((1,0,0), rad(90))
    for side, arm in ((-1,p["left"]),(1,p["right"])):
        sweep([(side*x,y,hh+z) for x,y,z in [(.5,-.12,0),*arm]], lambda q: .12*(.72+.42*q)*math.sqrt(max(0,1-max(0,(q-.8)/.2)**2)), glass, b, 32, 40)
    gear(b, (0,-1.02,hh+.02), p["gear"], brass, p["spin"])
    if p["smoke"] > .05:   # a thread of smoke where the flame went out
        m = mat("smoke", (.42,.42,.45), .9); m.node_tree.nodes["Principled BSDF"].inputs["Alpha"].default_value = .55*p["smoke"]; n = 9
        sweep([(.50+.09*(j/8)**.6*w(j*.27-p["puff"]),.1,1.60+1.35*p["smoke"]*j/8) for j in range(n)], lambda q: .05*math.sin(math.pi*min(1,q*.93+.05))*(1+.25*w(q*2-p["puff"]))+.006, m, root, 24, 60)
    return dict(x=p["x"], high=max(0,p["z"]-.05), wide=78+24*d)

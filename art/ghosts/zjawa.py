# Zjawa: a linen sheet with folk embroidery, worn by something with one wheel. "Zero Jumpscares, Awfully Well-mannered Apparition"
# The cloth is simulated once ("bake") and kept in zjawa-cloth.npz, so that every render looks the same and the loops close.
N, SIDE = 80, 2.02; HEAD = .66
DOWN = (.25,-.05,-.62)   # a hand at rest, from the middle of the head
def pose(**k):
    p = dict(x=0, z=1.95, roll=3, turn=0, pitch=0, left=DOWN, right=DOWN, col=TEAL, eye="ring", open=1, look=(0,0), glow=1.3, key=10, lean=8, gear=0, spin=0, wheel=0, fold=0); p.update(k); return p
HUB = pose()
def rolling(p): p["wheel"] = -p["x"]/.34*180/math.pi; return p
def idle(t): b = w(t); return rolling(pose(x=.05*w(t,1,.2), z=1.72+.025*b, roll=8+2*b, pitch=8, col=DIM, eye="line", glow=1, lean=11+2*b, key=10))
def peek(t):
    # Sits up, looks both ways, dozes off again.
    o = ease(part(t,.10,.28))-ease(part(t,.78,.92)); a = ease(part(t,.34,.44))-2*ease(part(t,.52,.62))+ease(part(t,.70,.78)); p = mix(idle(t), pose(z=1.93), o)
    p["turn"] = 24*a; p["look"] = (.035*a,0); p["eye"] = "ring" if o > .5 else "line"; p["open"] = min(1, .12+abs(o-.5)*2.4)-(.85 if .47 < t < .50 else 0); return rolling(p)
def unfold(t):
    p = mix(idle(0), HUB, back(t)); p["open"] = min(1, .12+abs(t-.5)*2.6); p["key"] = 10+180*ease(t); p["z"] += .06*bump(t,.3,.9); return rolling(p)   # the key turns half way round, which looks the same
def work(t):
    n = .03*w(t,2)
    return rolling(pose(x=.06*w(t), z=1.95+.025*w(t,2), roll=3*w(t), pitch=8, look=(.02*w(t),-.05), left=(.62,-.62,-.72+n), right=(.62,-.62,-.68-n), gear=1.35, spin=360*t, key=10+360*t, open=.12 if .62 < t < .66 else 1))
def wait(t):
    v = w(t,3); h = abs(w(t,1))
    return rolling(pose(x=.05*w(t), z=2.20+.08*h, roll=4+3*w(t), pitch=-3, col=AMBER, eye="wide", glow=1+.25*v, right=(1.0+.10*v,-.2,.86-.05*abs(v)), lean=8+5*v, open=.12 if .80 < t < .84 else 1))
def done(t):
    b = .5-.5*math.cos(TAU*t*2)
    return rolling(pose(x=.08*w(t), z=2.12+.14*b, roll=5*w(t), col=GREEN, eye="arc", left=(.98,-.15,.62+.18*b), right=(.98,-.15,.62+.18*b), key=10+180*t, lean=6*w(t)))
def fail(t):
    k = math.exp(-((t-.35)/.05)**2)*w(t,10); return pose(x=-.15, z=.60+.012*w(t), roll=-6+2*k, pitch=2, col=RED, eye="cross", glow=1.2-.5*(math.sin(t*61) > .3 and .3 < t < .5), lean=-36+3*w(t)+4*k, fold=1)
MOVES = dict(idle=idle, peek=peek, unfold=unfold, work_in=entering(work), work=work, wait_in=entering(wait), wait=wait, done_in=entering(done), done=done, fail_in=entering(fail), fail=fail)
def _fall(t): p = mix(HUB, fail(0), t); p["z"] = mix(1.95, .60, t*t); p["fold"] = part(t,.0,.8); return p
MOVES["fail_in"] = _fall

# ---------- what holds the sheet up
def spheres(p):
    c = V((p["x"],0,p["z"])); out = [(c, HEAD), (V((c.x,.03,max(c.z-.55,.0))), .60)]
    for s, h in ((-1,p["left"]),(1,p["right"])):
        a, b = c+V((.3*s,0,-.45)), c+V((h[0]*s,h[1],h[2]))
        out += [(a.lerp(b,i/7), .17-.03*i/7) for i in range(1,8)]
    return [(V((q.x,q.y,max(q.z,.0))), r) for q, r in out]
def flat():
    a = rad(4); P = []
    for i in range(N+1):
        for j in range(N+1): x, y = (j/N-.5)*2*SIDE, (i/N-.5)*2*SIDE; P.append((x*math.cos(a)-y*math.sin(a), x*math.sin(a)+y*math.cos(a), 2.68+.002*math.sin(9*x+5*y)))
    return P, [(i*(N+1)+j, i*(N+1)+j+1, (i+1)*(N+1)+j+1, (i+1)*(N+1)+j) for i in range(N) for j in range(N)]
def bake(parts):
    """Drops the sheet over HUB, then plays each "in" clip and its loop twice, and saves the shapes."""
    for name in parts:
        clear(); root.rotation_quaternion = Q(); settle = 80; seq = [HUB]*settle
        first = {"idle":"unfold"}.get(name, name+"_in"); n0 = CLIPS[first]; go = [MOVES[first](when(first, i)) for i in range(n0)]
        seq += go[::-1] if name == "idle" else go
        for clip in ([name]*2+["peek"] if name == "idle" else [name]*2): seq += [MOVES[clip](when(clip, i)) for i in range(CLIPS[clip])]
        seq.append(MOVES[name](0)); m = mat("x",(1,1,1)); balls = []
        for c, r in spheres(HUB): o = lathe([circle(max(r*math.sin(math.pi*i/12),1e-3), -r*math.cos(math.pi*i/12), 24) for i in range(13)], m, None, c); balls.append(o)
        for f, p in enumerate(seq):
            for o, (c, r) in zip(balls, spheres(p)): o.location = c; o.keyframe_insert("location", frame=f+1)
        for o in balls+[bpy.data.objects["ground"]]: o.modifiers.new("c","COLLISION"); o.collision.thickness_outer = .025; o.collision.cloth_friction = 14
        o = mesh(*flat(), m); cl = o.modifiers.new("cloth","CLOTH"); q = cl.settings; q.quality = 8; q.mass = .25; q.tension_stiffness = q.compression_stiffness = 22; q.shear_stiffness = 9; q.bending_stiffness = .9; q.air_damping = 2.2
        k = cl.collision_settings; k.distance_min = .02; k.collision_quality = 3; k.use_self_collision = True; k.self_distance_min = .018
        cl.point_cache.frame_start = 1; cl.point_cache.frame_end = sc.frame_end = len(seq); got = []
        for f in range(len(seq)):
            sc.frame_set(f+1); e = o.evaluated_get(bpy.context.evaluated_depsgraph_get()).data; a = np.empty(len(e.vertices)*3, np.float32); e.vertices.foreach_get("co", a); got.append(a)
            if f%40 == 0: print(name, f, len(seq), flush=True)
        np.save(os.path.join(HERE, f"cloth-{name}.npy"), np.array(got[settle-1:]).reshape(len(got)-settle+1,-1,3))
def join():
    """Makes the clips meet: the difference at each end is spread over the clip, which nobody sees."""
    raw = {n: np.load(os.path.join(HERE, f"cloth-{n}.npy")) for n in ("idle","work","wait","done","fail")}; hub = sum(a[0] for a in raw.values())/5; out = {}
    for n, a in raw.items():
        first = {"idle":"unfold"}.get(n, n+"_in"); k, c = CLIPS[first], CLIPS[n]; a = a[1:]; go, two = a[:k], a[k+c:k+2*c+1]
        ramp = lambda m: np.linspace(0,1,m)[:,None,None]
        out[n] = (two-(two[-1]-two[0])*ramp(c+1))[:c] if n != "idle" else None
        if n == "idle":
            end = a[k+2*c-1:]; two = a[k+c:k+2*c+1]; out[n] = (two-(two[-1]-two[0])*ramp(c+1))[:c]; pk = a[k+2*c:k+2*c+CLIPS["peek"]+1]; s = out[n][0]
            out["peek"] = (pk-(pk[0]-s)*(1-ramp(len(pk)))-(pk[-1]-s)*ramp(len(pk)))[:-1]
        s = out[n][0]; g = go-(go[0]-hub)*(1-ramp(k))-(go[-1]-s)*ramp(k); out[first] = g[::-1] if n == "idle" else g
    np.savez_compressed(os.path.join(HERE, "zjawa-cloth.npz"), **{n: np.diff(np.round(a*4000).astype(np.int16), axis=0, prepend=np.int16(0)) for n, a in out.items()})   # only what changes from picture to picture

# ---------- the picture
CLOTH = None
def linen():
    m = bpy.data.materials.get("linen")
    if m: return m
    n = 1024; im = np.zeros((n,n,4), np.float32); im[...] = (.62,.55,.43,1); red = (.30,.004,.006,1); blue = (.008,.022,.10,1)
    y, x = np.mgrid[0:n,0:n]; d = np.minimum.reduce([x,y,n-1-x,n-1-y]); k = np.where(np.minimum(x,n-1-x) < np.minimum(y,n-1-y), y, x); s = 6; dq = d//s; kq = k//s   # in stitches
    im[(dq>=2)&(dq<=3)] = red; im[dq==21] = red; per = 16; u = np.abs(kq%per-per//2); v = np.abs(dq-12)
    im[(u+v<=6)&(u+v>=5)] = red; im[u+v<=2] = blue; im[((u==per//2)&(v<=2))|((u>=per//2-2)&(v==0))] = red; im[(dq==24)&(kq%3==0)] = blue
    im[((x%s==0)|(y%s==0))&(im[...,0]<.55)] = (.34,.13,.10,1); im[...,:3] *= .93+.07*np.random.default_rng(1).random((n,n,1))
    I = bpy.data.images.new("linen", n, n, float_buffer=True); I.colorspace_settings.name = 'Linear Rec.709'; I.pixels.foreach_set(im.ravel()); I.pack()
    m = mat("linen", (1,1,1), .85); T = m.node_tree; t = T.nodes.new("ShaderNodeTexImage"); t.image = I; b = T.nodes["Principled BSDF"]; T.links.new(t.outputs[0], b.inputs["Base Color"]); b.inputs["Sheen Weight"].default_value = .1; return m
def build(p, clip, i):
    global CLOTH
    if CLOTH is None: CLOTH = {k: np.cumsum(v, axis=0, dtype=np.int32).astype(np.float32)/4000 for k, v in np.load(os.path.join(HERE, "zjawa-cloth.npz")).items()}
    brass, dark = BRASS(), DARK(); P, F = flat(); o = mesh(P, F, linen(), root); me = o.data; me.vertices.foreach_set("co", CLOTH[clip][i].ravel()); me.update()
    uv = me.uv_layers.new(); n = np.empty(len(me.loops), np.int32); me.loops.foreach_get("vertex_index", n); uv.data.foreach_set("uv", np.stack([(n%(N+1))/N, (n//(N+1))/N], 1).astype(np.float32).ravel())
    o.modifiers.new("t","SOLIDIFY").thickness = .022; q = o.modifiers.new("s","SUBSURF"); q.levels = 1; q.render_levels = 2
    bpy.context.view_layer.update(); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get()); c = V((p["x"],0,p["z"])); turn = tilt(p["roll"], p["turn"], p["pitch"])
    for s in (-1,1):   # they ride on the cloth, wherever it is in front of the face
        d = turn @ V((s*.40,-1,.04)).normalized(); at = tree.ray_cast(c+d*2, -d)[0]; far = min(max((at-c).length if at else 0, HEAD+.03), HEAD+.22)
        eye(root, c+d*(far+.03), d, p["eye"], p["col"], .165, .215 if s < 0 else .195, p["glow"], brass, p["look"], p["open"])
    # One wheel, so that she glides like a ghost and rattles like a clock. When she collapses it lies down under the sheet.
    f = p["fold"]; hub = V((p["x"],0,.36-.27*f)); wh = empty(hub, root); wh.rotation_quaternion = Q((0,0,1), rad(58)) @ Q((1,0,0), rad(90*(1-f))) @ Q((0,0,1), rad(p["wheel"]))
    torus(.28, .06, dark, wh); torus(.21, .03, brass, wh); ball(.07, brass, wh)
    for k in range(6): a = k*TAU/6; tube([(0,0,0),(.1*math.cos(a),.1*math.sin(a),0),(.21*math.cos(a),.21*math.sin(a),0)], .018, brass, wh, 8)
    top = p["z"]-.2
    if top-hub.z > .25:
        for y in (-.09,.09): tube([(hub.x-y,y,hub.z), (hub.x-y*.8,y,hub.z+.4*(top-hub.z)), (hub.x,0,top)], .035, brass, root)
    # The wind-up key on the crown.
    d = Q((0,1,0), rad(p["lean"])) @ V((0,0,1)); at = tree.ray_cast(c+d*2, -d)[0] or c+d*HEAD; k = empty(at, root); k.rotation_quaternion = Q((0,1,0), rad(p["lean"])) @ Q((0,0,1), rad(p["key"]))
    tube([(0,0,-.05),(0,0,.12),(0,0,.30)], .04, brass, k); torus(.075, .02, brass, k, (0,0,.02))
    for s in (-1,1): torus(.125, .034, brass, k, (s*.135,0,.38)).rotation_quaternion = Q((1,0,0), rad(90))
    gear(root, c+V((0,-1.02,-.62)), p["gear"], brass, p["spin"])
    return dict(x=p["x"], high=0, wide=70+75*f)

"""The ghosts: Ognik, Zjawa and Piksel. blender -b -P rig.py -- <who> <out dir> <spp> <scale %> <clip:frame> ...
Each has its own file with the model (build) and its movements (LOOPS_, HUB). This file has the stage they share with Kasztan."""
import bpy, sys, math, os, tempfile
import numpy as np
from mathutils import Vector as V, Matrix, Quaternion as Q
from mathutils.bvhtree import BVHTree
W, H, FPS = 440, 400, 20
HERE = os.path.dirname(os.path.abspath(__file__)); rad = math.radians; TAU = 2*math.pi

# ---------- time. Every clip is a function of 0..1. Loops end where they start; "in" clips lead there from HUB.
def w(t, n=1, s=0): return math.sin(TAU*(t*n+s))
def ease(t): t = min(1, max(0, t)); return t*t*(3-2*t)
def back(t): t = min(1, max(0, t))-1; return 1+2.3*t**3+1.3*t**2   # settles with a small overshoot
def part(t, a, b): return min(1, max(0, (t-a)/(b-a)))
def bump(t, a, b): return math.sin(math.pi*part(t, a, b))
def mix(a, b, t):
    if isinstance(a, dict): return {k: mix(a[k], b[k], t) for k in a}
    if isinstance(a, (list, tuple)): return type(a)(mix(x, y, t) for x, y in zip(a, b))
    if isinstance(a, str): return a if t < .5 else b
    return a+(b-a)*t
TEAL = (.12,.85,.75); DIM = (.35,.62,.55); AMBER = (1,.5,.06); GREEN = (.2,1,.22); RED = (1,.07,.04)
# Pictures per clip. Must match SkinPlayer.Clips in the app.
CLIPS = dict(idle=40, peek=56, unfold=26, work_in=11, work=48, wait_in=10, wait=48, done_in=11, done=40, fail_in=16, fail=48)
LOOPS = {'idle','peek','work','wait','done','fail'}
def when(clip, i): n = CLIPS[clip]; return i/n if clip in LOOPS else i/(n-1)

# ---------- making things. Everything a ghost is made of is rebuilt for every picture.
made = None
def mat(name, color, rough=.4, metal=0, coat=0, emit=0):
    m = bpy.data.materials.get(name)
    if not m: m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"].inputs
    b["Base Color"].default_value = (0,0,0,1) if emit else (*color,1); b["Roughness"].default_value = rough; b["Metallic"].default_value = metal; b["Coat Weight"].default_value = coat
    if emit: b["Emission Color"].default_value = (*color,1); b["Emission Strength"].default_value = emit
    return m
def put(o, parent=None, loc=(0,0,0)): made.objects.link(o); o.parent = parent; o.location = loc; o.rotation_mode = 'QUATERNION'; return o
def empty(loc=(0,0,0), parent=None): return put(bpy.data.objects.new("e", None), parent, loc)
def mesh(P, F, m, parent=None, loc=(0,0,0)):
    me = bpy.data.meshes.new("m"); me.from_pydata(P, [], F); me.update(); me.materials.append(m)
    me.polygons.foreach_set("use_smooth", [True]*len(me.polygons)); return put(bpy.data.objects.new("m", me), parent, loc)
def lathe(rings, m, parent=None, loc=(0,0,0), closed=False):
    """Joins rings of points into a surface."""
    n = len(rings[0]); k = len(rings); P = [p for r in rings for p in r]
    F = [(i*n+j, i*n+(j+1)%n, ((i+1)%k)*n+(j+1)%n, ((i+1)%k)*n+j) for i in range(k if closed else k-1) for j in range(n)]
    if not closed: F += [tuple(range(n))[::-1], tuple((k-1)*n+j for j in range(n))]
    return mesh(P, F, m, parent, loc)
def circle(r, z, n): return [(r*math.cos(TAU*j/n), r*math.sin(TAU*j/n), z) for j in range(n)]
def ball(r, m, parent=None, loc=(0,0,0)): return lathe([circle(max(r*math.sin(math.pi*i/24), 1e-4), -r*math.cos(math.pi*i/24), 48) for i in range(25)], m, parent, loc)
def torus(R, r, m, parent, loc=(0,0,0)): return lathe([circle(R+r*math.cos(TAU*i/18), r*math.sin(TAU*i/18), 72) for i in range(18)], m, parent, loc, True)
def smoothpath(P, n):
    P = [V(p) for p in P]; K = [P[0]*2-P[1]]+P+[P[-1]*2-P[-2]]; out = []
    for i in range(n+1):
        t = i/n*(len(P)-1); k = min(int(t), len(P)-2); f = t-k; a, b, c, d = K[k:k+4]
        out.append(.5*((2*b)+(c-a)*f+(2*a-5*b+4*c-d)*f*f+(3*b-a-3*c+d)*f**3))
    return out
def sweep(P, R, m, parent=None, n=40, steps=60):
    """A round body along a path. R(s) is its radius for s in 0..1."""
    C = smoothpath(P, steps); X = None; rings = []
    for i, c in enumerate(C):
        t = (C[min(i+1, steps)]-C[max(i-1, 0)]).normalized()
        X = (X-t*X.dot(t)).normalized() if X else (V((1,0,0))-t*t.x).normalized() if abs(t.x) < .95 else V((0,0,1))
        Y = t.cross(X); r = max(R(i/steps), .002); rings.append([c+X*r*math.cos(TAU*j/n)+Y*r*math.sin(TAU*j/n) for j in range(n)])
    return lathe(rings, m, parent)
def tube(P, r, m, parent=None, steps=24): return sweep(P, lambda s: r*math.sqrt(max(0, 1-max(0, abs(s-.5)*2-.9)**2/.01)), m, parent, 16, steps)
def eye(parent, p, n, kind, color, rx, ry, glow, rim=None, look=(0,0), open=1):
    """Dark glass set in the surface with a lit sign inside. Local Z looks out, Y is up."""
    e = empty(p, parent); up = (V((0,0,1))-n*n.z).normalized(); x = up.cross(n); e.rotation_quaternion = Matrix((x,up,n)).transposed().to_quaternion()
    e.scale = (1, max(.10, open), 1)
    ball(1, mat("eyeglass", (.004,.006,.009), .05, 0, 1), e).scale = (rx,ry,.075)
    if rim: torus(1, .14, rim, e).scale = (rx,ry,.16)
    L = mat("light", color, .4, 0, 0, glow); r = .028*rx/.17; lx, ly = look
    S = lambda q: [(u*rx+lx, v*ry+ly, .083-.02*(u*u+v*v)) for u, v in q]
    if kind == "ring": torus(.5, .17, L, e, (lx,ly,.066)).scale = (rx,ry*.95,.12)
    if kind == "wide": torus(.62, .17, L, e, (lx,ly,.060)).scale = (rx,ry*.95,.12)
    if kind == "line": tube(S([(-.5,-.05),(0,-.16),(.5,-.05)]), r, L, e)
    if kind == "arc": tube(S([(-.55,-.22),(-.32,.2),(0,.34),(.32,.2),(.55,-.22)]), r*1.15, L, e)
    if kind == "cross":
        for s in (1,-1): tube(S([(-.42,-.42*s),(0,0),(.42,.42*s)]), r, L, e)
def gear(parent, loc, s, m, spin=0):
    if s < .03: return
    g = empty(loc, parent); g.scale = (s,)*3; g.rotation_quaternion = Q((1,0,0), rad(75)) @ Q((0,0,1), rad(spin)); torus(.17, .05, m, g); torus(.055, .024, m, g)
    for i in range(10):
        t = i*math.pi/5; h = .0375; c = [(x*h,y*h,z*h) for z in (-1,1) for x, y in ((-1,-1),(1,-1),(1,1),(-1,1))]
        o = mesh(c, [(3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)], m, g, (.235*math.cos(t), .235*math.sin(t), 0)); o.rotation_quaternion = Q((0,0,1), t)
        o.data.polygons.foreach_set("use_smooth", [False]*6)
    for i in range(3): t = i*TAU/3; tube([(0,0,0),(.09*math.cos(t),.09*math.sin(t),0),(.17*math.cos(t),.17*math.sin(t),0)], .022, m, g, 8)
def tilt(roll=0, turn=0, pitch=0): return Q((0,1,0), rad(roll)) @ Q((0,0,1), rad(turn)) @ Q((1,0,0), rad(pitch))
BRASS = lambda: mat("brass", (.82,.52,.18), .21, 1)
DARK = lambda: mat("dark", (.05,.045,.04), .35, 1)

# ---------- the stage: Kasztan's camera and lights
CAM = V((-2.2,-10.2,3.9)); FRONT = math.atan2(CAM.y, CAM.x)
def stage(spp, scale):
    global sc, co, stay
    bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene; stay = sc.collection
    def area(loc, size, power, color):
        l = bpy.data.lights.new("l","AREA"); l.size = size; l.energy = power; l.color = color; o = bpy.data.objects.new("l", l); stay.objects.link(o); o.location = loc
        o.rotation_euler = (V((0,0,1.1))-V(loc)).to_track_quat('-Z','Y').to_euler()
    area((-4,-5,6),3,640,(1,.94,.86)); area((5,-3.5,3),3,260,(.82,.9,1)); area((3,4.5,5),2.4,620,(1,.9,.76)); area((-4.5,3,3.5),2,260,(.8,1,.9))
    world = bpy.data.worlds.new("w"); sc.world = world; world.use_nodes = True; b = world.node_tree.nodes["Background"]; b.inputs[0].default_value = (.78,.83,.9,1); b.inputs[1].default_value = .5
    me = bpy.data.meshes.new("ground"); me.from_pydata([(-9,-9,0),(9,-9,0),(9,9,0),(-9,9,0)], [], [(0,1,2,3)]); me.materials.append(mat("ground", (.5,.47,.43), .8))
    g = bpy.data.objects.new("ground", me); stay.objects.link(g); g.visible_camera = False  # bounces light only
    cam = bpy.data.cameras.new("c"); cam.lens = 68; cam.sensor_width = 36; co = bpy.data.objects.new("c", cam); stay.objects.link(co); co.location = CAM
    co.rotation_euler = (V((0,0,1.42))-CAM).to_track_quat('-Z','Y').to_euler(); sc.camera = co
    r = sc.render; r.engine = 'CYCLES'; r.fps = FPS; c = sc.cycles; c.samples = spp; c.use_adaptive_sampling = True; c.adaptive_threshold = .03; c.max_bounces = 6; c.sample_clamp_indirect = 2; c.sample_clamp_direct = 8
    c.caustics_reflective = c.caustics_refractive = False; c.seed = 3; c.use_denoising = True; c.denoiser = 'OPENIMAGEDENOISE'
    r.film_transparent = True; r.resolution_x = W; r.resolution_y = H; r.resolution_percentage = scale; r.use_persistent_data = True
    sc.view_settings.view_transform = 'Filmic'; sc.view_settings.exposure = -.05
    for look in ('High Contrast','Filmic - High Contrast'):
        try: sc.view_settings.look = look; break
        except TypeError: pass
    r.image_settings.file_format = 'PNG'; r.image_settings.color_mode = 'RGBA'; r.image_settings.color_depth = '16'
    try:  # Use the graphics card when there is one.
        prefs = bpy.context.preferences.addons['cycles'].preferences
        for kind in ('METAL','OPTIX','CUDA','HIP'):
            try: prefs.compute_device_type = kind
            except TypeError: continue
            prefs.get_devices(); found = [d for d in prefs.devices if d.type == kind]
            if found:
                for d in prefs.devices: d.use = d.type == kind
                c.device = 'GPU'; print('Rendering on', kind); break
    except Exception as e: print('Rendering on the processor:', e)
def clear():
    global made, root
    if made:
        old = list(made.objects); data = {o.data for o in old if o.data}; bpy.data.collections.remove(made)
        for o in old: bpy.data.objects.remove(o)
        for d in data: (bpy.data.meshes if isinstance(d, bpy.types.Mesh) else bpy.data.lights).remove(d)
    made = bpy.data.collections.new("ghost"); stay.children.link(made)
    root = empty(); root.rotation_quaternion = Q((0,0,1), FRONT+math.pi/2)   # local -Y looks at the viewer, X is right, Z is up
    bpy.context.view_layer.update(); return root

def screen(p):
    from bpy_extras.object_utils import world_to_camera_view
    v = world_to_camera_view(sc, co, root.matrix_world @ V(p)); return v.x*W, (1-v.y)*H
def finish(raw, path, info):
    """Puts a soft contact shadow under the picture and saves it."""
    im = bpy.data.images.load(raw); im.colorspace_settings.name = 'Non-Color'; im.alpha_mode = 'CHANNEL_PACKED'
    iw, ih = im.size; px = np.empty(iw*ih*4, np.float32); im.pixels.foreach_get(px); px = px.reshape(ih,iw,4); bpy.data.images.remove(im)
    k = iw/W; Y, X = np.mgrid[0:ih,0:iw]; X = (X+.5)/k; Y = H-(Y+.5)/k; sh = np.zeros((ih,iw)); x, y = screen((info["x"], 0, 0)); high = info["high"]; wide = info["wide"]; f = 1/(1+high*1.1)
    for rx, ry, a in ((wide*1.15, wide*.27, .50*f), (wide*.68, wide*.14, .34*f*f)):
        d = ((X-x)/rx)**2+((Y-y-2)/ry)**2; sh = 1-(1-sh)*(1-a*np.exp(-d*1.6))
    a = px[...,3]; out = a+sh*(1-a); px[...,:3] *= (a/np.maximum(out,1e-4))[...,None]; px[...,3] = out
    im = bpy.data.images.new('out', iw, ih, alpha=True); im.colorspace_settings.name = 'sRGB'; im.alpha_mode = 'STRAIGHT'
    im.pixels.foreach_set(px.astype(np.float32).ravel()); im.file_format = 'WEBP' if path.endswith('webp') else 'PNG'
    im.save(filepath=path, quality=90) if path.endswith('webp') else im.save(filepath=path); bpy.data.images.remove(im)

def entering(loop, arc=0):
    def f(t): p = mix(HUB, loop(0), ease(t) if arc else back(t)); p["z"] += arc*math.sin(math.pi*min(1, t)); return p
    return f

if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--")+1:]; who, out = args[0], args[1]
    exec(compile(open(os.path.join(HERE, who+".py")).read(), who+".py", "exec"))
    if out == "bake": stage(1, 100); bake(args[2:]); sys.exit()   # zjawa only: "bake idle work wait done fail", then "join"
    if out == "join": join(); sys.exit()
    spp, scale, jobs = int(args[2]), int(args[3]), args[4:]
    stage(spp, scale); os.makedirs(out, exist_ok=True)
    for job in jobs or [f"{n}:{i}" for n, count in CLIPS.items() for i in range(count)]:
        clip, i = job.split(":"); i = int(i); f = os.path.join(out, f"{clip}-{i:02d}.webp")
        if os.path.exists(f): continue
        clear(); info = build(MOVES[clip](when(clip, i)), clip, i)
        raw = os.path.join(tempfile.gettempdir(), f"ghost-{os.getpid()}.png"); sc.render.filepath = raw
        bpy.ops.render.render(write_still=True); finish(raw, f, info); os.remove(raw); print("Saved", os.path.basename(f), flush=True)

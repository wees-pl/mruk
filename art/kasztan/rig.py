"""Kasztan: an original clockwork chestnut. blender -b -P rig.py -- <out dir> <spp> <scale %> <clip:frame> ..."""
import bpy, sys, math, random, json, os
from mathutils import Vector, Matrix, Quaternion
W, H, FPS = 440, 400, 20
POSES = {}; exec(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "poses.py")).read(), POSES)
CLIPS, LOOPS = POSES["CLIPS"], POSES["LOOPS"]
args = sys.argv[sys.argv.index("--")+1:]
OUT, SPP, SCALE, JOBS = args[0], int(args[1]), int(args[2]), args[3:]
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene; col = sc.collection
rad = math.radians

# ---------- materials
def mat(name, color, rough=.4, metal=0, coat=0, emit=None):
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*color, 1); b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal; b.inputs["Coat Weight"].default_value = coat
    if emit: b.inputs["Emission Color"].default_value = (1,1,1,1); b.inputs["Emission Strength"].default_value = emit
    return m
def vary(m, a, b, scale, stretch=(1,1,1), detail=6, bump=0, lo=.35, hi=.68):
    t = m.node_tree; n = t.nodes; bs = n["Principled BSDF"]
    co = n.new("ShaderNodeTexCoord"); mp = n.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = stretch
    no = n.new("ShaderNodeTexNoise"); no.inputs["Scale"].default_value = scale; no.inputs["Detail"].default_value = detail
    r = n.new("ShaderNodeValToRGB"); e = r.color_ramp.elements; e[0].position=lo; e[1].position=hi; e[0].color=(*a,1); e[1].color=(*b,1)
    L = t.links.new
    L(co.outputs["Object"], mp.inputs[0]); L(mp.outputs[0], no.inputs["Vector"]); L(no.outputs["Fac"], r.inputs[0]); L(r.outputs[0], bs.inputs["Base Color"])
    if bump:
        bu = n.new("ShaderNodeBump"); bu.inputs["Strength"].default_value = bump; bu.inputs["Distance"].default_value=.05
        L(no.outputs["Fac"], bu.inputs["Height"]); L(bu.outputs[0], bs.inputs["Normal"])
nut = mat("nut", (.1,.02,.006), .17, 0, 1); vary(nut, (.05,.0095,.003), (.25,.06,.014), 2.2, (1.5,1.5,.28), lo=.3, hi=.72)
wood = mat("wood", (.13,.03,.009), .25, 0, .8)
husk = mat("husk", (.2,.33,.04), .5); vary(husk, (.035,.10,.008), (.15,.25,.022), 3.2, bump=.5)
inner = mat("inner", (.85,.74,.5), .7); vary(inner, (.7,.55,.32), (.92,.84,.63), 4, bump=.3)
spike = mat("spike", (.26,.30,.045), .4)
brass = mat("brass", (.82,.52,.18), .22, 1); dark = mat("dark", (.05,.045,.04), .35, 1)
cream = mat("cream", (.8,.62,.38), .45); vary(cream, (.62,.43,.24), (.9,.74,.5), 5)
glass = mat("glass", (.004,.006,.009), .04, 0, 1)
iris = mat("iris", (0,0,0), .4, 0, 0, 5); seam = mat("seam", (0,0,0), .4, 0, 0, 5)
ground = mat("ground", (.5,.47,.43), .8)

# ---------- helpers
def add(name, V, F, m, parent=None):
    me = bpy.data.meshes.new(name); me.from_pydata(V, [], F); me.update()
    for p in me.polygons: p.use_smooth = True
    o = bpy.data.objects.new(name, me); col.objects.link(o); o.rotation_mode = 'QUATERNION'
    for x in (m if isinstance(m, list) else [m]): me.materials.append(x)
    o.parent = parent; return o
def empty(loc=(0,0,0), parent=None):
    o = bpy.data.objects.new("e", None); col.objects.link(o); o.location = loc; o.parent = parent; o.rotation_mode = 'QUATERNION'; return o
def prim(fn, m, parent=None, **k):
    fn(**k); o = bpy.context.object; o.data.materials.append(m); o.parent = parent; o.rotation_mode = 'QUATERNION'
    bpy.ops.object.shade_smooth(); return o
def ball(r, m, parent=None, loc=(0,0,0)): return prim(bpy.ops.mesh.primitive_uv_sphere_add, m, parent, radius=r, location=loc, segments=40, ring_count=20)
def torus(R, r, m, parent, loc=(0,0,0)): return prim(bpy.ops.mesh.primitive_torus_add, m, parent, major_radius=R, minor_radius=r, major_segments=72, minor_segments=18, location=loc)
def cone(r1, r2, m, n=28):  # unit length along Z, placed with span()
    V = [(r*math.cos(2*math.pi*i/n), r*math.sin(2*math.pi*i/n), z) for r, z in ((r1,0),(r2,1)) for i in range(n)]
    F = [(i,(i+1)%n,n+(i+1)%n,n+i) for i in range(n)] + [tuple(range(n))[::-1], tuple(range(n,2*n))]
    return add("cone", V, F, m)
def span(o, a, b):
    d = b - a; L = max(d.length, 1e-4)
    o.location = a; o.rotation_quaternion = d.to_track_quat('Z','Y') if d.length > 1e-4 else Quaternion(); o.scale = (1,1,L)
def sph(r, th, ph): return Vector((r*math.sin(th)*math.cos(ph), r*math.sin(th)*math.sin(ph), r*math.cos(th)))

CAM = Vector((-2.2,-10.2,3.9)); FRONT = math.atan2(CAM.y, CAM.x)
root = empty()

# ---------- nut
body = ball(.9, nut, root)
for v in body.data.vertices:
    if v.co.z > .5: v.co.z += (v.co.z-.5)**2 * .7

# ---------- husk: four petals, a seam faces the viewer
def bumpy(n):  # low, slow bulges so that it is not a perfect ball
    return 1 + .022*math.sin(3.1*n.x+1.3)*math.cos(2.7*n.y) + .018*math.sin(4.3*n.z+2*n.x) - .035*n.z*abs(n.z)
random.seed(7); GA = math.pi*(3-math.sqrt(5)); N = 270; petals = []; tips = []
for q in range(4):
    mid = FRONT + math.pi/4 + q*math.pi/2; half = math.pi/4 - .016
    hinge = Vector((.30*math.cos(mid), .30*math.sin(mid), -.95)); piv = empty(hinge, root)
    petals.append((piv, Vector((-math.sin(mid), math.cos(mid), 0))))
    V, F = [], []; nt, np_ = 44, 26
    for i in range(nt+1):
        th = rad(1) + (math.pi-rad(1.5))*i/nt
        for j in range(np_+1):
            # Slightly wavy edges.
            u = j/np_*2-1; ph = mid + u*half*(1 - .012*(1+math.sin(th*9+q*2))*abs(u)**6)
            n = sph(1, th, ph); V.append(n*1.02*bumpy(n) - hinge)
    for i in range(nt):
        for j in range(np_): a = i*(np_+1)+j; F.append((a, a+np_+1, a+np_+2, a+1))
    p = add("petal", V, F, [husk, inner, husk], piv)
    s = p.modifiers.new("s", "SOLIDIFY"); s.thickness=.09; s.offset=-1; s.material_offset=1; s.material_offset_rim=1
    sv, sf = [], []
    for k in range(N):
        z = 1-2*(k+.5)/N; th = math.acos(z); ph = (k*GA)%(2*math.pi)
        d = (ph-mid+math.pi)%(2*math.pi)-math.pi
        if abs(d) > half-.07/max(.15,math.sin(th)) or z < -.92: continue
        n = sph(1, th+random.uniform(-.05,.05), ph+random.uniform(-.05,.05)); r0 = 1.02*bumpy(n); L = random.uniform(.13,.2)
        tip = (n + Vector((random.uniform(-.1,.1),random.uniform(-.1,.1),random.uniform(-.1,.1)))).normalized()
        x = n.orthogonal().normalized(); y = n.cross(x); m = 9
        for ring, (h, w) in enumerate(((-.03,.062),(.035,.04),(.6*L,.019),(L,.004))):
            c = n*r0 + tip*h
            for i in range(m): sv.append(c + x*w*math.cos(2*math.pi*i/m) + y*w*math.sin(2*math.pi*i/m) - hinge)
        b = len(sv)-4*m
        for ring in range(3):
            for i in range(m): sf.append((b+ring*m+i, b+ring*m+(i+1)%m, b+(ring+1)*m+(i+1)%m, b+(ring+1)*m+i))
        sf.append(tuple(b+3*m+i for i in range(m)))
    add("spikes", sv, sf, spike, piv); tips.append([Vector(v) for v in sv[3*9::4*9]])
core = ball(.925, seam, root)  # light inside the closed shell

# ---------- eye (local Z looks out, Y is up)
face = empty((0,0,0), root); ER = .36; EZ = .66
V, F = [], []; n = 64
for i in range(13):
    for j in range(n): V.append(sph(.913, .66*i/12, 2*math.pi*j/n))
for i in range(12):
    for j in range(n): F.append((i*n+j,(i+1)*n+j,(i+1)*n+(j+1)%n,i*n+(j+1)%n))
add("patch", V, F, cream, face)
torus(.405, .062, brass, face, (0,0,.81))
for a in range(8):
    t = a*math.pi/4+.39; ball(.03, dark, face, (.405*math.cos(t), .405*math.sin(t), .872))
eye = empty((0,0,EZ), face); ball(ER, glass, eye)
gaze = empty((0,0,0), eye); ring = torus(.135, .034, iris, gaze, (0,0,.333)); ring.scale = (1,1,.6)
def lid(sign):
    V, F = [], []; A, T = 18, 32; R = ER*1.045
    for i in range(A+1):
        e = rad(112)*i/A
        for j in range(T+1):
            t = math.pi*j/T; V.append((R*math.cos(t), sign*R*math.sin(t)*math.sin(e), R*math.sin(t)*math.cos(e)))
    for i in range(A):
        for j in range(T): q=i*(T+1)+j; F.append((q,q+1,q+T+2,q+T+1))
    o = add("lid", V, F, nut, eye); s = o.modifiers.new("s","SOLIDIFY"); s.thickness=.032; s.offset=1; return o
upper, lower = lid(1), lid(-1)

# ---------- legs
AZ = [rad(a) for a in (62, 142, 204, 322)]  # back right, back left, front left, front right
L1, L2, L3 = .92, .82, .42
legs = []
for _ in AZ:
    legs.append(dict(hip=ball(.17,dark), up=cone(.1,.08,brass), ups=cone(.13,.115,wood), knee=cone(.15,.15,brass), kneec=cone(.07,.07,dark),
        lo=cone(.082,.062,brass), los=cone(.108,.09,wood), ank=cone(.1,.1,brass), toe=cone(.06,.03,brass), tip=ball(.06,dark),
        f1=cone(.045,.034,brass), f2=cone(.045,.034,brass), g1=cone(.036,.018,brass), g2=cone(.036,.018,brass)))
def pose_leg(leg, hip, toe, ext, out, pinch):
    for o in leg.values(): o.hide_render = ext < .05
    if ext < .05: return
    l1, l2, l3 = L1*ext, L2*ext, L3*ext
    # The foot points down when standing and along the reach when it is raised.
    d = toe - hip; dirn = (Vector((0,0,-1))*(1-pinch) + d.normalized()*pinch + out*.25).normalized()
    ank = toe - dirn*l3; d = ank - hip; D = min(max(d.length, abs(l1-l2)+.02), l1+l2-.01); u = d.normalized(); ank = hip + u*D; toe = ank + dirn*l3
    pole = (Vector((0,0,1)) + out*.55); pole = (pole - u*pole.dot(u)).normalized()
    a = (l1*l1 - l2*l2 + D*D)/(2*D); knee = hip + u*a + pole*math.sqrt(max(0, l1*l1-a*a))
    s = u.cross(pole).normalized()
    leg["hip"].location = hip; span(leg["up"], hip, knee); span(leg["ups"], hip.lerp(knee,.3), hip.lerp(knee,.74))
    span(leg["knee"], knee-s*.15, knee+s*.15); span(leg["kneec"], knee-s*.17, knee+s*.17)
    span(leg["lo"], knee, ank); span(leg["los"], knee.lerp(ank,.28), knee.lerp(ank,.66)); span(leg["ank"], ank-s*.1, ank+s*.1)
    grab = pinch > .5
    for k in ("toe","tip"): leg[k].hide_render = grab
    for k in ("f1","f2","g1","g2"): leg[k].hide_render = not grab
    span(leg["toe"], ank, toe); leg["tip"].location = toe
    for k, f, g in ((1,"f1","g1"),(-1,"f2","g2")):
        m = ank.lerp(toe,.5) + s*k*.13*ext; span(leg[f], ank, m); span(leg[g], m, toe + s*k*.045)

# ---------- the gear he works on
gear = empty(); torus(.17, .05, brass, gear); torus(.055, .024, brass, gear)
for a in range(10):
    t = a*math.pi/5; prim(bpy.ops.mesh.primitive_cube_add, brass, gear, size=.075, location=(.235*math.cos(t),.235*math.sin(t),0)).rotation_quaternion = Quaternion((0,0,1),t)
for a in range(3):
    t = a*2*math.pi/3; o = cone(.022,.022,brass,12); o.parent = gear; span(o, Vector((0,0,0)), Vector((.17*math.cos(t),.17*math.sin(t),0)))

# ---------- light and camera
def area(loc, size, power, color, aim=(0,0,1.1)):
    l = bpy.data.lights.new("l","AREA"); l.size=size; l.energy=power; l.color=color; o=bpy.data.objects.new("l",l); col.objects.link(o); o.location=loc
    o.rotation_euler=(Vector(aim)-Vector(loc)).to_track_quat('-Z','Y').to_euler()
area((-4,-5,6),3,640,(1,.94,.86)); area((5,-3.5,3),3,260,(.82,.9,1)); area((3,4.5,5),2.4,620,(1,.9,.76)); area((-4.5,3,3.5),2,260,(.8,1,.9))
world=bpy.data.worlds.new("world"); sc.world=world; world.use_nodes=True; bg=world.node_tree.nodes["Background"]; bg.inputs[0].default_value=(.78,.83,.9,1); bg.inputs[1].default_value=.5
g = add("ground", [(-9,-9,0),(9,-9,0),(9,9,0),(-9,9,0)], [(0,1,2,3)], ground); g.visible_camera = False  # bounces light only
cam=bpy.data.cameras.new("c"); cam.lens=68; cam.sensor_width=36; co=bpy.data.objects.new("c",cam); col.objects.link(co); co.location=CAM
AIM=Vector((0,0,1.42)); co.rotation_euler=(AIM-CAM).to_track_quat('-Z','Y').to_euler(); sc.camera=co
bpy.context.view_layer.update()  # or the first picture gets its shadow in the wrong place
r=sc.render; r.engine='CYCLES'; c=sc.cycles; c.samples=SPP; c.use_adaptive_sampling=True; c.adaptive_threshold=.03; c.max_bounces=5; c.sample_clamp_indirect=2; c.sample_clamp_direct=8
c.caustics_reflective=False; c.caustics_refractive=False
r.film_transparent=True; r.resolution_x=W; r.resolution_y=H; r.resolution_percentage=SCALE; r.use_persistent_data=True
sc.view_settings.view_transform='Filmic'; sc.view_settings.exposure=-.05
for look in ('High Contrast','Filmic - High Contrast'):
    try: sc.view_settings.look=look; break
    except TypeError: pass
r.image_settings.file_format='PNG'; r.image_settings.color_mode='RGBA'; r.image_settings.color_depth='16'
try: c.denoiser='OPENIMAGEDENOISE'; c.use_denoising=True; OIDN=True
except TypeError: c.use_denoising=False; OIDN=False
# Use the graphics card when there is one.
try:
    prefs=bpy.context.preferences.addons['cycles'].preferences
    for kind in ('METAL','OPTIX','CUDA','HIP'):
        try: prefs.compute_device_type=kind
        except TypeError: continue
        prefs.get_devices(); found=[d for d in prefs.devices if d.type==kind]
        if found:
            for d in prefs.devices: d.use = d.type==kind
            c.device='GPU'; print('Rendering on', kind); break
except Exception as e: print('Rendering on the processor:', e)

from bpy_extras.object_utils import world_to_camera_view
def screen(p): v = world_to_camera_view(sc, co, Vector(p)); return (v.x*W, (1-v.y)*H)

def apply(p):
    up = Vector((0,0,1)); view = Vector((math.cos(FRONT), math.sin(FRONT), 0)); right = Vector((-view.y, view.x, 0))
    q = Quaternion(view, rad(p["roll"])) @ Quaternion(right, rad(p["pitch"])) @ Quaternion(up, rad(p["turn"]))
    root.location = right*p["x"] + up*p["z"]; root.rotation_quaternion = q
    for i, (piv, ax) in enumerate(petals): piv.rotation_quaternion = Quaternion(ax, rad(p["open"]*66 + p["flap"][i]))
    # Rest on the ground, never in it.
    R3 = q.to_matrix(); low = min((R3 @ (piv.location + piv.rotation_quaternion @ v)).z for (piv,_), pts in zip(petals, tips) for v in pts)
    low = min(low, (R3 @ Vector((0,0,1))).z*1.05 if p["roll"] > 90 else 0)
    root.location.z = max(root.location.z, .015 - low)
    M = Matrix.Translation(root.location) @ q.to_matrix().to_4x4()
    shut = 1 - min(1, max(0, p["open"])/.22)
    lit = 1 - min(1, max(0, p["open"])/.07); k = .93 + .07*lit; core.scale = (k,k,k*.97); core.hide_render = lit <= 0
    body.scale = (1-.03*shut, 1-.03*shut, 1-.13*shut)
    fd = (view + up*.20).normalized(); face.rotation_quaternion = fd.to_track_quat('Z','Y'); face.location = fd*(-.20*shut)
    gaze.rotation_quaternion = Quaternion((0,1,0), rad(p["gx"])) @ Quaternion((1,0,0), rad(-p["gy"]))
    upper.rotation_quaternion = Quaternion((1,0,0), rad(-p["lid"])); lower.rotation_quaternion = Quaternion((1,0,0), rad(p["low"]))
    for m, k in ((iris,p["glow"]),(seam,p["seam"])):
        b = m.node_tree.nodes["Principled BSDF"]; b.inputs["Emission Color"].default_value=(*p["color"],1); b.inputs["Emission Strength"].default_value=k*.36
    feet = []
    for i, az in enumerate(AZ):
        L = p["legs"][i]; out = Vector((math.cos(az), math.sin(az), 0)); hip = M @ (out*.74 + up*-.30)
        a = Vector(L["at"]); t = right*a.x + view*a.y + up*a.z   # x: right on screen, y: towards the viewer, z: up
        if L["local"] > 0: t = t.lerp(M @ t, L["local"])
        toe = hip.lerp(t, p["ext"]); o = out if L["local"] < .5 else (M.to_3x3() @ out)
        pose_leg(legs[i], hip, toe, p["ext"], o, L["pinch"])
        if p["ext"] > .3: feet.append((*screen((toe.x,toe.y,0)), max(0,toe.z)))
    G = p["gear"]; show = G is not None
    for o in gear.children_recursive: o.hide_render = not show
    if show:
        a = Vector(G["at"]); gear.location = right*a.x + view*a.y + up*a.z
        gear.rotation_quaternion = (view + up*G.get("tilt",.15)).normalized().to_track_quat('Z','Y') @ Quaternion((0,0,1), rad(G["spin"])); gear.scale = (G["s"],)*3
    low = root.location.z - (1.10 if p["roll"] < 90 else 1.05) - .45*min(1,max(0,p["open"]))*(p["roll"] < 90)
    return dict(body=screen((root.location.x, root.location.y, 0)), high=max(0, low), wide=p["open"], feet=feet)

import numpy as np
def finish(raw, path, info):
    """Puts a soft contact shadow under the picture and saves it."""
    im=bpy.data.images.load(raw); im.colorspace_settings.name='Non-Color'; im.alpha_mode='CHANNEL_PACKED'
    iw,ih=im.size; px=np.empty(iw*ih*4,np.float32); im.pixels.foreach_get(px); px=px.reshape(ih,iw,4); bpy.data.images.remove(im)
    if not OIDN:
        try:
            import cv2
            rgb=(np.clip(px[...,:3],0,1)*255).astype(np.uint8); px[...,:3]=cv2.fastNlMeansDenoisingColored(rgb,None,4,8,5,15)/255
        except ImportError: pass
    k=iw/W; Y,X=np.mgrid[0:ih,0:iw]; X=(X+.5)/k; Y=H-(Y+.5)/k; sh=np.zeros((ih,iw))
    def blob(x,y,rx,ry,a):
        nonlocal sh; d=((X-x)/rx)**2+((Y-y)/ry)**2; sh=1-(1-sh)*(1-a*np.exp(-d*1.6))
    x,y=info['body']; f=1/(1+info['high']*1.1); wide=info['wide']
    blob(x,y+2,78+48*wide,19+10*wide,.50*f); blob(x,y,46+14*wide,10,.34*f*f)
    for fx,fy,fz in info['feet']: blob(fx,fy,15,5,.5*math.exp(-fz*5))
    a=px[...,3]; out=a+sh*(1-a); px[...,:3]*=(a/np.maximum(out,1e-4))[...,None]; px[...,3]=out
    im=bpy.data.images.new('out',iw,ih,alpha=True); im.colorspace_settings.name='sRGB'; im.alpha_mode='STRAIGHT'
    im.pixels.foreach_set(px.astype(np.float32).ravel()); im.file_format='WEBP' if path.endswith('webp') else 'PNG'
    im.save(filepath=path, quality=90) if path.endswith('webp') else im.save(filepath=path); bpy.data.images.remove(im)

os.makedirs(OUT, exist_ok=True)
import tempfile
for job in (JOBS or [f"{n}:{i}" for n,(count,_) in CLIPS.items() for i in range(count)]):
    name, i = job.split(":"); i = int(i); f = os.path.join(OUT, f"{name}-{i:02d}.{os.environ.get('KASZTAN_FORMAT','webp')}")
    if os.path.exists(f): continue
    n = CLIPS[name][0]; loop = name in LOOPS
    info = apply(CLIPS[name][1](i/n if loop else i/(n-1)))
    raw = os.path.join(tempfile.gettempdir(), f"kasztan-{os.getpid()}.png")
    r.filepath = raw; bpy.ops.render.render(write_still=True); finish(raw, f, info); os.remove(raw); print("Saved", os.path.basename(f), flush=True)

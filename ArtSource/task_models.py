# Dựng model low-poly cho các task (chạy: blender -b --python task_models.py -- <outDir>)
# Toạ độ: Blender Z = Unity Y (lên). Blender -Y = Unity +Z (vào tường / dọc ván) sau khi xuất FBX (axis_forward=-Z, up=Y).
# Mỗi phần là 1 object tên cố định; gốc ở (0,0,0) = gốc prefab. Tên material trùng material LP_* trong Unity để gán lại.
import bpy, bmesh, math, random, sys, os
from mathutils import Vector, Matrix

out_dir = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "."
os.makedirs(out_dir, exist_ok=True)

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)

def mat(name, rgb):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color = (*rgb, 1.0)
    return m

def obj_from_bm(name, bm, material):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = False
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    if material: me.materials.append(material)
    return o

def U(x, y, z):
    """Toạ độ Unity (x, y lên, z tới) -> Blender."""
    return Vector((x, -z, y))

def box(bm, center, size, rot_deg=(0, 0, 0), jitter=0.0, rng=None):
    """Hộp theo toạ độ Unity: center/size (x,y,z), rot quanh trục Unity (x,y,z)."""
    hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
    rx, ry, rz = [math.radians(a) for a in rot_deg]
    R = Matrix.Rotation(ry, 3, 'Y') @ Matrix.Rotation(rx, 3, 'X') @ Matrix.Rotation(rz, 3, 'Z')  # trên trục Unity
    verts = []
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                p = Vector((sx * hx, sy * hy, sz * hz))
                if jitter and rng: p += Vector((rng.uniform(-jitter, jitter), rng.uniform(-jitter, jitter), rng.uniform(-jitter, jitter)))
                p = R @ p
                verts.append(bm.verts.new(U(center[0] + p.x, center[1] + p.y, center[2] + p.z)))
    idx = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    for f in idx:
        try: bm.faces.new([verts[i] for i in f])
        except ValueError: pass
    return verts

def cyl(bm, p0, p1, r, seg=6, r1=None):
    """Trụ / nón giữa 2 điểm Unity."""
    r1 = r if r1 is None else r1
    a, b = U(*p0), U(*p1)
    axis = (b - a).normalized()
    t = axis.orthogonal().normalized(); s = axis.cross(t)
    ring0, ring1 = [], []
    for i in range(seg):
        ang = 2 * math.pi * i / seg
        d = t * math.cos(ang) + s * math.sin(ang)
        ring0.append(bm.verts.new(a + d * r)); ring1.append(bm.verts.new(b + d * r1))
    for i in range(seg):
        j = (i + 1) % seg
        bm.faces.new([ring0[i], ring0[j], ring1[j], ring1[i]])
    bm.faces.new(list(reversed(ring0))); bm.faces.new(ring1)

def export(name, objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    path = os.path.join(out_dir, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                             axis_forward='-Z', axis_up='Y', bake_space_transform=True, object_types={'MESH'},
                             mesh_smooth_type='FACE', add_leaf_bones=False)
    return path

def save_blend(name):
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out_dir, name + ".blend"))

WOOD = (0.55, 0.36, 0.2); WOOD_DARK = (0.3, 0.19, 0.1); HOLE = (0.03, 0.03, 0.035); METAL = (0.42, 0.44, 0.47)
made = []

# ------------------------------------------------------------------ Ván sàn kêu
reset(); rng = random.Random(3)
m_wood, m_dark, m_hole, m_rust = mat("LP_Wood", WOOD), mat("LP_WoodGrain", WOOD_DARK), mat("LP_Hole", HOLE), mat("LP_Rust", (0.35, 0.18, 0.08))
# Tấm ván: 2 nửa tách đôi ở đầu +Z (vết nứt dọc), mép sứt mẻ
bm = bmesh.new()
box(bm, (0, 0.022, -0.2), (0.32, 0.025, 0.9), jitter=0.004, rng=rng)
box(bm, (-0.085, 0.024, 0.45), (0.15, 0.025, 0.4), (0, -2.5, 0), jitter=0.004, rng=rng)
box(bm, (0.085, 0.03, 0.44), (0.15, 0.025, 0.42), (-4, 3, 2), jitter=0.004, rng=rng)  # nửa vênh lên
plank = obj_from_bm("Plank", bm, m_wood)
bm = bmesh.new()  # vân gỗ tối + mắt gỗ
for i in range(5):
    x = -0.12 + i * 0.06 + rng.uniform(-0.01, 0.01)
    box(bm, (x, 0.0355, -0.2 + rng.uniform(-0.1, 0.1)), (0.008, 0.002, rng.uniform(0.4, 0.8)))
box(bm, (0.06, 0.0356, -0.45), (0.05, 0.002, 0.035), (0, 30, 0))
box(bm, (0.0, 0.0365, 0.35), (0.012, 0.003, 0.42))  # khe nứt
grain = obj_from_bm("Grain", bm, m_dark)
bm = bmesh.new()  # dằm gỗ ở chỗ nứt
for i in range(4):
    z = 0.62 + rng.uniform(-0.05, 0.03); x = rng.uniform(-0.03, 0.03)
    box(bm, (x, 0.042, z), (0.01, 0.007, 0.055), (rng.uniform(-25, -10), rng.uniform(-20, 20), 0))
spl = obj_from_bm("Splinters", bm, m_wood)
bm = bmesh.new()
box(bm, (0, 0.003, 0), (0.38, 0.004, 1.36))
gap = obj_from_bm("Gap", bm, m_hole)
bm = bmesh.new()  # đinh cũ cong, gỉ
cyl(bm, (0.1, 0.035, -0.58), (0.105, 0.065, -0.585), 0.006)
cyl(bm, (0.105, 0.065, -0.585), (0.14, 0.072, -0.6), 0.006)
nail = obj_from_bm("OldNail", bm, m_rust)
made.append(export("SqueakyBoard_Model", [plank, grain, spl, gap, nail])); save_blend("SqueakyBoard_Model")

# ------------------------------------------------------------------ Mảng tường bong tróc (mặt tường z=0, -z ra phòng)
reset(); rng = random.Random(11)
m_peel, m_flake, m_brick, m_mortar = mat("LP_PeelingPaint", (0.52, 0.47, 0.36)), mat("LP_PeelFlake", (0.7, 0.66, 0.55)), mat("LP_Brick", (0.5, 0.22, 0.15)), mat("LP_Mortar", (0.62, 0.58, 0.5))
W, H, cell = 1.3, 1.0, 0.05
nx, ny = int(W / cell), int(H / cell)
def blob(x, y, cx, cy, rx, ry, seed):
    a = math.atan2((y - cy) / ry, (x - cx) / rx)
    r = 1.0 + 0.25 * math.sin(3 * a + seed) + 0.15 * math.sin(7 * a + seed * 2)
    return ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 < r * r
def ring(cx, cy, rx, ry, n, seed, jag):
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n
        r = 1.0 + 0.22 * math.sin(3 * a + seed) + 0.12 * math.sin(7 * a + seed * 2) + rng.uniform(-jag, jag)
        pts.append((cx + math.cos(a) * rx * r, cy + math.sin(a) * ry * r))
    return pts
# Lớp sơn: 1 mảng liền, mép rách răng cưa, có lỗ lộ gạch ở giữa (tam giác hoá bằng triangle_fill)
outer = ring(0, 0, W * 0.47, H * 0.45, 40, 0.7, 0.09)
hole = ring(-0.18, 0.05, 0.27, 0.2, 22, 2.1, 0.18)
bm = bmesh.new()
def loop(pts, z):
    vs = [bm.verts.new(U(x, y, z)) for x, y in pts]
    for k in range(len(vs)): bm.edges.new((vs[k], vs[(k + 1) % len(vs)]))
loop(outer, -0.007); loop(hole, -0.007)
bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=bm.edges[:])
def inside(px, py, poly):
    c = False; j = len(poly) - 1
    for i in range(len(poly)):
        xi, yi = poly[i]; xj, yj = poly[j]
        if ((yi > py) != (yj > py)) and (px < (xj - xi) * (py - yi) / (yj - yi + 1e-9) + xi): c = not c
        j = i
    return c
bmesh.ops.delete(bm, geom=[f for f in bm.faces if inside(f.calc_center_median().x, f.calc_center_median().z, hole)], context='FACES')
for f in bm.faces:  # quay mặt ra phòng: phía phòng là Unity -Z = Blender +Y
    if f.normal.y < 0: f.normal_flip()
peel = obj_from_bm("Peeling", bm, m_peel)
hole_cells = [(x, y) for x in [i * 0.04 - 0.5 for i in range(26)] for y in [j * 0.04 - 0.3 for j in range(16)] if inside(x, y, hole)]
bm = bmesh.new()  # gạch sau lỗ
for row in range(6):
    y = -0.2 + row * 0.075
    off = 0.06 if row % 2 else 0
    for k in range(8):
        x = -0.48 + off + k * 0.125
        if any(abs(x - hx) < 0.09 and abs(y - hy) < 0.06 for hx, hy in hole_cells):
            box(bm, (x, y, -0.004), (0.115, 0.065, 0.006), jitter=0.003, rng=rng)
bricks = obj_from_bm("Bricks", bm, m_brick)
bm = bmesh.new()
for hx, hy in hole_cells: box(bm, (hx, hy, -0.0015), (cell, cell, 0.002))
mortar = obj_from_bm("Mortar", bm, m_mortar)
curls = []
for c in range(8):  # vảy sơn cong vểnh ở mép lỗ / mép ngoài
    bm = bmesh.new()
    ang = rng.uniform(0, 2 * math.pi)
    if c < 5: cx, cy = -0.18 + math.cos(ang) * 0.3, 0.05 + math.sin(ang) * 0.22
    else: cx, cy = math.cos(ang) * 0.6, math.sin(ang) * 0.46
    w = rng.uniform(0.06, 0.12); seg = 4; L = rng.uniform(0.07, 0.13)
    prev = None
    for s in range(seg + 1):  # dải cong ra khỏi tường
        t = s / seg; bend = t * t * 0.06
        px = cx + math.cos(ang) * L * t; py = cy + math.sin(ang) * L * t
        tx, ty = -math.sin(ang) * w / 2, math.cos(ang) * w / 2
        a = bm.verts.new(U(px - tx, py - ty, -0.008 - bend)); b = bm.verts.new(U(px + tx, py + ty, -0.008 - bend))
        if prev: bm.faces.new([prev[0], prev[1], b, a])
        prev = (a, b)
    bmesh.ops.solidify(bm, geom=bm.faces[:], thickness=0.004)  # 2 mặt: nhìn từ đâu cũng không đen
    curls.append(obj_from_bm("Curl%d" % c, bm, m_flake))
made.append(export("PaintPatch_Model", [peel, bricks, mortar] + curls)); save_blend("PaintPatch_Model")

# ------------------------------------------------------------------ Túi rác
reset(); rng = random.Random(5)
m_bag, m_tie = mat("LP_TrashBag", (0.06, 0.06, 0.07)), mat("LP_BagTie", (0.9, 0.75, 0.1))
bm = bmesh.new()
bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
for v in bm.verts:
    p = v.co
    n = 1 + 0.12 * math.sin(p.x * 5 + 1) * math.cos(p.y * 4) + rng.uniform(-0.05, 0.05)
    x, y, z = p.x * 0.19 * n, p.y * 0.17 * n, p.z * 0.17 * n   # Blender z = lên
    if z < -0.11: z = -0.11 + (z + 0.11) * 0.2   # đáy phẳng
    if z > 0.1: x *= 0.75; y *= 0.75             # thót lên cổ
    v.co = Vector((x, y, z))
bag = obj_from_bm("Bag", bm, m_bag)
bm = bmesh.new()
cyl(bm, (0, 0.12, 0), (0, 0.2, 0), 0.085, 7, 0.028)        # cổ túi ngắn, túm lại
box(bm, (-0.035, 0.225, 0), (0.07, 0.05, 0.02), (0, 10, 35)) # 2 tai buộc
box(bm, (0.035, 0.225, 0.01), (0.07, 0.05, 0.02), (0, -15, -30))
neck = obj_from_bm("Knot", bm, m_bag)
bm = bmesh.new(); cyl(bm, (0, 0.19, 0), (0, 0.205, 0), 0.034, 7)
tie = obj_from_bm("Tie", bm, m_tie)
made.append(export("TrashBag_Model", [bag, neck, tie])); save_blend("TrashBag_Model")

# ------------------------------------------------------------------ Thùng rác có bánh xe
reset(); rng = random.Random(9)
m_bin, m_bdark, m_hole = mat("LP_BinGreen", (0.12, 0.42, 0.2)), mat("LP_BinDark", (0.07, 0.2, 0.1)), mat("LP_Hole", HOLE)
w, d, h, t = 0.8, 0.65, 0.6, 0.04
bm = bmesh.new()
# Thân hơi loe miệng: 4 vách nghiêng nhẹ
box(bm, (0, h / 2, -d / 2 + 0.01), (w, h, t), (-2, 0, 0))
box(bm, (0, h / 2, d / 2 - 0.01), (w, h, t), (2, 0, 0))
box(bm, (-w / 2 + 0.01, h / 2, 0), (t, h, d), (0, 0, -2))
box(bm, (w / 2 - 0.01, h / 2, 0), (t, h, d), (0, 0, 2))
box(bm, (0, t / 2, 0), (w - 0.04, t, d - 0.04))
for i in range(3):  # gân dọc mặt trước
    box(bm, (-0.25 + i * 0.25, 0.25, -d / 2 - 0.012), (0.05, 0.42, 0.02))
body = obj_from_bm("Body", bm, m_bin)
bm = bmesh.new()
box(bm, (0, h, -d / 2), (w + 0.04, 0.035, 0.07))   # vành miệng
box(bm, (0, h, d / 2), (w + 0.04, 0.035, 0.07))
box(bm, (-w / 2, h, 0), (0.07, 0.035, d + 0.04))
box(bm, (w / 2, h, 0), (0.07, 0.035, d + 0.04))
box(bm, (0, h + 0.05, d / 2 + 0.09), (w * 0.8, 0.03, 0.03))   # tay kéo
box(bm, (-w * 0.38, h + 0.02, d / 2 + 0.06), (0.03, 0.07, 0.07)); box(bm, (w * 0.38, h + 0.02, d / 2 + 0.06), (0.03, 0.07, 0.07))
box(bm, (0, h + 0.3, d / 2 + 0.12), (w + 0.04, 0.035, d + 0.04), (-72, 0, 0))   # nắp mở dựng ra sau
rim = obj_from_bm("Rim", bm, m_bdark)
bm = bmesh.new()
for sx in (-1, 1):
    cyl(bm, (sx * (w / 2 + 0.02), 0.08, d / 2 - 0.02), (sx * (w / 2 - 0.04), 0.08, d / 2 - 0.02), 0.08, 8)
cyl(bm, (-w / 2, 0.08, d / 2 - 0.02), (w / 2, 0.08, d / 2 - 0.02), 0.015, 6)
box(bm, (0, 0.02, -d / 2 + 0.06), (w * 0.9, 0.04, 0.06))   # chân trước
wheels = obj_from_bm("Wheels", bm, m_hole)
made.append(export("TrashBin_Model", [body, rim, wheels])); save_blend("TrashBin_Model")

print("EXPORTED:", made)

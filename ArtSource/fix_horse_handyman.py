# Sửa lỗi model người chơi HorseHandyman trong Blender (chạy: blender -b HorseHandyman.blend --python fix_horse_handyman.py -- [save])
# Lỗi tìm được bằng playtest (đo độ giãn cạnh khi chạy 21 animation trong Unity):
#  1. Mõm ngựa: hàm dưới nửa gán Head nửa gán Jaw -> há miệng (hí, trúng đòn, chết, ăn) là mõm rách toạc.
#  2. Ba lô + đồ cắm trên ba lô (cà rốt, thước dây): vật cứng bị chia cho Spine / Spine2 -> cúi người là ba lô gập đôi.
#  3. Mũ trùm (Body_Tint) và băng keo trên mũ ăn trọng số xương tai -> tai vẫy là mũ rách.
#  4. Vai / nách áo: thân áo và tay áo giáp nhau không chuyển tiếp -> giơ tay là áo dưới nách giãn x8.
#  5. Yếm quần trước ngực chỉ là mảnh tam giác rời + mặt lật -> ngực áo lốm đốm. Dựng lại tấm yếm liền.
import bpy, bmesh, sys, math
from mathutils import Vector
from mathutils.bvhtree import BVHTree

SAVE = "save" in sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else False
obj = bpy.data.objects["HorseHandyman"]
me = obj.data
mats = [m.name if m else "" for m in me.materials]
vg = {g.name: g.index for g in obj.vertex_groups}
log = []

def mat_idx(name): return mats.index(name)

def weights(v):
    return {obj.vertex_groups[g.group].name: g.weight for g in v.groups if g.weight > 0.0}

def set_weights(vi, w):
    for g in list(me.vertices[vi].groups):
        obj.vertex_groups[g.group].remove([vi])
    tot = sum(w.values())
    for name, x in w.items():
        if x <= 0: continue
        obj.vertex_groups[name].add([vi], x / tot, 'REPLACE')

# Vật liệu của từng đỉnh (đỉnh dùng ở nhiều vật liệu: lấy tất cả)
vmats = [set() for _ in me.vertices]
for p in me.polygons:
    for vi in p.vertices: vmats[vi].add(mats[p.material_index])

# ---------------------------------------------------------------- 1. Hàm dưới
jaw_bone = bpy.data.objects["HorseHandyman_Rig"].data.bones["Jaw"]
rig = bpy.data.objects["HorseHandyman_Rig"]
jaw_head = rig.matrix_world @ jaw_bone.head_local
mouth_pts = [me.vertices[vi].co for p in me.polygons if mats[p.material_index] == "Mouth" for vi in p.vertices]
mouth_z = sum(c.z for c in mouth_pts) / len(mouth_pts)
log.append(f"jaw pivot {tuple(round(x,3) for x in jaw_head)} mouth line z={mouth_z:.3f}")
JAW_MATS = {"HorseMuzzle", "HorseHead", "Mouth"}
band = 0.015
n_jaw = 0
for v in me.vertices:
    if not (vmats[v.index] & JAW_MATS) or (vmats[v.index] & {"Teeth", "EyeWhite", "EyePupil", "Body_Tint"}): continue
    c = v.co
    if c.y > jaw_head.y - 0.02 or c.z < jaw_head.z - 0.16 or c.z > mouth_z + band: continue  # chỉ phía trước khớp hàm, quanh đường miệng
    w = weights(v)
    if not w or sum(x for k, x in w.items() if k in ("Head", "Jaw")) < 0.95: continue        # chỉ đỉnh của đầu / hàm
    t = (mouth_z + band - c.z) / (2 * band)               # 0 trên đường miệng -> 1 dưới
    t = max(0.0, min(1.0, t))
    set_weights(v.index, {"Jaw": t, "Head": 1 - t} if 0 < t < 1 else ({"Jaw": 1.0} if t >= 1 else {"Head": 1.0}))
    n_jaw += 1
log.append(f"1. jaw: gán lại {n_jaw} đỉnh mõm / hàm theo đường miệng")

# ---------------------------------------------------------------- 2. Ba lô + đồ cắm trên ba lô: cứng 100% Spine2
RIGID = {"Backpack", "TapeMeasure", "Carrot", "CarrotLeaf"}
n_bp = 0
for v in me.vertices:
    if vmats[v.index] and vmats[v.index] <= RIGID:
        set_weights(v.index, {"Spine2": 1.0}); n_bp += 1
log.append(f"2. ba lô: {n_bp} đỉnh -> Spine2")

# ---------------------------------------------------------------- 3. Đường nối mũ - gốc tai: chỉ theo tai 50% (tai xuyên qua lỗ mũ, bỏ hẳn thì tai tách khỏi mũ)
n_ear = 0
for v in me.vertices:
    if "Body_Tint" not in vmats[v.index]: continue
    w = weights(v)
    moved = 0.0
    for ear in ("Ear_L", "Ear_R"):
        if ear in w: moved += w[ear] * 0.5; w[ear] *= 0.5
    if moved > 0:
        w["Head"] = w.get("Head", 0.0) + moved
        set_weights(v.index, w); n_ear += 1
log.append(f"3. đường nối mũ-tai: {n_ear} đỉnh giảm trọng số tai còn 50%")

# ---------------------------------------------------------------- 4. Vai / nách áo: làm mượt trọng số vùng giáp ranh
TORSO_ARM = {"Spine", "Spine1", "Spine2", "Neck", "LeftShoulder", "RightShoulder", "LeftArm", "RightArm"}
bm = bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table()
# hàn theo vị trí để đi qua các mép tách
key = lambda co: (round(co.x, 5), round(co.y, 5), round(co.z, 5))
groups_by_pos = {}
for v in me.vertices: groups_by_pos.setdefault(key(v.co), []).append(v.index)
nbr = [set() for _ in me.vertices]
for e in bm.edges:
    a, b = e.verts[0].index, e.verts[1].index
    for x in groups_by_pos[key(me.vertices[a].co)]:
        for y in groups_by_pos[key(me.vertices[b].co)]:
            nbr[x].add(y); nbr[y].add(x)
bm.free()
def dom(vi):
    w = weights(me.vertices[vi]); return max(w, key=w.get) if w else None
cloth = [v.index for v in me.vertices if "Body_Tint" in vmats[v.index] and dom(v.index) in TORSO_ARM]
boundary = {vi for vi in cloth if any(dom(n) in TORSO_ARM and dom(n) != dom(vi) and ("Arm" in (dom(n) or "") or "Arm" in (dom(vi) or "") or "Shoulder" in (dom(vi) or "")) for n in nbr[vi])}
region = set(boundary)
for _ in range(2):
    region |= {n for vi in region for n in nbr[vi] if n in set(cloth)}
cur = {vi: weights(me.vertices[vi]) for vi in region}
for _ in range(3):
    nxt = {}
    for vi in region:
        acc = dict(cur[vi])
        cnt = 1
        for n in nbr[vi]:
            w = cur.get(n) or weights(me.vertices[n])
            if not w or not (set(w) & TORSO_ARM): continue
            for k2, x in w.items(): acc[k2] = acc.get(k2, 0.0) + x
            cnt += 1
        acc = {k2: x / cnt for k2, x in acc.items()}
        top = dict(sorted(acc.items(), key=lambda kv: -kv[1])[:4])
        nxt[vi] = top
    cur = nxt
for vi, w in cur.items(): set_weights(vi, w)
log.append(f"4. vai/nách: làm mượt {len(region)} đỉnh áo ({len(boundary)} đỉnh giáp ranh)")

# ---------------------------------------------------------------- 5. Tấm yếm quần liền
belt_pts = [me.vertices[vi].co for p in me.polygons if mats[p.material_index] == "Belt" for vi in p.vertices]
belt_top = max(c.z for c in belt_pts); belt_mid = sum(c.z for c in belt_pts) / len(belt_pts)
center_y = sum(v.co.y for v in me.vertices) / len(me.vertices)
front = lambda c: c.y < center_y    # mặt trước = phía mõm (-Y)
ov = mat_idx("Overalls")
old_bib = [p for p in me.polygons if p.material_index == ov and all(me.vertices[vi].co.z > belt_top and front(me.vertices[vi].co) for vi in p.vertices)]
bib_vs = {vi for p in me.polygons if p.material_index == ov for vi in p.vertices if me.vertices[vi].co.z > belt_top and front(me.vertices[vi].co)}
xs = [me.vertices[vi].co.x for vi in bib_vs]; zs = [me.vertices[vi].co.z for vi in bib_vs]
cx = (min(xs) + max(xs)) / 2; halfw = (max(xs) - min(xs)) / 2 * 0.7
zs_sorted = sorted(zs)
z0, z1 = belt_mid, zs_sorted[int(len(zs_sorted) * 0.9)] + 0.005  # phân vị 90%: bỏ đỉnh dây đeo lên vai (đỉnh hàn chung)
log.append(f"5. yếm cũ: {len(old_bib)} mặt; tấm mới x={cx-halfw:.3f}..{cx+halfw:.3f} z={z0:.3f}..{z1:.3f}")
# BVH các mặt áo + yếm cũ (mặt trước nhất)
bm = bmesh.new(); bm.from_mesh(me)
surf_faces = [f for f in bm.faces if mats[f.material_index] in ("Body_Tint", "Overalls")]
verts = [v.co.copy() for v in bm.verts]
polys = [[v.index for v in f.verts] for f in surf_faces]
bvh = BVHTree.FromPolygons(verts, polys)
NX, NZ, GAP = 12, 10, 0.008
grid = []
for iz in range(NZ):
    row = []
    for ix in range(NX):
        x = cx - halfw + 2 * halfw * ix / (NX - 1); z = z0 + (z1 - z0) * iz / (NZ - 1)
        best = None
        for ox, oz in ((0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)):
            px = x + ox * halfw / (NX - 1); pz = min(z1, max(z0, z + oz * (z1 - z0) / (2 * (NZ - 1))))
            hit = bvh.ray_cast(Vector((px, -2.0, pz)), Vector((0, 1, 0)))
            if hit[0] is not None and (best is None or hit[0].y < best): best = hit[0].y
        if best is None: raise RuntimeError("bib grid off body")
        row.append(Vector((x, best - GAP, z)))
    grid.append(row)
# xoá mặt yếm vỡ cũ
bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.index in {p.index for p in old_bib}], context='FACES_ONLY')
bm.verts.ensure_lookup_table()
newv = [[bm.verts.new(co) for co in row] for row in grid]
for iz in range(NZ - 1):
    for ix in range(NX - 1):
        f = bm.faces.new((newv[iz][ix], newv[iz][ix + 1], newv[iz + 1][ix + 1], newv[iz + 1][ix]))
        f.material_index = ov
        f.normal_update()
        if f.normal.y > 0: f.normal_flip()   # quay ra trước (-Y)
        f.smooth = False
bm.verts.index_update()
new_idx = [v.index for row in newv for v in row]
bm.to_mesh(me); bm.free(); me.update()
# trọng số tấm yếm: copy từ đỉnh áo / quần gần nhất phía trước
src = [v for v in me.vertices if v.index not in set(new_idx) and front(v.co) and z0 - 0.1 < v.co.z < z1 + 0.1 and weights(v)]
for vi in new_idx:
    co = me.vertices[vi].co
    near = min(src, key=lambda s: (s.co - co).length_squared)
    set_weights(vi, weights(near))
# nút kim loại trên yếm ra trước tấm yếm
metal = mat_idx("Metal")
mv = {vi for p in me.polygons if p.material_index == metal for vi in p.vertices}
n_btn = 0
for vi in mv:
    c = me.vertices[vi].co
    if belt_top < c.z < z1 + 0.03 and front(c) and abs(c.x - cx) < halfw + 0.05:
        c.y -= GAP + 0.006; n_btn += 1
log.append(f"5. tấm yếm: {len(new_idx)} đỉnh mới, {n_btn} đỉnh nút đưa ra trước")

# ---------------------------------------------------------------- kiểm tra trọng số
bad = sum(1 for v in me.vertices if abs(sum(g.weight for g in v.groups) - 1.0) > 0.02 or len(v.groups) == 0)
log.append(f"đỉnh có tổng trọng số != 1 hoặc không có xương: {bad}")
for l in log: print("FIX", l)
if SAVE:
    bpy.ops.wm.save_mainfile()
    print("FIX saved", bpy.data.filepath)

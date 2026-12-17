# Cắt rời hàm dưới của đầu ngựa khỏi mõm trên: trước đây hàm nối với mõm bằng các mặt ở 2 bên mép
# -> há miệng (hí, ăn, trúng đòn, chết) thì các mặt đó bị kéo dãn, nhìn như 2 phần miệng dính nhau.
#  1. Phân mặt quanh miệng làm 2 phía: phía hàm (trung bình trọng số Jaw >= 0.5) và phía mõm.
#  2. Tách cạnh ranh giới (split_edges) -> hàm thành mảnh riêng.
#  3. Đỉnh trên mép cắt: phía hàm theo Jaw 100%, phía mõm theo Head 100% (không còn kéo dãn).
#  4. Bịt mép cắt mỗi bên bằng material Mouth (lòng miệng tối) -> há ra thấy lòng miệng, không thấy lỗ.
# Chạy: blender -b HorseHandyman.blend --python split_horse_jaw.py -- [save]
import bpy, bmesh, sys
SAVE = "--" in sys.argv and "save" in sys.argv[sys.argv.index("--") + 1:]

obj = bpy.data.objects["HorseHandyman"]; me = obj.data
mats = [m.name for m in me.materials]
MOUTH = mats.index("Mouth")
vgs = {g.name: g.index for g in obj.vertex_groups}
JAW, HEAD = vgs["Jaw"], vgs["Head"]

def wj(v):
    return next((g.weight for g in v.groups if g.group == JAW), 0.0)

bm = bmesh.new(); bm.from_mesh(me)
bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table()
deform = bm.verts.layers.deform.active
jw = [wj(v) for v in me.vertices]

# 1. Phía của từng mặt có dính tới xương hàm
side = {}
for f in bm.faces:
    ws = [jw[v.index] for v in f.verts]
    if max(ws) <= 0.0: continue
    side[f.index] = sum(ws) / len(ws) >= 0.5
jaw_faces = {i for i, s in side.items() if s}
print("SPLIT mặt quanh hàm:", len(side), "| phía hàm:", len(jaw_faces))

# 2. Cạnh ranh giới: 1 mặt phía hàm, 1 mặt phía mõm (mặt không dính hàm tính là phía mõm)
def is_jaw(f): return f.index in jaw_faces
border = [e for e in bm.edges if len(e.link_faces) == 2 and is_jaw(e.link_faces[0]) != is_jaw(e.link_faces[1])]
print("SPLIT cạnh ranh giới:", len(border))
jaw_face_refs = [f for f in bm.faces if is_jaw(f)]
head_side_refs = [f for f in bm.faces if f.index in side and not is_jaw(f)]   # mặt quanh miệng phía mõm
key = lambda co: (round(co.x, 6), round(co.y, 6), round(co.z, 6))
cut_pos = {key(v.co) for e in border for v in e.verts}   # chỉ đường cắt mới, không đụng mép hở sẵn có (cổ tay áo, mép mũ...)
bmesh.ops.split_edges(bm, edges=border)
bm.verts.ensure_lookup_table()

# 3. Trọng số đỉnh trên mép cắt (đỉnh có cạnh biên mới)
cut_verts = {v for v in bm.verts if key(v.co) in cut_pos}
jaw_set = set(jaw_face_refs)
n_j = n_h = 0
for v in cut_verts:
    on_jaw = any(f in jaw_set for f in v.link_faces)
    on_head = any(f not in jaw_set for f in v.link_faces)
    if on_jaw and on_head: continue  # không nên xảy ra sau khi tách
    d = v[deform]
    d.clear()
    if on_jaw: d[JAW] = 1.0; n_j += 1
    else: d[HEAD] = 1.0; n_h += 1
print("SPLIT đỉnh mép cắt: theo Jaw", n_j, "| theo Head", n_h)

# 3b. Toàn bộ đỉnh của các mặt quanh miệng theo hẳn xương phía mình (hàm cứng, mõm cứng) -> không còn mảnh mỏng bị kéo
n_rigid = 0
for faces, bone in ((jaw_face_refs, JAW), (head_side_refs, HEAD)):
    for f in faces:
        for v in f.verts:
            if v in cut_verts: continue
            if bone == JAW and any(g not in jaw_set for g in v.link_faces): continue   # đỉnh dùng chung với mặt đầu bên ngoài: giữ nguyên
            if bone == HEAD and any(g in jaw_set for g in v.link_faces): continue
            d = v[deform]
            if len(d) == 1 and bone in d and d[bone] >= 0.999: continue
            d.clear(); d[bone] = 1.0; n_rigid += 1
print("SPLIT đỉnh quanh miệng gán cứng:", n_rigid)

# 4. Bịt mép cắt (chỉ các lỗ mới tạo ra, mỗi bên 1 lần)
new_border = [e for e in bm.edges if e.is_boundary and all(v in cut_verts for v in e.verts)]
before = len(bm.faces)
res = bmesh.ops.holes_fill(bm, edges=new_border, sides=0)
for f in res["faces"]:
    f.material_index = MOUTH
    f.smooth = False
bmesh.ops.recalc_face_normals(bm, faces=res["faces"])
print("SPLIT mặt bịt mép cắt:", len(res["faces"]))

bm.to_mesh(me); bm.free(); me.update()
bad = sum(1 for v in me.vertices if not v.groups or abs(sum(g.weight for g in v.groups) - 1) > 0.02)
print("SPLIT verts", len(me.vertices), "faces", len(me.polygons), "| đỉnh trọng số lỗi:", bad)
if SAVE: bpy.ops.wm.save_mainfile(); print("SPLIT saved")

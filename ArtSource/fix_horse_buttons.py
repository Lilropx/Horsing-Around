# Sửa phụ cho fix_horse_handyman.py (bước 5): khi đưa nút kim loại ra trước tấm yếm, các đỉnh hàn chung với áo cũng bị kéo theo
# -> lòi mảng áo quanh nút. Trả các đỉnh dùng chung (Metal + vật liệu khác) về chỗ cũ; chỉ đỉnh riêng của nút ở phía trước.
import bpy, sys
SAVE = "--" in sys.argv and "save" in sys.argv[sys.argv.index("--") + 1:]
obj = bpy.data.objects["HorseHandyman"]; me = obj.data; mats = [m.name for m in me.materials]
vm = [set() for _ in me.vertices]
for p in me.polygons:
    for vi in p.vertices: vm[vi].add(mats[p.material_index])
belt_top = max(me.vertices[vi].co.z for p in me.polygons if mats[p.material_index] == "Belt" for vi in p.vertices)
center_y = sum(v.co.y for v in me.vertices) / len(me.vertices)
SHIFT = 0.008 + 0.006           # = GAP + 0.006 trong fix_horse_handyman.py
cx, halfw, z1 = 0.0, 0.145, 1.069  # khung tấm yếm (log của fix_horse_handyman.py)
n = 0
for v in me.vertices:
    c = v.co
    if "Metal" in vm[v.index] and len(vm[v.index]) > 1 and belt_top < c.z < z1 + 0.03 and c.y < center_y and abs(c.x - cx) < halfw + 0.05:
        c.y += SHIFT; n += 1
me.update()
print("BTN trả về", n, "đỉnh dùng chung nút/áo")
if SAVE: bpy.ops.wm.save_mainfile(); print("BTN saved")

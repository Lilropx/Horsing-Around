# Hoàn tác 2 thay đổi sai của fix_horse_handyman.py / fix_horse_anim_clipping.py (há miệng khi hí là thiết kế, không phải lỗi):
#  - trọng số mõm / hàm (bước 1 "jaw") -> lấy lại đúng trọng số gốc từ bản sao lưu (khớp đỉnh theo vị trí)
#  - action Emote_Neigh (đã bị ngẩng đầu thêm) -> thay bằng action gốc từ bản sao lưu
# Chạy: blender -b HorseHandyman.blend --python restore_horse_jaw.py -- <backup.blend> [save]
import bpy, sys
args = sys.argv[sys.argv.index("--") + 1:]
backup, SAVE = args[0], "save" in args

obj = bpy.data.objects["HorseHandyman"]; me = obj.data; mats = [m.name for m in me.materials]
with bpy.data.libraries.load(backup, link=False) as (src, dst):
    dst.objects = ["HorseHandyman"]
    dst.actions = ["Emote_Neigh"]
old = dst.objects[0]; old_me = old.data
key = lambda co: (round(co.x, 5), round(co.y, 5), round(co.z, 5))
old_by_pos = {key(v.co): v for v in old_me.vertices}

vm = [set() for _ in me.vertices]
for p in me.polygons:
    for vi in p.vertices: vm[vi].add(mats[p.material_index])
JAW_MATS = {"HorseMuzzle", "HorseHead", "Mouth"}
n = 0
for v in me.vertices:
    if not (vm[v.index] & JAW_MATS) or (vm[v.index] & {"Teeth", "EyeWhite", "EyePupil", "Body_Tint"}): continue
    ov = old_by_pos.get(key(v.co))
    if ov is None: continue
    old_w = {old.vertex_groups[g.group].name: g.weight for g in ov.groups}
    cur_w = {obj.vertex_groups[g.group].name: g.weight for g in v.groups}
    if old_w == cur_w: continue
    for g in list(v.groups): obj.vertex_groups[g.group].remove([v.index])
    for name, w in old_w.items(): obj.vertex_groups[name].add([v.index], w, 'REPLACE')
    n += 1
print("RESTORE trọng số mõm/hàm gốc:", n, "đỉnh")

# Action Emote_Neigh gốc
new_act = dst.actions[0]
cur = bpy.data.actions.get("Emote_Neigh")
if cur is not None and cur != new_act: bpy.data.actions.remove(cur)
new_act.name = "Emote_Neigh"
new_act.use_fake_user = True
print("RESTORE action:", new_act.name, "frames", tuple(new_act.frame_range))

bpy.data.objects.remove(old); bpy.data.meshes.remove(old_me)
if SAVE: bpy.ops.wm.save_mainfile(); print("RESTORE saved")

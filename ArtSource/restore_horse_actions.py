# Thay các action bằng bản gốc từ file sao lưu (hoàn tác fix_horse_anim_clipping.py theo yêu cầu).
# Chạy: blender -b HorseHandyman.blend --python restore_horse_actions.py -- <backup.blend> <Action1,Action2,...> [save]
import bpy, sys
args = sys.argv[sys.argv.index("--") + 1:]
backup, names, SAVE = args[0], args[1].split(","), "save" in args
with bpy.data.libraries.load(backup, link=False) as (src, dst):
    missing = [n for n in names if n not in src.actions]
    dst.actions = [n for n in names if n in src.actions]
for n in missing: print("RESTORE thiếu trong bản sao lưu:", n)
for act in dst.actions:
    want = act.name.split(".")[0]
    cur = bpy.data.actions.get(want)
    if cur is not None and cur != act: bpy.data.actions.remove(cur)
    act.name = want
    act.use_fake_user = True
    print("RESTORE action gốc:", act.name, tuple(act.frame_range))
if SAVE: bpy.ops.wm.save_mainfile(); print("RESTORE saved")

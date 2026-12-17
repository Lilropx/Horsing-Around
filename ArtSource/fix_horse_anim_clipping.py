# Sửa animation người chơi: tay xuyên vào mõm ngựa dài (Hammer, Eat, Emote_Neigh, Pickup, Scared_Idle, Interact).
# Ở khung tay chạm mõm, xoay thêm xương Head (ngẩng / ngoảnh) góc nhỏ nhất để mõm cách găng tay đủ xa, chuyển mượt +-5 khung.
# Chạy: blender -b HorseHandyman.blend --python fix_horse_anim_clipping.py -- [save]
import bpy, sys, math
from mathutils import Quaternion, Vector, Matrix
from mathutils.kdtree import KDTree

SAVE = "--" in sys.argv and "save" in sys.argv[sys.argv.index("--") + 1:]
TARGETS = {"Hammer": 0.06, "Emote_Neigh": 0.06, "Pickup": 0.06, "Scared_Idle": 0.06, "Interact": 0.06, "Eat": 0.03}
RAMP = 5

obj = bpy.data.objects["HorseHandyman"]; rig = bpy.data.objects["HorseHandyman_Rig"]; me = obj.data
mats = [m.name for m in me.materials]
vm = [set() for _ in me.vertices]
for p in me.polygons:
    for vi in p.vertices: vm[vi].add(mats[p.material_index])
muzzle = [v.index for v in me.vertices if vm[v.index] & {"HorseMuzzle", "Teeth", "Mouth"} or ("HorseHead" in vm[v.index] and v.co.y < -0.3)]
hands = [v.index for v in me.vertices if vm[v.index] == {"Gloves"}]
sc = bpy.context.scene
if not rig.animation_data: rig.animation_data_create()

def curves(act):
    fcs = getattr(act, "fcurves", None)
    if fcs is None or len(fcs) == 0:
        fcs = [fc for layer in act.layers for strip in layer.strips for cb in strip.channelbags for fc in cb.fcurves]
    return [fc for fc in fcs if fc.data_path == 'pose.bones["Head"].rotation_quaternion']

def sample(f):
    sc.frame_set(f)
    dg = bpy.context.evaluated_depsgraph_get()
    ev = obj.evaluated_get(dg); m = ev.to_mesh(); mw = obj.matrix_world
    mz = [mw @ m.vertices[i].co for i in muzzle]; hd = [mw @ m.vertices[i].co for i in hands]
    ev.to_mesh_clear()
    head_w = rig.matrix_world @ rig.pose.bones["Head"].matrix
    return mz, hd, head_w

def min_dist(points, kd): return min(kd.find(p)[2] for p in points)

CANDS = [(ax, sg * math.radians(a)) for a in (8, 14, 20, 26, 32, 40) for ax in ("X", "Z") for sg in (-1, 1)]

for name, clear in TARGETS.items():
    act = bpy.data.actions[name]
    rig.animation_data.action = act
    if hasattr(rig.animation_data, "action_slot") and act.slots: rig.animation_data.action_slot = act.slots[0]
    f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
    # Khung chạm + dữ liệu để thử từng hướng xoay cố định
    frames = {}
    for f in range(f0, f1 + 1):
        mz, hd, H = sample(f)
        kd = KDTree(len(hd)); [kd.insert(p, n) for n, p in enumerate(hd)]; kd.balance()
        if min_dist(mz, kd) < clear: frames[f] = (mz, kd, H)
    need = frames
    if not frames:
        print(f"ANIM {name}: không chạm"); continue
    best_opt = None
    for ax in (Vector((1, 0, 0)), Vector((0, 0, 1)), Vector((1, 0, 1)).normalized(), Vector((1, 0, -1)).normalized()):
        for sg in (-1, 1):
            per_try = {}
            for f, (mz, kd, H) in frames.items():
                Hi = H.inverted(); got = None
                for a in range(6, 52, 4):
                    R = Matrix.Rotation(sg * math.radians(a), 4, ax)
                    if min_dist([H @ R @ Hi @ p for p in mz], kd) >= clear: got = math.radians(a); break
                if got is None: per_try = None; break
                per_try[f] = got
            if per_try is not None and (best_opt is None or max(per_try.values()) < max(best_opt[2].values())):
                best_opt = (ax, sg > 0, per_try)
    if best_opt is None:
        print(f"ANIM {name}: không hướng nào gỡ được hết, bỏ qua"); continue
    ax, pos, per = best_opt
    env = {}
    for f in range(f0, f1 + 1):
        v = 0.0
        for k, a in per.items():
            t = 1.0 - min(1.0, abs(f - k) / (RAMP + 1))
            v = max(v, a * (t * t * (3 - 2 * t)))
        env[f] = v * (1 if pos else -1)
    fcs = sorted(curves(act), key=lambda fc: fc.array_index)
    axis = ax  # trục xoay (hệ xương Head): X = ngẩng/cúi, Z = ngoảnh, chéo = cả hai
    for f in range(f0, f1 + 1):
        if abs(env[f]) < 1e-4: continue
        q = Quaternion([fc.evaluate(f) for fc in fcs])
        q2 = q @ Quaternion(axis, env[f])
        for fc in fcs:
            for kp in fc.keyframe_points:
                if abs(kp.co.x - f) < 0.01:
                    kp.co.y = q2[fc.array_index]; kp.handle_left.y = kp.co.y; kp.handle_right.y = kp.co.y
    for fc in fcs: fc.update()
    # kiểm tra lại
    worst = 9.0
    for f in range(f0, f1 + 1):
        mz, hd, H = sample(f)
        kd = KDTree(len(hd)); [kd.insert(p, n) for n, p in enumerate(hd)]; kd.balance()
        worst = min(worst, min_dist(mz, kd))
    print(f"ANIM {name}: {len(need)} khung chạm -> xoay đầu quanh {tuple(round(c, 2) for c in ax)} tối đa {math.degrees(max(per.values())):.0f} độ; mõm-tay nhỏ nhất sau sửa {worst:.3f}")


# ---------------------------------------------------------------- Hammer: đầu cúi gằm theo cú đập -> mõm chúi vào 2 tay cầm búa.
# Xoay thêm không đủ (cần > 50 độ). Giảm bớt độ cúi của Neck + Head (kéo dần về tư thế đứng) ở các khung chạm.
def bone_curves(act, bone):
    fcs = getattr(act, "fcurves", None)
    if fcs is None or len(fcs) == 0:
        fcs = [fc for layer in act.layers for strip in layer.strips for cb in strip.channelbags for fc in cb.fcurves]
    return sorted([fc for fc in fcs if fc.data_path == f'pose.bones["{bone}"].rotation_quaternion'], key=lambda fc: fc.array_index)

def hammer_fix(clear=0.06):
    act = bpy.data.actions["Hammer"]
    rig.animation_data.action = act
    if hasattr(rig.animation_data, "action_slot") and act.slots: rig.animation_data.action_slot = act.slots[0]
    f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
    hits = []
    for f in range(f0, f1 + 1):
        mz, hd, H = sample(f)
        kd = KDTree(len(hd)); [kd.insert(p, n) for n, p in enumerate(hd)]; kd.balance()
        if min_dist(mz, kd) < clear: hits.append(f)
    if not hits:
        print("ANIM Hammer (giảm cúi): không chạm"); return
    bones = ("Neck", "Head", "Spine2")
    orig = {b: {f: Quaternion([fc.evaluate(f) for fc in bone_curves(act, b)]) for f in range(f0, f1 + 1)} for b in bones}
    def env(f):
        v = 0.0
        for k in hits:
            t = 1.0 - min(1.0, abs(f - k) / (RAMP + 1)); v = max(v, t * t * (3 - 2 * t))
        return v
    def apply(k):
        for b in bones:
            fcs = bone_curves(act, b)
            for f in range(f0, f1 + 1):
                q = orig[b][f].slerp(Quaternion(), k * env(f) * (0.6 if b == "Spine2" else 1.0))
                for fc in fcs:
                    for kp in fc.keyframe_points:
                        if abs(kp.co.x - f) < 0.01: kp.co.y = q[fc.array_index]; kp.handle_left.y = kp.co.y; kp.handle_right.y = kp.co.y
            for fc in fcs: fc.update()
    worst = 0
    for k in (0.2, 0.4, 0.6, 0.8, 1.0):
        apply(k)
        worst = 9.0
        for f in range(f0, f1 + 1):
            mz, hd, H = sample(f)
            kd = KDTree(len(hd)); [kd.insert(p, n) for n, p in enumerate(hd)]; kd.balance()
            worst = min(worst, min_dist(mz, kd))
        if worst >= clear: break
    print(f"ANIM Hammer (giảm cúi): {len(hits)} khung chạm -> kéo Neck/Head về tư thế đứng {int(k*100)}%; mõm-tay nhỏ nhất sau sửa {worst:.3f}")

# hammer_fix() - không đủ: tay búa đưa ra giữa mặt kể cả khi đầu thẳng -> dang vai tay búa (bên dưới)
# ---------------------------------------------------------------- Hammer: tay cầm búa đưa ra ngay trước cằm / vung ngang qua mõm.
# Dang vai tay búa ra ngoài (góc nhỏ nhất đủ cho tay đi lệch sang bên mõm), chuyển mượt +-5 khung.
def arm_fix(name="Hammer", clear=0.05):
    act = bpy.data.actions[name]
    rig.animation_data.action = act
    if hasattr(rig.animation_data, "action_slot") and act.slots: rig.animation_data.action_slot = act.slots[0]
    f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
    # tay nào chạm: so với vị trí xương RightHand / LeftHand
    sc.frame_set(f0)
    side_of = lambda b: (rig.matrix_world @ rig.pose.bones[b].head).x
    def hand_ids(side): return [i for i in hands if (me.vertices[i].co.x > 0) == (side > 0)]
    def measure(ids):
        out = {}
        for f in range(f0, f1 + 1):
            sc.frame_set(f); dg = bpy.context.evaluated_depsgraph_get(); ev = obj.evaluated_get(dg); m = ev.to_mesh()
            kd = KDTree(len(ids)); [kd.insert(m.vertices[i].co, n) for n, i in enumerate(ids)]; kd.balance()
            out[f] = min(kd.find(m.vertices[i].co)[2] for i in muzzle); ev.to_mesh_clear()
        return out
    for arm, handb in (("RightArm", "RightHand"), ("LeftArm", "LeftHand")):
        ids = hand_ids(side_of(handb))
        base = measure(ids)
        hits = [f for f, d in base.items() if d < clear]
        if not hits: continue
        fcs = bone_curves(act, arm)
        orig = {f: Quaternion([fc.evaluate(f) for fc in fcs]) for f in range(f0, f1 + 1)}
        def env(f):
            v = 0.0
            for k in hits:
                t = 1.0 - min(1.0, abs(f - k) / (RAMP + 1)); v = max(v, t * t * (3 - 2 * t))
            return v
        def apply(axis, ang):
            for f in range(f0, f1 + 1):
                q = orig[f] @ Quaternion(axis, ang * env(f))
                for fc in fcs:
                    for kp in fc.keyframe_points:
                        if abs(kp.co.x - f) < 0.01: kp.co.y = q[fc.array_index]; kp.handle_left.y = kp.co.y; kp.handle_right.y = kp.co.y
            for fc in fcs: fc.update()
        done = None
        for a in range(5, 45, 5):
            for axis in (Vector((0, 0, 1)), Vector((1, 0, 0))):
                for sg in (1, -1):
                    apply(axis, sg * math.radians(a))
                    worst = min(measure(ids).values())
                    if worst >= clear: done = (axis, sg * a, worst); break
                if done: break
            if done: break
        if not done:
            apply(Vector((0, 0, 1)), 0.0); print(f"ANIM {name}: {arm} không gỡ được trong 40 độ"); continue
        print(f"ANIM {name}: tay {handb} chạm {len(hits)} khung -> dang {arm} {done[1]} độ quanh {tuple(done[0])}; mõm-tay nhỏ nhất sau sửa {done[2]:.3f}")

arm_fix()
rig.animation_data.action = None
if SAVE:
    bpy.ops.wm.save_mainfile(); print("ANIM saved (all)")

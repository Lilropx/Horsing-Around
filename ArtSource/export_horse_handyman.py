# Xuất 2 FBX của nhân vật người chơi từ HorseHandyman.blend (thiết lập khớp bản cũ: không leaf bone, trục mặc định,
# take tên "HorseHandyman_Rig|<Action>" để Unity giữ nguyên cắt clip trong .meta)
import bpy, os
d = os.path.dirname(bpy.data.filepath)
rig = bpy.data.objects["HorseHandyman_Rig"]; body = bpy.data.objects["HorseHandyman"]
bpy.ops.object.mode_set(mode='OBJECT') if bpy.context.object and bpy.context.object.mode != 'OBJECT' else None
for o in bpy.context.view_layer.objects: o.select_set(False)
rig.select_set(True); body.select_set(True); bpy.context.view_layer.objects.active = rig
if rig.animation_data: rig.animation_data.action = None
common = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False, mesh_smooth_type='FACE',
              apply_scale_options='FBX_SCALE_NONE', axis_forward='-Z', axis_up='Y', use_armature_deform_only=False)
bpy.ops.export_scene.fbx(filepath=os.path.join(d, "HorseHandyman.fbx"), bake_anim=False, **common)
bpy.ops.export_scene.fbx(filepath=os.path.join(d, "HorseHandyman_Animated.fbx"), bake_anim=True, bake_anim_use_all_actions=True,
                         bake_anim_use_nla_strips=False, bake_anim_use_all_bones=True, bake_anim_force_startend_keying=True,
                         bake_anim_step=1.0, bake_anim_simplify_factor=1.0, **common)
print("EXPORTED", os.path.getsize(os.path.join(d, "HorseHandyman.fbx")), os.path.getsize(os.path.join(d, "HorseHandyman_Animated.fbx")))

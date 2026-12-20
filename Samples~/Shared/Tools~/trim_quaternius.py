# Builds Quaternius_Mannequin.fbx (the samples' trimmed character) from the Quaternius Universal Animation Library packs (CC0).
# Run: blender -b --factory-startup --python trim_quaternius.py -- <folder with UAL1/UAL2 Standard (+_RM) fbx> <output.fbx>
# Clips: in-place ones from UAL1_Standard, root-motion ones from the _RM files. The import settings (clip list, loops,
# root motion node) live in the fbx.meta; a new clip needs an entry there too.

import bpy, sys, json, os
args = sys.argv[sys.argv.index('--')+1:]
q, out = args[0], args[1]
bpy.ops.wm.read_factory_settings(use_empty=True)

def load(file, wanted):
    before_obj = set(bpy.data.objects); before_act = set(bpy.data.actions)
    bpy.ops.import_scene.fbx(filepath=os.path.join(q, file))
    new_objs = [o for o in bpy.data.objects if o not in before_obj]
    got = {}
    for a in bpy.data.actions:
        if a in before_act: continue
        clip = a.name.split('|')[-1].split('.')[0]
        if clip in wanted: got[clip] = a
        else: bpy.data.actions.remove(a)
    return new_objs, got

in_place = ["Idle_Loop","Walk_Loop","Jog_Fwd_Loop","Sprint_Loop","Crouch_Idle_Loop","Crouch_Fwd_Loop","Interact","PickUp_Table",
            "Punch_Jab","Punch_Cross","Hit_Chest","Death01","Sword_Idle","Pistol_Idle_Loop","Pistol_Aim_Down","Pistol_Aim_Neutral",
            "Pistol_Aim_Up","Pistol_Shoot"]
keep_objs, actions = load("UAL1_Standard.fbx", in_place)
extra = []
for file, wanted in [("UAL1_Standard_RM.fbx", ["Roll"]), ("UAL2_Standard_RM.fbx", ["Sword_Dash", "ClimbUp_1m"])]:
    objs, got = load(file, wanted)
    extra += objs
    actions.update(got)
for o in extra:
    bpy.data.objects.remove(o, do_unlink=True)
for m in [m for m in bpy.data.meshes if m.users == 0]: bpy.data.meshes.remove(m)
for a in [a for a in bpy.data.armatures if a.users == 0]: bpy.data.armatures.remove(a)

arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
arm.animation_data_create()
# Every action gets bound to the kept armature, named plainly; the exporter writes them as Armature|<name>.
for clip, a in sorted(actions.items()):
    a.name = clip
    a.use_fake_user = True
    if hasattr(a, "slots") and len(a.slots):
        arm.animation_data.action = a
        arm.animation_data.action_slot = a.slots[0]
arm.animation_data.action = None
# The exporter writes the bones' current pose as the model's default pose (Unity's avatar reference): back to rest.
for pb in arm.pose.bones:
    pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.scale = (1, 1, 1)
bpy.context.view_layer.update()
# Unity reads the model's default pose (the avatar's reference) from the file's first take, and takes are written in name
# order: a one-frame rest take named to sort first, as the source packs do (the importer doesn't list it as a clip).
for pb in arm.pose.bones:
    pb.rotation_mode = 'QUATERNION'
    for path in ("location", "rotation_quaternion", "scale"):
        pb.keyframe_insert(data_path=path, frame=0)
arm.animation_data.action.name = "A_TPose"
arm.animation_data.action.use_fake_user = True

bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=out, use_selection=False, object_types={'ARMATURE','MESH'}, add_leaf_bones=False,
    bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True,
    apply_scale_options='FBX_SCALE_ALL', path_mode='STRIP', embed_textures=False,
    # Blender's own axes (Z up), as the source packs are written: no compensating rotation on the Armature node, which
    # would turn Unity's root motion node (Armature/root) and with it the whole character.
    axis_forward='-Y', axis_up='Z')
print("RESULT" + json.dumps({"actions": sorted(actions), "objects": [o.name for o in bpy.data.objects], "size": os.path.getsize(out)}))

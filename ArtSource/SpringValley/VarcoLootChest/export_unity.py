"""Export Y-up local pivots, without FBX's nested bake-transform offsets."""
import bpy
import math
from mathutils import Matrix

collection = bpy.data.collections['SV_Chest_Optimized']
root = bpy.data.objects['SV_VARCO_LootChest']
output = r'C:/Users/mbc/Desktop/NC_AI/DogLife/Assets/Art/SpringValley/Props/VarcoLootChest/SV_VARCO_LootChest.fbx'
convert = Matrix.Rotation(-math.pi/2, 4, 'X')
restore = convert.inverted()
bpy.ops.object.select_all(action='DESELECT')
for ob in collection.objects:
    ob.hide_set(False)
    ob.hide_render = False
    ob.select_set(True)
    if ob.type == 'MESH':
        ob.data.transform(convert)
    if ob != root:
        ob.location = convert @ ob.location
root.rotation_euler.x = math.pi/2
bpy.context.view_layer.objects.active = root
bpy.context.view_layer.update()
try:
    bpy.ops.export_scene.fbx(filepath=output, use_selection=True, object_types={'EMPTY', 'MESH'},
        global_scale=1.0, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
        bake_space_transform=False, mesh_smooth_type='FACE', use_tspace=True,
        bake_anim=False, path_mode='STRIP', add_leaf_bones=False)
finally:
    root.rotation_euler.x = 0
    for ob in collection.objects:
        if ob.type == 'MESH':
            ob.data.transform(restore)
            lower = not ob.name.endswith('LOD0')
            ob.hide_set(lower)
            ob.hide_render = lower
        if ob != root:
            ob.location = restore @ ob.location
bpy.context.view_layer.update()
bpy.ops.wm.save_as_mainfile(filepath=bpy.data.filepath)
print('Exported Y-up hierarchy:', output)

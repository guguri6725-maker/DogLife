"""Render the finished baked model and an exploded view, then restore the editable chest."""
import bpy
import os
from mathutils import Vector

OUT=r'C:\Users\mbc\Desktop\NC_AI\DogLife\ArtSource\SpringValley\LootChest'
s=bpy.context.scene
s.frame_set(1)
model=bpy.data.collections['CHEST | Export Parts']
root=bpy.data.objects['SV_LootChest']
root['size_m']='1.37 W including handles x 0.857 D x 0.768 H; wooden body is 1.2 m wide'
root['parts_count']=10
root['preview_frames']='1 closed; 20 latch released; 52-75 open; 100 closed'
root['textures']='UV atlas / 2K base color and tangent normal / 1K metallic and roughness'
readme=bpy.data.texts.get('ABOUT_SV_LootChest') or bpy.data.texts.new('ABOUT_SV_LootChest')
readme.clear()
readme.write('SPRINGVALLEY LOOT CHEST\n\n10 separate meshes. Body stays fixed. LidPivot rotates around local X, 0 to -108 degrees. LatchPivot releases first. Left and right handles have their own upper pivots.\n\nTimeline: frame 1 CLOSED / 20 UNLATCHED / 52-75 OPEN / 100 CLOSED.\n\nBaked atlas keeps grain attached to the animated pieces. Original procedural materials are retained as fake-user materials for editing. Each mesh stores its original material names and source_material_index face attribute.\n\nThe STUDIO collection and the original Scene are excluded from FBX/GLB export. FBX and GLB use metres and preserve the separated hierarchy. No gameplay scripts or loot behavior are included.\n')
bpy.ops.object.select_all(action='DESELECT')
for ob in model.objects: ob.select_set(True)
bpy.context.view_layer.objects.active=root
# Include both moving parts in the GLB animation export.
bpy.ops.export_scene.gltf(filepath=os.path.join(OUT,'SV_LootChest_Parts.glb'),export_format='GLB',use_selection=True,export_animations=True,export_animation_mode='SCENE',export_yup=True)
s.cycles.samples=48

def aim(cam,target):
    cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler()

def render_previews():
    cam=s.camera
    original_cam=(cam.location.copy(),cam.rotation_euler.copy(),cam.data.lens)
    transforms={o.name:o.matrix_basis.copy() for o in model.objects}
    try:
        s['final_preview_job']='closed'
        s.frame_set(1)
        s.render.filepath=os.path.join(OUT,'LootChest_Closed.png')
        bpy.ops.render.render(write_still=True)
        s['final_preview_job']='open'
        s.frame_set(60)
        cam.location=(1.95,-2.9,2.00)
        aim(cam,(0,0.12,0.65))
        cam.data.lens=53
        s.render.filepath=os.path.join(OUT,'LootChest_Open.png')
        bpy.ops.render.render(write_still=True)
        s['final_preview_job']='exploded'
        s.frame_set(1)
        # Offsets are only for this illustration; the source is saved fully assembled.
        bpy.data.objects['LidPivot'].location.z+=0.37
        bpy.data.objects['LidPivot'].location.y+=0.06
        bpy.data.objects['LatchPivot'].location.y-=0.23
        bpy.data.objects['Front_LockPlate'].location.y-=0.23
        bpy.data.objects['Handle_L_Pivot'].location.x-=0.19
        bpy.data.objects['Handle_R_Pivot'].location.x+=0.19
        cam.location=(2.05,-3.4,2.0)
        aim(cam,(0,0,0.60))
        cam.data.lens=53
        s.render.filepath=os.path.join(OUT,'LootChest_Parts.png')
        bpy.ops.render.render(write_still=True)
        s['final_preview_job']='complete'
    except Exception as e:
        s['final_preview_job']='error '+repr(e)
    finally:
        for name,matrix in transforms.items(): bpy.data.objects[name].matrix_basis=matrix
        cam.location,cam.rotation_euler,cam.data.lens=original_cam
        s.frame_set(1)
        s.render.filepath=os.path.join(OUT,'LootChest_Closed.png')
        bpy.ops.object.select_all(action='DESELECT')
        root.select_set(True)
        bpy.context.view_layer.objects.active=root
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT,'SV_LootChest_Parts.blend'))
    return None

bpy.app.timers.register(render_previews,first_interval=0.5)
print('Final closed, opened and exploded renders scheduled')

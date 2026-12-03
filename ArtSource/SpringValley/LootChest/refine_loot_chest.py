"""Refine grain, correct pivots and prepare packed UVs without changing other Blender scenes."""
import bpy
import bmesh
import os
from mathutils import Vector

OUT = r'C:\Users\mbc\Desktop\NC_AI\DogLife\ArtSource\SpringValley\LootChest'
s=bpy.context.scene
s.frame_set(1)
for name,point in [('LidPivot',(0,0.386,0.550)),('LatchPivot',(0,-0.423,0.546)),('Handle_L_Pivot',(-0.639,0,0.372)),('Handle_R_Pivot',(0.639,0,0.372))]:
    ob=bpy.data.objects[name]
    children=[(c,c.matrix_world.copy()) for c in ob.children]
    mw=ob.matrix_world.copy()
    mw.translation=point
    ob.matrix_world=mw
    bpy.context.view_layer.update()
    for child,world in children:
        child.matrix_world=world
    bpy.context.view_layer.update()

for name in ['SV_Chest_Walnut_Long','SV_Chest_Walnut_End']:
    mat=bpy.data.materials[name]
    nodes=mat.node_tree.nodes
    links=mat.node_tree.links
    tex=next(n for n in nodes if n.type=='TEX_COORD')
    mapping=next(n for n in nodes if n.type=='VECT_MATH')
    # Low-frequency distortion bends the fibers, avoiding perfect laminated stripes.
    warp=nodes.new('ShaderNodeTexNoise')
    warp.label='Natural grain direction variation'
    warp.inputs['Scale'].default_value=5.5
    warp.inputs['Detail'].default_value=3.0
    links.new(tex.outputs['Object'],warp.inputs['Vector'])
    center=nodes.new('ShaderNodeVectorMath')
    center.operation='SUBTRACT'
    center.inputs[1].default_value=(0.5,0.5,0.5)
    links.new(warp.outputs['Color'],center.inputs[0])
    amount=nodes.new('ShaderNodeVectorMath')
    amount.operation='MULTIPLY'
    amount.inputs[1].default_value=(0.018,0.065,0.052) if name.endswith('Long') else (0.065,0.018,0.052)
    links.new(center.outputs[0],amount.inputs[0])
    add=nodes.new('ShaderNodeVectorMath')
    add.operation='ADD'
    links.new(tex.outputs['Object'],add.inputs[0])
    links.new(amount.outputs[0],add.inputs[1])
    links.new(add.outputs[0],mapping.inputs[0])
    ramp=next(n for n in nodes if n.type=='VALTORGB')
    for e in ramp.color_ramp.elements:
        e.color=tuple(c*0.57 for c in e.color[:3])+(1,)
    bump=next(n for n in nodes if n.type=='BUMP')
    bump.inputs['Strength'].default_value=0.44
    bump.inputs['Distance'].default_value=0.0035

parts=[o for o in bpy.data.collections['CHEST | Export Parts'].objects if o.type=='MESH']
for ob in parts:
    bm=bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(ob.data)
    bm.free()

# Pack all functional pieces into one atlas so the exported mesh uses a small material set.
bpy.ops.object.select_all(action='DESELECT')
for ob in parts:
    ob.select_set(True)
    bpy.context.view_layer.objects.active=ob
    if not ob.data.uv_layers:
        ob.data.uv_layers.new(name='Chest_AtlasUV')
    ob.data.uv_layers.active.name='Chest_AtlasUV'
bpy.context.view_layer.objects.active=parts[0]
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=1.151917, island_margin=0.006)
bpy.ops.object.mode_set(mode='OBJECT')
s['chest_build_state']='refined and unwrapped'
s.cycles.samples=32
s.render.filepath=os.path.join(OUT,'LootChest_Closed.png')
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT,'SV_LootChest_Parts.blend'))
print('Refined walnut and prepared atlas UVs for',len(parts),'separate meshes')

def previews():
    try:
        s['preview_job']='refined closed render'
        s.frame_set(1)
        s.render.filepath=os.path.join(OUT,'LootChest_Closed.png')
        bpy.ops.render.render(write_still=True)
        s['preview_job']='open render'
        s.frame_set(60)
        cam=s.camera
        oldloc=cam.location.copy()
        oldrot=cam.rotation_euler.copy()
        oldlens=cam.data.lens
        cam.location=(1.95,-2.9,2.00)
        cam.rotation_euler=(Vector((0,0.12,0.65))-cam.location).to_track_quat('-Z','Y').to_euler()
        cam.data.lens=53
        s.render.filepath=os.path.join(OUT,'LootChest_Open.png')
        bpy.ops.render.render(write_still=True)
        cam.location=oldloc
        cam.rotation_euler=oldrot
        cam.data.lens=oldlens
        s.frame_set(1)
        s['preview_job']='refined previews done'
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT,'SV_LootChest_Parts.blend'))
    except Exception as e:
        s['preview_job']='error '+str(e)
    return None
bpy.app.timers.register(previews,first_interval=0.5)
print('Closed/open preview renders scheduled')

"""Bake portable PBR textures and export only the separated chest, excluding its studio."""
import bpy
import os
import json
import time

OUT=r'C:\Users\mbc\Desktop\NC_AI\DogLife\ArtSource\SpringValley\LootChest'
TEX=os.path.join(OUT,'Textures')
os.makedirs(TEX,exist_ok=True)
s=bpy.context.scene
model=bpy.data.collections['CHEST | Export Parts']
parts=[o for o in model.objects if o.type=='MESH']
materials=list({m for ob in parts for m in ob.data.materials if m})
images={}
jobs=[('BaseColor',2048),('Roughness',1024),('Metallic',1024),('Normal',2048)]
started=time.time()

def enum_value(owner,prop,value):
    if value not in [i.identifier for i in owner.bl_rna.properties[prop].enum_items]:
        raise ValueError('Unsupported enum '+prop+': '+value)
    setattr(owner,prop,value)

def progress(state,**details):
    s['export_job']=state
    with open(os.path.join(OUT,'export_progress.json'),'w',encoding='utf-8') as f:
        json.dump({'state':state,'elapsed_seconds':round(time.time()-started,1),**details},f,indent=2)

def select_parts():
    bpy.ops.object.select_all(action='DESELECT')
    for ob in parts: ob.select_set(True)
    bpy.context.view_layer.objects.active=parts[0]

def bake_map(kind,size):
    progress('baking '+kind)
    s.frame_set(1)
    select_parts()
    image=bpy.data.images.new('SV_LootChest_'+kind,width=size,height=size,alpha=False)
    if kind!='BaseColor':
        # Blender registers color spaces dynamically, so validate through the RNA setter.
        try: image.colorspace_settings.name='Non-Color'
        except TypeError: pass
    image.filepath_raw=os.path.join(TEX,'SV_LootChest_'+kind+'.png')
    enum_value(image,'file_format','PNG')
    restores=[]
    for mat in materials:
        nodes=mat.node_tree.nodes
        links=mat.node_tree.links
        target=nodes.new('ShaderNodeTexImage')
        target.name='BAKE_TARGET_'+kind
        target.image=image
        nodes.active=target
        if kind in ('BaseColor','Roughness','Metallic'):
            bs=next(n for n in nodes if n.type=='BSDF_PRINCIPLED')
            output=next(n for n in nodes if n.type=='OUTPUT_MATERIAL')
            previous=output.inputs['Surface'].links[0].from_socket
            emit=nodes.new('ShaderNodeEmission')
            inp=bs.inputs['Base Color' if kind=='BaseColor' else kind]
            if inp.is_linked:
                links.new(inp.links[0].from_socket,emit.inputs['Color'])
            else:
                val=inp.default_value
                emit.inputs['Color'].default_value=val if kind=='BaseColor' else (val,val,val,1)
            links.new(emit.outputs[0],output.inputs['Surface'])
            restores.append((mat,output,previous,emit))
    s.render.bake.use_selected_to_active=False
    s.render.bake.margin=12 if size==2048 else 6
    s.render.bake.use_clear=False
    s.render.bake.use_pass_direct=False
    s.render.bake.use_pass_indirect=False
    s.render.bake.use_pass_color=True
    s.cycles.samples=4
    try:
        bake_type='NORMAL' if kind=='Normal' else 'EMIT'
        available=[i.identifier for i in bpy.ops.object.bake.get_rna_type().properties['type'].enum_items]
        if bake_type not in available: raise ValueError('Bake unavailable: '+bake_type)
        bpy.ops.object.bake(type=bake_type)
        image.save()
        images[kind]=image
    finally:
        for mat,output,previous,emit in restores:
            mat.node_tree.links.new(previous,output.inputs['Surface'])
            mat.node_tree.nodes.remove(emit)
    progress('finished '+kind,path=image.filepath_raw)

def export_asset():
    progress('exporting separate parts')
    # Use baked material for interchange; keep the procedural masters in the .blend source.
    mat=bpy.data.materials.new('SV_LootChest_Atlas')
    mat.use_nodes=True
    nodes=mat.node_tree.nodes
    links=mat.node_tree.links
    bs=next(n for n in nodes if n.type=='BSDF_PRINCIPLED')
    for kind in ('BaseColor','Roughness','Metallic','Normal'):
        node=nodes.new('ShaderNodeTexImage')
        node.image=images[kind]
        node.label=kind
        if kind=='Normal':
            normal=nodes.new('ShaderNodeNormalMap')
            links.new(node.outputs['Color'],normal.inputs['Color'])
            links.new(normal.outputs['Normal'],bs.inputs['Normal'])
        else:
            links.new(node.outputs['Color'],bs.inputs['Base Color' if kind=='BaseColor' else kind])
    original=[]
    for ob in parts:
        original.append((ob,list(ob.data.materials),[p.material_index for p in ob.data.polygons]))
        ob.data.materials.clear()
        ob.data.materials.append(mat)
        for p in ob.data.polygons: p.material_index=0
    bpy.ops.object.select_all(action='DESELECT')
    for ob in model.objects: ob.select_set(True)
    bpy.context.view_layer.objects.active=bpy.data.objects['SV_LootChest']
    s.frame_set(1)
    try:
        # Standard Unity axes, metre scale, and the separate object hierarchy are retained.
        bpy.ops.export_scene.fbx(filepath=os.path.join(OUT,'SV_LootChest_Parts.fbx'),use_selection=True,axis_forward='-Z',axis_up='Y',global_scale=1.0,apply_unit_scale=True,use_mesh_modifiers=True,add_leaf_bones=False,bake_anim=True,bake_anim_use_nla_strips=False,bake_anim_use_all_actions=False,bake_anim_simplify_factor=0.0,path_mode='RELATIVE',embed_textures=False)
        bpy.ops.export_scene.gltf(filepath=os.path.join(OUT,'SV_LootChest_Parts.glb'),export_format='GLB',use_selection=True,export_animations=True,export_yup=True)
    finally:
        for ob,mats,indices in original:
            ob.data.materials.clear()
            for m in mats: ob.data.materials.append(m)
            for p,index in zip(ob.data.polygons,indices): p.material_index=index
    for im in images.values():
        im.filepath='//Textures/'+os.path.basename(im.filepath_raw)
        im.pack()
    s.cycles.samples=48
    s.frame_set(1)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT,'SV_LootChest_Parts.blend'))
    progress('complete',parts=len(parts),triangles=sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in parts))

def next_job():
    if s.get('preview_job')!='refined previews done':
        progress('waiting for preview renders')
        return 3.0
    try:
        if jobs:
            kind,size=jobs.pop(0)
            bake_map(kind,size)
            return 0.5
        export_asset()
    except Exception as e:
        progress('error',message=repr(e))
        import traceback
        with open(os.path.join(OUT,'export_error.txt'),'w',encoding='utf-8') as f:
            f.write(traceback.format_exc())
    return None

progress('queued')
bpy.app.timers.register(next_job,first_interval=0.5)
print('Texture baking and chest-only FBX/GLB export queued')

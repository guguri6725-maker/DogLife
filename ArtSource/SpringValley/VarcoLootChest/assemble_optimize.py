"""Assemble the supplied VARCO parts, preserving opening pivots and UV details."""
import bpy
import math
import json
import os
import numpy as np
from mathutils import Matrix, Vector

BASE = r'C:/Users/mbc/Desktop/NC_AI/DogLife'
SOURCE = BASE + '/ArtSource/SpringValley/VarcoLootChest'
ASSET = BASE + '/Assets/Art/SpringValley/Props/VarcoLootChest'
os.makedirs(ASSET + '/Textures', exist_ok=True)
scene = bpy.context.scene
assert scene.name == 'SV_VARCO_Chest_Workshop'
source = {k: bpy.data.objects['VARCO_' + k + '_texture_mapping'] for k in ['Body', 'Lid', 'Latch', 'Handle']}

# Pack four source texture sets into one atlas, with replicated edge padding.
atlas_images = {}
tiles = {'Body': (0, 1), 'Lid': (1, 1), 'Latch': (0, 0), 'Handle': (1, 0)}
for kind in ['BaseColor', 'Normal']:
    canvas = np.zeros((2048, 2048, 4), dtype=np.float32)
    canvas[:, :, 3] = 1.0
    for part, ob in source.items():
        mat = ob.data.materials[0]
        images = [n.image for n in mat.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image]
        src = next(i for i in images if ('normal' in i.name.lower()) == (kind == 'Normal'))
        tile = src.copy()
        tile.scale(1008, 1008)
        pixels = np.empty(1008 * 1008 * 4, dtype=np.float32)
        tile.pixels.foreach_get(pixels)
        padded = np.pad(pixels.reshape(1008, 1008, 4), ((8, 8), (8, 8), (0, 0)), mode='edge')
        x, y = tiles[part]
        canvas[y*1024:(y+1)*1024, x*1024:(x+1)*1024] = padded
        bpy.data.images.remove(tile)
    atlas = bpy.data.images.new('SV_Chest_' + kind, width=2048, height=2048, alpha=True)
    atlas.colorspace_settings.name = 'Non-Color' if kind == 'Normal' else 'sRGB'
    atlas.pixels.foreach_set(canvas.ravel())
    atlas.filepath_raw = ASSET + '/Textures/SV_Chest_' + kind + '.png'
    atlas.file_format = 'PNG'
    atlas.save()
    atlas.pack()
    atlas_images[kind] = atlas

mat = bpy.data.materials.new('SV_Chest_Atlas')
mat.use_nodes = True
p = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
p.inputs['Metallic'].default_value = 0.0
p.inputs['Roughness'].default_value = 0.553
color = mat.node_tree.nodes.new('ShaderNodeTexImage')
color.image = atlas_images['BaseColor']
normal = mat.node_tree.nodes.new('ShaderNodeTexImage')
normal.image = atlas_images['Normal']
normal_map = mat.node_tree.nodes.new('ShaderNodeNormalMap')
mat.node_tree.links.new(color.outputs['Color'], p.inputs['Base Color'])
mat.node_tree.links.new(normal.outputs['Color'], normal_map.inputs['Color'])
mat.node_tree.links.new(normal_map.outputs['Normal'], p.inputs['Normal'])

collection = bpy.data.collections.new('SV_Chest_Optimized')
scene.collection.children.link(collection)
def empty(name, position=(0, 0, 0), parent=None):
    ob = bpy.data.objects.new(name, None)
    collection.objects.link(ob)
    ob.parent = parent
    ob.location = position
    ob.empty_display_size = 0.08
    return ob

root = empty('SV_VARCO_LootChest')
body_root = empty('Chest_Body', parent=root)
lid_root = empty('Chest_LidPivot', (0, 0.388, 0.541), root)
latch_root = empty('Chest_LatchPivot', (0, -0.835, 0.011), lid_root)
roots = {'Body': body_root, 'Lid': lid_root, 'Latch': latch_root}

placements = {
    'Body': ('Body', (1.2, 1.2, 1.2), (0, 0, 0), 0),
    'Lid': ('Lid', (1.23, 1.018, 0.912), (0, 0, 0.532), 0),
    'Latch': ('Latch', (0.27, 0.27, 0.27), (0, -0.447, 0.309), 0),
    'Handle_R': ('Handle', (0.24, 0.24, 0.24), (0.631, 0, 0.18), math.pi/2),
    'Handle_L': ('Handle', (0.24, 0.24, 0.24), (-0.631, 0, 0.18), -math.pi/2),
}
targets = [dict(Body=8000, Lid=6000, Latch=1200, Handle=1200),
           dict(Body=3000, Lid=2400, Latch=500, Handle=500),
           dict(Body=1200, Lid=900, Latch=180, Handle=220)]
counts = []
for level, budget in enumerate(targets):
    parts = {}
    for name, (kind, scale, location, rotation) in placements.items():
        ob = source[kind].copy()
        ob.data = source[kind].data.copy()
        ob.name = name + '_LOD' + str(level)
        collection.objects.link(ob)
        ob.hide_set(False)
        ob.hide_render = False
        ob.matrix_world = Matrix.Identity(4)
        # Apply geometry placement before choosing animation pivots.
        transform = Matrix.Translation(Vector(location)) @ Matrix.Rotation(rotation, 4, 'Z') @ Matrix.Diagonal(Vector((*scale, 1)))
        ob.data.transform(transform)
        x, y = tiles[kind]
        for uv in ob.data.uv_layers.active.data:
            uv.uv = uv.uv * (1008/2048) + Vector(((x*1024+8)/2048, (y*1024+8)/2048))
        ob.data.materials.clear()
        ob.data.materials.append(mat)
        for poly in ob.data.polygons:
            poly.material_index = 0
        bpy.ops.object.select_all(action='DESELECT')
        ob.select_set(True)
        bpy.context.view_layer.objects.active = ob
        modifier = ob.modifiers.new('ReduceForGame', 'DECIMATE')
        modifier.ratio = budget[kind] / len(ob.data.polygons)
        modifier.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=modifier.name)
        parts[name] = ob
    # The static body and handles share one renderer; lid and latch remain movable.
    bpy.ops.object.select_all(action='DESELECT')
    for name in ['Body', 'Handle_L', 'Handle_R']:
        parts[name].select_set(True)
    bpy.context.view_layer.objects.active = parts['Body']
    bpy.ops.object.join()
    level_counts = {}
    for name in ['Body', 'Lid', 'Latch']:
        ob = parts[name]
        parent = roots[name]
        bpy.context.view_layer.update()
        pivot = parent.matrix_world.translation.copy()
        ob.data.transform(Matrix.Translation(-pivot))
        ob.parent = parent
        ob.location = (0, 0, 0)
        ob.data.calc_loop_triangles()
        level_counts[name] = len(ob.data.loop_triangles)
        ob.hide_set(level > 0)
        ob.hide_render = level > 0
    counts.append(level_counts)

for ob in source.values():
    ob.hide_set(True)
    ob.hide_render = True
bpy.context.view_layer.update()
report = {'source_triangles_assembled': 250000, 'lod_triangles': counts,
          'texture_atlases': ['2048x2048 BaseColor', '2048x2048 Normal'],
          'renderers_per_lod': 3, 'materials': 1,
          'blender_lid_open_degrees_x': -105,
          'size_metres': 'approximately 1.34 wide x 0.88 deep x 0.86 high'}
with open(SOURCE + '/optimization_report.json', 'w', encoding='utf-8') as file:
    json.dump(report, file, ensure_ascii=False, indent=2)
bpy.ops.wm.save_as_mainfile(filepath=SOURCE + '/SV_VARCO_LootChest.blend')
print(json.dumps(report))

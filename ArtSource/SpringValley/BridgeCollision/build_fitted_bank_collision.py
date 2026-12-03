"""Fit bank-root collision to the visible mesh while keeping the bridge lane clear."""
import bpy
import bmesh
import json
import math
import numpy as np
from mathutils import Matrix

BASE = r'C:/Users/mbc/Desktop/NC_AI/DogLife'
SOURCE = BASE + '/ArtSource/SpringValley/BridgeCollision'
OUTPUT = BASE + '/Assets/Scenes/SpringValley/Geometry/BridgeCollision'
with open(SOURCE + '/bank_roots_source.json', encoding='utf-8') as f:
    source = json.load(f)
with open(SOURCE + '/continuous_profile.json', encoding='utf-8') as f:
    survey = json.load(f)

previous_scene = bpy.data.scenes.get('SV_VARCO_Chest_Workshop') or bpy.context.window.scene
scene = bpy.data.scenes.new('SV_BankRoot_Collision_Workshop')
bpy.context.window.scene = scene
origin = np.array(survey['origin'])
direction = np.array(survey['direction'])
side = np.array(survey['side'])

def convert_point(p):
    return (-float(p[0]), -float(p[2]), float(p[1]))

def create_mesh(name, vertices, faces):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    ob = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(ob)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    return ob

indices = source['triangles']

def clip_polygon(poly, normal, distance):
    """Keep a plane's outer half-space without moving any source surface."""
    result = []
    for i, p in enumerate(poly):
        q = poly[(i+1) % len(poly)]
        a = float(np.dot(p-origin, normal) - distance)
        b = float(np.dot(q-origin, normal) - distance)
        if a >= 0:
            result.append(p)
        if (a >= 0) != (b >= 0):
            result.append(p + (q-p) * (a/(a-b)))
    return result

# Preserve original triangles outside the established walking lane. Direct plane
# clipping also handles the source's open, buried root tips without boolean artifacts.
regions = [[(-direction, 3.0)], [(direction, 105.0)],
           [(direction, -3.0), (-direction, -105.0), (side, 3.95)],
           [(direction, -3.0), (-direction, -105.0), (-side, 3.95)]]
vertices, faces = [], []
for i in range(0, len(indices), 3):
    triangle = [np.array(source['vertices'][j]) for j in indices[i:i+3]]
    for region in regions:
        poly = triangle
        for normal, distance in region:
            if not poly:
                break
            poly = clip_polygon(poly, normal, distance)
        if len(poly) < 3:
            continue
        start = len(vertices)
        vertices.extend(convert_point(p) for p in poly)
        for j in range(1, len(poly)-1):
            if np.linalg.norm(np.cross(poly[j]-poly[0], poly[j+1]-poly[0])) > .000001:
                faces.append((start, start+j, start+j+1))
roots = create_mesh('Bridge_FittedBankRoots', vertices, faces)
bpy.context.view_layer.objects.active = roots
roots.select_set(True)

# Weld shared vertices; open cut edges face the already-solid walkway.
bm = bmesh.new()
bm.from_mesh(roots.data)
bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.0001)
bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
open_edges = sum(not edge.is_manifold for edge in bm.edges)
bm.to_mesh(roots.data)
bm.free()
roots.data.calc_loop_triangles()
report = {'source_triangles': len(indices)//3,
          'collision_triangles': len(roots.data.loop_triangles),
          'non_manifold_edges': open_edges,
          'clear_lane_width': 7.9,
          'method': 'Exact source triangles outside the walking corridor',
          'visual_mesh_unchanged': True}

root = bpy.data.objects.new('SV_BridgeFittedBankRoots', None)
scene.collection.objects.link(root)
roots.parent = root
axis_conversion = Matrix.Rotation(-math.pi/2, 4, 'X')
roots.data.transform(axis_conversion)
root.rotation_euler.x = math.pi/2
root.select_set(True)
bpy.context.view_layer.update()
bpy.ops.export_scene.fbx(filepath=OUTPUT+'/SV_BridgeFittedBankRoots.fbx',
    use_selection=True, object_types={'EMPTY','MESH'}, global_scale=1,
    apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
    bake_space_transform=False, mesh_smooth_type='FACE', bake_anim=False,
    add_leaf_bones=False, path_mode='STRIP')
root.rotation_euler.x = 0
roots.data.transform(axis_conversion.inverted())
bpy.data.libraries.write(SOURCE+'/SV_BridgeFittedBankRoots.blend', {scene}, compress=True)
with open(SOURCE+'/bank_root_geometry_report.json', 'w', encoding='utf-8') as f:
    json.dump(report, f, indent=2)
bpy.context.window.scene = previous_scene
print(json.dumps(report))

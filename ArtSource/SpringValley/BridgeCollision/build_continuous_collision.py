"""Build welded bridge collision surfaces from the surveyed Unity walkway."""
import bpy
import json
import math
import os
import numpy as np
from mathutils import Matrix

BASE = r'C:/Users/mbc/Desktop/NC_AI/DogLife'
SOURCE = BASE + '/ArtSource/SpringValley/BridgeCollision'
OUTPUT = BASE + '/Assets/Scenes/SpringValley/Geometry/BridgeCollision'
os.makedirs(OUTPUT, exist_ok=True)
with open(SOURCE + '/surface_survey.json', encoding='utf-8') as f:
    survey = json.load(f)
samples = survey['samples']
s_values = np.array([v['s'] for v in samples])
visual = np.array([[v['visual'] for v in row['lanes']] for row in samples])
terrain = np.array([[v['terrain'] for v in row['lanes']] for row in samples])
main = (s_values >= 0) & (s_values <= 89)
coeff = np.polyfit(s_values[main]/100, visual[main, 1:4].mean(axis=1), 3)

def smoothstep(a, b, x):
    t = np.clip((x-a)/(b-a), 0, 1)
    return t*t*(3-2*t)

# Fit the straight span, then follow the bank's cross-slope at the upper landing.
profiles = []
for lane in range(1, 4):
    regular = np.polyval(coeff, s_values/100) + 0.015
    top = np.where(visual[:, lane] > -900, visual[:, lane] + 0.015, terrain[:, lane] - 0.035)
    weight = smoothstep(89, 95, s_values)
    h = regular*(1-weight) + top*weight
    # Both end caps are buried in terrain, so there is no exposed vertical lip.
    entry = smoothstep(-2.5, 0, s_values)
    h = (terrain[:, lane]-0.035)*(1-entry) + h*entry
    exit_blend = smoothstep(101, 104.5, s_values)
    h = h*(1-exit_blend) + (terrain[:, lane]-0.035)*exit_blend
    # Remove small source-mesh ripples while preserving the long ramp curvature.
    smooth = h.copy()
    for i in range(2, len(h)-2):
        smooth[i] = np.dot(h[i-2:i+3], [-3,12,17,12,-3])/35
    profiles.append(smooth)

origin = np.array(survey['start'])
direction = np.array(survey['direction'])
side = np.array(survey['side'])

def height(s, offset):
    h = [float(np.interp(s, s_values, p)) for p in profiles]
    if offset < 0:
        return h[1] + (h[1]-h[0])*(offset/3)
    return h[1] + (h[2]-h[1])*(offset/3)

def point(s, offset, lift=0):
    world = origin + direction*s + side*offset
    world[1] = height(s, offset) + lift
    local = world-origin
    # Blender is Z-up; the FBX exporter also accounts for Unity's handedness.
    return (-float(local[0]), -float(local[2]), float(local[1]))

scene = bpy.data.scenes.new('SV_Bridge_Collision_Workshop')
bpy.context.window.scene = scene
root = bpy.data.objects.new('SV_BridgeContinuousCollision', None)
scene.collection.objects.link(root)
objects = []

def make_mesh(name, vertices, faces):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    ob = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(ob)
    ob.parent = root
    objects.append(ob)
    # Recalculate winding on the closed, shared-vertex shell.
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    ob.select_set(False)
    return ob

stations = np.arange(-3.0, 105.01, 0.5)
offsets = [-4.6, -3.0, 0.0, 3.0, 4.6]
vertices = []
for lift in [0, -0.65]:
    for s in stations:
        for x in offsets:
            vertices.append(point(float(s), x, lift))
n, w = len(stations), len(offsets)
bottom = n*w
faces = []
for i in range(n-1):
    for j in range(w-1):
        a = i*w+j
        faces.append((a,a+w,a+w+1,a+1))
        faces.append((bottom+a,bottom+a+1,bottom+a+w+1,bottom+a+w))
    for j in [0,w-1]:
        a=i*w+j
        faces.append((a,bottom+a,bottom+a+w,a+w))
for i in [0,n-1]:
    for j in range(w-1):
        a=i*w+j
        faces.append((a,a+1,bottom+a+1,bottom+a))
make_mesh('Bridge_WeldedWalkSurface', vertices, faces)

for side_sign, name in [(-1,'Bridge_LeftSmoothRail'),(1,'Bridge_RightSmoothRail')]:
    verts, faces = [], []
    rail_stations=np.arange(0,101.01,.5)
    for s in rail_stations:
        top=2.35*smoothstep(0,6,s)*(1-smoothstep(93,101,s))
        for off,lift in [(4.22,-.65),(5.45,-.65),(5.45,top),(4.22,top)]:
            verts.append(point(float(s),side_sign*off,float(lift)))
    for i in range(len(rail_stations)-1):
        for j in range(4):
            a=i*4+j;b=i*4+(j+1)%4
            faces.append((a,b,b+4,a+4))
    faces.extend([(0,3,2,1),tuple(range(len(verts)-4,len(verts)))])
    make_mesh(name,verts,faces)

# Export local axes already in Y-up coordinates; every Unity transform stays identity.
convert=Matrix.Rotation(-math.pi/2,4,'X')
for ob in objects:
    ob.data.transform(convert)
    ob.select_set(True)
root.rotation_euler.x=math.pi/2
root.select_set(True)
bpy.context.view_layer.objects.active=root
bpy.context.view_layer.update()
bpy.ops.export_scene.fbx(filepath=OUTPUT+'/SV_BridgeContinuousCollision.fbx',
    use_selection=True, object_types={'EMPTY','MESH'}, global_scale=1,
    apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',
    bake_space_transform=False,mesh_smooth_type='FACE',bake_anim=False,
    add_leaf_bones=False,path_mode='STRIP')
root.rotation_euler.x=0
for ob in objects: ob.data.transform(convert.inverted())
# Keep only this collision scene in its source file, without unrelated chest assets.
bpy.data.libraries.write(SOURCE+'/SV_BridgeContinuousCollision.blend', {scene}, compress=True)
profile=[{'s':float(s),'center_y':height(float(s),0),
          'left_y':height(float(s),-3.4),'right_y':height(float(s),3.4)} for s in stations]
with open(SOURCE+'/continuous_profile.json','w',encoding='utf-8') as f:
    json.dump({'origin':origin.tolist(),'direction':direction.tolist(),'side':side.tolist(),'profile':profile},f,indent=2)
for ob in objects:
    ob.data.calc_loop_triangles()
    print(ob.name,len(ob.data.vertices),'vertices',len(ob.data.loop_triangles),'triangles')

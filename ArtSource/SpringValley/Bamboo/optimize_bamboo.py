"""원본 UV를 유지해 경량화하고, 기존 파괴 애니메이션용 두 파츠로 나눕니다."""
import bpy
import bmesh
import json
from pathlib import Path
from mathutils import Matrix, Vector

ROOT = Path('C:/Users/mbc/Desktop/NC_AI/DogLife')
SOURCE = ROOT / 'ArtSource/SpringValley/Bamboo'
OUTPUT = ROOT / 'Assets/Art/SpringValley/Props/Bamboo'
OUTPUT.mkdir(parents=True, exist_ok=True)
assert bpy.context.scene.name == 'SV_Bamboo_Workshop'
source = bpy.data.objects['texture_mapping']
# 반복 보정 시 이번 작업에서 만든 복사본만 갱신하고 원본은 보존합니다.
for name in ('Bamboo_Optimized_Master', 'Bamboo_Lower', 'Bamboo_Upper'):
    old = bpy.data.objects.get(name)
    if old:
        mesh = old.data
        bpy.data.objects.remove(old, do_unlink=True)
        if mesh.users == 0:
            bpy.data.meshes.remove(mesh)
source.data.calc_loop_triangles()
original_triangles = len(source.data.loop_triangles)
ob = source.copy()
ob.data = source.data.copy()
ob.name = 'Bamboo_Optimized_Master'
bpy.context.scene.collection.objects.link(ob)

# 바닥 중심 피벗과 기존 충돌체에 맞는 실제 크기로 정규화합니다.
coords = [ob.matrix_world @ v.co for v in ob.data.vertices]
lo = Vector(tuple(min(v[i] for v in coords) for i in range(3)))
hi = Vector(tuple(max(v[i] for v in coords) for i in range(3)))
center = Vector(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, lo.z))
radial = .32 / max(hi.x-lo.x, hi.y-lo.y)
height = 2.75 / (hi.z-lo.z)
ob.data.transform(Matrix.Diagonal((radial, radial, height, 1)) @ Matrix.Translation(-center) @ ob.matrix_world)
ob.matrix_world = Matrix.Identity(4)
# VARCO의 UV 경계 중복 정점을 먼저 연결해야 감량 시 표면 조각이 벌어지지 않습니다.
bm = bmesh.new()
bm.from_mesh(ob.data)
bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.00005)
bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
bm.to_mesh(ob.data)
bm.free()
bpy.ops.object.select_all(action='DESELECT')
ob.select_set(True)
bpy.context.view_layer.objects.active = ob
reduce = ob.modifiers.new('Game_1800_Triangles', 'DECIMATE')
reduce.ratio = 1800 / original_triangles
reduce.use_collapse_triangulate = True
bpy.ops.object.modifier_apply(modifier=reduce.name)
for poly in ob.data.polygons:
    poly.use_smooth = True

# 텍스처는 하나의 공용 세트만 사용하고 노멀맵은 1K로 줄입니다.
material = source.data.materials[0]
textures = {}
for node in material.node_tree.nodes:
    if node.type != 'TEX_IMAGE' or not node.image:
        continue
    normal = 'normal' in node.image.name.lower()
    image = node.image.copy()
    if max(image.size) > 1024:
        image.scale(1024, 1024)
    image.filepath_raw = str(OUTPUT / ('Bamboo_Normal.png' if normal else 'Bamboo_BaseColor.png'))
    image.file_format = 'PNG'
    image.save()
    textures['normal' if normal else 'base_color'] = image.filepath_raw

pieces = []
counts = {}
for upper in (False, True):
    part = ob.copy()
    part.data = ob.data.copy()
    part.name = 'Bamboo_Upper' if upper else 'Bamboo_Lower'
    part.data.name = part.name
    bpy.context.scene.collection.objects.link(part)
    bm = bmesh.new()
    bm.from_mesh(part.data)
    # 두 파츠를 같은 평면으로 자르고 절단면에만 셰이더용 마스크를 넣습니다.
    result = bmesh.ops.bisect_plane(bm, geom=list(bm.verts)+list(bm.edges)+list(bm.faces),
        dist=.000001, plane_co=(0, 0, .9), plane_no=(0, 0, 1),
        clear_inner=upper, clear_outer=not upper)
    cut_edges = [e for e in bm.edges if e.is_boundary and all(abs(v.co.z-.9)<.0001 for v in e.verts)]
    cap_faces = bmesh.ops.holes_fill(bm, edges=cut_edges, sides=0)['faces']
    mask = bm.loops.layers.uv.get('FractureMask') or bm.loops.layers.uv.new('FractureMask')
    for face in bm.faces:
        is_cap = face in cap_faces
        for loop in face.loops:
            loop[mask].uv = (1 if is_cap else 0, 0)
        if is_cap:
            face.smooth = False
            face.material_index = 0
    bmesh.ops.triangulate(bm, faces=list(bm.faces))
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(part.data)
    bm.free()
    if upper:
        part.data.transform(Matrix.Translation((0, 0, -.9)))
        part.location.z = .9
    part.data.calc_loop_triangles()
    counts[part.name] = len(part.data.loop_triangles)
    pieces.append(part)

bpy.ops.object.select_all(action='DESELECT')
for part in pieces:
    part.select_set(True)
bpy.context.view_layer.objects.active = pieces[0]
bpy.ops.export_scene.fbx(filepath=str(OUTPUT / 'Bamboo_Optimized.fbx'), use_selection=True,
    object_types={'MESH'}, axis_forward='-Z', axis_up='Y', bake_space_transform=True,
    apply_unit_scale=True, use_mesh_modifiers=True, mesh_smooth_type='FACE',
    use_custom_props=False, bake_anim=False, path_mode='STRIP', embed_textures=False)
source.hide_set(True)
source.hide_render = True
ob.hide_set(True)
ob.hide_render = True
report = {'source_triangles': original_triangles, 'optimized_parts': counts,
    'optimized_triangles': sum(counts.values()),
    'reduction_percent': round(100*(1-sum(counts.values())/original_triangles), 2),
    'dimensions_metres': [.32, .32, 2.75], 'break_height_metres': .9,
    'textures': textures, 'renderers_per_stalk': 2, 'material_count': 1}
(SOURCE / 'optimization_report.json').write_text(json.dumps(report, indent=2), encoding='utf-8')
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / 'Bamboo_Optimized.blend'))
print(json.dumps(report))

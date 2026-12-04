"""Blender에서 판다 전용 앉기 루프와 Unity용 뼈대 행렬을 함께 저장합니다."""
import bpy
import json
import math
from pathlib import Path
from mathutils import Matrix, Vector, Quaternion

folder = Path(r'C:/Users/mbc/Desktop/NC_AI/DogLife/ArtSource/SpringValley/Panda')
source = json.loads((folder / 'panda_optimized.json').read_text())
original = json.loads((folder / 'panda_sit_original.json').read_text())[43]
joints = [Vector(p) for p in source['joints']]
base = [Matrix((a[:4], a[4:8], a[8:12], (0, 0, 0, 1))) for a in original]
rig = bpy.data.objects['Panda_Rig']
conversion = Matrix(((1.8,0,0,0),(0,0,1.8,0),(0,-1.8,0,0),(0,0,0,1)))
inverse = conversion.inverted()

def around(point, rotation):
    return Matrix.Translation(point) @ rotation.to_matrix().to_4x4() @ Matrix.Translation(-point)

def skin_at(index, position, rotation):
    return Matrix.Translation(position) @ rotation.to_matrix().to_4x4() @ Matrix.Translation(-joints[index])

def limb(matrices, chain, ankle, toe, hint):
    # 두 구간의 길이를 유지해 발을 옮겨도 팔다리가 늘어나지 않게 합니다.
    upper, lower, wrist, tip = chain
    hip = matrices[upper] @ joints[upper]
    a = (joints[lower]-joints[upper]).length
    b = (joints[wrist]-joints[lower]).length
    axis = (ankle-hip).normalized()
    length = min((ankle-hip).length, a+b-.001)
    # 목표가 너무 멀어도 관절 사이가 벌어지지 않도록 발 전체를 도달 범위로 옮깁니다.
    reachable_ankle = hip+axis*length
    toe += reachable_ankle-ankle
    ankle = reachable_ankle
    along = (a*a-b*b+length*length)/(2*length)
    pole = hint-hip; pole = (pole-axis*pole.dot(axis)).normalized()
    elbow = hip+axis*along+pole*math.sqrt(max(0, a*a-along*along))
    positions = [hip, elbow, ankle, toe]
    rotations = []
    for k, index in enumerate(chain[:3]):
        rotation = (joints[chain[k+1]]-joints[index]).normalized().rotation_difference((positions[k+1]-positions[k]).normalized())
        rotations.append(rotation)
        matrices[index] = skin_at(index, positions[k], rotation)
    matrices[tip] = skin_at(tip, toe, rotations[-1])

def sitting_pose(frame):
    phase = 2*math.pi*frame/86
    breath = .006*math.sin(phase)
    pelvis = base[1] @ joints[1]
    body = Matrix.Translation(Vector((0,.06+breath,.06))) @ around(pelvis, Quaternion(Vector((1,0,0)),math.radians(-8)))
    matrices = [body @ m for m in base]
    # 턱을 낮추고 시선은 앞으로 둡니다. 큰 몸통에 맞춰 뒷발을 앞쪽으로 편하게 펼칩니다.
    head = matrices[6] @ joints[6]
    head_rotation = Quaternion(Vector((0,1,0)),math.radians(.7*math.sin(phase))) @ Quaternion(Vector((1,0,0)),math.radians(6))
    matrices[6] = skin_at(6,head,head_rotation)
    matrices[7] = matrices[6].copy()
    # 짧은 판다 꼬리는 말린 개 꼬리 동작을 따르지 않고 엉덩이 뒤에 둡니다.
    tail = skin_at(18,Vector((0,.33+breath,-.60)),Quaternion())
    for index in (18,19,20): matrices[index] = tail.copy()
    for side, front, rear in [(1,(9,10,11,12),(21,22,23,24)),(-1,(14,15,16,17),(25,26,27,28))]:
        # 두꺼운 배와 허벅지의 털 밖으로 앞발을 빼고 팔꿈치를 살짝 벌립니다.
        limb(matrices,front,Vector((side*.35,.64,.31)),Vector((side*.36,.51,.43)),Vector((side*.50,.85,.22)))
        limb(matrices,rear,Vector((side*.46,.14,.12)),Vector((side*.49,.10,.20)),Vector((side*.67,.32,-.16)))
    return matrices

rig.animation_data_create()
action = bpy.data.actions.get('Panda_RelaxedSit')
if action: bpy.data.actions.remove(action)
rig.animation_data.action = bpy.data.actions.new('Panda_RelaxedSit')
output = []
for frame in range(87):
    matrices = sitting_pose(frame)
    output.append([[m[row][column] for row in range(3) for column in range(4)] for m in matrices])
    bpy.context.scene.frame_set(frame+1)
    for index, matrix in enumerate(matrices):
        bone = rig.pose.bones['PandaBone_%02d'%index]
        bone.rotation_mode = 'QUATERNION'
        bone.matrix = inverse @ matrix @ conversion @ bone.bone.matrix_local
        bpy.context.view_layer.update()
        for path in ('location','rotation_quaternion','scale'):
            bone.keyframe_insert(data_path=path,frame=frame+1,group=bone.name)
(folder/'panda_sitting.json').write_text(json.dumps(output,separators=(',',':')))
bpy.context.scene.frame_start = 1
bpy.context.scene.frame_end = 87
bpy.context.scene.render.fps = 30
bpy.context.scene.frame_set(1)
print('Panda_RelaxedSit: 87 frames, 30fps, seamless seated breathing loop')

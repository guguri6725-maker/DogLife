"""Build the SpringValley chest in its own Blender scene; keep existing scenes intact."""
import bpy
import math
import random
import os
from mathutils import Vector, Matrix

ROOT = r'C:\Users\mbc\Desktop\NC_AI\DogLife'
OUT = os.path.join(ROOT, 'ArtSource', 'SpringValley', 'LootChest')
os.makedirs(OUT, exist_ok=True)
random.seed(42)

def enum(obj, prop, value):
    choices = [i.identifier for i in obj.bl_rna.properties[prop].enum_items]
    if value in choices:
        setattr(obj, prop, value)

scene = bpy.data.scenes.new('SV_LootChest_Workshop')
bpy.context.window.scene = scene
enum(scene.unit_settings, 'system', 'METRIC')
scene.unit_settings.scale_length = 1.0
model = bpy.data.collections.new('CHEST | Export Parts')
studio = bpy.data.collections.new('STUDIO | Preview Only')
scene.collection.children.link(model)
scene.collection.children.link(studio)

def empty(name, location=(0, 0, 0), parent=None):
    ob = bpy.data.objects.new(name, None)
    model.objects.link(ob)
    ob.empty_display_size = 0.06
    ob.location = location
    bpy.context.view_layer.update()
    if parent:
        mw = ob.matrix_world.copy()
        ob.parent = parent
        ob.matrix_world = mw
    return ob

root = empty('SV_LootChest')
root['asset'] = 'SpringValley walnut loot chest'
root['front'] = 'Blender -Y; FBX Unity +Z'
root['size_m'] = '1.25 W x 0.82 D x 0.77 H'
body = empty('Body', parent=root)
lid = empty('LidPivot', (0, 0.386, 0.55), root)
lid['open_axis'] = 'Local X: closed 0 degrees, open -108 degrees'
latch = empty('LatchPivot', (0, -0.412, 0.545), lid)
left_handle = empty('Handle_L_Pivot', (-0.637, 0, 0.375), body)
right_handle = empty('Handle_R_Pivot', (0.637, 0, 0.375), body)
groups = {}

def material(name, colors, metallic=0.0, roughness=0.6, axis=None, moss=False):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    bs = next(n for n in nodes if n.type == 'BSDF_PRINCIPLED')
    bs.inputs['Metallic'].default_value = metallic
    bs.inputs['Roughness'].default_value = roughness
    tex = nodes.new('ShaderNodeTexCoord')
    tex.object = root
    scale = nodes.new('ShaderNodeVectorMath')
    enum(scale, 'operation', 'MULTIPLY')
    scale.inputs[1].default_value = (2.4, 75, 98) if axis == 'X' else ((75, 2.4, 98) if axis == 'Y' else (72, 72, 72))
    links.new(tex.outputs['Object'], scale.inputs[0])
    noise = nodes.new('ShaderNodeTexNoise')
    noise.inputs['Scale'].default_value = 1
    noise.inputs['Detail'].default_value = 3.5
    noise.inputs['Roughness'].default_value = 0.72
    links.new(scale.outputs[0], noise.inputs['Vector'])
    ramp = nodes.new('ShaderNodeValToRGB')
    ramp.color_ramp.elements.remove(ramp.color_ramp.elements[1])
    for index, (position, color) in enumerate(colors):
        el = ramp.color_ramp.elements[0] if index == 0 else ramp.color_ramp.elements.new(position)
        el.position = position
        el.color = (*color, 1)
    links.new(noise.outputs['Fac'], ramp.inputs[0])
    links.new(ramp.outputs['Color'], bs.inputs['Base Color'])
    bump = nodes.new('ShaderNodeBump')
    bump.inputs['Strength'].default_value = 0.32 if axis else 0.18
    bump.inputs['Distance'].default_value = 0.003 if axis else 0.0013
    links.new(noise.outputs['Fac'], bump.inputs['Height'])
    links.new(bump.outputs['Normal'], bs.inputs['Normal'])
    # A second, finer grain breaks up the roughness and keeps brass from looking plastic.
    fine = nodes.new('ShaderNodeTexNoise')
    fine.inputs['Scale'].default_value = 7
    fine.inputs['Detail'].default_value = 2
    links.new(scale.outputs[0], fine.inputs['Vector'])
    rough = nodes.new('ShaderNodeMapRange')
    rough.inputs['To Min'].default_value = roughness - 0.12
    rough.inputs['To Max'].default_value = roughness + 0.13
    links.new(fine.outputs['Fac'], rough.inputs['Value'])
    links.new(rough.outputs['Result'], bs.inputs['Roughness'])
    mat.diffuse_color = (*colors[len(colors)//2][1], 1)
    return mat

walnut = [(0.15,(0.014,0.005,0.002)),(0.33,(0.038,0.012,0.004)),(0.49,(0.095,0.034,0.011)),(0.65,(0.19,0.078,0.028)),(0.83,(0.29,0.14,0.055))]
wood_x = material('SV_Chest_Walnut_Long', walnut, axis='X')
wood_y = material('SV_Chest_Walnut_End', walnut, axis='Y')
iron = material('SV_Chest_ForgedIron', [(0.15,(0.018,0.022,0.022)),(0.52,(0.043,0.050,0.048)),(0.85,(0.10,0.095,0.075))], 0.78, 0.65)
brass = material('SV_Chest_AntiqueBrass', [(0.12,(0.074,0.041,0.014)),(0.5,(0.28,0.16,0.055)),(0.86,(0.52,0.34,0.14))], 0.82, 0.43)
edge = material('SV_Chest_BurnishedEdges', [(0.12,(0.17,0.09,0.028)),(0.50,(0.40,0.25,0.096)),(0.85,(0.60,0.42,0.21))], 0.83, 0.37)
dark = material('SV_Chest_EngravedRecess', [(0.0,(0.008,0.006,0.003)),(1.0,(0.03,0.019,0.007))], 0.35, 0.8)
moss = material('SV_Chest_Moss', [(0.2,(0.018,0.027,0.005)),(0.53,(0.058,0.072,0.012)),(0.8,(0.12,0.13,0.029))], 0, 0.93)

def mesh(name, verts, faces, mat, group, bevel=0):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.update()
    ob = bpy.data.objects.new(name, me)
    model.objects.link(ob)
    me.materials.append(mat)
    if bevel:
        mod = ob.modifiers.new('Soft worn edges', 'BEVEL')
        mod.width = bevel
        mod.segments = 2
    groups.setdefault(group, []).append(ob)
    return ob

def box(name, pos, size, mat, group, bevel=0.003):
    x,y,z = size
    verts = [(pos[0]+a*x/2,pos[1]+b*y/2,pos[2]+c*z/2) for a,b,c in [(-1,-1,-1),(-1,-1,1),(-1,1,-1),(-1,1,1),(1,-1,-1),(1,-1,1),(1,1,-1),(1,1,1)]]
    faces = [(0,4,6,2),(1,3,7,5),(0,1,5,4),(2,6,7,3),(0,2,3,1),(4,5,7,6)]
    return mesh(name, verts, faces, mat, group, bevel)

def orient(normal):
    return Vector((0,0,1)).rotation_difference(Vector(normal)).to_matrix()

def cylinder(name, pos, radius, length, normal, mat, group, segments=16, bevel=0.001):
    rot=orient(normal)
    verts=[Vector(pos)+rot@Vector((radius*math.cos(i*math.tau/segments), radius*math.sin(i*math.tau/segments), k*length/2)) for k in (-1,1) for i in range(segments)]
    faces=[tuple(range(segments-1,-1,-1)),tuple(range(segments,2*segments))]
    faces += [(i,(i+1)%segments,(i+1)%segments+segments,i+segments) for i in range(segments)]
    return mesh(name,verts,faces,mat,group,bevel)

def rivet(pos, normal, group, radius=0.010):
    rot=orient(normal)
    seg=10
    verts=[]
    for j in range(4):
        a=j*math.pi/6
        rr=radius*math.cos(a)
        for i in range(seg):
            verts.append(Vector(pos)+rot@Vector((rr*math.cos(i*math.tau/seg),rr*math.sin(i*math.tau/seg),radius*0.62*math.sin(a))))
    faces=[(j*seg+i,j*seg+(i+1)%seg,(j+1)*seg+(i+1)%seg,(j+1)*seg+i) for j in range(3) for i in range(seg)]
    ob=mesh('Brass rivet',verts,faces,edge,group)
    for p in ob.data.polygons: p.use_smooth=True
    return ob

def tube(name, points, radius, mat, group, sides=6, closed=False):
    pts=[Vector(p) for p in points]
    verts=[]
    for i,p in enumerate(pts):
        tangent=(pts[(i+1)%len(pts)]-pts[i-1]).normalized() if closed else (pts[min(i+1,len(pts)-1)]-pts[max(0,i-1)]).normalized()
        side=tangent.cross(Vector((0,1,0)))
        if side.length<0.1: side=tangent.cross(Vector((1,0,0)))
        side.normalize()
        up=tangent.cross(side).normalized()
        for k in range(sides):
            verts.append(p+radius*(math.cos(k*math.tau/sides)*side+math.sin(k*math.tau/sides)*up))
    faces=[(i*sides+j,i*sides+(j+1)%sides,((i+1)%len(pts))*sides+(j+1)%sides,((i+1)%len(pts))*sides+j) for i in range(len(pts) if closed else len(pts)-1) for j in range(sides)]
    ob=mesh(name,verts,faces,mat,group)
    for p in ob.data.polygons: p.use_smooth=True
    return ob

# The bottom and four walls remain hollow, so an opened chest has a real interior.
for i in range(6):
    box('Floor plank',(-0.50+i*0.20,0,0.105),(0.197,0.71,0.045),wood_y,'Body_Wood')
for i in range(3):
    z=0.185+i*0.139
    for y in (-0.364,0.364):
        box('Long wall plank',(0,y,z),(1.20,0.045,0.136),wood_x,'Body_Wood',0.0035)
    for x in (-0.584,0.584):
        box('End wall plank',(x,0,z),(0.04,0.684,0.136),wood_y,'Body_Wood',0.0035)
for x in (-0.585,0.585):
    for y in (-0.35,0.35):
        box('Corner oak post',(x,y,0.315),(0.07,0.075,0.45),wood_x,'Body_Wood')
        box('Small chest foot',(x,y,0.055),(0.11,0.12,0.09),iron,'Body_Metal',0.009)
for y in (-0.363,0.363):
    box('Upper lip',(0,y,0.535),(1.20,0.05,0.033),wood_x,'Body_Wood',0.003)
    box('Lower frame',(0,y,0.105),(1.20,0.06,0.045),wood_x,'Body_Wood')
for x in (-0.583,0.583):
    box('Side upper lip',(x,0,0.535),(0.04,0.68,0.033),wood_y,'Body_Wood')

# Reinforced straps continue around the lid, with fine brass edge strips.
for x in (-0.382,0.382):
    for y,n in [(-0.392,(0,-1,0)),(0.392,(0,1,0))]:
        box('Body iron band',(x,y,0.323),(0.076,0.012,0.421),iron,'Body_Metal',0.002)
        for dx in (-0.039,0.039):
            box('Band brass piping',(x+dx,y+n[1]*0.003,0.323),(0.004,0.007,0.42),brass,'Body_Metal',0.001)
        for z in (0.16,0.31,0.475): rivet((x,y+n[1]*0.009,z),n,'Body_Metal')

def plate(name, outline, fixed, thickness, axis, mat, group, bevel=0.002):
    verts=[]
    for v in (fixed-thickness/2,fixed+thickness/2):
        for a,b in outline:
            verts.append((a,v,b) if axis=='Y' else (v,a,b))
    n=len(outline)
    faces=[tuple(range(n-1,-1,-1)),tuple(range(n,2*n))]+[(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
    return mesh(name,verts,faces,mat,group,bevel)

for x in (-0.57,0.57):
    for y in (-0.389,0.389):
        p=[(x-0.058,0.065),(x+0.058,0.065),(x+0.058,0.205),(x+0.026,0.205),(x+0.005,0.178),(x-0.058,0.178)]
        plate('Foot corner brass',p,y,0.014,'Y',brass,'Body_Metal',0.004)
        for dx,z in [(-0.031,0.11),(0.029,0.165)]: rivet((x+dx,y+math.copysign(0.010,y),z),(0,math.copysign(1,y),0),'Body_Metal',0.009)
    for y in (-0.324,0.324):
        box('Corner side brass',(math.copysign(0.612,x),y,0.126),(0.015,0.13,0.125),brass,'Body_Metal',0.005)
        rivet((math.copysign(0.623,x),y,0.14),(math.copysign(1,x),0,0),'Body_Metal',0.009)

# Curved lid consists of individually beveled planks and a closed wooden end cap.
def arch(name, xmin,xmax,tmin,tmax,outer,inner,mat,group,steps=28,bevel=0.001):
    verts=[]
    for x in (xmin,xmax):
        for layer in (outer,inner):
            for i in range(steps+1):
                t=tmin+(tmax-tmin)*i/steps
                verts.append((x,-layer[0]*math.cos(t),0.551+layer[1]*math.sin(t)))
    n=steps+1
    faces=[]
    for i in range(steps):
        faces += [(i,i+1,2*n+i+1,2*n+i),(n+i,3*n+i,3*n+i+1,n+i+1),(i,n+i,n+i+1,i+1),(2*n+i,2*n+i+1,3*n+i+1,3*n+i)]
    faces += [(0,2*n,3*n,n),(n-1,2*n-1,4*n-1,3*n-1)]
    return mesh(name,verts,faces,mat,group,bevel)

for i in range(10):
    a=i*math.pi/10+0.004
    b=(i+1)*math.pi/10-0.004
    arch('Curved lid plank',-0.595,0.595,a,b,(0.386,0.213),(0.356,0.184),wood_x,'Lid_Wood',4,0.0015)
for x in (-0.582,0.582):
    outline=[(-0.378,0.549),(0.378,0.549)]+[(-0.378*math.cos(math.pi-i*math.pi/24),0.551+0.200*math.sin(math.pi-i*math.pi/24)) for i in range(1,24)]
    plate('Arched lid end cap',outline,x,0.034,'X',wood_y,'Lid_Wood',0.002)
for y in (-0.366,0.366):
    box('Lid underside rim',(0,y,0.557),(1.20,0.041,0.03),wood_x,'Lid_Wood',0.002)
for x in (-0.575,0.575):
    box('Lid underside side rim',(x,0,0.558),(0.045,0.714,0.027),wood_y,'Lid_Wood',0.002)
for x in (-0.382,0.382):
    arch('Arched iron strap',x-0.038,x+0.038,0,math.pi,(0.398,0.224),(0.389,0.215),iron,'Lid_Metal',32)
    for dx in (-0.039,0.039):
        arch('Arched brass piping',x+dx-0.002,x+dx+0.002,0,math.pi,(0.400,0.226),(0.391,0.217),brass,'Lid_Metal',32)
    for t in (0.14,0.70,1.27,1.88,2.48,3.0):
        n=Vector((0,-math.cos(t)/0.398,math.sin(t)/0.224)).normalized()
        rivet((x,-0.400*math.cos(t),0.551+0.227*math.sin(t)),n,'Lid_Metal')
for x in (-0.607,0.607):
    arch('Lid end brass hoop',x-0.018,x+0.018,0,math.pi,(0.399,0.227),(0.382,0.208),brass,'Lid_Metal',40,0.002)
    for t in (0.30,0.9,1.57,2.24,2.84):
        rivet((math.copysign(0.627,x),-0.390*math.cos(t),0.551+0.218*math.sin(t)),(math.copysign(1,x),0,0),'Lid_Metal',0.007)
    for y in (-0.384,0.384):
        box('Lid end corner shoe',(x,y,0.567),(0.10,0.032,0.065),brass,'Lid_Metal',0.006)
        rivet((x,y+math.copysign(0.020,y),0.57),(0,math.copysign(1,y),0),'Lid_Metal',0.010)

# Separate side handles turn about their upper mounting pins.
for x,side in [(-0.626,'L'),(0.626,'R')]:
    sign=math.copysign(1,x)
    box('Handle mount',(x,0,0.365),(0.016,0.105,0.09),brass,'Body_Metal',0.008)
    for y in (-0.035,0.035): rivet((x+sign*0.011,y,0.392),(sign,0,0),'Body_Metal',0.0065)
    cylinder('Handle pin',(x+sign*0.013,0,0.372),0.015,0.08,(0,1,0),brass,'Body_Metal')
    pts=[(x+sign*(0.035+0.012*math.sin(t)),0.064*math.sin(t),0.293+0.078*math.cos(t)) for t in [i*math.tau/40 for i in range(40)]]
    tube('Forged ring handle',pts,0.012,brass,'Handle_'+side,8,True)

# Fixed engraved escutcheon and a separate hinged clasp; neither bridges the moving lid.
outline=[(-0.09,0.486),(-0.075,0.502),(0.075,0.502),(0.09,0.486),(0.09,0.373),(0.061,0.349),(0.044,0.311),(0,0.300),(-0.044,0.311),(-0.061,0.349),(-0.09,0.373)]
plate('Leaf lock plate',outline,-0.404,0.016,'Y',brass,'Front_LockPlate',0.004)
for x,z in [(-0.067,0.478),(0.067,0.478),(0,0.326)]: rivet((x,-0.418,z),(0,-1,0),'Front_LockPlate',0.008)
tube('Engraved stem',[(0,-0.414,0.346),(-0.006,-0.414,0.377),(0.006,-0.414,0.413),(0.017,-0.414,0.447)],0.0022,dark,'Front_LockPlate')
for cx,cz,ang,length in [(-0.028,0.399,-0.72,0.044),(0.033,0.427,0.70,0.047),(0.03,0.382,1.12,0.032)]:
    pts=[]
    for i in range(25):
        t=i*math.tau/25
        a=0.010*math.sin(t)*abs(math.sin(t))
        b=length*0.5*math.cos(t)
        pts.append((cx+a*math.cos(ang)+b*math.sin(ang),-0.414,cz-a*math.sin(ang)+b*math.cos(ang)))
    tube('Leaf engraving',pts,0.0022,dark,'Front_LockPlate',5,True)
    tube('Leaf vein',[(cx-length*0.40*math.sin(ang),-0.415,cz-length*0.40*math.cos(ang)),(cx+length*0.40*math.sin(ang),-0.415,cz+length*0.40*math.cos(ang))],0.0014,dark,'Front_LockPlate')
box('Upper latch mounting plate',(0,-0.395,0.575),(0.105,0.014,0.07),brass,'Lid_Metal',0.009)
for x in (-0.039,0.039): rivet((x,-0.407,0.589),(0,-1,0),'Lid_Metal',0.0055)
cylinder('Latch hinge barrel',(0,-0.423,0.546),0.019,0.086,(1,0,0),brass,'Latch',20)
plate('Hinged latch tongue',[(-0.032,0.551),(0.032,0.551),(0.032,0.484),(0.022,0.474),(-0.022,0.474),(-0.032,0.484)],-0.433,0.012,'Y',brass,'Latch',0.003)
box('Latch catch slot',(0,-0.441,0.487),(0.025,0.002,0.009),dark,'Latch',0.003)

# The rear pin remains on the body; the top hinge leaf belongs to the lid.
for x in (-0.382,0.382):
    box('Fixed hinge leaf',(x,0.398,0.506),(0.086,0.014,0.069),brass,'Hinges_Fixed',0.004)
    box('Moving hinge leaf',(x,0.397,0.575),(0.086,0.012,0.055),brass,'Hinges_Moving',0.004)
    cylinder('Hinge pin',(x,0.386,0.550),0.012,0.110,(1,0,0),iron,'Hinges_Fixed',16)
    for j in (-1,0,1):
        cylinder('Hinge knuckle',(x+j*0.030,0.386,0.550),0.020,0.028,(1,0,0),brass,'Hinges_Moving' if j==0 else 'Hinges_Fixed',16)
    for dx in (-0.027,0.027):
        rivet((x+dx,0.411,0.491),(0,1,0),'Hinges_Fixed',0.006)
        rivet((x+dx,0.409,0.588),(0,1,0),'Hinges_Moving',0.006)

# Sparse inset grain checks add readable hand-worn detail at game-camera distance.
for i in range(28):
    x=random.uniform(-0.50,0.48)
    z=random.choice((0.19,0.33,0.46))+random.uniform(-0.045,0.045)
    length=random.uniform(0.024,0.13)
    pts=[(x+j*length/4,-0.388,z+random.uniform(-0.0014,0.0014)) for j in range(5)]
    tube('Wood surface check',pts,0.00065,dark,'Body_Wood',4)
for sx in (-1,1):
    for sy in (-1,1):
        for j in range(7):
            x=sx*random.uniform(0.53,0.61)
            y=sy*random.uniform(0.32,0.398)
            z=random.uniform(0.055,0.096)
            r=random.uniform(0.005,0.012)
            box('Moss fleck',(x,y,z),(r*2,r,0.002),moss,'Body_Metal',0.001)

# Consolidate by functional part, retaining editable materials and explicit hinge pivots.
parents={'Body_Wood':body,'Body_Metal':body,'Front_LockPlate':body,'Hinges_Fixed':body,'Lid_Wood':lid,'Lid_Metal':lid,'Hinges_Moving':lid,'Latch':latch,'Handle_L':left_handle,'Handle_R':right_handle}
parts=[]
for name,objects in groups.items():
    bpy.ops.object.select_all(action='DESELECT')
    for ob in objects:
        ob.select_set(True)
        bpy.context.view_layer.objects.active=ob
        for mod in list(ob.modifiers):
            bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.context.view_layer.objects.active=objects[0]
    bpy.ops.object.join()
    ob=bpy.context.object
    ob.name=name
    # Geometry is modeled in chest coordinates, so preserve the world transform when parenting.
    mw=ob.matrix_world.copy()
    ob.parent=parents[name]
    ob.matrix_world=mw
    parts.append(ob)

# A named open/close action makes it easy to inspect the separation and hinge motion.
scene.frame_start=1
scene.frame_end=100
scene.render.fps=30
for frame,lid_angle,latch_angle in [(1,0,0),(10,0,0),(20,0,-95),(52,-108,-95),(75,-108,-95),(92,0,-95),(100,0,0)]:
    lid.rotation_euler.x=math.radians(lid_angle)
    lid.keyframe_insert(data_path='rotation_euler',frame=frame)
    latch.rotation_euler.x=math.radians(latch_angle)
    latch.keyframe_insert(data_path='rotation_euler',frame=frame)
for ob,name in [(lid,'Chest_Open_Close'),(latch,'Latch_Release')]:
    if ob.animation_data and ob.animation_data.action:
        ob.animation_data.action.name=name
for name,frame in [('CLOSED',1),('UNLATCH',20),('OPEN',52),('CLOSED AGAIN',100)]:
    scene.timeline_markers.new(name,frame=frame)
scene.frame_set(1)

def studio_object(name,data,location):
    ob=bpy.data.objects.new(name,data)
    studio.objects.link(ob)
    ob.location=location
    return ob

def aim(ob,point):
    ob.rotation_euler=(Vector(point)-ob.location).to_track_quat('-Z','Y').to_euler()

world=bpy.data.worlds.new('Chest Studio World')
world.use_nodes=True
bg=next(n for n in world.node_tree.nodes if n.type=='BACKGROUND')
bg.inputs['Color'].default_value=(0.23,0.26,0.30,1)
bg.inputs['Strength'].default_value=0.35
scene.world=world
for name,pos,power,size,color in [('Key softbox',(-2.5,-3.0,4.0),450,3.0,(1.0,0.83,0.64)),('Fill softbox',(3,-1,2.0),300,2.5,(0.68,0.80,1.0)),('Rim softbox',(0,2,3.0),550,2.0,(1.0,0.88,0.68))]:
    data=bpy.data.lights.new(name,'AREA')
    data.energy=power
    data.shape='DISK' if 'DISK' in [i.identifier for i in data.bl_rna.properties['shape'].enum_items] else data.shape
    data.size=size
    data.color=color
    light=studio_object(name,data,pos)
    aim(light,(0,0,0.35))
camdata=bpy.data.cameras.new('Chest Preview Camera')
cam=studio_object('Chest Preview Camera',camdata,(1.75,-2.4,1.55))
camdata.lens=58
aim(cam,(0,0,0.38))
scene.camera=cam
groundmat=bpy.data.materials.new('Studio warm charcoal')
groundmat.use_nodes=True
gbs=next(n for n in groundmat.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
gbs.inputs['Base Color'].default_value=(0.055,0.047,0.037,1)
gbs.inputs['Roughness'].default_value=0.8
me=bpy.data.meshes.new('Studio floor')
me.from_pydata([(-200,-200,0),(200,-200,0),(200,200,0),(-200,200,0)],[],[(0,1,2,3)])
floor=studio_object('Studio floor',me,(0,0,0))
floor.data.materials.append(groundmat)
scene.render.resolution_x=1400
scene.render.resolution_y=1000
scene.render.resolution_percentage=100
enum(scene.render.image_settings,'file_format','PNG')
scene.render.film_transparent=False
try:
    scene.render.engine='CYCLES'
except TypeError as e:
    print(e)
scene.cycles.samples=48
scene.cycles.use_denoising=True
scene.view_settings.exposure=0
scene.render.filepath=os.path.join(OUT,'LootChest_Closed.png')
bpy.ops.object.select_all(action='DESELECT')
root.select_set(True)
bpy.context.view_layer.objects.active=root
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        area.spaces.active.region_3d.view_distance=2.5
        area.spaces.active.region_3d.view_location=(0,0,0.38)
        area.spaces.active.region_3d.view_rotation=cam.rotation_euler.to_quaternion()
        enum(area.spaces.active.shading,'type','MATERIAL')
scene['chest_build_state']='geometry complete'
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT,'SV_LootChest_Parts.blend'))
print({'scene':scene.name,'parts':[p.name for p in parts],'vertices':sum(len(p.data.vertices) for p in parts),'triangles':sum(sum(len(f.vertices)-2 for f in p.data.polygons) for p in parts),'source':bpy.data.filepath})

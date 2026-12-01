"""Blender 5.2, background --factory-startup --python model.py. Dimensions in metres."""
import math
from pathlib import Path
import bpy
from mathutils import Vector, Matrix

SRC=Path(__file__).resolve().parent
OUT=SRC.parents[2]/'UnityProject/Assets/Resources/Equipment/RailSupply'
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
mat=bpy.data.materials.new('Supply finish')
mat.use_nodes=True
image=bpy.data.images.load(str(OUT/'SupplyFinish.png'))
image.pack()
tex=mat.node_tree.nodes.new('ShaderNodeTexImage')
tex.image=image
mat.node_tree.links.new(tex.outputs['Color'],mat.node_tree.nodes.get('Principled BSDF').inputs['Base Color'])
parts=[]
def surface(obj,name,swatch,bevel=0):
    obj.name=name
    obj.data.materials.append(mat)
    uv=obj.data.uv_layers.active or obj.data.uv_layers.new(name='UVMap')
    for face in obj.data.polygons:
        axis=max(range(3),key=lambda i:abs(face.normal[i]))
        for index in face.loop_indices:
            v=obj.data.vertices[obj.data.loops[index].vertex_index].co
            a,b=[v[i] for i in range(3) if i!=axis]
            uv.data[index].uv=((swatch%4+.5+.43*math.sin(2.8*a))/4,
                               1-(swatch//4+.5+.43*math.sin(2.8*b))/4)
    if bevel:
        mod=obj.modifiers.new('Machined edges','BEVEL')
        mod.width=bevel;mod.segments=3;mod.affect='EDGES';mod.harden_normals=True
        mod=obj.modifiers.new('Broad panel normals','WEIGHTED_NORMAL')
        mod.keep_sharp=True
    parts.append(obj)
    return obj
def box(name,p,d,s,bevel=.012):
    bpy.ops.mesh.primitive_cube_add(size=1,location=p)
    obj=bpy.context.object
    obj.dimensions=d
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    return surface(obj,name,s,bevel)
def profile(name,rings,s,bevel=.01):
    verts=[]; faces=[]
    for z,w,d,c in rings:
        x=w/2;y=d/2
        verts.extend([(a,b,z) for a,b in [(-x+c,-y),(x-c,-y),(x,-y+c),(x,y-c),(x-c,y),(-x+c,y),(-x,y-c),(-x,-y+c)]])
    faces.append(tuple(reversed(range(8))))
    for i in range(len(rings)-1):
        for j in range(8):
            k=8*i; nj=(j+1)%8
            faces.append((k+j,k+nj,k+nj+8,k+j+8))
    faces.append(tuple(range(len(verts)-8,len(verts))))
    mesh=bpy.data.meshes.new(name);mesh.from_pydata(verts,[],faces);mesh.update()
    obj=bpy.data.objects.new(name,mesh);bpy.context.collection.objects.link(obj)
    return surface(obj,name,s,bevel)
def tube(name,a,b,r,s,sides=16):
    delta=Vector(b)-Vector(a)
    bpy.ops.mesh.primitive_cylinder_add(vertices=sides,radius=r,depth=delta.length,location=(Vector(a)+Vector(b))*.5)
    o=bpy.context.object;o.rotation_euler=delta.to_track_quat('Z','Y').to_euler()
    for f in o.data.polygons:
        f.use_smooth=len(f.vertices)==4
    return surface(o,name,s,min(r*.16,.004))
def label(name,center,right,up,pixels):
    c=Vector(center);u=Vector(right)*.5;v=Vector(up)*.5
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata([c-u-v,c+u-v,c+u+v,c-u+v],[],[(0,1,2,3)]);mesh.update()
    o=bpy.data.objects.new(name,mesh);bpy.context.collection.objects.link(o)
    surface(o,name,0)
    left,top,right,bottom=pixels
    for i,(x,y) in enumerate([(left,bottom),(right,bottom),(right,top),(left,top)]):
        mesh.uv_layers.active.data[i].uv=(x/1024,1-y/1024)
CASE=(4,835,635,1019)
SIGN=(3,515,1020,820)
END=(654,836,1019,1019)
def build_case():
    for x in [-.43,.43]:
        box('Stacking foot',(x,0,.05),(.23,.82,.10),2,.028)
    profile('Lower bumper',[(.08,1.28,.83,.091),(.14,1.42,.93,.10),(.20,1.42,.93,.10)],1)
    profile('Pressed steel tub',[(.15,1.32,.855,.092),(.24,1.37,.88,.085),(.65,1.37,.88,.085)],0,.018)
    profile('Shut line',[(.638,1.413,.912,.086),(.676,1.413,.912,.086)],2,.007)
    profile('Overlapping lid',[(.674,1.418,.925,.089),(.737,1.418,.925,.089),(.808,1.33,.85,.082)],7,.012)
    box('Lid recess',(0,0,.805),(1.10,.59,.026),1,.055)
    for x in [-.48,-.35,.35,.48]:
        box('Stacking rib',(x,0,.831),(.061,.65,.048),0,.018)
    for y in [-.13,.13]:
        box('Grip mount',(-.115,y,.835),(.12,.083,.052),3,.017)
        box('Grip riser',(-.117,y,.862),(.064,.054,.086),1)
    box('Top carry grip',(-.117,0,.904),(.07,.312,.066),2,.026)
    for face in [-1,1]:
        y=face*.449
        label('Inventory plate',(0,y+face*.012,.406),(-face*.535,0,0),(0,0,.159),CASE)
        box('Plate bezel',(0,y,.406),(.557,.021,.184),1,.016)
        for x in [-.528,-.373,.373,.528]:
            box('Pressed tub flute',(x,face*.441,.392),(.045,.039,.322),7,.019)
        for x in [-.46,.46]:
            box('Latch base',(x,face*.465,.608),(.123,.033,.179),1,.018)
            box('Toggle clasp',(x,face*.485,.602),(.074,.026,.106),4,.014)
            tube('Clasp pivot',(x-.050,face*.501,.661),(x+.050,face*.501,.661),.016,3)
        for x in [-.279,.279]:
            tube('Countersunk fastener',(x,y,.41),(x,y+face*.015,.41),.009,3,8)
        box('Recessed end panel',(face*.68,0,.44),(.022,.574,.30),1,.028)
        label('End mark',(face*.693,0,.49),(0,face*.275,0),(0,0,.138),END)
        for y0 in [-.16,.16]:
            box('End handle shoe',(face*.696,y0,.33),(.044,.059,.095),3,.012)
        tube('End grip',(face*.72,-.17,.345),(face*.72,.17,.345),.024,2)
    box('Lid stencil bed',(.15,0,.825),(.244,.42,.018),1)
    label('Top mark',(.15,0,.836),(0,.36,0),(-.107,0,0),CASE)
def build_dock():
    for x in [-.54,.54]:
        box('Dock runner',(x,0,.038),(.21,1.07,.076),2,.019)
    box('Mounting tray',(0,0,.092),(1.48,1.07,.071),1,.027)
    for x in [-.50,.50]:
        box('Mast socket',(x,.483,.25),(.105,.105,.29),1,.012)
        box('Square stanchion',(x,.483,.929),(.053,.058,1.45),7,.009)
        box('Reflector band',(x,.483,1.32),(.055,.060,.11),4,.004)
    box('Enamel sign carrier',(0,.483,1.818),(1.17,.075,.387),1,.031)
    for face in [-1,1]:
        label('Wayfinding face',(0,.483+face*.0385,1.818),(-face*1.135,0,0),(0,0,.342),SIGN)
    for x in [-.66,.66]:
        box('Dock return',(x,0,.164),(.10,1.03,.095),7,.018)
def export_mesh(name):
    deps=bpy.context.evaluated_depsgraph_get()
    clone=[]
    for item in parts:
        mesh=bpy.data.meshes.new_from_object(item.evaluated_get(deps),preserve_all_data_layers=True,depsgraph=deps)
        o=bpy.data.objects.new('export piece',mesh);bpy.context.collection.objects.link(o);o.matrix_world=item.matrix_world.copy()
        clone.append(o)
    bpy.ops.object.select_all(action='DESELECT')
    for o in clone:o.select_set(True)
    bpy.context.view_layer.objects.active=clone[0];bpy.ops.object.join()
    obj=bpy.context.object;obj.name=name
    obj.data.transform(obj.matrix_world);obj.matrix_world=Matrix.Identity(4)
    bpy.ops.export_scene.fbx(filepath=str(OUT/(name+'.fbx')),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',bake_space_transform=True,apply_scale_options='FBX_SCALE_ALL',bake_anim=False,mesh_smooth_type='OFF',path_mode='STRIP')
    bpy.data.objects.remove(obj,do_unlink=True)
    group=bpy.data.collections.new(name);bpy.context.scene.collection.children.link(group)
    for item in parts:
        for collection in list(item.users_collection):collection.objects.unlink(item)
        group.objects.link(item)
    parts.clear()
build_case();export_mesh('TransitCase')
build_dock();export_mesh('SupplyDock')
for o in bpy.data.collections['TransitCase'].objects:o.location.z+=.129
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'RailSupply.blend'),compress=True)

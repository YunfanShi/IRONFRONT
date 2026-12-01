import bpy
import sys
from pathlib import Path
from mathutils import Vector

workspace = Path(__file__).resolve().parents[4]
inputs = workspace / '输出_火箭筒与AA_减面_2026-10-31'
art = workspace / 'IRONFRONT/UnityProject/Assets/Art/Equipment'
specs = [
    ('Model01_fd465834', 'AntiAirLauncher', .305, -.035, .115, .295, .120, .554742, -.580687),
    ('Model02_8615146f', 'AntiArmorLauncher', .312, -.175, .115, .170, .125, .533065, -.618527),
]
for ident, key, tube_y, grip_z, grip_y, support_z, support_y, muzzle_z, rear_z in specs:
    for lod in range(3):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.gltf(filepath=str(inputs / ident / f'{ident}_LOD{lod}.glb'))
        points = {
            'MountTubeOrigin': (0, tube_y, 0),
            'MountTubeForward': (0, tube_y, 1),
            'MountTubeUp': (0, tube_y + 1, 0),
            'MountRightGrip': (0, grip_y, grip_z),
            'MountLeftGrip': (0, support_y, support_z),
            'MountMuzzle': (0, tube_y, muzzle_z),
            'MountRear': (0, tube_y, rear_z),
        }
        for name, (x, y, z) in points.items():
            obj = bpy.data.objects.new(name, None)
            bpy.context.scene.collection.objects.link(obj)
            obj.location = (x, -z, y)
            obj.empty_display_size = .015
        bpy.ops.object.select_all(action='SELECT')
        bpy.ops.export_scene.fbx(filepath=str(art/key/'Models'/f'{key}_LOD{lod}.fbx'),
            use_selection=True, object_types={'MESH','EMPTY'}, bake_anim=False,
            axis_forward='-Z', axis_up='Y', apply_unit_scale=True,
            apply_scale_options='FBX_SCALE_UNITS', use_tspace=True,
            mesh_smooth_type='OFF', path_mode='RELATIVE', embed_textures=False)
        print('MOUNT_EXPORT',key,lod,flush=True)

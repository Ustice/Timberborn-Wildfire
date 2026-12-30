"""Export the fitted Warden helmet, tank, nozzle and hose with the official Blender exporter.

/Applications/Blender.app/Contents/MacOS/Blender --background --python scripts/art/export_warden_attachments.py
Requires the same installed official timbermesh exporter as export_fire_response.py.
"""
import json
from pathlib import Path
import struct
import sys
import zlib
import bpy
from mathutils.kdtree import KDTree

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
PLUGIN = Path.home() / 'repos/timbermesh/src/timbermesh_blender_plugin'
sys.path.insert(0, str(PLUGIN))
sys.path.insert(0, str(Path(__file__).resolve().parent))
from timbermesh_exporter import Exporter, ExportSettings
from native_materials import IRON, assign_native_materials
import model_pb2
import warden_gear
from warden_helmet import helmet


def verify_origin(objects, node):
    # Slots in the atlas can split a point into several vertices. Every
    # exported point still has to be on the authored mesh in socket space.
    tree = KDTree(sum(len(obj.data.vertices) for obj in objects))
    for obj in objects:
        for vertex in obj.data.vertices:
            x, y, z = obj.matrix_world @ vertex.co
            tree.insert((-x, z, -y), vertex.index)
    tree.balance()
    positions, = (p.data for p in node.vertexProperties if p.name == 'position')
    assert len(positions) == node.vertexCount * 12
    assert max(tree.find(v)[2] for v in struct.iter_unpack('<fff', positions)) < 1e-6


output = ROOT / 'src/Wildfire.Timberborn/Data/Equipment/FireResponse'
output.mkdir(parents=True, exist_ok=True)
report = []
for name, build in [('WardenHelmet', helmet), ('WardenTank', warden_gear.harness),
                    ('WardenWand', warden_gear.wand), ('WardenHose', warden_gear.hose)]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if name == 'WardenTank':
        bpy.ops.import_scene.gltf(filepath=str(ROOT / 'art/fire-response/attachments/WardenTank.glb'))
    build()
    meshes = [obj for obj in bpy.context.scene.objects if obj.type == 'MESH']
    for obj in meshes:
        assign_native_materials(obj, IRON)
    bpy.context.view_layer.update()
    target = output / (name + '.IronTeeth.timbermesh')
    # Keep source origin; attachment wrappers, not source geometry, will own fitting.
    Exporter.export_collection(bpy.context.scene.collection, str(target),
        ExportSettings(bpy.context, True, False, False))
    model = model_pb2.Model()
    model.ParseFromString(zlib.decompress(target.read_bytes()))
    node, = model.nodes
    verify_origin(meshes, node)
    materials = sorted({mesh.material for node in model.nodes for mesh in node.meshes})
    assert materials and set(materials) <= set(IRON.values())
    assert all(not node.vertexAnimations and not node.nodeAnimations for node in model.nodes)
    triangles = sum(len(mesh.indices) // 3 for node in model.nodes for mesh in node.meshes)
    report.append({'model': name, 'triangles': triangles, 'materials': materials})

assert [part['triangles'] for part in report] == [942, 3652, 460, 268]
print('WILDFIRE_WARDEN_NATIVE_EXPORT ' + json.dumps(report))

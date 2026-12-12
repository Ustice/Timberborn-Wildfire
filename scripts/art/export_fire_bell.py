"""Rebuild the gameplay Fire Bell with three movable parts using Blender and Timbermesh."""
from pathlib import Path
import sys
import zlib
import bpy
from mathutils import Vector

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(Path.home() / 'repos/timbermesh/src/timbermesh_blender_plugin'))
sys.path.insert(0, str(Path(__file__).resolve().parent))
from timbermesh_exporter import Exporter, ExportSettings
from native_materials import FOLK, assign_native_materials
import model_pb2
import bell_mechanism as bell

art = ROOT / 'art/fire-response'
target = ROOT / 'src/Wildfire.Timberborn/Data/Buildings/FireResponse/FireBell.Folktails.timbermesh'
mapping = dict(FOLK, ochre='BaseWood_Yellow.Folktails')
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(art / 'FireBell_Folktails.glb'))
bell.add_mechanism()
scene = bpy.context.scene
bpy.context.view_layer.update()
objects = [o for o in scene.objects if o.type == 'MESH']
ground = min((obj.matrix_world @ Vector(c)).z for obj in objects for c in obj.bound_box)
shift = Vector((-1, -1, -ground))
for obj in objects:
    assign_native_materials(obj, mapping)
    world = obj.matrix_world.copy()
    world.translation += shift
    obj.parent = None
    obj.matrix_world = world
bpy.context.view_layer.update()


def pivot(name, point, meshes, parent=None):
    node = bpy.data.objects.new(name, None)
    scene.collection.objects.link(node)
    node.parent = parent
    node.location = shift + Vector(point) - (parent.matrix_world.translation if parent else Vector())
    bpy.context.view_layer.update()
    for part in meshes:
        obj = scene.objects[part]
        world = obj.matrix_world.copy()
        obj.parent = node
        obj.matrix_world = world
    bpy.context.view_layer.update()
    return node


# The hanging assembly turns about the transverse suspension axle.
yoke = pivot('#AlarmYoke', bell.AXLE, bell.SHELL_PARTS)
pivot('#AlarmStriker', bell.HINGE, bell.STRIKER_PARTS, yoke)
pivot('#AlarmPull', bell.PULL, bell.ROPE_PARTS, yoke)

Exporter.export_collection(scene.collection, str(target), ExportSettings(bpy.context, True, False, False))
model = model_pb2.Model()
model.ParseFromString(zlib.decompress(target.read_bytes()))
assert {n.name for n in model.nodes if n.meshes} == {'Scene Collection', '#AlarmYoke', '#AlarmStriker', '#AlarmPull'}
assert all(mesh.material in mapping.values() for n in model.nodes for mesh in n.meshes)
assert sum(len(m.indices) // 3 for n in model.nodes for m in n.meshes) == sum(len(o.data.loop_triangles) for o in objects)

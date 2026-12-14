"""Export both playable buildings with independent, locally hinged Timbermesh parts."""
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
from native_materials import FOLK, IRON, assign_native_materials
import model_pb2
import bell_mechanism as bell
import station_gauge as gauge

ART = ROOT / 'art/fire-response'
OUTPUT = ROOT / 'src/Wildfire.Timberborn/Data/Buildings/FireResponse'


def export(source, name, width, mapping, prepare, parts):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(ART / source))
    prepare()
    scene = bpy.context.scene
    bpy.context.view_layer.update()
    objects = [o for o in scene.objects if o.type == 'MESH']
    ground = min((obj.matrix_world @ Vector(c)).z for obj in objects for c in obj.bound_box)
    shift = Vector((-width / 2, -width / 2, -ground))
    for obj in objects:
        assign_native_materials(obj, mapping)
        world = obj.matrix_world.copy()
        world.translation += shift
        obj.parent = None
        obj.matrix_world = world
    bpy.context.view_layer.update()

    # The official exporter keeps # nodes while batching everything else.
    for key, point, meshes, parent in parts:
        node = bpy.data.objects.new(key, None)
        scene.collection.objects.link(node)
        node.parent = scene.objects[parent] if parent else None
        node.location = shift + Vector(point) - (node.parent.matrix_world.translation if parent else Vector())
        bpy.context.view_layer.update()
        for part in meshes:
            obj = scene.objects[part]
            world = obj.matrix_world.copy()
            obj.parent = node
            obj.matrix_world = world
        bpy.context.view_layer.update()

    target = OUTPUT / (name + '.timbermesh')
    Exporter.export_collection(scene.collection, str(target), ExportSettings(bpy.context, True, False, False))
    model = model_pb2.Model()
    model.ParseFromString(zlib.decompress(target.read_bytes()))
    assert {n.name for n in model.nodes if n.meshes} == {'Scene Collection', *(key for key, *_ in parts)}
    # The preview loads both factions' atlases. A real colony loads one.
    faction = name.rsplit('.', 1)[1]
    for node in model.nodes:
        for mesh in node.meshes:
            assert mesh.material in mapping.values()
            assert '.' not in mesh.material or mesh.material.endswith('.' + faction), (name, mesh.material)
    assert sum(len(m.indices) // 3 for n in model.nodes for m in n.meshes) == sum(len(o.data.loop_triangles) for o in objects)


export('FireBell_Folktails.glb', 'FireBell.Folktails', 2, dict(FOLK, ochre='BaseWood_Yellow.Folktails'),
       bell.add_mechanism, [
           ('#AlarmYoke', bell.AXLE, bell.SHELL_PARTS, None),
           ('#AlarmStriker', bell.HINGE, bell.STRIKER_PARTS, '#AlarmYoke'),
           ('#AlarmPull', bell.PULL, bell.ROPE_PARTS, '#AlarmYoke'),
       ])
export('WardenStation_Ironteeth.glb', 'WardenStation.IronTeeth', 3, dict(IRON, brass='BaseMetal.IronTeeth'),
       gauge.add_gauge, [('#WaterLevel', gauge.FOOT, ['Float tab'], None)])

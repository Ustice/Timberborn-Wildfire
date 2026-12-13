"""Blender background script. Standing thermometers and air samplers for the Automation group."""
from pathlib import Path
import math
import sys
import zlib
import bpy

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(Path.home() / 'repos/timbermesh/src/timbermesh_blender_plugin'))
sys.path.insert(0, str(Path(__file__).resolve().parent))
from timbermesh_exporter import Exporter, ExportSettings
from native_materials import assign_native_materials
import model_pb2


def finish(label, material):
    obj = bpy.context.object
    obj.name = label
    obj.data.materials.append(bpy.data.materials.get(material) or bpy.data.materials.new(material))
    return obj


def board(label, material, location, size):
    bpy.ops.mesh.primitive_cube_add(location=location, size=1)
    bpy.context.object.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return finish(label, material)


def lathe(label, material, bottom, top, r, s=None, sides=12):
    bpy.ops.mesh.primitive_cone_add(vertices=sides, radius1=r, radius2=r if s is None else s,
                                   depth=top-bottom, location=(0, 0, (top+bottom)/2))
    return finish(label, material)


def thermometer(folk):
    lathe('Core', 'metal', .11, .996, .136)
    for z in (.69, .778, .866):
        lathe('Heat fin', 'paint', z, z+.045, .265, .234, 10 if folk else 8)
    # Thermometer scale on both faces, with a bulb and three calibration marks.
    for side in (-1, 1):
        board('Enamel', 'scale', (0, .276*side, .526), (.196, .045, .622))
        board('Stem', 'paint', (-.03, .31*side, .56), (.046, .038, .465))
        for z in (.48, .6, .72):
            board('Mark', 'metal', (.054, .31*side, z), (.067, .025, .019))
        bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=.075, depth=.044,
            location=(-.025, .318*side, .34), rotation=(math.pi/2, 0, 0))
        finish('Bulb', 'paint')


def sampler(folk):
    # Radial air intake with four louvres and two flared collection horns.
    lathe('Foot ring', 'paint', .15, .22, .244, .195)
    lathe('Barrel', 'frame', .195, .954, .16, .167)
    for z in (.34, .435, .53, .625):
        lathe('Louvre', 'scale', z, z+.051, .287, .221, 16 if folk else 8)
    for side in (-1, 1):
        for label, material, start, end, inner, outer in [
            ('Duct', 'metal', .105, .258, .068, .068),
            ('Horn', 'paint', .257, .389, .068, .164),
            ('Lip', 'metal', .389, .423, .177, .177),
            ('Mesh', 'frame', .423, .428, .136, .136),
        ]:
            obj = lathe(label, material, start, end, inner, outer)
            obj.rotation_euler.y = side * math.pi / 2
            obj.location = (side * (start+end)/2, 0, .82)
    lathe('Hood', 'metal', .875, .963, .278, .174)


def build(faction, name, instrument):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    folk = faction == 'Folktails'
    palette = {
        'frame': 'BaseWood_Brown.Folktails' if folk else 'BaseWood_DarkBrown.IronTeeth',
        'metal': 'BaseMetal.' + faction,
        'paint': 'BaseWood_Yellow.Folktails' if folk else 'Plaster_Orange.IronTeeth',
        'scale': 'Plaster_White.' + faction,
        'lens': 'WindowsAtlas.' + faction,
    }
    # Squared footing, splayed supports and a finned collector below the lantern.
    board('Foot', 'frame', (0, 0, .043), (.78, .78, .086))
    board('Shoe', 'metal', (0, 0, .102), (.65, .65, .045))
    for x in (-1, 1):
        for y in (-1, 1):
            leg = board('Brace', 'frame' if folk else 'metal', (.177*x, .177*y, .494), (.096, .096, .777))
            leg.rotation_euler = (.22*y, -.22*x, 0)
    instrument(folk)
    lathe('Neck', 'metal', .924, 1.02, .138, .222)
    lathe('Seat', 'frame', 1.02, 1.075, .239)
    lathe('Lantern', 'lens', 1.074, 1.537, .229, .229, 16)
    lathe('Rim', 'metal', 1.535, 1.59, .245, .222)
    lathe('Cap', 'metal', 1.59, 1.629, .222, .142)

    scene = bpy.context.scene
    bpy.context.view_layer.update()
    objects = list(scene.objects)
    for obj in objects:
        assign_native_materials(obj, palette)
        if obj.name == 'Lantern':
            # Interior of the bright circular lens on each faction's lighting map.
            mesh = obj.data
            for face in mesh.polygons:
                if abs(face.normal.z) > .01:
                    continue
                face.use_smooth = True
                for index in face.loop_indices:
                    v = mesh.vertices[mesh.loops[index].vertex_index].co
                    mesh.uv_layers.active.data[index].uv = (.375 + .008 * math.atan2(v.y, v.x), .875 + .1 * v.z)
    target = ROOT / 'src/Wildfire.Timberborn/Data/Buildings/FireResponse' / f'{name}.{faction}.timbermesh'
    Exporter.export_collection(scene.collection, str(target), ExportSettings(bpy.context, True, False, False))
    model = model_pb2.Model()
    model.ParseFromString(zlib.decompress(target.read_bytes()))
    meshes = [mesh for node in model.nodes for mesh in node.meshes]
    assert {mesh.material for mesh in meshes} == set(palette.values())
    assert sum(len(mesh.indices)//3 for mesh in meshes) == sum(len(o.data.loop_triangles) for o in objects)


for faction in ['Folktails', 'IronTeeth']:
    build(faction, 'HeatSensor', thermometer)
    build(faction, 'AirQualitySensor', sampler)

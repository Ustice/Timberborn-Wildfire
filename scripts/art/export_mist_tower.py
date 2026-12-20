"""Folktails mist tower. Run with Blender in background mode."""
from math import cos, pi, sin
from pathlib import Path
import sys
import zlib

import bpy
from mathutils import Vector

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path.home() / 'repos/timbermesh/src/timbermesh_blender_plugin'))
sys.path.insert(0, str(Path(__file__).resolve().parent))
from timbermesh_exporter import Exporter, ExportSettings
from native_materials import assign_native_materials
import model_pb2

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / 'src/Wildfire.Timberborn/Data/Buildings/FireResponse/MistTower.Folktails.timbermesh'
PALETTE = {
    'frame': 'BaseWood_Brown.Folktails',
    'stave': 'BaseWood_LightBrown.Folktails',
    'brass': 'BaseMetal.Folktails',
    'yellow': 'BaseWood_Yellow.Folktails',
    'reed': 'ThatchedRoof.Folktails',
    'lime': 'Plaster_White.Folktails',
}


def part(name, surface):
    obj = bpy.context.object
    obj.name = name
    obj.data.materials.append(bpy.data.materials.get(surface) or bpy.data.materials.new(surface))
    return obj


def plank(name, surface, center, size):
    bpy.ops.mesh.primitive_cube_add(location=center, size=1)
    bpy.context.object.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return part(name, surface)


def beam(name, surface, a, b, width):
    a, b = Vector(a), Vector(b)
    obj = plank(name, surface, (a + b) / 2, (width, width, (b - a).length))
    obj.rotation_euler = (b - a).to_track_quat('Z', 'Y').to_euler()


def pipe(name, surface, a, b, r, end=None, sides=12):
    a, b = Vector(a), Vector(b)
    bpy.ops.mesh.primitive_cone_add(vertices=sides, radius1=r, radius2=end if end else r,
                                    depth=(b - a).length, location=(a + b) / 2)
    obj = part(name, surface)
    obj.rotation_euler = (b - a).to_track_quat('Z', 'Y').to_euler()


def ring(name, surface, z, top, radius, end=None):
    pipe(name, surface, (0, 0, z), (0, 0, top), radius, end, 16)


def scaffold():
    for i in range(9):
        plank('Pump deck', 'stave', (0, (i - 4) * .195, .084), (1.78, .188, .12))
    for x in (-1, 1):
        for y in (-1, 1):
            plank('Foot', 'lime', (.72*x, .72*y, .13), (.32, .32, .26))
            beam('Splayed post', 'frame', (.72*x, .72*y, .25), (.55*x, .55*y, 1.42), .17)
            plank('Joint', 'yellow', (.57*x, .57*y, 1.29), (.235, .235, .12))
        for y in (-1, 1):
            beam('Knee brace', 'stave', (.625*x, .605*y, .93), (.625*x, .14*y, 1.4), .105)
        plank('Ledger', 'frame', (.56*x, 0, 1.4), (.19, 1.76, .15))
        plank('Bearer', 'stave', (0, .56*x, 1.54), (1.68, .19, .14))
    # A treadwheel drives the low pump. Leave a clear approach under the eaves.
    for y in (-.38, .1):
        for j in range(12):
            a = j * pi / 6
            b = a + pi / 6
            beam('Tread rim', 'frame', (.48*cos(a), y, .7 + .48*sin(a)),
                 (.48*cos(b), y, .7 + .48*sin(b)), .076)
            if j % 2 == 0:
                beam('Spoke', 'yellow', (0, y, .7), (.47*cos(a), y, .7 + .47*sin(a)), .06)
            if y < 0:
                tread = plank('Footboard', 'stave', (.46*cos(a), -.14, .7 + .46*sin(a)), (.063, .49, .18))
                tread.rotation_euler.y = -a
    pipe('Axle', 'brass', (0, -.59, .7), (0, .42, .7), .091)
    for y in (-.51, .32):
        plank('Bearing', 'frame', (0, y, .44), (.17, .12, .62))


def cistern():
    ring('Vat', 'frame', 1.6, 2.43, .69)
    for i in range(16):
        a = i * pi / 8
        board = plank('Stave', 'stave', (.69*cos(a), .69*sin(a), 2.01), (.06, .263, .83))
        board.rotation_euler.z = a
    for z in (1.68, 2.28):
        ring('Hoop', 'brass', z, z+.078, .754)
    ring('Painted stripe', 'yellow', 1.92, 2.065, .745)
    ring('Fascia', 'frame', 2.395, 2.49, .88)
    ring('Reed skirt', 'reed', 2.443, 2.685, .945, .52)
    ring('Reed cap', 'reed', 2.614, 2.861, .713, .202)
    ring('Crown', 'yellow', 2.832, 2.915, .244, .191)
    ring('Cap', 'brass', 2.915, 2.977, .168, .09)


def spray_bar():
    for side in (-1, 1):
        x = .54 * side
        pipe('Pump riser', 'brass', (x, .695, .21), (x, .695, 2.15), .047)
        pipe('Feed', 'brass', (x, .4, 2.15), (x, .828, 2.15), .063)
        for z in (.4, 1.14, 1.79):
            pipe('Collar', 'yellow', (x, .695, z), (x, .695, z+.077), .083)
    pipe('Manifold', 'brass', (-.9, .825, 2.15), (.9, .825, 2.15), .066)
    for i in range(6):
        x = (i - 2.5) * .315
        pipe('Rose', 'yellow', (x, .825, 2.15), (x, .952, 2.092), .05, .117)
        pipe('Perforated plate', 'brass', (x, .952, 2.092), (x, .969, 2.084), .093)


bpy.ops.wm.read_factory_settings(use_empty=True)
scaffold()
cistern()
spray_bar()
scene = bpy.context.scene
bpy.context.view_layer.update()
# Timbermesh maps Blender +Y to world -Z. Turn the entire assembly
# so the spray bar faces the blueprint entrance (+Z).
for obj in scene.objects:
    obj.location.x *= -1
    obj.location.y *= -1
    obj.rotation_euler.z += pi
    assign_native_materials(obj, PALETTE)
bpy.context.view_layer.update()
Exporter.export_collection(scene.collection, str(OUTPUT), ExportSettings(bpy.context, True, False, False))
model = model_pb2.Model()
model.ParseFromString(zlib.decompress(OUTPUT.read_bytes()))
meshes = [mesh for node in model.nodes for mesh in node.meshes]
assert {mesh.material for mesh in meshes} == set(PALETTE.values())
assert sum(len(mesh.indices)//3 for mesh in meshes) == sum(len(o.data.loop_triangles) for o in scene.objects)

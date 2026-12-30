"""Folktails mist tower. Run with Blender in background mode."""
from math import cos, pi, sin
from pathlib import Path
import sys
import zlib

import bpy
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path.home() / 'repos/timbermesh/src/timbermesh_blender_plugin'))
sys.path.insert(0, str(Path(__file__).resolve().parent))
from timbermesh_exporter import Exporter, ExportSettings
from building_footprint import check_footing, place_building, positions
from native_materials import assign_native_materials
from fire_woodwork import beam, pipe, plank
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
    pipe('Axle', 'brass', (0, -.59, .7), (0, .48, .7), .091)
    for y in (-.51, .32):
        plank('Bearing', 'frame', (0, y, .44), (.17, .12, .62))


def pump():
    # The crank runs in front of the wheel. Feed the two risers from
    # one cylinder on the deck.
    beam('Crank', 'yellow', (0, .45, .70), (.18, .45, .53), .065)
    pipe('Crank pin', 'brass', (.18, .42, .53), (.18, .55, .53), .047, sides=8)
    beam('Rod', 'brass', (.18, .52, .53), (0, .695, .43), .052)
    pipe('Cylinder', 'yellow', (0, .695, .15), (0, .695, .37), .128)
    pipe('Gland', 'brass', (0, .695, .35), (0, .695, .39), .14)
    pipe('Piston', 'brass', (0, .695, .39), (0, .695, .451), .046)
    pipe('Supply', 'brass', (-.58, .695, .234), (.58, .695, .234), .055)


def shell(name, surface, strips):
    # Each strip runs along the profile. Connect adjacent strips around
    # the axis, leaving the ends open where they meet a supporting part.
    width = len(strips[0])
    points = [point for strip in strips for point in strip]
    faces = []
    for start in range(0, len(points), width):
        other = (start + width) % len(points)
        for i in range(width-1):
            a, b = start + i, other + i
            faces.append((a, b, b+1, a+1))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(points, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    mesh.materials.append(bpy.data.materials.get(surface) or bpy.data.materials.new(surface))


def thatch(name, bottom, top, radius, tip):
    # A thick, uneven cut edge and the folds of tied bundles.
    strips = []
    for i in range(32):
        a = i * pi / 16
        fold = .029 * (i % 2)
        edge = bottom + .014*sin(5*a) + fold * .5
        section = ((radius-.14, edge+.022), (radius-.045, edge),
                   (radius-fold, edge+.066), (tip-.4*fold, top))
        strips.append([(r*cos(a), r*sin(a), z) for r, z in section])
    shell(name, 'reed', strips)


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
    thatch('Reed skirt', 2.409, 2.683, .945, .51)
    thatch('Reed cap', 2.59, 2.872, .721, .182)
    ring('Binding', 'frame', 2.765, 2.8, .489, .401)
    ring('Crown', 'yellow', 2.832, 2.915, .244, .191)
    ring('Cap', 'brass', 2.915, 2.96, .168, .09)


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
        # The droplets in MistPresentation start at these six mouths.
        pipe('Neck', 'brass', (x, .825, 2.15), (x, .872, 2.084), .042, sides=8)
        pipe('Rose', 'yellow', (x, .85, 2.084), (x, .932, 2.084), .044, .112)
        profile = ((.11, .915), (.117, .95), (.098, .969), (.047, .969), (.036, .93))
        shell('Jet', 'brass', [[(x+r*cos(a), y, 2.084-r*sin(a)) for r, y in profile]
                               for a in (j*pi/6 for j in range(12))])


def check_jets(node):
    # Ray-test the actual exported geometry. Each drop starts inside a
    # recessed opening with a metal rim on either side.
    vertices = positions(node)
    check_footing(vertices, 2)
    faces = [m.indices[i:i+3] for m in node.meshes for i in range(0, len(m.indices), 3)]
    surface = BVHTree.FromPolygons(vertices, faces, all_triangles=True)
    for i in range(6):
        x = 1 + (i - 2.5) * .315
        for offset in (-.07, 0, .07):
            point, *_ = surface.ray_cast((x + offset, 2.084, 2.1), (0, 0, -1))
            expected = 1.932 if offset == 0 else 1.969
            assert point and abs(point.z - expected) < .001, (i, offset, point)


bpy.ops.wm.read_factory_settings(use_empty=True)
scaffold()
pump()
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
place_building(scene.objects, OUTPUT)
bpy.context.view_layer.update()
Exporter.export_collection(scene.collection, str(OUTPUT), ExportSettings(bpy.context, True, False, False))
model = model_pb2.Model()
model.ParseFromString(zlib.decompress(OUTPUT.read_bytes()))
meshes = [mesh for node in model.nodes for mesh in node.meshes]
assert {mesh.material for mesh in meshes} == set(PALETTE.values())
assert sum(len(mesh.indices)//3 for mesh in meshes) == sum(len(o.data.loop_triangles) for o in scene.objects)
node, = model.nodes
check_jets(node)

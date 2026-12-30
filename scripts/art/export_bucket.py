"""Export the Folktails brigade pail and its independently visible water surface."""
from math import cos, sin, tau
from pathlib import Path
import sys
import zlib

import bpy
import bmesh

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path.home() / 'repos/timbermesh/src/timbermesh_blender_plugin'))
sys.path.insert(0, str(Path(__file__).resolve().parent))
from timbermesh_exporter import Exporter, ExportSettings
from fire_woodwork import pipe
from native_materials import FOLK, assign_native_materials
import model_pb2

destination = Path(__file__).resolve().parents[2] / 'src/Wildfire.Timberborn/Data/Equipment/FireResponse'
FINISHES = dict(FOLK, yellow='BaseWood_Yellow.Folktails')
STAVES = 12


def ring(radius, height, *, zigzag=0, seam=None):
    # Only the exposed lip needs extra vertices for the individual stave ends.
    points = []
    for i in range(STAVES):
        z = height + (zigzag if i % 2 else -zigzag)
        for offset in ((0, .06, .94) if seam else (0,)):
            r, h = seam if seam and offset == 0 else (radius, z)
            angle = tau * (i + offset - .5) / STAVES
            points.append((r * cos(angle), r * sin(angle), h))
    return points


def vessel():
    # Each finish covers the strip up to its ring. The chevron is part of
    # the wall, so there is no second shell under the brigade markings.
    profile = [
        ('wood', ring(.155, .000)),
        ('plank', ring(.160, .012)),
        ('plank', ring(.164, .042)),
        ('metal', ring(.177, .048)),
        ('metal', ring(.179, .075)),
        ('metal', ring(.167, .080)),
        ('yellow', ring(.173, .135, zigzag=.026)),
        ('wood', ring(.179, .183, zigzag=.026)),
        ('yellow', ring(.186, .246)),
        ('metal', ring(.201, .250)),
        ('metal', ring(.203, .281)),
        ('metal', ring(.190, .281, seam=(.185, .281))),
        ('plank', ring(.193, .322, seam=(.188, .313))),
        ('plank', ring(.188, .328, seam=(.183, .319))),
        ('plank', ring(.159, .328, seam=(.165, .319))),
        ('plank', ring(.151, .293, seam=(.151, .293))),
        ('plank', ring(.131, .032, seam=(.131, .032))),
    ]
    points = []
    faces = []
    finishes = []
    previous = []
    for finish, row in profile:
        current = list(range(len(points), len(points) + len(row)))
        points.extend(row)
        if not previous:
            faces.append(tuple(reversed(current)))
        elif len(previous) == len(current):
            for i in range(len(row)):
                faces.append((previous[i-1], previous[i], current[i], current[i-1]))
        else:
            # The flat shoulder of the upper hoop joins the two resolutions.
            assert len(current) == len(previous) * 3
            for i in range(len(previous)):
                j = 3 * i
                faces.append((previous[i-1], previous[i], current[j], current[j-1], current[j-2], current[j-3]))
        finishes.extend([finish] * (len(faces) - len(finishes)))
        previous = current
    faces.append(tuple(previous))
    finishes.append('wood')

    mesh = bpy.data.meshes.new('Staves and ironwork')
    mesh.from_pydata(points, [], faces)
    mesh.update()
    solid = bmesh.new()
    solid.from_mesh(mesh)
    assert all(edge.is_contiguous for edge in solid.edges) and solid.calc_volume(signed=True) > 0
    solid.free()
    bpy.context.collection.objects.link(bpy.data.objects.new(mesh.name, mesh))
    for name in dict.fromkeys(finishes):
        mesh.materials.append(bpy.data.materials.new(name))
    for face, name in zip(mesh.polygons, finishes, strict=True):
        face.material_index = mesh.materials.find(name)


def bail():
    # The native carry pose cradles the staves in both hands. Rest the
    # bail against the front hoop (-Y) so it clears the muzzle and water.
    pipe('Hand grip', 'plank', (-.079, -.209, .222), (.079, -.209, .222), .025, sides=8)
    bow = [(.204, 0, .280), (.208, -.065, .265), (.178, -.126, .241),
           (.135, -.178, .229), (.074, -.209, .222)]
    for side in (-1, 1):
        pipe('Hinge', 'metal', (.178*side, 0, .28), (.211*side, 0, .28), .031, sides=8)
        pipe('Pin', 'wood', (.209*side, 0, .28), (.213*side, 0, .28), .016, sides=6)
        pipe('Socket', 'metal', (.065*side, -.209, .222), (.081*side, -.209, .222), .027, sides=8)
        curve = bpy.data.curves.new('Bail', 'CURVE')
        curve.dimensions = '3D'
        curve.bevel_depth = .012
        curve.bevel_resolution = 0
        line = curve.splines.new('POLY')
        line.points.add(len(bow) - 1)
        for point, (x, y, z) in zip(line.points, bow, strict=True):
            point.co = (side*x, y, z, 1)
        obj = bpy.data.objects.new('Bail', curve)
        bpy.context.collection.objects.link(obj)
        curve.materials.append(bpy.data.materials['metal'])
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)
        bpy.ops.object.convert(target='MESH')
        obj.select_set(False)


def export_pail():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    vessel()
    bail()
    for obj in bpy.context.scene.objects:
        obj.location.x -= .5
        obj.location.y -= .5
        assign_native_materials(obj, FINISHES)
    bpy.context.view_layer.update()
    target = destination / 'BrigadeBucket.Folktails.timbermesh'
    Exporter.export_collection(bpy.context.scene.collection, str(target),
                               ExportSettings(bpy.context, True, False, False))
    model = model_pb2.Model.FromString(zlib.decompress(target.read_bytes()))
    node, = model.nodes
    assert {mesh.material for mesh in node.meshes} == {FINISHES[k] for k in ('plank', 'metal', 'yellow', 'wood')}
    assert sum(len(mesh.indices) // 3 for mesh in node.meshes) <= 1100


export_pail()

# The carry rig centers both parts at (.5, .5). The exporter negates X and Y.
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.mesh.primitive_cylinder_add(vertices=24, radius=.154, depth=.016,
                                   location=(-.5, -.5, .285))
water = bpy.context.object
water.name = "WaterSurface"
water.data.materials.append(bpy.data.materials.new("Water"))
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
target = destination / 'BrigadeWater.Folktails.timbermesh'
Exporter.export_collection(bpy.context.scene.collection, str(target),
                           ExportSettings(bpy.context, True, False, False))
model = model_pb2.Model()
model.ParseFromString(zlib.decompress(target.read_bytes()))
meshes = [mesh for node in model.nodes for mesh in node.meshes]
assert {mesh.material for mesh in meshes} == {'Water'}
assert sum(len(mesh.indices) // 3 for mesh in meshes) == 92

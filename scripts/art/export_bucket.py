"""Stage the authored open pail and export its removable water surface at the same origin."""
from pathlib import Path
import math
import tempfile
import sys
import zlib

import bpy

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(Path.home() / 'repos/timbermesh/src/timbermesh_blender_plugin'))
from timbermesh_exporter import Exporter, ExportSettings
import model_pb2

destination = ROOT / 'src/Wildfire.Timberborn/Data/Equipment/FireResponse'
source = ROOT / 'art/fire-response/game-mod/Buildings/WildfirePreview/BrigadeBucket.timbermesh'

def mark_pail():
    # A bright sleeve between the iron hoops, visible from every approach.
    # The zigzag also identifies the brigade under the selection tint.
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mesh = bpy.data.meshes.new('Brigade band')
    vertices, faces = [], []
    sides = 24
    for i in range(sides):
        angle = math.tau * i / sides
        tip = .025 * (abs(i % 4 - 2) - 1)
        for height in (.072, .135 + tip, .185 + tip, .25):
            vertices.append((-.5 + .198 * math.cos(angle), -.5 + .198 * math.sin(angle), height))
        for row in range(3):
            a, b = i * 4 + row, (i + 1) % sides * 4 + row
            faces.append((a, b, b + 1, a + 1))
    mesh.from_pydata(vertices, [], faces)
    bpy.context.scene.collection.objects.link(bpy.data.objects.new(mesh.name, mesh))
    mesh.materials.append(bpy.data.materials.new('BaseWood_Yellow.Folktails'))
    mesh.materials.append(bpy.data.materials.new('BaseWood_Brown.Folktails'))
    uv = mesh.uv_layers.new(name='NativeAtlas')
    for face in mesh.polygons:
        face.material_index = int(face.index % 3 == 1)
        for i, coords in zip(face.loop_indices, ((.529, .56), (.547, .56), (.547, .59), (.529, .59))):
            uv.data[i].uv = coords
    bpy.context.view_layer.update()
    band = model_pb2.Model()
    with tempfile.TemporaryDirectory() as tmp:
        path = Path(tmp) / 'band.timbermesh'
        Exporter.export_collection(bpy.context.scene.collection, str(path),
                                   ExportSettings(bpy.context, True, False, False))
        band.ParseFromString(zlib.decompress(path.read_bytes()))
    node, = band.nodes
    assert sum(len(mesh.indices) for mesh in node.meshes) == sides * 3 * 6
    pail = model_pb2.Model()
    pail.ParseFromString(zlib.decompress(source.read_bytes()))
    assert len(pail.nodes) == 1
    node.name, node.parent = 'Brigade band', 0
    pail.nodes.append(node)
    (destination / 'BrigadeBucket.Folktails.timbermesh').write_bytes(zlib.compress(pail.SerializeToString()))


mark_pail()

# The static preview occupies the middle of a 1x1 tile. In Blender the
# exporter negates X and Y, and the barrel rim sits 0.328 above its base.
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

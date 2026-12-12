"""Stage the authored open pail and export its removable water surface at the same origin."""
from pathlib import Path
import shutil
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
shutil.copyfile(source, destination / 'BrigadeBucket.Folktails.timbermesh')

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

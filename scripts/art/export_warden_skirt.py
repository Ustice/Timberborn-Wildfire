"""Build an isolated Timbermesh fitting sample from the authored Warden coat."""
from pathlib import Path
import sys
import zlib

import bpy

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(Path.home() / "repos/timbermesh/src/timbermesh_blender_plugin"))
sys.path.insert(0, str(Path(__file__).resolve().parent))
from timbermesh_exporter import Exporter, ExportSettings
from native_materials import IRON, assign_native_materials
import model_pb2

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(ROOT / "art/fire-response/attachments/WardenSkirt.glb"))

# Use the same four atlas regions that are already on the Warden gear.
# Name the cloth before UV mapping so it uses the plain navy fabric.
sources = {
    "Indigo canvas": "uniform", "Blue steel": "metal", "Ochre enamel": "red",
    "Worn copper": "rust", "Bright brass": "iron", "Oiled leather": "darkwood", "Seams": "edge",
}
for name, key in sources.items():
    bpy.data.materials[name].name = key

panels = {}
triangles = 0
for obj in bpy.context.scene.objects:
    if obj.type != "MESH":
        continue
    triangles += len(obj.data.loop_triangles)
    assign_native_materials(obj, IRON)
    # Keep one renderer. Store the hinge for each panel and its stud in
    # spare UV channels. The native material reads the first UV as usual.
    panel = obj.parent or obj
    pivot = (0, 0, 0)
    if panel.name.startswith("Hem "):
        x, y, z = panel.location
        pivot = (-x, z, -y)
        panels[panel.name] = pivot
    assert len(obj.data.uv_layers) == 1
    uv1 = obj.data.uv_layers.new(name="PivotXZ")
    uv2 = obj.data.uv_layers.new(name="PivotY")
    for i in range(len(obj.data.loops)):
        uv1.data[i].uv = (pivot[0], pivot[2])
        uv2.data[i].uv = (pivot[1], 0)
bpy.context.view_layer.update()
assert len(set(panels.values())) == 13

target = ROOT / "artifacts/warden-tailoring/WardenSkirt.IronTeeth.timbermesh"
target.parent.mkdir(parents=True, exist_ok=True)
Exporter.export_collection(bpy.context.scene.collection, str(target), ExportSettings(bpy.context, True, False, False))
model = model_pb2.Model()
model.ParseFromString(zlib.decompress(target.read_bytes()))
meshes = [mesh for node in model.nodes for mesh in node.meshes]
materials = {mesh.material for mesh in meshes}
assert materials == {IRON[key] for key in sources.values()}
assert sum(len(mesh.indices) // 3 for mesh in meshes) == triangles
assert len(model.nodes) == 1 and len(meshes) == 4
print(f"Verified {triangles} triangles, {len(materials)} materials and {len(panels)} pivots in {target}")

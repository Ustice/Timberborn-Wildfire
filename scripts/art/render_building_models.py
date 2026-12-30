"""Render the two illustrated model views on the public Grove board."""
from pathlib import Path
import sys
import bpy
from mathutils import Vector

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import bell_mechanism
import station_gauge
import warden_station

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / 'docs/research/grove'


def illuminate(position, power, size, color):
    bpy.ops.object.light_add(type='AREA', location=position)
    lamp = bpy.context.object
    lamp.rotation_euler = (Vector((0, 0, 1)) - lamp.location).to_track_quat('-Z', 'Y').to_euler()
    lamp.data.energy = power
    lamp.data.size = size
    lamp.data.color = color


def render(name, source, view, file):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(ROOT / 'art/fire-response' / source))
    if name == 'FireBell':
        bell_mechanism.add_mechanism()
    else:
        warden_station.fit_station()
        bpy.context.scene.objects['Float tab'].location.z += station_gauge.TRAVEL
    # Lift small-screen contrast and reflect the native metal and green roof.
    paints = {'brass': (.39, .36, .29), 'ochre': (.96, .44, .04)} if name == 'FireBell' else {
        'darkwood': (.20, .092, .045), 'greenroof': (.085, .265, .165), 'red': (.88, .173, .046)}
    for key, rgb in paints.items():
        material = bpy.data.materials[key]
        material.use_nodes = True
        shader = next(n for n in material.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        shader.inputs['Base Color'].default_value = (*rgb, 1)
    scene = bpy.context.scene
    bpy.context.view_layer.update()
    points = [obj.matrix_world @ Vector(corner) for obj in scene.objects if obj.type == 'MESH'
              for corner in obj.bound_box]
    bpy.ops.object.camera_add(location=view)
    camera = bpy.context.object
    scene.camera = camera
    camera.data.type = 'ORTHO'
    camera.rotation_euler = (-Vector(view)).to_track_quat('-Z', 'Y').to_euler()
    bpy.context.view_layer.update()
    projected = [camera.matrix_world.inverted() @ point for point in points]
    x, y = ([v[i] for v in projected] for i in (0, 1))
    camera.data.ortho_scale = max(max(x) - min(x), max(y) - min(y)) * 1.045
    camera.location += camera.rotation_euler.to_matrix() @ Vector(((min(x) + max(x)) / 2, (min(y) + max(y)) / 2, 0))
    illuminate((0, -5, 1), 145, 3, (1, .89, .75))
    illuminate((-4, -6, 7), 780, 4, (1, .88, .71))
    illuminate((5, -3, 3), 410, 5, (.77, .92, 1))
    illuminate((2, 4, 5), 1050, 3, (1, .84, .63))
    scene.world = bpy.data.worlds.new('Skylight')
    scene.world.color = (.45, .5, .56)
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.view_settings.look = 'AgX - Medium High Contrast'
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = 256
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.use_stamp = False
    scene.render.filepath = str(OUTPUT / file)
    bpy.ops.render.render(write_still=True)


OUTPUT.mkdir(parents=True, exist_ok=True)
render('FireBell', 'FireBell_Folktails.glb', (3, -8, 2.45), 'bell-model.png')
render('WardenStation', 'WardenStation_Ironteeth.glb', (4, -8, 3.25), 'station-model.png')

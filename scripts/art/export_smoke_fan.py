"""Iron Teeth smoke fan, static cage and separate rotating impeller."""
from math import cos, pi, sin
from pathlib import Path
import sys
import zlib

import bpy

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path.home() / 'repos/timbermesh/src/timbermesh_blender_plugin'))
sys.path.insert(0, str(Path(__file__).resolve().parent))
from timbermesh_exporter import Exporter, ExportSettings
from native_materials import IRON, assign_native_materials
from fire_woodwork import beam, pipe, plank
import model_pb2

OUT = Path(__file__).resolve().parents[2] / 'src/Wildfire.Timberborn/Data/Buildings/FireResponse'
AXLE = 1.42


def band(name, surface, radius, width, depth, y):
    for i in range(16):
        a = (i + .5) * pi / 8
        block = plank(name, surface, (radius * sin(a), y, AXLE + radius * cos(a)),
                      (radius * .403, depth, width))
        block.rotation_euler.y = a


def housing():
    for x in (-1, 1):
        plank('Runner', 'wood', (.32*x, 0, .09), (.23,.88,.18))
        plank('Cast foot', 'iron', (.32*x, .28, .19), (.26,.18,.19))
        beam('Brace', 'wood', (.32*x, -.31, .12), (.4*x, 0, 1.38), .116)
        beam('Brace', 'wood', (.32*x, .31, .12), (.4*x, 0, 1.38), .116)
        pipe('Side port', 'metal', (.31*x, 0, .5), (.49*x, 0, .5), .19, .135)
        pipe('Flange', 'brass', (.42*x, 0, .5), (.465*x, 0, .5), .178)
        beam('Flow arrow', 'stone', (.13*x,.25,.74), (0,.39,.74), .059)
    plank('Gearbox', 'rust', (0, 0, .47), (.66,.76,.46))
    plank('Belt', 'metal', (0,-.23,.94), (.31,.16,1.02))
    pipe('Drive shaft', 'metal', (0,-.49,.5), (0,-.36,.5), .15)
    pipe('Hub', 'metal', (0,-.36,AXLE), (0,.35,AXLE), .123)
    band('Outer shroud','rust',.446,.083,.44,0)
    for side in (-1, 1):
        band('Rim','iron',.453,.081,.064,.235*side)
        band('Trim','brass',.416,.028,.036,.273*side)
        for n in range(4):
            a = n*pi/2 + pi/4
            pipe('Guard', 'metal', (0,.30*side,AXLE),
                 (.444*sin(a),.26*side,AXLE+.444*cos(a)), .017, sides=6)
    pipe('Cone', 'rust', (0,.29,AXLE), (0,.41,AXLE), .146,.067)
    pipe('Fastener', 'brass', (0,.405,AXLE), (0,.432,AXLE), .063,sides=6)
    for sign in (-1,1):
        beam('Exhaust mark','stone',(.1*sign,-.03,1.92), (0,.12,1.92), .054)


def rotor():
    for n in range(6):
        a = n*pi/3
        blade = plank('Paddle', 'stone', (.249*sin(a),0,.249*cos(a)), (.143,.042,.29))
        blade.rotation_euler.y = a
        blade.rotation_euler.rotate_axis('Z', .46)
        lip = plank('Leading edge','brass',(.25*sin(a)+.064*cos(a),.034,.25*cos(a)-.064*sin(a)),
                    (.025,.038,.29))
        lip.rotation_euler.y = a


def export(name, build):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    build()
    scene = bpy.context.scene
    for obj in scene.objects:
        obj.location.x *= -1
        obj.location.y *= -1
        obj.rotation_euler.z += pi
        assign_native_materials(obj, IRON)
    bpy.context.view_layer.update()
    output = OUT / (name + '.IronTeeth.timbermesh')
    Exporter.export_collection(scene.collection, str(output), ExportSettings(bpy.context, True, False, False))
    model = model_pb2.Model()
    model.ParseFromString(zlib.decompress(output.read_bytes()))
    meshes = [mesh for node in model.nodes for mesh in node.meshes]
    assert meshes and {mesh.material for mesh in meshes} <= set(IRON.values())
    assert sum(len(mesh.indices)//3 for mesh in meshes) == sum(len(o.data.loop_triangles) for o in scene.objects)


export('SmokeFan', housing)
export('SmokeRotor', rotor)

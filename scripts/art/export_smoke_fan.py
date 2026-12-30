"""Iron Teeth smoke fan, static cage and separate rotating impeller."""
import json
from math import cos, pi, radians, sin
from pathlib import Path
import sys
import zlib

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path.home() / 'repos/timbermesh/src/timbermesh_blender_plugin'))
sys.path.insert(0, str(Path(__file__).resolve().parent))
from timbermesh_exporter import Exporter, ExportSettings
from building_footprint import check_footing, place_building, positions
from native_materials import IRON, assign_native_materials
from fire_woodwork import beam, pipe, plank
import model_pb2

OUT = Path(__file__).resolve().parents[2] / 'src/Wildfire.Timberborn/Data/Buildings/FireResponse'
AXLE = 1.42


def shroud(name, surface, profile, side=1):
    """Revolve a closed section (depth, radius) around the horizontal axle."""
    sides = 16
    angles = [(i+.5)*pi/8 for i in range(sides)]
    rows = profile if side > 0 else reversed(profile)
    points = [(r*sin(a), side*y, AXLE+r*cos(a)) for y,r in rows for a in angles]
    faces = []
    for row in range(len(profile)):
        start, end = row*sides, (row+1)*sides % len(points)
        for i in range(sides):
            j = (i+1) % sides
            faces.append((start+i, start+j, end+j, end+i))
    part_mesh(name, surface, points, faces)


def part_mesh(name, surface, points, faces):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(points, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(bpy.data.materials.get(surface) or bpy.data.materials.new(surface))
    bpy.context.collection.objects.link(obj)


def drive():
    # Three shaft connections below the impeller. The uprights meet the
    # outside lips of the shroud, clear of the swept volume of the blades.
    for side in (-1, 1):
        x = .32*side
        plank('Runner', 'wood', (x, 0, .09), (.23,.88,.18))
        for y in (-1, 1):
            plank('Cast foot', 'iron', (x, .28*y, .19), (.24,.19,.15))
            beam('Brace', 'wood', (x, .31*y, .18), (.418*side, .189*y, 1.29), .116)
            pipe('Hinge pin', 'metal', (.38*side, .188*y, 1.265), (.492*side, .188*y, 1.265), .063, sides=8)
        pipe('Side port', 'metal', (.31*side, 0, .5), (.49*side, 0, .5), .19, .135)
        pipe('Flange', 'iron', (.405*side, 0, .5), (.458*side, 0, .5), .178)
    plank('Gearbox', 'rust', (0, 0, .47), (.66,.76,.46))
    for height in (.256,.68):
        plank('Cast lip', 'iron', (0, 0, height), (.684,.786,.049))
    plank('Intake', 'wood', (0,.382,.47), (.466,.032,.30))
    for height in (.375,.47,.565):
        slat = plank('Louvre', 'metal', (0,.403,height), (.48,.077,.041))
        slat.rotation_euler.x = -.42
    # Guard the belt between the power takeoff and the rear bearing.
    plank('Belt cover', 'metal', (0,-.284,.96), (.306,.148,.93))
    pipe('Drive shaft', 'metal', (0,-.49,.5), (0,-.355,.5), .15)
    for x in (-.098,.098):
        plank('Raised rib', 'rust', (x,-.36,.987), (.052,.038,.626))


def housing():
    drive()
    shroud('Enamel cowl', 'rust', [(-.224,.486),(.224,.486),(.224,.423),(-.224,.423)])
    for side in (-1,1):
        profile = [(.194,.492),(.255,.492),(.281,.466),(.281,.414),(.195,.414)]
        shroud('Rolled rim', 'iron', profile, side)
        for n in range(4):
            a = n*pi/2 + pi/4
            pipe('Guard', 'metal', (0,.30*side,AXLE), (.45*sin(a),.26*side,AXLE+.45*cos(a)), .017, sides=6)
        # The spindle turns inside the open sleeve behind each guard.
        sleeve = [(.083,.122),(.144,.122),(.144,.095),(.083,.095)]
        shroud('Sleeve', 'metal', sleeve, side)
        pipe('Bearing', 'metal', (0,.14*side,AXLE), (0,.32*side,AXLE), .122)
    pipe('Rear pulley', 'rust', (0,-.302,AXLE), (0,-.377,AXLE), .155)
    pipe('Axle nut', 'iron', (0,-.371,AXLE), (0,-.411,AXLE), .075, sides=6)
    pipe('Nose', 'rust', (0,.29,AXLE), (0,.41,AXLE), .146,.067)
    pipe('Fastener', 'brass', (0,.405,AXLE), (0,.432,AXLE), .063,sides=6)
    # The two chevrons always mark the front tile, including in updraft mode.
    for y in (-.149,.017):
        for x in (-.135,.135):
            beam('Outlet', 'stone', (x,y,1.893), (0,y+.114,1.902), .049)


def rotor():
    pipe('Spindle', 'metal', (0,-.13,0), (0,.13,0), .088)
    pipe('Blade collar', 'metal', (0,-.066,0), (0,.066,0), .145)
    # The chord widens and flattens toward the tip. Each cross-section
    # lists radius, swept offset, half width and pitch in radians.
    stations = [(.123,0,.050,.72),(.229,.013,.084,.60),
                (.337,-.012,.106,.41),(.367,-.033,.080,.35)]
    for n in range(6):
        a = n*pi/3
        points, faces = [], []
        for r, offset, half, pitch in stations:
            for sign, depth in ((-1,-.012),(1,-.012),(1,.012),(-1,.012)):
                tangent = offset + sign*half*cos(pitch) - depth*sin(pitch)
                y = sign*half*sin(pitch) + depth*cos(pitch)
                points.append((r*sin(a)+tangent*cos(a), y, r*cos(a)-tangent*sin(a)))
        for j in range(len(stations)-1):
            for i in range(4):
                k, m = 4*j+i, 4*j+(i+1)%4
                faces.append((k,m,m+4,k+4))
        faces.extend([(3,2,1,0), tuple(range(len(points)-4,len(points)))])
        part_mesh('Curved vane', 'stone', points, faces)


def export(name, build):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    build()
    scene = bpy.context.scene
    # After the exporter converts axes, +Y in the design faces the
    # first tile of FanRange (+Z in Unity). The rotor keeps its own origin.
    for obj in scene.objects:
        obj.location.x *= -1
        obj.location.y *= -1
        obj.rotation_euler.z += pi
        assign_native_materials(obj, IRON)
    output = OUT / (name + '.IronTeeth.timbermesh')
    if name == 'SmokeFan':
        place_building(scene.objects, output)
    bpy.context.view_layer.update()
    Exporter.export_collection(scene.collection, str(output), ExportSettings(bpy.context, True, False, False))
    model = model_pb2.Model()
    model.ParseFromString(zlib.decompress(output.read_bytes()))
    meshes = [mesh for node in model.nodes for mesh in node.meshes]
    assert meshes and {mesh.material for mesh in meshes} <= set(IRON.values())
    assert sum(len(mesh.indices)//3 for mesh in meshes) == sum(len(o.data.loop_triangles) for o in scene.objects)

    node, = model.nodes
    vertices = [Vector(v) for v in positions(node)]
    faces = [mesh.indices[i:i+3] for mesh in meshes for i in range(0, len(mesh.indices), 3)]
    return vertices, faces


def verify_rotation(body, blades):
    # Test the exported parts in the same local frame used by FanRotor.
    blueprint = json.loads((OUT / 'SmokeFan.IronTeeth.blueprint.json').read_text())
    rotor = blueprint['Children']['#Finished']['Children']['Rotor']['TransformSpec']
    pivot = Vector(tuple(rotor['Position'][axis] for axis in 'XYZ'))
    check_footing(body[0], 1)
    assert pivot == Vector((.5, AXLE, .5))
    fixed = BVHTree.FromPolygons(*body, all_triangles=True)
    vertices, faces = blades
    for angle in range(360):
        spin = Matrix.Rotation(radians(angle), 3, 'Z')
        points = [pivot + spin @ point for point in vertices]
        moving = BVHTree.FromPolygons(points, faces, all_triangles=True)
        assert not fixed.overlap(moving), f'Smoke Fan rotor hits housing at {angle} degrees'


verify_rotation(export('SmokeFan', housing), export('SmokeRotor', rotor))

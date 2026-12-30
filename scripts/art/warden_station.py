"""Working fittings for the Iron Teeth station, in the preview GLB's local frame."""
from math import pi

import bpy
from mathutils import Vector

from fire_woodwork import beam, part, pipe, plank
import station_gauge


def hoop(name, paint, center, radius, thickness):
    bpy.ops.mesh.primitive_torus_add(location=center, major_radius=radius, minor_radius=thickness,
                                   major_segments=20, minor_segments=6)
    obj = part(name, paint)
    obj.rotation_euler.x = pi / 2


def roof():
    # Stand the seams proud of the sheathing. The old square battens
    # crowded together at the hips and overlapped the sheet below.
    corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    for i, (x, y) in enumerate(corners):
        u, v = corners[(i+1) % 4]
        eave = Vector((1.43*x, 1.04*y, 1.65))
        cap = Vector((.95*x, .58*y, 2.13))
        count = 8 if x != u else 6
        for j in range(1, count):
            t = j / count
            a = eave.lerp((1.43*u, 1.04*v, 1.65), t)
            b = cap.lerp((.95*u, .58*v, 2.13), t)
            edge = j in (1, count-1)
            beam('Standing seam', 'rust' if edge else 'greenroof', a, b, .079 if edge else .048)
    plank('Vent well', 'darkwood', (0, 0, 2.19), (1.58, .86, .06))
    for y in (-.42, .42):
        plank('Vent rail', 'metal', (0, y, 2.235), (1.65, .08, .13))
    for x in (-.79, .79):
        plank('Vent end', 'rust', (x, 0, 2.235), (.08, .79, .13))
    for i in range(8):
        blade = plank('Louver', 'metal', ((i-3.5)*.187, 0, 2.25), (.16, .8, .043))
        blade.rotation_euler.y = .42


def badge():
    # The white drop on the hanging sign repeats the Water menu icon.
    outline = [(0, .122), (-.086, -.005), (-.087, -.058), (-.057, -.097),
               (0, -.116), (.057, -.097), (.087, -.058), (.086, -.005)]
    mesh = bpy.data.meshes.new('Water drop')
    mesh.from_pydata([(x-.30, -.948, z+1.40) for x, z in outline], [], [tuple(range(len(outline)))])
    mesh.update()
    obj = bpy.data.objects.new(mesh.name, mesh)
    bpy.context.collection.objects.link(obj)
    mesh.materials.append(bpy.data.materials['stone'])


def reservoir():
    for z in (.30, 1.30):
        pipe('Tank band', 'brass', (.84, -.12, z-.036), (.84, -.12, z+.036), .363, sides=20)
    hoop('Valve handle', 'rust', (.53, -.72, .47), .12, .021)
    pipe('Valve stem', 'brass', (.53, -.75, .47), (.55, -.65, .44), .038)
    # Keep the cap and slider in their original positions.
    station_gauge.add_gauge()


def hose_rack():
    # Leave the middle approach open. The reel sits on the opposite side
    # of the step from the moving reservoir gauge.
    x, z = -.79, .785
    for y in (-.44, -.05):
        for side in (-1, 1):
            beam('Reel leg', 'metal', (x+.25*side, y, .26), (x, y, z), .067)
    pipe('Hub', 'metal', (x, -.525, z), (x, .03, z), .092)
    for y in (-.365, -.24, -.115):
        hoop('Hose coil', 'red', (x, y, z), .295, .072)
    hoop('Reel rim', 'metal', (x, -.44, z), .365, .029)
    for dx, dz in ((0, .36), (.31, -.18), (-.31, -.18)):
        beam('Spoke', 'metal', (x, -.44, z), (x+dx, -.44, z+dz), .04)
    pipe('Axle cap', 'rust', (x, -.55, z), (x, -.52, z), .056, sides=8)

def workbench():
    # A shallow bench leaves clearance behind the reservoir.
    plank('Bench', 'darkwood', (.41, .55, .7), (1.32, .47, .105))
    for x in (-.14, .94):
        plank('Bench foot', 'metal', (x, .55, .46), (.09, .37, .42))
    for x in (-.12, .20):
        plank('Cradle', 'metal', (x, .47, .8), (.065, .25, .13))
    pipe('Grip', 'rust', (-.205, .47, .92), (.112, .47, .92), .079)
    pipe('Spare nozzle', 'brass', (.112, .47, .92), (.37, .47, .92), .10, .046)


def fit_station():
    replace = ('Green roof batten', 'Roof vent slat', 'Reservoir band', 'Valve handwheel',
               'Iron rivet', 'Equipment peg', 'Work bench', 'Bench leg')
    for obj in list(bpy.context.scene.objects):
        if obj.name.startswith(replace):
            bpy.data.objects.remove(obj, do_unlink=True)
    roof()
    badge()
    plank('Anchor', 'rust', (0, .921, .447), (.22, .09, .176))
    for side in (-1, 1):
        beam('Rear brace', 'metal', (0, .912, .42), (1.16*side, .912, 1.52), .074)
    for x in (-1.2, 1.2):
        for z in (.58, 1.04, 1.50):
            pipe('Bolt', 'metal', (x, -.935, z), (x, -.89, z), .039, sides=6)
    workbench()
    hose_rack()
    reservoir()

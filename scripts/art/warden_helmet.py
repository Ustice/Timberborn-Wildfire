"""Iron Teeth helmet in adult #Head coordinates. +Z points toward the muzzle."""
from math import cos, sin, tau

import bpy
from mathutils import Vector

from warden_gear import blender, finish, rod, sweep


def shell(name, material, profile, closed=False):
    # Each row is an elliptical hoop. The edge of the shell rises over
    # the ears and drops behind them to cover the back of the head.
    sides = 24
    points = []
    for width, depth, height, relief in profile:
        for i in range(sides):
            a = tau * i / sides
            front = cos(a)
            arch = max(0, 1 - ((front + .29) / .70)**2)
            y = height + relief * (.015 * front + .030 * arch**2)
            points.append(blender((width * sin(a), y, depth * front - .007)))
    faces = []
    for j in range(len(profile) if closed else len(profile)-1):
        m = j * sides
        n = (j+1) * sides % len(points)
        for i in range(sides):
            k = (i+1) % sides
            faces.append((m+i, n+i, n+k, m+k))
    if not closed:
        faces.append(tuple(reversed(range(len(points)-sides, len(points)))))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(points, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    finish(obj, name, material)


def helmet():
    shell('Enamel', 'rust', [
        (.099,.105,-.075,1), (.100,.106,-.053,.82), (.093,.099,-.024,.50),
        (.080,.085,-.001,.22), (.057,.063,.016,.08), (.028,.032,.025,0)])
    shell('Bound edge', 'metal', [
        (.088,.094,-.077,1), (.120,.146,-.083,1), (.123,.149,-.078,1),
        (.120,.146,-.073,1), (.098,.104,-.067,1), (.088,.094,-.069,1)], True)
    shell('Lining', 'uniform', [
        (.082,.089,-.088,1), (.092,.098,-.088,1), (.097,.102,-.072,1),
        (.082,.089,-.071,1)], True)
    # Follow the curved crown from the neck to the shield.
    ridge = [(0,y,z) for y,z in [(-.065,-.112),(-.032,-.106),(-.004,-.092),
        (.015,-.070),(.025,-.039),(.026,-.007),(.025,.025),(.017,.056),
        (.003,.078),(-.020,.092)]]
    sweep('Crown seam', ridge, [(-.010,-.005),(.010,-.005),(.007,.009),(-.007,.009)],
          Vector((1,0,0)), 'iron')
    for side in (-1, 1):
        rod('Pivot', (.095*side,-.035,.012), (.104*side,-.035,.012), .010, 'metal', 8)
        rod('Brow stud', (.017*side,-.037,.099), (.017*side,-.037,.106), .006, 'iron', 8)
    sweep('Brow plate', [(-.026,-.036,.096),(.026,-.036,.096)],
          [(-.024,-.011),(.022,-.011),(.018,.006),(-.024,.006)], Vector((0,1,0)), 'uniform')

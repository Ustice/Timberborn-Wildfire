"""Fit the review cylinder and author the wearable sprayer in one pack space.

Points here are attachment coordinates (+Y up, +Z toward the wearer). The
Timbermesh exporter converts Blender's axes back to these at export.
"""
from math import cos, pi, sin, tau

import bpy
from mathutils import Matrix, Vector


def blender(point):
    x, y, z = point
    return Vector((-x, -z, y))


def finish(obj, name, material):
    obj.name = name
    obj.data.materials.append(bpy.data.materials.get(material) or bpy.data.materials.new(material))


def rod(name, a, b, radius, material, sides=10):
    a, b = blender(a), blender(b)
    bpy.ops.mesh.primitive_cylinder_add(vertices=sides, radius=radius, depth=(b-a).length,
        location=(a+b)/2, rotation=(b-a).to_track_quat('Z', 'Y').to_euler())
    finish(bpy.context.object, name, material)


def sweep(name, path, section, across, material):
    points = list(map(Vector, path))
    vertices, faces = [], []
    n = len(section)
    for i, p in enumerate(points):
        direction = (points[min(i+1, len(points)-1)] - points[max(0, i-1)]).normalized()
        v = direction.cross(across).normalized()
        u = v.cross(direction)
        vertices.extend(blender(p + x*u + y*v) for x, y in section)
        if i:
            for j in range(n):
                a, b = (i-1)*n+j, (i-1)*n+(j+1)%n
                faces.append((a, b, b+n, a+n))
    faces.extend([tuple(reversed(range(n))), tuple(range(len(vertices)-n, len(vertices)))])
    mesh = bpy.data.meshes.new(name)
    # Converting the attachment frame to Blender reverses handedness.
    mesh.from_pydata(vertices, [], [tuple(reversed(face)) for face in faces])
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    finish(obj, name, material)


def harness():
    for obj in list(bpy.context.scene.objects):
        if obj.name.startswith(('Shoulder strap', 'Strap buckle')):
            bpy.data.objects.remove(obj, do_unlink=True)
        elif obj.type == 'MESH':
            # Shorten the vessel above the lower rim. At a gallop the cap
            # points toward the brim, while the base must still clear the tail.
            obj.matrix_world = Matrix.Diagonal((1, 1, .81, 1)) @ obj.matrix_world
    section = [(-.054,-.017),(.054,-.017),(.054,.017),(-.054,.017)]
    for side in (-1, 1):
        # Fold over the shoulder before returning under the foreleg.
        path = [(side*x,y,z) for x,y,z in [
            (.14,.51,.2),(.16,.66,.28),(.21,.76,.40),(.23,.80,.55),
            (.23,.76,.70),(.21,.66,.82),(.19,.45,.876),(.22,.26,.81),
            (.37,.18,.66),(.373,.17,.48),(.29,.18,.33),(.14,.18,.2)]]
        sweep('Shoulder webbing', path, section, Vector((1,0,0)), 'darkwood')
        rod('Chest slide', (.19*side-.065,.45,.89), (.19*side+.065,.45,.89), .018, 'brass', 6)
    rod('Hose coupling', (-.18,.22,0), (-.28,.22,0), .043, 'iron')
    rod('Stow clip', (-.14,.44,-.135), (-.318,.44,-.356), .033, 'iron')


def wand():
    # The native carry pose puts the paws .238 apart. The offset loop
    # returns the forward brace to the second paw at .64 deployed scale.
    def barrel(lo, hi, radius, material):
        rod('Nozzle', (-.318,lo,-.356), (-.318,hi,-.356), radius, material, 12)
    barrel(.30, .75, .044, 'brass')
    barrel(.39, .565, .053, 'darkwood')
    for offset in (.39, .545, .705):
        barrel(offset, offset+.021, .060, 'iron')
    barrel(.575, .705, .064, 'rust')
    barrel(.733, .775, .059, 'brass')
    rod('Rear grip', (-.318,.335,-.356), (-.318,.31,-.215), .037, 'wood')
    rod('Inlet', (-.318,.31,-.255), (-.318,.31,-.210), .044, 'iron')
    sweep('Forward brace', [(-.318,.478,-.356),(-.02,.478,-.356),(.054,.435,-.356),
        (.054,.36,-.356),(.054,.31,-.224),(-.318,.31,-.224)],
        [(-.019,-.019),(.019,-.019),(.019,.019),(-.019,.019)], Vector((0,1,.4)), 'iron')
    rod('Brace grip', (.054,.36,-.356), (.054,.31,-.224), .035, 'darkwood')


def hose():
    # Bow perpendicular to the axis used for interpolation by FlexibleHose.
    a, b = Vector((-.2,.22,0)), Vector((-.318,.31,-.224))
    outward = Vector((-.34,-.27,.071))
    path = [a.lerp(b, i/16) + sin(pi*i/16)*outward for i in range(17)]
    circle = [(.023*cos(i*tau/8), .023*sin(i*tau/8)) for i in range(8)]
    sweep('Flexible hose', path, circle, Vector((0,1,0)), 'edge')

"""Small Blender primitives shared by the smoke buildings."""
import bpy
from mathutils import Vector


def part(name, surface):
    obj = bpy.context.object
    obj.name = name
    obj.data.materials.append(bpy.data.materials.get(surface) or bpy.data.materials.new(surface))
    return obj


def plank(name, surface, center, size):
    bpy.ops.mesh.primitive_cube_add(location=center, size=1)
    bpy.context.object.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return part(name, surface)


def beam(name, surface, a, b, width):
    a, b = Vector(a), Vector(b)
    obj = plank(name, surface, (a + b) / 2, (width, width, (b - a).length))
    obj.rotation_euler = (b - a).to_track_quat('Z', 'Y').to_euler()


def pipe(name, surface, a, b, r, end=None, sides=12):
    a, b = Vector(a), Vector(b)
    bpy.ops.mesh.primitive_cone_add(vertices=sides, radius1=r, radius2=end if end else r,
                                    depth=(b - a).length, location=(a + b) / 2)
    obj = part(name, surface)
    obj.rotation_euler = (b - a).to_track_quat('Z', 'Y').to_euler()

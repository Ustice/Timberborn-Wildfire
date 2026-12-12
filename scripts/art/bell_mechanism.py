"""Art additions shared by the in-game bell and its construction icon."""
import bpy
from mathutils import Vector

# Local Blender positions, in tiles. The axle runs parallel to the crossbar.
AXLE = (0, 0, 1.72)
HINGE = (0, 0, 1.41)
PULL = (.405, -.16, 1.57)
SHELL_PARTS = ['Flared bell', 'Bell crown', 'Mount', 'Hub', 'Lever', 'Rim', 'Bead']
STRIKER_PARTS = ['Clapper', 'Hammer']
ROPE_PARTS = ['Pull line', 'Toggle', 'Knot']


def add_mechanism():
    # The single-piece preview rope passes through the swinging rim. Move
    # its connection outboard and hang the line from a short crank.
    bpy.data.objects.remove(bpy.context.scene.objects['Pull rope'], do_unlink=True)
    accent = bpy.data.materials.new('ochre')
    accent.diffuse_color = (.93, .44, .05, 1)

    def finish(name, paint):
        obj = bpy.context.object
        obj.name = name
        obj.data.materials.append(bpy.data.materials[paint])
        return obj

    def rod(name, a, b, radius, paint):
        axis = Vector(b) - Vector(a)
        bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=radius, depth=axis.length,
                                           location=(Vector(a) + Vector(b)) / 2)
        obj = finish(name, paint)
        obj.rotation_euler = axis.to_track_quat('Z', 'Y').to_euler()

    def knob(name, point, radius, paint):
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=2, radius=radius, location=point)
        finish(name, paint)

    rod('Mount', (0, 0, 1.61), AXLE, .074, 'metal')
    rod('Hub', AXLE, (.449, 0, 1.72), .053, 'metal')
    rod('Lever', (.405, 0, 1.72), PULL, .044, 'wood')
    for name, radius, thickness, z in [('Rim', .319, .021, 1.195), ('Bead', .182, .013, 1.406)]:
        bpy.ops.mesh.primitive_torus_add(major_segments=24, minor_segments=6,
                                        major_radius=radius, minor_radius=thickness, location=(0, 0, z))
        finish(name, 'ochre')
    knob('Hammer', (0, 0, 1.104), .066, 'metal')
    rod('Pull line', PULL, (.405, -.16, .64), .019, 'cloth')
    rod('Toggle', (.305, -.16, .68), (.505, -.16, .68), .038, 'ochre')
    knob('Knot', (.405, -.16, .635), .034, 'cloth')
    bpy.context.view_layer.update()

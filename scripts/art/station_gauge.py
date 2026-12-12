"""A mechanical float indicator on the forward side of the station reservoir."""
import bpy

FOOT = (.719, -.51, .52)
TRAVEL = .72


def box(name, point, size, material):
    bpy.ops.mesh.primitive_cube_add(size=1, location=point)
    obj = bpy.context.object
    obj.name = name
    obj.scale = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    obj.data.materials.append(bpy.data.materials[material])


def add_gauge():
    # The steel pipe lies lower and slightly to the right of the scale.
    x, y, low = FOOT
    box('Gauge backing', (x, y + .052, low + TRAVEL / 2), (.235, .095, TRAVEL + .13), 'darkwood')
    box('Guide', (x, y - .006, low + TRAVEL / 2), (.035, .04, TRAVEL + .09), 'metal')
    for i in range(5):
        box('Graduation', (x + .073, y - .009, low + i * TRAVEL / 4), (.086, .023, .024), 'stone')
    box('Float tab', (x - .013, y - .032, low), (.17, .057, .063), 'red')

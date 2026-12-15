"""Create a standalone Warden coat study and a front/rear review render in Blender."""

import bpy
from math import cos, sin, radians, tau, pi
from mathutils import Vector, Quaternion
from mathutils.bvhtree import BVHTree
import sys
from pathlib import Path

out = Path(__file__).resolve().parents[2] / "artifacts/warden-tailoring"
out.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)


def finish(name, rgb, metal=0, rough=0.57):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*rgb, 1)
    mat.use_nodes = True
    shader = mat.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = mat.diffuse_color
    shader.inputs["Roughness"].default_value = rough
    shader.inputs["Metallic"].default_value = metal
    return mat


coat = finish("Indigo canvas", (0.028, 0.070, 0.10))
slate = finish("Blue steel", (0.118, 0.195, 0.217), 0.58, 0.43)
orange = finish("Ochre enamel", (0.89, 0.219, 0.039), 0.15)
edge = finish("Worn copper", (0.78, 0.339, 0.096), 0.62, 0.36)
brass = finish("Bright brass", (0.95, 0.603, 0.205), 0.68, 0.32)
belt = finish("Oiled leather", (0.116, 0.046, 0.021))
black = finish("Seams", (0.019, 0.024, 0.028))


def mesh(name, points, faces, mat, thickness=0, roundover=0):
    data = bpy.data.meshes.new(name)
    data.from_pydata(points, [], faces)
    data.update()
    if data.validate():
        raise ValueError(f"Invalid geometry on {name}")
    obj = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(obj)
    data.materials.append(mat)
    if thickness:
        obj.modifiers.new("Lining", "SOLIDIFY").thickness = thickness
    if roundover:
        bevel = obj.modifiers.new("Rolled edge", "BEVEL")
        bevel.width = roundover
        bevel.segments = 1
        bevel.angle_limit = radians(28)
    return obj


def block(name, pos, dims, mat, angle=0, radius=0.004):
    x, y, z = [v / 2 for v in dims]
    points = [(i * x, j * y, k * z) for k in (-1, 1) for i, j in ((1, 1), (-1, 1), (-1, -1), (1, -1))]
    faces = [(3, 2, 1, 0), (4, 5, 6, 7)] + [(i, (i + 1) % 4, (i + 1) % 4 + 4, i + 4) for i in range(4)]
    obj = mesh(name, points, faces, mat, roundover=radius)
    obj.location = pos
    obj.rotation_euler.z = angle
    return obj


def oval(width, depth, z, a):
    return width * sin(a), -depth * cos(a), z


def bands(name, levels, mat, start=0, end=tau, n=16, thickness=0.008):
    wrap = end - start == tau
    points = [
        oval(w, d, z, start + (end - start) * i / n) for w, d, z in levels for i in range(n + int(not wrap))
    ]
    stride = n + int(not wrap)
    faces = []
    for row in range(len(levels) - 1):
        for i in range(n):
            a, b = row * stride + i, row * stride + (i + 1) % stride
            faces.append((a, b, b + stride, a + stride))
    return mesh(name, points, faces, mat, thickness)


def tab(number):
    # Separate hanging panels pivot about their top edges. The back three
    # sections of a sixteen-part circle stay open at the base of the tail.
    center = number * tau / 16
    side = abs(number)
    # Stagger the outer panels so they can slide over their neighbours.
    hinge = Vector(oval(0.277, 0.221, 0.295, center))
    hem = (0, 0.014, 0.018, 0.025, 0.043, 0.048, 0.082)[side]
    points = []
    for t in (0, 0.06, 0.14, 0.205, 0.74, 1):
        for u in (-1, 0, 1):
            taper = 0.74 if t == 0 else 1
            angle = center + u * taper * radians(11.8)
            w = 0.358 - 0.096 * t
            d = 0.318 - 0.124 * t
            depth = (0.01 if u == 0 else 0) + (0.017 + 0.021 * (1 - t) if side % 2 == 0 else 0)
            z = hem + (0.298 - hem) * t + (0.009 * abs(u) if t == 0 else 0)
            points.append(Vector(oval(w + depth, d + depth, z, angle)) - hinge)
    faces = [(i, i + 1, i + 4, i + 3) for i in range(15) if i % 3 != 2]
    obj = mesh(f"Hem {number:+03}", points, faces, slate, 0.008)
    obj.location = hinge
    obj.data.materials.append(edge)
    obj.data.materials.append(orange)
    for face in obj.data.polygons:
        face.material_index = (1, 0, 2, 0, 0)[face.index // 2]
    pin = block("Stud", points[13], (0.026, 0.021, 0.026), brass, center, 0)
    pin.parent = obj
    return obj


def pattern():
    for i in range(-6, 7):
        tab(i)
    bands("Waist", [(0.279, 0.22, 0.241), (0.271, 0.212, 0.345), (0.260, 0.202, 0.395)], coat)
    # Leave both armholes open from the waist to the shoulder.
    for theta in (0, pi):
        a, b = theta - pi * 3 / 8, theta + pi * 3 / 8
        bands(
            "Quilted yoke",
            [(0.263, 0.204, 0.372), (0.277, 0.199, 0.459), (0.274, 0.182, 0.544), (0.153, 0.133, 0.618)],
            coat,
            a,
            b,
            6,
            0.019,
        )
        bands("Reflector", [(0.281, 0.203, 0.472), (0.28, 0.197, 0.502)], orange, a, b, 6)
        for side in (-1, 1):
            u = theta + side * pi / 4
            bands(
                "Leather brace",
                [
                    (0.275, 0.226, 0.322),
                    (0.274, 0.213, 0.395),
                    (0.29, 0.211, 0.46),
                    (0.284, 0.194, 0.547),
                    (0.16, 0.137, 0.623),
                ],
                belt,
                u - 0.115,
                u + 0.115,
                2,
                0.01,
            )
            block("Brace clip", oval(0.285, 0.214, 0.432, u), (0.063, 0.023, 0.039), edge, u)
    bands(
        "Standing collar",
        [(0.192, 0.144, 0.572), (0.165, 0.148, 0.609), (0.159, 0.146, 0.661)],
        coat,
        thickness=0.019,
    )
    bands("Neck binding", [(0.162, 0.148, 0.65), (0.164, 0.149, 0.664)], edge)
    bands("Belt", [(0.306, 0.249, 0.253), (0.293, 0.239, 0.327)], belt, thickness=0.033)
    bands("Belt rim", [(0.311, 0.253, 0.249), (0.307, 0.251, 0.267)], black)
    for i in range(-7, 9):
        a = i * tau / 16
        if i % 2:
            block("Keeper", oval(0.301, 0.245, 0.293, a), (0.034, 0.022, 0.084), edge, a, 0)
    block("Buckle", (0, -0.25, 0.295), (0.132, 0.031, 0.093), brass, radius=0.01)
    block("Buckle inset", (0, -0.269, 0.295), (0.094, 0.016, 0.059), belt)
    block("Tongue", (-0.023, -0.283, 0.295), (0.077, 0.012, 0.019), brass)
    bands(
        "Placket",
        [(0.27, 0.217, 0.322), (0.27, 0.211, 0.388), (0.28, 0.21, 0.46), (0.28, 0.196, 0.554)],
        black,
        -0.09,
        0.09,
        1,
    )
    for y, z in ((-0.215, 0.374), (-0.211, 0.45), (-0.198, 0.53)):
        block("Clasp", (0, y, z), (0.072, 0.024, 0.023), edge)
    for side in (-1, 1):
        block("Shoulder bridge", (0.195 * side, 0, 0.553), (0.14, 0.177, 0.044), coat, radius=0.012)
        block("Shoulder plate", (0.205 * side, 0, 0.582), (0.131, 0.191, 0.03), slate, radius=0.008)


def light(pos, watts, size, tint):
    bpy.ops.object.light_add(type="AREA", location=pos)
    lamp = bpy.context.object
    lamp.rotation_euler = (Vector((0, 0, 0.3)) - lamp.location).to_track_quat("-Z", "Y").to_euler()
    lamp.data.energy, lamp.data.size, lamp.data.color = watts, size, tint


def review():
    objects = list(bpy.context.scene.objects)
    for index, group in enumerate((objects, [o.copy() for o in objects])):
        if index:
            copied = dict(zip(objects, group))
            for obj in group:
                bpy.context.collection.objects.link(obj)
                if obj.parent:
                    obj.parent = copied[obj.parent]
        mannequin = bpy.data.objects.new("Front" if not index else "Tail clearance", None)
        bpy.context.collection.objects.link(mannequin)
        for obj in group:
            if not obj.parent:
                obj.parent = mannequin
        mannequin.location.x = -0.437 if not index else 0.437
        mannequin.rotation_euler.z = radians(23 if not index else 155)
    studio()
    scene = bpy.context.scene
    scene.render.image_settings.file_format = "JPEG"
    scene.render.image_settings.quality = 94
    scene.render.filepath = str(out / "warden.jpg")
    bpy.ops.render.render(write_still=True)


def studio():
    block("Floor", (0, 0, -0.021), (200, 200, 0.02), finish("Paper", (0.67, 0.60, 0.48)), radius=0)
    light((-2, -3, 3), 195, 2.5, (1, 0.89, 0.74))
    light((3, -2, 1.7), 130, 2, (0.72, 0.88, 1))
    light((1, 2.5, 3), 270, 1.6, (1, 0.87, 0.67))
    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Daylight")
    scene.world.color = (0.55, 0.64, 0.72)
    bpy.ops.object.camera_add(location=(0, -5, 2.05))
    camera = bpy.context.object
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = 1.89
    camera.rotation_euler = (Vector((0, 0, 0.315)) - camera.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = camera
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 12
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 1280, 700
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"


def bounds(obj):
    return BVHTree.FromPolygons(
        [obj.matrix_world @ v.co for v in obj.data.vertices],
        [list(p.vertices) for p in obj.data.polygons],
    )


def check_swing(render):
    # Reimport the actual interchange file before checking parent transforms.
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(out / "WardenSkirt.glb"))
    scene = bpy.context.scene
    pieces = {obj.name: obj for obj in scene.objects}
    panels = {i: pieces[f"Hem {i:+03}"] for i in range(-6, 7)}
    assert len([name for name in pieces if name.startswith("Hem ")]) == len(panels)
    root = bpy.data.objects.new("Turntable", None)
    bpy.context.collection.objects.link(root)
    for obj in pieces.values():
        if obj.parent is None:
            obj.parent = root
    fps = 24
    count = 4 * fps

    def pose(frame):
        # A sinusoidal lateral sway and two small rises per stride. Treat each
        # lamella as a damped hinge with a restoring torque from the stiff lining.
        # The steady-state angle follows the radial part of the acceleration.
        t = frame / fps
        w = tau * 1.25
        travel = 0.016
        root.rotation_euler.z = radians(23) + tau * frame / count
        root.location = root.rotation_euler.to_matrix() @ Vector(
            (travel * sin(w * t), 0, 0.042 + 0.009 * cos(2 * w * t))
        )
        for i, obj in panels.items():
            a = i * tau / 16
            radius = 0.15 - 0.005 * abs(i)
            k = 9.81 / radius + 62
            damping = 10
            angle = (
                travel
                * w
                * w
                * sin(a)
                / radius
                * ((k - w * w) * sin(w * t) - damping * w * cos(w * t))
                / ((k - w * w) ** 2 + (damping * w) ** 2)
            )
            obj.rotation_mode = "QUATERNION"
            obj.rotation_quaternion = Quaternion((cos(a), sin(a), 0), -angle)
        bpy.context.view_layer.update()

    triangles = sum(len(obj.data.polygons) for obj in pieces.values() if obj.type == "MESH")
    print("Review triangles", triangles)
    for frame in range(count):
        pose(frame)
        belt = bounds(pieces["Belt"])
        previous = None
        for panel in panels.values():
            shape = bounds(panel)
            assert len(panel.children) == 1 and shape.overlap(bounds(panel.children[0]))
            assert shape.overlap(belt), (frame, panel.name, "detached")
            assert not previous or not previous.overlap(shape), (frame, panel.name, "panel collision")
            assert min((panel.matrix_world @ v.co).z for v in panel.data.vertices) > 0
            previous = shape
    print("Verified panel joints, adjacent clearance and floor over", count, "poses")

    if not render:
        return
    frames = out / "frames"
    frames.mkdir(exist_ok=True)
    studio()
    scene.camera.data.ortho_scale = 1.03
    scene.camera.rotation_euler = (
        (Vector((0, 0, 0.36)) - scene.camera.location).to_track_quat("-Z", "Y").to_euler()
    )
    scene.render.image_settings.file_format = "PNG"
    scene.cycles.samples = 5
    scene.render.resolution_x = scene.render.resolution_y = 720
    for frame in range(count):
        pose(frame)
        scene.render.filepath = str(frames / f"{frame:03}.png")
        bpy.ops.render.render(write_still=True)


pattern()
bpy.ops.export_scene.gltf(filepath=str(out / "WardenSkirt.glb"), export_format="GLB", export_apply=True)
review()
check_swing("--render-study" in sys.argv)

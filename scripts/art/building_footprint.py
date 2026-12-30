"""Place centered Blender designs in Timberborn's corner-based building frame."""
import json
from pathlib import Path
import struct


def place_building(objects, target: Path):
    # Both horizontal axes change sign in the official Timbermesh exporter.
    blueprint = json.loads(target.with_suffix('.blueprint.json').read_text())
    size = blueprint['BlockObjectSpec']['Size']
    for obj in objects:
        obj.location.x -= size['X'] / 2
        obj.location.y -= size['Y'] / 2


def positions(node):
    data, = (p.data for p in node.vertexProperties if p.name == 'position')
    return list(struct.iter_unpack('<fff', data))


def check_footing(vertices, width):
    # The plinth or feet must be centered even on asymmetric buildings.
    for axis in (0, 2):
        feet = [v[axis] for v in vertices if abs(v[1]) < .0001]
        low, high = min(feet), max(feet)
        assert low >= 0 and high <= width and abs(low + high - width) < .001, (axis, low, high)

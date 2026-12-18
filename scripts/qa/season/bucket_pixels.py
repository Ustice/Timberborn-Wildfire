"""Check the rendered bucket pins in the Mac 1920×1080 reference captures."""
import argparse
from collections import Counter
from pathlib import Path
import struct
import subprocess

# Solid fills used by BucketPin.Draw. Ignore antialiased edge pixels.
GOLD = bytes((255, 210, 114))
WATER = bytes((94, 221, 251))
BACK = bytes((28, 39, 35))


def groups(rgb, width):
    points = {}
    for color in (GOLD, WATER, BACK):
        offset = rgb.find(color)
        while offset >= 0:
            if offset % 3 == 0:
                points[divmod(offset // 3, width)] = color
            offset = rgb.find(color, offset + 1)

    # Bridge one antialiased pixel. Two touching volunteers still have
    # several pixels of space between their markers at this UI scale.
    while points:
        point, ink = points.popitem()
        group = {point: ink}
        pending = [point]
        while pending:
            y, x = pending.pop()
            for row in range(y - 2, y + 3):
                for col in range(x - 2, x + 3):
                    neighbor = (row, col)
                    if neighbor in points:
                        group[neighbor] = points.pop(neighbor)
                        pending.append(neighbor)
        if len(group) >= 100:
            yield group


def check_frame(rgb, width, empty, full):
    kinds = Counter()
    for group in groups(rgb, width):
        ys, xs = zip(*group)
        colors = Counter(group.values())
        if not (33 <= max(xs) - min(xs) + 1 <= 42 and 38 <= max(ys) - min(ys) + 1 <= 48
                and colors[BACK] >= 300 and colors[GOLD] >= 75):
            raise ValueError("Incomplete bucket shape or unexpected UI scale")
        # A blue outline alone can survive a broken fill. Sample the
        # 9×8 patch inside the pail, below the handle and above the base.
        top, left = min(ys), min(xs)
        inside = Counter(group.get((top + y, left + x)) for y in range(19, 27) for x in range(14, 23))
        if colors[WATER] >= 220 and inside[WATER] >= 60:
            kinds["full"] += 1
        elif not colors[WATER] and colors[GOLD] >= 200 and inside[BACK] >= 60:
            kinds["empty"] += 1
        else:
            raise ValueError("Indistinct bucket fill")
    if (kinds["empty"], kinds["full"]) != (empty, full):
        raise ValueError(f"Expected {empty} empty and {full} full buckets, saw {dict(kinds)}")


def verify(path, empty, full):
    with path.open("rb") as source:
        header = source.read(24)
    if header[:8] != b"\x89PNG\r\n\x1a\n" or struct.unpack(">II", header[16:]) != (1920, 1080):
        raise ValueError("Expected the 1920×1080 Mac reference PNG")
    rgb = subprocess.check_output(["ffmpeg", "-v", "error", "-threads", "1", "-i", str(path),
                                   "-frames:v", "1", "-pix_fmt", "rgb24", "-threads", "1", "-f", "rawvideo", "-"])
    if len(rgb) != 1920 * 1080 * 3:
        raise ValueError("Incomplete reference frame")
    try:
        check_frame(rgb, 1920, empty, full)
    except ValueError as error:
        raise ValueError(f"{path.name}: {error}") from error
    print(path.name, "empty", empty, "full", full)


def audit(folder, mode):
    if mode == "resume":
        holding = folder / "recovery-holding.png"
        if holding.exists():
            verify(holding, 0, 1)
        verify(folder / "recovery-return.png", 0, 1)
        verify(folder / "recovery-deposited.png", 0, 0)
        return
    if mode == "held":
        verify(folder / "held.png", 0, 1)
        side = folder / "held-side.png"
        if side.exists():  # Earlier observers only captured the front.
            verify(side, 0, 1)
        return
    verify(folder / "duty-fetch.png", 1, 0)
    verify(folder / "duty-loaded.png", 0, 1)
    if mode == "cancel":
        verify(folder / "duty-keeper.png", 0, 0)
        verify(folder / "duty-bell.png", 2, 1)
        verify(folder / "duty-return.png", 0, 1)
    else:
        verify(folder / "duty-empty.png", 1, 0)
    verify(folder / "duty-idle.png", 0, 0)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("delivery", "cancel", "held", "resume"))
    parser.add_argument("folder", type=Path)
    args = parser.parse_args()
    audit(args.folder, args.mode)

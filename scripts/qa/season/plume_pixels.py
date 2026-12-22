"""Check the effect toggle in the paused Iron Teeth plume replay."""
import argparse
from pathlib import Path

from reference_frame import WIDTH, read_rgb


def detail(rgb, left, top, width, height):
    # Smoke hides sharp edges. Average the horizontal and vertical differences
    # between neighbouring pixels so a drifting puff needn't match exactly.
    stride = WIDTH * 3
    total = 0
    for y in range(top, top + height):
        start = y * stride + left * 3
        for i in range(start, start + width * 3):
            total += abs(rgb[i] - rgb[i + 3]) + abs(rgb[i] - rgb[i + stride])
    return total / (6 * width * height)


def measure(path):
    rgb = read_rgb(path)
    # HeatViewWatch.ObservePlume fixes this camera at (65, 16, 54).
    street = detail(rgb, 920, 360, 160, 80)
    trees = detail(rgb, 1250, 430, 80, 100)
    print(f"{path.name} street {street:.2f}, trees {trees:.2f}")
    return street, trees


def stable(values, tolerance):
    return min(values) > 0 and max(values) <= (1 + tolerance) * min(values)


def audit(folder):
    readings = [measure(folder / f"{name}.png") for name in ("full", "faded", "normal")]
    (full, faded, normal), trees = zip(*readings)
    if not stable(trees, .15):
        raise ValueError("The trees outside the plume changed during the comparison")
    if not stable((full, normal), .25):
        raise ValueError("The street did not return to its original visibility")
    if faded < 1.5 * max(full, normal):
        raise ValueError("Fading smoke did not reveal the street")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    audit(parser.parse_args().folder)

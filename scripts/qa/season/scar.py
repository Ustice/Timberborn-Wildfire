"""Validate a paused surface trial or compare two archived looks of the same scene."""
from base64 import b64decode
from dataclasses import dataclass
import hashlib
import json
from pathlib import Path
import re
import struct
import sys
from zipfile import ZipFile

from check import check_archive, check_package, digest, require

SHOTS = {"scar": {"street": .4, "below": .4, "near": .4, "timber": -4.75, "bark": -6},
         "pine": {"grove": .4, "close": -6}}
VISUALS = {"ComputeShaders/wildfire_effects_mac", "ComputeShaders/wildfire_visual_mac"}
CLOCK = {"scar-day": b"0.5", "scar-night": b"0.875"}


def set_lighting(raw, mode):
    # Retain all other bytes including native floating point data. Only
    # accept the dawn clock from the archived day 453 factory fire.
    dawn = rb'("DayNightCycle"\s*:\s*\{\s*"DayNumber"\s*:\s*453,\s*"DayProgress"\s*:\s*)0(?:\.0+)?(?=\s*\})'
    changed, count = re.subn(dawn, lambda m: m[1] + CLOCK[mode], raw)
    require(count == 1, "Expected one dawn clock")
    return changed


def prepare(mode, source, output):
    with ZipFile(source) as original, ZipFile(output, "x") as copy:
        require(original.namelist().count("world.json") == 1, "Expected one world")
        for entry in original.infolist():
            raw = original.read(entry)
            copy.writestr(entry, set_lighting(raw, mode) if entry.filename == "world.json" else raw)


def cameras(log, scene):
    lines = [line for line in log.splitlines() if line.startswith("SURFACE ")]
    shots = SHOTS[scene]
    require([line.split()[1] for line in lines] == list(shots), "Missing or repeated surface shot")
    for line, (name, zoom) in zip(lines, shots.items()):
        pose = re.fullmatch(r"SURFACE \w+ target=(\S+) zoom=(\S+) yaw=\S+ pitch=\S+ top=(\d+)", line)
        require(pose and abs(float(pose[2]) - zoom) < .001, f"Unexpected {name} zoom")
        if name == "below":
            require(int(pose[3]) == 4, "Missing cutaway")
    return lines


def size(path):
    with path.open("rb") as stream:
        header = stream.read(24)
        stream.seek(-12, 2)
        require(stream.tell() > 10000 and header.startswith(b"\x89PNG\r\n\x1a\n\0\0\0\rIHDR")
                and stream.read() == b"\0\0\0\0IEND\xaeB\x60\x82", f"Incomplete {path.name}")
    return struct.unpack_from(">II", header, 16)


@dataclass
class Trial:
    world: str
    build: str
    poses: list
    resolution: tuple
    files: dict
    initial: dict
    restored: dict
    log: str


def review(folder, scene, source=None, legacy=False):
    require(scene in SHOTS, "Unknown scene")
    check_archive(folder)
    files = check_package(folder, "SeasonObserver")
    require((folder/"plant-surfaces").read_text() == scene, "Wrong trial")
    copy = folder/"copy"/(folder.name+".timber")
    if source:
        require(digest(source) == digest(copy), "Source changed")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    with ZipFile(copy) as game:
        raw = game.read("world.json")
        initial = json.loads(raw)
    with ZipFile(folder/"restored.timber") as game:
        restored = json.loads(game.read("world.json"))
    for key in ("WildfireRuntime", "DayNightCycle"):
        require(initial["Singletons"][key] == restored["Singletons"][key], key+" changed during reload")
    if scene == "scar":
        marks = initial["Singletons"]["WildfireRuntime"]["GroundScorchV1"]
        require(len(b64decode(marks, validate=True)) == 4 + 522 * 5, "Unexpected burn scar")
    if legacy:
        require(scene == "scar" and not re.search("^SURFACE ", log, re.M), "Expected pre-camera archive")
        poses = []
        names = ("street", "below", "near")
    else:
        poses = cameras(log, scene)
        names = SHOTS[scene]
        if (folder/"alerts.png").exists() or "SCAR interface=" in log:
            ui = [line for line in log.splitlines() if line.startswith("SCAR interface=")]
            require(scene == "scar" and ui == ["SCAR interface=False", "SCAR interface=True"],
                    "Expected a clean view and restored interface")
            names = [*names, "alerts"]
    dimensions = {size(folder/(name+".png")) for name in names}
    require(len(dimensions) == 1, "Resolution changed within trial")
    # The observer embeds the trial directory, so compare its camera readings
    # and the player package, whose contents exclude the observer.
    return Trial(hashlib.sha256(raw).hexdigest(), digest(folder/"steam-build.json"), poses,
                 dimensions.pop(), files, initial, restored, log)


def compare_packages(left, right):
    require(left.keys() == right.keys() and VISUALS <= left.keys(), "Different package contents")
    changed = {name for name in left if left[name] != right[name]}
    require(changed <= VISUALS | {name+".manifest" for name in VISUALS}, "Nonvisual package change")
    require(changed & VISUALS, "Expected a different visual bundle")


def compare(left, right, legacy=False):
    scene = (left/"plant-surfaces").read_text()
    a = review(left, scene, legacy=legacy)
    b = review(right, scene, legacy=legacy)
    require(a.world == b.world, "Different world")
    require(a.build == b.build, "Different game build")
    require(("SCAR interface=False" in a.log) == ("SCAR interface=False" in b.log),
            "Different interface visibility")
    require(a.poses == b.poses, "Different camera")
    require(a.resolution == b.resolution, "Different resolution")
    compare_packages(a.files, b.files)
    print("Same scene, build and resolution.", "Legacy wide shots only. Cameras unverified." if legacy
          else f"Matched {len(a.poses)} camera poses.")


if __name__ == "__main__":
    if sys.argv[1] in CLOCK:
        prepare(sys.argv[1], *map(Path, sys.argv[2:]))
    elif sys.argv[1] in ("compare", "legacy"):
        compare(*map(Path, sys.argv[2:]), legacy=sys.argv[1] == "legacy")
    else:
        folder, source = map(Path, sys.argv[1:])
        review(folder, "scar", source)
        print("Matched paused simulation, 522 heat marks and five camera views")

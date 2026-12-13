"""Compare clean and contaminated five-charge burns from one Iron Teeth dawn."""
import base64
import json
import sys
import zipfile
from pathlib import Path

from check import Reading, digest, require
from grove import SITES, audit, timing


def input_fields(folder):
    with zipfile.ZipFile(folder / "copy" / (folder.name + ".timber")) as archive:
        world = archive.read("world.json")
    encoded = json.loads(world)["Singletons"]["WildfireRuntime"]["Snapshot"].splitlines()[1].split("\t")[1].encode()
    return world.replace(encoded, b""), base64.b64decode(encoded, validate=True)


def verify_pair(clean, polluted):
    bundle = "probe/ComputeShaders/wildfire_compute_mac"
    require(digest(clean / bundle) == digest(polluted / bundle), "Use the same shader on both sides")
    require(not (clean / "tainted-oaks").exists() and (polluted / "tainted-oaks").exists(), "Expected clean then polluted")
    for folder in clean, polluted:
        require(timing(folder) == 3 and (folder / "reserve").read_text() == "5", "Use five charges at normal speed")
    a, x = input_fields(clean)
    b, y = input_fields(polluted)
    require(a == b and len(x) == len(y), "Native world or snapshot length changed")
    # Independently compare all bytes. Each oak occupies three layers. Only
    # bits 1..3 of the high byte of each material word should differ.
    expected = {112 + 6*540672 + 4*(root + 16384*z) + 3: 14 for root in SITES for z in range(3)}
    actual = {i: left ^ right for i, (left, right) in enumerate(zip(x, y)) if left != right}
    require(actual == expected, "Unexpected material changes")


def native_fields(file):
    with zipfile.ZipFile(file) as archive:
        state = json.loads(archive.read("world.json"))["Singletons"]
    soil = state["SoilContaminationSimulator"]["ContaminationLevels"]["Array"].split()
    water = state["WaterMapNew"]["WaterColumns"]["Array"].split()
    return {"soil": list(map(float, soil)), "water": [0 if v == "0" else float(v.split(":")[1]) for v in water]}


def compare(clean, polluted, dawn):
    verify_pair(clean, polluted)
    for folder in clean, polluted:
        frames = audit(folder, dawn)
        print("Sampled maximum smoke", max(v[2] for v in frames.values()), "ash", max(v[3] for v in frames.values()))
    for name in ["opening.timber", *(f.name for f in sorted(clean.glob("fire-*.timber"))), "end.timber"]:
        left, right = clean / name, polluted / name
        a, b = Reading(left, 128), Reading(right, 128)
        require(a.tick == b.tick, "Unmatched checkpoint")
        print(name, "different fire cells", sum(x != y for x, y in zip(a.cells, b.cells)),
              "different smoke or ash amounts", sum(bool((x ^ y) & 0xe38) for x, y in zip(a.air, b.air)),
              "polluted ash bands", sum(v >> 9 & 7 for v in b.air if v & 0x7000))
        first, second = native_fields(left), native_fields(right)
        for field, values in first.items():
            require(len(values) == len(second[field]), "Different native field lengths")
            delta = [y - x for x, y in zip(values, second[field])]
            print(field, "entries higher by >0.0001", sum(d > 0.0001 for d in delta),
                  "lower", sum(d < -0.0001 for d in delta), "largest increase", max(delta))


if __name__ == "__main__":
    compare(*map(Path, sys.argv[1:]))

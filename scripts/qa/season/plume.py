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
    # The old soil grade occupies bits 25–27. Switching the fuel
    # behavior from 1 to 2 flips bits 22 and 23 in the preceding byte.
    mode = (polluted / "tainted-oaks").read_text()
    offset, mask = {"5": (3, 14), "fuel": (2, 192)}[mode]
    expected = {112 + 6*540672 + 4*(root + 16384*z) + offset: mask for root in SITES for z in range(3)}
    actual = {i: left ^ right for i, (left, right) in enumerate(zip(x, y)) if left != right}
    require(actual == expected, "Unexpected material changes")


def native_fields(file):
    with zipfile.ZipFile(file) as archive:
        state = json.loads(archive.read("world.json"))["Singletons"]
    soil = state["SoilContaminationSimulator"]["ContaminationLevels"]["Array"].split()
    water = state["WaterMapNew"]["WaterColumns"]["Array"].split()
    return {"soil": list(map(float, soil)), "water": [0 if v == "0" else float(v.split(":")[1]) for v in water]}


def crops(file):
    with zipfile.ZipFile(file) as archive:
        entities = json.loads(archive.read("world.json"))["Entities"]
    return {e["Id"]: e["Components"] for e in entities if e["Template"] == "Kohlrabi"}


def dead(plant):
    return plant.get("LivingNaturalResource", {}).get("IsDead", False)


def contaminated(plant):
    return plant.get("ContaminatedNaturalResource", {}).get("DyingProgress", 0)


def crop_outcomes(clean, polluted, name):
    # The native moisture timer can differ by a float rounding step as soon
    # as the game loads. Compare the input archives before either has run.
    original = crops(clean / "copy" / (clean.name + ".timber"))
    require(original == crops(polluted / "copy" / (polluted.name + ".timber")), "Different starting plants")
    a, b = crops(clean / name), crops(polluted / name)
    shared = {i for i in original.keys() & a.keys() & b.keys() if not dead(original[i])}
    require(all(original[i]["BlockObject"] == a[i]["BlockObject"] == b[i]["BlockObject"]
                for i in shared), "A crop moved")
    print(name, "originally live shared plants", len(shared),
          "dead clean", sum(dead(a[i]) for i in shared), "dead polluted", sum(dead(b[i]) for i in shared),
          "full contamination and dead in polluted only",
          sum(dead(b[i]) and contaminated(b[i]) == 1 and not dead(a[i]) for i in shared))
    return [(a[i], b[i]) for i in sorted(shared)]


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
        crop_outcomes(clean, polluted, name)
        first, second = native_fields(left), native_fields(right)
        for field, values in first.items():
            require(len(values) == len(second[field]), "Different native field lengths")
            delta = [y - x for x, y in zip(values, second[field])]
            print(field, "entries higher by >0.0001", sum(d > 0.0001 for d in delta),
                  "lower", sum(d < -0.0001 for d in delta), "largest increase", max(delta))


if __name__ == "__main__":
    compare(*map(Path, sys.argv[1:]))

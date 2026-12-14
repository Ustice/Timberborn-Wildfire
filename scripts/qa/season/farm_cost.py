"""Compare unmarked day-219 farm replays, with the same save, shader and clock."""
import base64
import json
import math
import statistics
import struct
import sys
from pathlib import Path
from typing import NamedTuple
from uuid import UUID

from check import digest, require, tick_samples
from crop import check_day
from deck import world
from iron import targets


def timings(observed, start, end):
    steps = tick_samples(observed, "wildfire_timberborn_dispatch_completed", start, end)
    plans = tick_samples(observed, "wildfire_owned_runtime_profile", start, end)
    changes = tick_samples(observed, "wildfire_timberborn_delta_consumer_completed", start, end)
    require(all(int(row["started_burning"]) == int(row["water_changed"]) == 0 for row in changes),
            "Expected a quiet farm")
    require(all(row["layout_compared"] == row["native_projection_compared"] == "False" for row in plans),
            "Separate verification and timing builds")

    def durations(rows, key):
        values = [float(row[key]) for row in rows]
        require(all(math.isfinite(ms) and ms >= 0 for ms in values), "Invalid timing")
        return values

    require(all(row["layout_reused"] in {"True", "False"} and int(row["gc_collections"]) >= 0 for row in plans),
            "Invalid planning diagnostics")
    total = durations(steps, "elapsed_ms")
    stages = [durations(plans, key) for key in ("gpu_snapshot_ms", "verify_ms", "closure_ms")]
    reads = [a + b for a, b in zip(durations(plans, "capture_ms"), durations(plans, "reread_ms"))]
    environment = [a + b for a, b in zip(durations(plans, "native_environment_ms"),
                                          durations(plans, "native_environment_verify_ms"))]
    require(all(terrain <= read + .002 for terrain, read in zip(environment, reads)), "Environment exceeds read")
    require(all(sum(parts) <= ms + .003 for ms, *parts in zip(total, reads, *stages)), "Stages exceed dispatch")
    return dict(steps=len(total), seconds=round(sum(total)/1000, 2), median=round(statistics.median(total), 2),
                p95=round(statistics.quantiles(total, n=20)[18], 2), over=sum(ms >= 300 for ms in total),
                rebuilt=sum(row["layout_reused"] == "False" for row in plans),
                collections=sum(int(row["gc_collections"]) for row in plans),
                reads=round(statistics.median(reads), 2),
                environment=round(statistics.median(environment), 2),
                stages=[round(statistics.median(stage), 2) for stage in stages])


class Plant(NamedTuple):
    kind: str
    root: int


class Field(NamedTuple):
    header: bytes
    planes: dict
    owners: dict
    growth: dict


def owner(identity, original, entities, cell):
    # Native IDs for new plants vary across saves. Keep the species and plot as
    # the identity and measure native growth separately from simulation state.
    if identity in original:
        return identity
    entity = entities[identity]
    components = entity["Components"]
    xyz = components["BlockObject"]["Coordinates"]
    kind = entity["Template"]
    height = {"Kohlrabi": 1, "Oak": 3}.get(kind, 0)
    require(xyz["X"] == cell % 128 and xyz["Y"] == cell // 128 % 128 and
            0 <= cell // 16384 - xyz["Z"] < height, "Unexpected new owner or wrong plant position")
    return Plant(kind, xyz["X"] + 128 * xyz["Y"] + 16384 * xyz["Z"])


def grid(file, original):
    runtime, entities = world(file)
    header, owned, *_ = runtime["Snapshot"].splitlines()
    require(header == "WF\t2" and owned.startswith("OWNED\t"), "Expected owned field")
    data = base64.b64decode(owned.split("\t")[1], validate=True)
    require(struct.unpack_from("<6I", data) == (4, 1, 128, 128, 33, 2365), "Wrong final map or tick")
    # The owned envelope begins with 100 bytes of header, seed and parameters.
    offset = 100
    planes = {}
    for name, kind in (("cells", "H"), ("transport", "I"), ("companion", "I"), ("targets", "I"), ("slots", "I")):
        count, = struct.unpack_from("<I", data, offset)
        require(count == 128 * 128 * 33, "Wrong plane length")
        offset += 4
        end = offset + count * struct.calcsize("<" + kind)
        require(end <= len(data), "Truncated plane")
        planes[name] = memoryview(data)[offset:end].cast(kind)
        offset = end
    by_id = {UUID(key): value for key, value in entities.items()}
    binding = targets(data)
    owners = {cell: owner(binding(cell), original, by_id, cell)
              for cell, target in enumerate(planes["targets"]) if target}
    growth = {}
    for plant in set(owners.values()):
        if not isinstance(plant, Plant):
            continue
        identity = binding(plant.root)
        if plant.kind == "Oak":
            require(all(identity == binding(plant.root + height * 16384) for height in (1, 2)),
                    "Split owner in new oak")
        growth[plant] = by_id[identity]["Components"]["Growable"]["GrowthProgress"]
    return Field(data[:100], planes, owners, growth)


def compare_fields(reference, current):
    require(current.header == reference.header, "Seed or parameters changed")
    differences = {key: sum(a != b for a, b in zip(reference.planes[key], plane))
                   for key, plane in current.planes.items()}
    print("Different words vs first run", differences)
    require(current.owners == reference.owners, "Different plot or saved owner")
    require(all(v == 0 for k, v in differences.items() if k != "targets"), "Changed simulation planes")
    print("Matched occupied cells", len(current.owners), "including", len(current.growth), "new plants")
    for plant, progress in sorted(current.growth.items()):
        if progress != reference.growth[plant]:
            print("Growth change", plant, progress - reference.growth[plant])


def compare(folders):
    require(len(set(folders)) == len(folders) >= 2, "Expected distinct archived runs")
    reference = None
    source = folders[0] / "copy" / (folders[0].name + ".timber")
    require(digest(source) == "5686a4e6fdd9971a0f13d04d6a4e121149e11283be74925d3096d358f25cbca6",
            "Unexpected farm")
    original = {UUID(key) for key in world(source)[1]}
    for folder in folders:
        require((folder / "crop").read_text() == "control", "Expected untreated day")
        require(digest(folder / "probe/ComputeShaders/wildfire_compute_mac") ==
                "37324f50c92f2d18578edefbfff5991592119e31311f8d887eef118843523ccc", "Shader mismatch")
        check_day(folder, source)
        current = grid(folder / "end.timber", original)
        if reference is None:
            reference = current
        compare_fields(reference, current)
        log = (folder / "game.log").read_text().partition("SEASON finished day=220")[0]
        print(json.dumps(timings(log, 1904, 2365)))


if __name__ == "__main__":
    compare(list(map(Path, sys.argv[1:])))

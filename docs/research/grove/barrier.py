"""Compress exported native soil levels. Never collapse a positive reading to zero."""
import base64
import json
from pathlib import Path
import sys
import zipfile

SIDE = 17
TICKS = 281
BUILDINGS = {"ContaminationBarrier": "Folktails", "IrrigationBarrier": "IronTeeth"}


def costs(managed):
    with zipfile.ZipFile(managed.parent / "StreamingAssets/Modding/Blueprints.zip") as blueprints:
        def read(path):
            return json.loads(blueprints.read(path + ".blueprint.json"))

        tick = read("Configurations/TickTime")["TickTimeSpec"]["TickIntervalInSeconds"]
        assert tick == 0.6
        result = {}
        for name, faction in BUILDINGS.items():
            plan = read(f"Buildings/Landscaping/{name}/{name}.{faction}")
            assert plan["SoilBarrierSpec"]["BlockContamination"]
            bill, = [spec["BuildingCost"] for spec in plan.values() if isinstance(spec, dict) and "BuildingCost" in spec]
            result[faction] = {good["Id"]: good["Amount"] for good in bill}
        return result


def study(folder, managed):
    ids = {}
    trials = {}
    for path in sorted(folder.glob("soil-*.json")):
        _, strength, ring, duration = path.stem.split("-")
        data = json.loads(path.read_text())
        maps, blocked = data["maps"], data["blocked"]
        assert len(maps) == TICKS and all(len(m) == SIDE**2 for m in maps)
        assert not any(maps[0]) and not any(maps[-1])
        assert len(set(blocked)) == len(blocked)
        assert all(0 <= i < SIDE**2 and not any(m[i] for m in maps) for i in blocked)
        columns = []
        for column in zip(*maps):
            assert all(0 <= x <= 1 for x in column)
            values = bytes(max(1, round(255*x)) if x else 0 for x in column)
            columns.append(ids.setdefault(values, len(ids)))
        counts = [sum(x > 0 for x in m) for m in maps]
        name = ring if ring != "Open" else strength + "-" + duration
        assert name not in trials
        trials[name] = dict(strength=int(strength), cutoff=int(duration), blocked=blocked,
                            columns=columns, peak=max(counts), peakAt=counts.index(max(counts)),
                            clear=1+max((t for t, count in enumerate(counts) if count), default=-1))
    assert len(trials) == 14
    packed = base64.b64encode(b"".join(ids)).decode("ascii")
    reference = base64.b64decode(packed)
    for path in folder.glob("soil-*.json"):
        _, strength, ring, duration = path.stem.split("-")
        trial = trials[ring if ring != "Open" else strength + "-" + duration]
        for tick, frame in enumerate(json.loads(path.read_text())["maps"]):
            for index, level in zip(trial["columns"], frame):
                display = reference[index*TICKS + tick]
                assert (display > 0) == (level > 0) and abs(level - display/255) <= 1/255
    print(len(trials)*TICKS*SIDE**2, "cell samples,", len(ids), "unique curves")
    return dict(costs=costs(managed), ticks=TICKS, side=SIDE, trials=trials, curves=packed)


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Assertions required")
    directory, managed, output = map(Path, sys.argv[1:])
    output.write_text("const barrierStudy=" + json.dumps(study(directory, managed), separators=(",", ":")) + ";\n")

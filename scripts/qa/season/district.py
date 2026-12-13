"""Compare a staffed Fire Bell with and without workplace participation."""
import json
import re
import sys
from collections import Counter
from pathlib import Path
from zipfile import ZipFile

from incident import PINE, Reading, audit, digest, require, scenario, wind


def workplaces(file):
    with ZipFile(file) as archive:
        entities = json.loads(archive.read("world.json"))["Entities"]
    bell, = [e for e in entities if e["Template"] == "Wildfire.FireBell.Folktails"]
    staff = [e["Id"] for e in entities if e["Components"].get("Worker", {}).get("Workplace") == bell["Id"]]
    flags = {e["Id"]: e["Components"]["Wildfire.FireBrigadeWorkplace"]["Volunteers"]
             for e in entities if e["Id"] != bell["Id"] and "Wildfire.FireBrigadeWorkplace" in e["Components"]}
    require(len(flags) == 13 and len(staff) == 1, "Expected staffed district")
    return bell, staff, flags


def district(folder, mode):
    require((folder/"district").read_text() == mode and scenario(folder) == PINE, "Wrong district trial")
    audit(folder)
    log = (folder/"game.log").read_text().split("SEASON finished day=81")[0]
    expected = 13 if mode == "volunteers" else 0
    require(f"DISTRICT mode={mode} workplaces=13 opted={expected}" in log, "Unexpected participation")
    bell, staff, flags = workplaces(folder/PINE.checkpoints[0])
    require(sum(flags.values()) == expected, "Opt-in mismatch")
    rows = re.findall(r"^DUTY tick=(\d+) actor=([0-9a-f]{32}) phase=(\w+) loaded=(\w+) owned=(\w+) "
                      r"bound=(\w+) applied=(\S+) abort=(\S+) escape=(\w+)", log, re.M)
    if not expected:
        require(all(phase == "Idle" and loaded == bound == "False" and point == "-"
                    for _, _, phase, loaded, _, bound, point, _, _ in rows), "Borrowed without permission")
    observed = [(int(t) - PINE.hit, int(n)) for t, n in re.findall(r"^INCIDENT tick=(\d+) flames=(\d+)", log, re.M)]
    print(mode, "peak observed", max(observed, key=lambda sample: sample[1]), "last observed flame",
          max(t for t, n in observed if n), "phases", Counter(row[2] for row in rows))
    return bell, staff, flags.keys()


def compare(control, prepared):
    protected = district(control, "protected")
    volunteers = district(prepared, "volunteers")
    require(protected == volunteers, "Different keeper, stations or workplaces")
    require(digest(control/"copy"/(control.name+".timber")) == digest(prepared/"copy"/(prepared.name+".timber")),
            "Different input saves")
    for name in PINE.checkpoints:
        a, b = control/name, prepared/name
        left, right = Reading(a), Reading(b)
        match = left.cells == right.cells and left.air == right.air
        if name == PINE.checkpoints[0]:
            require(match and wind(a) == wind(b), "Different starting field or wind")
        print(name, "same field", match, "same wind", wind(a) == wind(b), "burning",
              sum(bool(v >> 13) for v in left.cells), sum(bool(v >> 13) for v in right.cells))


if __name__ == "__main__":
    compare(*map(Path, sys.argv[1:]))

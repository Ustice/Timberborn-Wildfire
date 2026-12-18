"""Prepare a verified disposable fixture with steady wind and optionally no tanks."""
import json
from copy import copy as clone
import sys
from zipfile import ZipFile


SCHEDULES = {
    "bell": (b"3.09769225", b"4.0"),
    "fresh": (b"3.09769225", b"4.0"),
    "shore": (b"3.09769225", b"4.0"),
    "owned": (b"5.895225", b"7.0"),
    "district": (b"80.24241", b"81.25"),
}


def prepared(source, name, fixture="bell"):
    data = source.read(name)
    if name != "world.json":
        return data
    before, after = SCHEDULES[fixture]
    field = b'"NextWindChangeTime":%s}'
    if data.count(field % before) != 1:
        raise ValueError("Unexpected wind schedule")
    if fixture == "fresh":
        runtime = json.loads(data)["Singletons"]["WildfireRuntime"]
        state = b'"WildfireRuntime":' + json.dumps(runtime, separators=(",", ":")).encode() + b","
        if data.count(state) != 1 or not runtime["Snapshot"].startswith("WF\t1\nFIRE\t"):
            raise ValueError("Unknown legacy field")
        data = data.replace(state, b"")
    if fixture in ("shore", "fresh"):
        entities = json.loads(data)["Entities"]
        for size in ("Small", "Medium"):
            tank, = [e for e in entities if e["Template"] == size + "Tank.Folktails"]
            encoded = json.dumps(tank, separators=(",", ":")).encode() + b","
            if data.count(encoded) != 1 or data.count(tank["Id"].encode()) != 1:
                raise ValueError("Cannot remove a referenced tank")
            data = data.replace(encoded, b"")
    return data.replace(field % before, field % after)


if __name__ == "__main__":
    _, mode, original, copy, *options = sys.argv
    fixture = options[0] if options else "bell"
    if len(options) > 1 or fixture not in SCHEDULES:
        raise ValueError("Unexpected wind fixture")
    with ZipFile(original) as source:
        if mode == "create":
            with ZipFile(copy, "x") as output:
                for entry in source.infolist():
                    output.writestr(clone(entry), prepared(source, entry.filename, fixture))
        elif mode != "verify":
            raise ValueError("Expected create or verify")
        with ZipFile(copy) as result:
            if result.namelist() != source.namelist() or any(
                    result.read(name) != prepared(source, name, fixture) for name in source.namelist()):
                raise ValueError("Unexpected changes to the fixture")

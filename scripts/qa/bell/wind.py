"""Postpone a single weather roll on the pinned disposable save, preserving all other bytes."""
from copy import copy as clone
import sys
from zipfile import ZipFile


def prepared(source, name, owned=False):
    data = source.read(name)
    if name == "world.json":
        key = b'"NextWindChangeTime":5.895225}' if owned else b'"NextWindChangeTime":3.09769225}'
        if data.count(key) != 1:
            raise ValueError("Unexpected wind schedule")
        return data.replace(key, b'"NextWindChangeTime":7.0}' if owned else b'"NextWindChangeTime":4.0}')
    return data


if __name__ == "__main__":
    _, mode, original, copy, *options = sys.argv
    if options not in ([], ["owned"]):
        raise ValueError("Unexpected wind fixture")
    owned = bool(options)
    with ZipFile(original) as source:
        if mode == "create":
            with ZipFile(copy, "x") as output:
                for entry in source.infolist():
                    output.writestr(clone(entry), prepared(source, entry.filename, owned))
        elif mode != "verify":
            raise ValueError("Expected create or verify")
        with ZipFile(copy) as result:
            if result.namelist() != source.namelist() or any(
                    result.read(name) != prepared(source, name, owned) for name in source.namelist()):
                raise ValueError("Expected only the delayed wind change")

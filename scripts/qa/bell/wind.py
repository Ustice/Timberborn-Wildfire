"""Postpone a single weather roll on the pinned disposable save, preserving all other bytes."""
from copy import copy as clone
import sys
from zipfile import ZipFile


def prepared(source, name):
    data = source.read(name)
    if name == "world.json":
        key = b'"NextWindChangeTime":3.09769225}'
        if data.count(key) != 1:
            raise ValueError("Unexpected wind schedule")
        return data.replace(key, b'"NextWindChangeTime":4.0}')
    return data


if __name__ == "__main__":
    _, mode, original, copy = sys.argv
    with ZipFile(original) as source:
        if mode == "create":
            with ZipFile(copy, "x") as output:
                for entry in source.infolist():
                    output.writestr(clone(entry), prepared(source, entry.filename))
        elif mode != "verify":
            raise ValueError("Expected create or verify")
        with ZipFile(copy) as result:
            if result.namelist() != source.namelist() or any(
                    result.read(name) != prepared(source, name) for name in source.namelist()):
                raise ValueError("Expected only the delayed wind change")

"""Empty only the station on the pinned disposable save, preserving all other bytes."""
from copy import copy as clone
import sys
from zipfile import ZipFile


def prepared(source, name):
    data = source.read(name)
    if name == "world.json":
        stock = b'"Inventory:Wildfire.WardenStation":{"Storage":{"Goods":[{"Good":"Water","Amount":20}]}},'
        if data.count(stock) != 1:
            raise ValueError("Unexpected station stock")
        return data.replace(stock, b"")
    return data


def verify(original, copy):
    with ZipFile(original) as source, ZipFile(copy) as result:
        if result.namelist() != source.namelist() or any(
                result.read(name) != prepared(source, name) for name in source.namelist()):
            raise ValueError("Expected only the empty station")


if __name__ == "__main__":
    _, original, copy = sys.argv
    with ZipFile(original) as source, ZipFile(copy, "x") as output:
        for entry in source.infolist():
            output.writestr(clone(entry), prepared(source, entry.filename))
    verify(original, copy)

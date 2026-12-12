"""Change only the imported soil bits in the pines on a disposable steady copy."""
import base64
import json
import struct
import sys
from copy import copy as clone
from pathlib import Path
from zipfile import ZipFile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "bell"))
from wind import prepared


def polluted(source, name, level):
    data = prepared(source, name, owned=True)
    if name != "world.json":
        return data
    lines = json.loads(data)["Singletons"]["WildfireRuntime"]["Snapshot"].splitlines()
    key, encoded = lines[1].split("\t")
    payload = bytearray(base64.b64decode(encoded, validate=True))
    if key != "OWNED" or struct.unpack_from("<7I", payload) != (4, 1, 100, 50, 33, 1886, 0):
        raise ValueError("Unexpected material snapshot")
    n = 165000
    for offset in (100, 104 + 2*n, 108 + 6*n):
        if struct.unpack_from("<I", payload, offset)[0] != n:
            raise ValueError("Unexpected field size")
    layers = {"roots": 1, "whole": 3}[level]
    for root in (i + 5000*z for i in (21022, 21023, 21122, 21123) for z in range(layers)):
        offset = 112 + 6*n + 4*root
        word, = struct.unpack_from("<I", payload, offset)
        if word != 0x500c04:
            raise ValueError("Expected a clean pine cell")
        struct.pack_into("<I", payload, offset, word | (7 << 25))
    if data.count(encoded.encode()) != 1:
        raise ValueError("Expected one owned snapshot")
    return data.replace(encoded.encode(), base64.b64encode(payload))


if __name__ == "__main__":
    _, mode, original, copy, level = sys.argv
    with ZipFile(original) as source:
        if mode == "create":
            with ZipFile(copy, "x") as output:
                for entry in source.infolist():
                    output.writestr(clone(entry), polluted(source, entry.filename, level))
        elif mode != "verify":
            raise ValueError("Expected create or verify")
        with ZipFile(copy) as result:
            if result.namelist() != source.namelist() or any(
                    result.read(name) != polluted(source, name, level) for name in source.namelist()):
                raise ValueError("Changed more than the weather schedule and pine soil bits")

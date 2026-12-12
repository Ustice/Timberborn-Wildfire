"""Audit the 20.4-second living stand export and its separate native reload."""
from pathlib import Path
import base64
import json
import math
import re
import struct
import sys
import uuid
import zipfile
from check_aftermath import compare, pines


def fuel_records(before, archive, after, *, replaced=frozenset(), prior=frozenset(), spent_dead=frozenset()):
    with zipfile.ZipFile(archive) as save:
        state = json.loads(save.read("world.json"))["Singletons"]["WildfireGroveResearch"]
    if "GroundAshV1" in state:
        from check_ground import check
        assert archive.name == "aftermath.timber"
        check(archive.parent)
    else:
        assert set(state)=={"LivingScarsV1"}
    data = base64.b64decode(state["LivingScarsV1"],validate=True)
    tiles = {identity:i for i,(identity,_) in before.items()}
    assert spent_dead <= prior
    records = {}
    for guid,initial,remaining in struct.iter_unpack("<16sdd",data):
        tile = tiles[str(uuid.UUID(bytes_le=guid))]
        assert tile not in records and 0 <= remaining < initial <= 14
        assert (tile in replaced or tile in spent_dead or (tile not in prior and after[tile][1])) == (remaining==0)
        records[tile] = initial,remaining
    assert {i for i,(_,remaining) in records.items() if remaining==0} == replaced | spent_dead | {i for i in before if i not in prior and after[i][1]}
    return records


def read(before, folder):
    archive = folder / "aftermath.timber"
    log = (folder / "game.log").read_text()
    after = pines(archive)
    compare(before, after, log)
    records = fuel_records(before, archive, after)
    assert len(records)==31
    total = sum(initial-left for initial,left in records.values())
    assert f"GROVE scars saved 31 spent={total:.6f} bytes=992" in log
    assert f"{total:.6f}" == "279.592076"
    print("Verified 31 identities and 992 bytes including three partly burned pines")
    return records


def check_reload(records, log):
    observed = re.findall(r"^GROVE scar tile=(\d+) initial=(\S+) remaining=(\S+)$",log,re.M)
    assert len(observed)==len(records)
    restored = {int(i):(float(initial),float(left)) for i,initial,left in observed}
    assert restored.keys() == records.keys()
    for i,(initial,left) in records.items():
        size, remaining = restored[i]
        assert 0 <= remaining < size <= 14
        assert math.isclose(size-remaining,initial-left,rel_tol=0,abs_tol=1e-12)
        if not left:
            assert not remaining
    assert "GROVE scars restored 31 spent=279.592076" in log
    assert "STAND start" not in log and "GROVE death" not in log
    assert "STAND done" in log and "Exception:" not in log
    print("Fresh game restored each loss, without another fire or death call")


if __name__ == "__main__":
    records = read(pines(sys.argv[1],original=True),Path(sys.argv[2]))
    if len(sys.argv)>3:
        check_reload(records,Path(sys.argv[3]).read_text())

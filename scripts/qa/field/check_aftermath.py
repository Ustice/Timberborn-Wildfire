"""Verify native pine deaths by matching registry identities in two disposable saves."""
from pathlib import Path
import json
import re
import sys
import zipfile


def pines(archive, *, original=False):
    with zipfile.ZipFile(archive) as save:
        entities = json.loads(save.read("world.json"))["Entities"]
    result = {}
    for entity in entities:
        if entity["Template"] != "Pine":
            continue
        parts = entity["Components"]
        pos = parts["BlockObject"]["Coordinates"]
        x, y = pos["X"] - 34, pos["Y"] - 2
        if 1 <= x <= 14 and 1 <= y <= 6 and pos["Z"] == 3:
            tile = x + 16*y
            assert tile not in result
            result[tile] = (entity["Id"], parts.get("LivingNaturalResource", {}).get("IsDead",False))
    if original:
        assert len(result) == 59
    return result


def compare(before, after, log, *, final_step=4800, replaced=frozenset(), expected=59):
    assert len(before)==expected and before.keys() <= after.keys(), "Lost original pine tile"
    assert len({identity for identity,_ in after.values()})==len(after), "Duplicate pine identity"
    newcomers = after.keys() - before.keys()
    if newcomers:
        print("Excluded new pine tiles from original cohort",sorted(newcomers))
    assert replaced <= before.keys()
    for i, (identity, dead) in before.items():
        assert (identity != after[i][0]) == (i in replaced), f"Unexpected tree identity at {i}"
        assert not dead, "Expected the original all-living grove"
    rows = re.findall(r"^GROVE death (\d+) (\d+) (\d+)",log,re.M)
    tiles = [int(row[1]) for row in rows]
    assert len(set(tiles)) == len(rows)
    assert [int(row[2]) for row in rows] == list(range(1,len(rows)+1))
    assert set(tiles) == replaced | {i for i in before if after[i][1]}
    outcomes = re.findall(r"^GROVE outcome intact=(\d+) scorched=(\d+) exhausted=(\d+) deaths=(\d+) alreadyDead=(\d+)",log,re.M)
    assert len(outcomes) == 1
    intact, scorched, spent, deaths, prior = map(int,outcomes[0])
    assert intact + scorched + spent == expected
    assert spent == deaths == len(rows) > 0 and not prior
    assert f"GROVE exported at {final_step}\n" in log
    print(f"Verified {deaths} native deaths, {intact} intact and {scorched} scorched")


if __name__ == "__main__":
    folder = Path(sys.argv[2])
    compare(pines(sys.argv[1], original=True),pines(folder/"aftermath.timber"),(folder/"game.log").read_text())

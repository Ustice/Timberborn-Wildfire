"""Verify paired native fire trials from private archives and local player logs."""
from pathlib import Path
import sys
from check_aftermath import compare, pines


def trial(before, folder, wet):
    after = pines(folder / "aftermath.timber")
    log = (folder / "game.log").read_text()
    compare(before, after, log)
    assert "GROVE native dead=0 immature=25 fuel=591.985302" in log
    rows = [r.split()[2:8] for r in log.splitlines() if r.startswith("STAND data ")]
    assert [(r[0],int(r[1])) for r in rows] == [(str(wet),i) for i in range(24,4801,24)]
    return {i for i,(_,dead) in after.items() if dead},rows


if __name__ == "__main__":
    before = pines(sys.argv[1])
    dry, a = trial(before,Path(sys.argv[2]),False)
    wet, b = trial(before,Path(sys.argv[3]),True)
    assert [r[1:] for r in a[:40]] == [r[1:] for r in b[:40]]
    assert all(float(r[2]) == 0 for r in a)
    assert all(float(r[2]) > 4.9 for r in b[40:60])
    assert all(float(r[5]) == 0 for r in b)
    assert float(a[-1][5]) > 0
    print("Saved",len(dry-wet),"additional losses",len(wet-dry))

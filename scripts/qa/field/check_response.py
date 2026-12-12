"""Verify one manual or sensor release against the dry control and native archive."""
from pathlib import Path
import re
import sys
from check_living_pair import trial, pines


def response(before, dry_rows, folder):
    dead, rows = trial(before,folder,True)
    log = (folder / "game.log").read_text()
    [(unconfined, automatic)] = re.findall(r"^GROVE plan open=(True|False) automatic=(True|False)$",log,re.M)
    [(step, source)] = re.findall(r"^GROVE release (\d+) (sensor|manual)$",log,re.M)
    assert source == "manual" or automatic == "True"
    tick = int(step)
    assert 0 < tick < 4800 and tick % 24 == 0
    count = tick // 24
    assert [r[1:] for r in rows[:count]] == [r[1:] for r in dry_rows[:count]]
    assert float(rows[count][2]) == 5
    if unconfined == "False":
        assert all(float(r[2]) > 4.9 for r in rows[count:count+20])
    print(source, tick/40, "seconds,", len(before)-len(dead), "alive, spent", rows[-1][4],
          "beyond strip", rows[-1][5])


if __name__ == "__main__":
    before = pines(sys.argv[1], original=True)
    _, dry = trial(before, Path(sys.argv[2]), False)
    for directory in sys.argv[3:]:
        response(before, dry, Path(directory))

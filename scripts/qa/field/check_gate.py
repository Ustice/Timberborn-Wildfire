"""Compare two releases that differ only in when the channel opens."""
import sys
from pathlib import Path
from check_living_pair import pines, trial


def compare_gate(source, opened, closed):
    before = pines(source, original=True)
    early, a = trial(before, opened, True)
    held, b = trial(before, closed, True)
    assert "GROVE release 600 manual" in (opened/"game.log").read_text()
    assert "GROVE gate 600 delay=0" in (closed/"game.log").read_text()
    assert [r[1:] for r in a[:45]] == [r[1:] for r in b[:45]]
    assert float(b[25][2]) == 5 and all(float(r[2]) > 0 for r in b[25:])
    assert float(a[-1][2]) == 0 and float(a[-1][5]) > 0
    print("Kept closed",len(early-held),"saved,",len(held-early),"additional deaths")
    print("Final mean depth",float(b[-1][2])/5,"spent",b[-1][4],"far",b[-1][5])


if __name__ == "__main__":
    compare_gate(*map(Path,sys.argv[1:]))

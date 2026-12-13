"""Compare isolated GPU steps to the fire trace on a disposable district."""
import sys
from pathlib import Path
import struct

from check import CELLS, Reading, require
from delivery import apply_frame, coordinates
from district import world
from incident import PINE
from recall import audit


def setup(parent, folder):
    result, when, _ = audit(parent)
    require(when == 22, "Expected a second call after two clear steps")
    rows = [(t - when, coordinates(pt)) for t, pt in result.pours if t >= when]
    require(rows and rows[0][0] > 0 and len(set(t for t, _ in rows)) == len(rows), "Invalid schedule")
    return when, ''.join(f"{t} {i}\n" for t, i in rows)


def verify(parent, folder, when):
    unpack = struct.Struct(f'<{CELLS}H')
    actual = [0] * CELLS
    with (parent/'fire-cells.bin').open('rb') as trace, (folder/'recorded.bin').open('rb') as prediction:
        for age in range(144):
            apply_frame(trace, actual, age + PINE.hit)
            if age < when:
                continue
            cells = unpack.unpack(prediction.read(unpack.size))
            diff = [i for i, (a,b) in enumerate(zip(actual,cells)) if a!=b]
            if age-when in (0,1,2,5,10,12,15,20,25,40,60,80,100,121) or (diff and age-when<5):
                print("Replay",age-when,"different",len(diff),"fire",sum((actual[i]>>13)!=(cells[i]>>13) for i in diff),
                      "burning",sum(c>>13>0 for c in cells),"first",[(i,actual[i],cells[i]) for i in diff[:3]])
        require(not prediction.read(1), "Unexpected replay tail")


if __name__ == "__main__":
    mode, parent, folder = sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3])
    when, schedule = setup(parent, folder)
    payload = world(parent/'recall.timber')['Singletons']['WildfireRuntime']['Snapshot']
    if mode == "prepare":
        (folder/'bucket-source').write_text(payload)
        (folder/'bucket-plan').write_text(schedule)
    elif mode == "audit":
        require((folder/'bucket-source').read_text() == payload and (folder/'bucket-plan').read_text() == schedule,
                "Replay inputs changed")
        log = (folder/'game.log').read_text()
        require('BUCKET finished' in log and 'SEASON failed' not in log, "GPU run failed")
        verify(parent, folder, when)
    else:
        raise ValueError(mode)

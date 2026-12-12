"""Check every stored ground tile against the final map and optional host reload."""
import base64
import csv
import json
from pathlib import Path
import re
import struct
import sys
from zipfile import ZipFile


def check(folder, reload=None):
    with ZipFile(folder/'aftermath.timber') as archive:
        state = json.loads(archive.read('world.json'))['Singletons']['WildfireGroveResearch']
    assert state.keys() == {'LivingScarsV1', 'GroundAshV1'}
    data = base64.b64decode(state['GroundAshV1'], validate=True)
    width,height=(32,16) if (folder/"forest").exists() else (16,8)
    count=width*height
    assert len(data)==1+16*count
    tag = (folder/'ash-source').read_text().strip() == 'spark'
    assert data[0] == int(tag)
    deposits = list(struct.iter_unpack('<dd', data[1:]))
    with (folder/'deposits.csv').open() as f:
        rows = list(csv.DictReader(f))[-count:]
    assert len(rows) == len(deposits) == count
    for i, ((mass, traced), r) in enumerate(zip(deposits, rows)):
        assert (int(r['x']), int(r['y'])) == (i%width, i//width)
        assert 0 <= traced <= mass
        assert float(r['ash']) == mass, (i, r, mass)
        # Capture caps the tracer at total mass. Only accept the observed
        # float32 underflow range here, even though the writer is more lenient.
        part = float(r['tagged'])
        assert part - mass < 2**-126 and min(mass, part) == traced, (i, r, mass, traced)
    # Match the native left-to-right double additions exactly. Python's
    # compensated sum can differ from that order by one last-place bit.
    mass = traced = 0.
    for m, t in deposits:
        mass += m
        traced += t
    print(count,'ground tiles matched', mass, traced, 'test', tag)
    if reload:
        log = (reload/'game.log').read_text()
        assert 'STAND done' in log and 'Exception:' not in log and 'GROVE scars restored' in log
        [(m, t, source)] = re.findall(r'^GROVE ground restored (\S+) (\S+) test=(\w+)$', log, re.M)
        assert (float(m), float(t), source) == (mass, traced, str(tag))
        print('Native load matched the stored quantities and tag mode')


if __name__ == '__main__':
    check(*map(Path, sys.argv[1:]))

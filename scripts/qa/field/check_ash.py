"""Match native ash to an independent Unity replay and the original tree trace."""

import csv
import re
import statistics
import sys
from pathlib import Path


def timings(path):
    log = (path / 'game.log').read_text()
    assert 'STAND done' in log and 'Exception:' not in log and 'Shader error' not in log
    rows = re.findall(r'^STAND data True (\d+) .* ([\d.]+)$', log, re.M)
    assert [int(step) for step, _ in rows] == list(range(4, 3201, 4))
    times = [float(ms) for _, ms in rows]
    return statistics.median(times), statistics.quantiles(times, n=100)[94]


def compare(path, control, replay):
    assert (path / 'trees.csv').read_bytes() == (control / 'trees.csv').read_bytes() == (replay / 'trees.csv').read_bytes()
    log = (path / 'game.log').read_text()
    source = (path / 'ash-source').read_text().strip()
    if source == 'soil':
        # Only comparable to the zero-tag replay when all native source tiles were clean.
        assert 'GROVE contaminated soil under 0 pines' in log
        assert re.findall(r'^GROVE sources (.+)$', log, re.M) == ['0 ' + '0'*128]
        source = 'clean'
    assert source in ('spark', 'clean')
    with (replay / 'deposits.csv').open() as f:
        rows = [r for r in csv.DictReader(f) if r.pop('case') == source]
    with (path / 'deposits.csv').open() as f:
        actual = list(csv.DictReader(f))
    assert len(actual) == len(rows) == 16 * 128
    worst = 0
    for i, (ref, obs) in enumerate(zip(rows, actual)):
        for field, value in zip(['tick', 'x', 'y'], [(i//128+1)*50, i%16, i//16%8]):
            assert int(ref[field]) == int(obs[field]) == value
        for field in ('ash', 'tagged'):
            diff = abs(float(ref[field]) - float(obs[field]))
            assert diff < 1e-6, (i, field, ref, obs)
            worst = max(worst, diff)
    print('Matched 47,200 tree readings and 2,048 tile pairs. Worst absolute difference', worst)
    print('Final ash, tagged', *(sum(float(r[k]) for r in actual[-128:]) for k in ('ash', 'tagged')))
    print('Step time in ms (median and p95) control', timings(control), 'with ash', timings(path))


if __name__ == '__main__':
    compare(*map(Path, sys.argv[1:]))

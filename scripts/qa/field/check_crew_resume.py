"""Compare two game sessions with the uninterrupted, one-bucket Unity run."""
import argparse
from pathlib import Path


def check(condition, reason):
    if not condition:
        raise ValueError(reason)


def compare(first, second, reference, file, per_tick, interval):
    expected = (reference / file).read_bytes().splitlines(keepends=True)
    header = expected.pop(0)
    count = 800 // interval * per_tick
    check(len(expected) == 2 * count, f"Wrong number of rows in reference {file}")
    for half, directory in enumerate((first, second)):
        lines = (directory / file).read_bytes().splitlines(keepends=True)
        check(lines.pop(0) == header and len(lines) == count, f"Incomplete {directory.name}/{file}")
        for index, line in enumerate(lines):
            offset = half * count + index
            tick = (offset // per_tick + 1) * interval
            stamp = tick * 4 if file == 'trees.csv' else tick
            check(line.startswith(f"{stamp},".encode()), f"Wrong timestamp at {file} row {offset}")
            check(line == expected[offset], f"{file} first difference at tick {tick}, row {index % per_tick}")
    print(f"{file} matched all {len(expected):,} readings including the restart")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('first', 'second', 'reference'):
        parser.add_argument(name, type=Path)
    args = parser.parse_args()
    first, second, reference = args.first, args.second, args.reference
    for directory in (first, second):
        log = (directory / 'game.log').read_text()
        check('STAND done' in log and 'Exception:' not in log and 'Shader error' not in log,
              'Game did not finish cleanly')
        check((directory / 'completed-lock/lock.json').exists(), 'Missing restored game receipt')
    check((second / 'follow-crew').exists(), 'Not a crew continuation')
    source = second / 'copy' / (second.name + '.timber')
    check(source.read_bytes() == (first / 'incident.timber').read_bytes(), 'Mismatched incident')
    check((second / 'aftermath.timber').exists(), 'Expected a cold aftermath')
    compare(first, second, reference, 'trees.csv', 140, 1)
    compare(first, second, reference, 'deposits.csv', 512, 50)


if __name__ == '__main__':
    main()

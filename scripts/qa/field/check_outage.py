"""Trace the same Water through a disabled source, a full tank and a real deposit."""
from math import dist
import re


def require(ok, message):
    if not ok:
        raise ValueError(message)


def records(log, name):
    return re.findall('^' + name + r' (.*)$', log, re.M)


def verify(log, path, turn, unload, before, restored):
    require(turn < 240 and 280 < unload < 480, 'Outage outside loaded return')
    require(records(log, 'RUNNER hold') == ['240'], 'Worker did not stop at outage')
    require(len({path[t] for t in range(240, 281, 4)}) == 1, 'Moved without a safe destination')
    require(records(log, 'RUNNER reroute') == ['280 tap=(23.50, 4.00, 17.50)'], 'Wrong replacement tap')
    require([int(t) for t in re.findall(r'^RUNNER walk (\d+) Refill Running ', log, re.M)] == [turn, 280],
            'Expected two distinct return walks')
    require(dist(path[unload], (-2.5, 17.5)) < .25 and dist(path[280], path[unload]) > 5,
            'Water did not travel to the small tank')
    require((before, restored) == (29, 30), 'Expected a single vacancy')
    require(records(log, 'OUTAGE transfer') == ['Consumed amount=-1', 'None amount=1'], 'Extra or missing stock event')
    require(f'OUTAGE transfer None amount=1\nRUNNER refund {unload} stock=29 after=30\n' in log,
            'Deposit not synchronized with unloading')
    for step, hands, slot, small, free in readings(log, unload):
        if step <= unload:
            expected = 'source' if step == 240 else 'none' if step <= 280 else 'small'
            require(hands == 'Water' and slot == expected, f'Wrong hands or reservation at {step}')
        require(small == (29 if 280 <= step <= unload else 30), 'Small tank changed away from a transfer')
        require(free == int(step == 280), 'Wrong vacancy or reservation at the small tank')


def delivered(log, trip):
    require(trip['pickup'] < 240 < trip['pour'] < 480, 'Expected to lose the tank on the way to the fire')
    require('RUNNER hold ' not in log and 'RUNNER reroute ' not in log, 'Delivery should continue')
    require(records(log, 'OUTAGE transfer') == ['Consumed amount=-1'], 'Unexpected deposit at the small tank')
    for step, hands, slot, small, _ in readings(log, trip['pour']):
        if step <= trip['pour']:
            require(hands == 'Water' and slot == ('source' if step == 240 else 'none'),
                    'Delivery lost cargo or kept a disabled slot')
        require(small == (30 if step < 280 else 29), 'Unexpected small tank stock')


def readings(log, unload):
    require(records(log, 'OUTAGE disabled') == ['240 eligible=False capacity=30'], 'Missing source outage')
    require(records(log, 'OUTAGE capacity') == ['240 delta=-1'], 'Stale return slot after shutdown')
    readings = records(log, 'OUTAGE state')
    fields = r'(\d+) hands=(\w+) slot=(\w+) source=(\d+) held=(\d+) small=(\d+) free=(\d+)'
    steps = range(240, 481, 4)
    require(len(readings) == len(steps), 'Incomplete storage history')
    disabled_stock = None
    for step, line in zip(steps, readings):
        m = re.fullmatch(fields, line)
        require(m and int(m[1]) == step, 'Malformed storage reading')
        _, hands, slot, source, _, small, free = m.groups()
        if step == unload + 4:
            require((hands, slot) == ('empty', 'none'), 'Cargo or reservation survived unloading')
        if step == 240:
            disabled_stock = source
        require(source == disabled_stock, 'Disabled source changed stock')
        yield step, hands, slot, int(small), int(free)


if __name__ == '__main__':
    import sys
    from pathlib import Path
    from compare_trials import match_start, match_trees
    from worker_paths import runner

    recall, response = map(Path, sys.argv[1:])
    match_start(recall, response)
    returned = runner(recall, challenge='outage', require_plan=True)
    poured = runner(response, require_plan=True)
    delivered((response / 'game.log').read_text(), poured)
    match_trees(recall, response, poured['wet'])
    for label, folder, trip in [('Recall', recall, returned), ('Response', response, poured)]:
        log = (folder / 'game.log').read_text()
        require(records(log, 'WATCH') == ['selected allow=True'], 'Expected a Forest Watch run')
        print(label, {key: value for key, value in trip.items() if key != 'path'}, records(log, 'GROVE outcome'))

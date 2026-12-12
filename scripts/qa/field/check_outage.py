"""Trace the same Water through a disabled source, a full tank and a real deposit."""
from math import dist
import re


def require(ok, message):
    if not ok:
        raise ValueError(message)


def verify(log, path, turn, unload, before, restored):
    def records(name):
        return re.findall('^' + name + r' (.*)$', log, re.M)

    require(turn < 240 and 280 < unload < 480, 'Outage outside loaded return')
    require(records('OUTAGE disabled') == ['240 eligible=False capacity=30'], 'Missing source outage')
    require(records('RUNNER hold') == ['240'], 'Worker did not stop at outage')
    require(len({path[t] for t in range(240, 281, 4)}) == 1, 'Moved without a safe destination')
    require(records('OUTAGE capacity') == ['240 delta=-1'], 'Stale return slot after shutdown')
    require(records('RUNNER reroute') == ['280 tap=(23.50, 4.00, 17.50)'], 'Wrong replacement tap')
    require([int(t) for t in re.findall(r'^RUNNER walk (\d+) Refill Running ', log, re.M)] == [turn, 280],
            'Expected two distinct return walks')
    require(dist(path[unload], (-2.5, 17.5)) < .25 and dist(path[280], path[unload]) > 5,
            'Water did not travel to the small tank')
    require((before, restored) == (29, 30), 'Expected a single vacancy')
    require(records('OUTAGE transfer') == ['Consumed amount=-1', 'None amount=1'], 'Extra or missing stock event')
    require(f'OUTAGE transfer None amount=1\nRUNNER refund {unload} stock=29 after=30\n' in log,
            'Deposit not synchronized with unloading')
    readings = records('OUTAGE state')
    fields = r'(\d+) hands=(\w+) slot=(\w+) source=(\d+) held=(\d+) small=(\d+) free=(\d+)'
    steps = range(240, 481, 4)
    require(len(readings) == len(steps), 'Incomplete storage history')
    for step, line in zip(steps, readings):
        m = re.fullmatch(fields, line)
        require(m and int(m[1]) == step, 'Malformed storage reading')
        _, hands, slot, source, _, small, free = m.groups()
        if step <= unload:
            expected = 'source' if step == 240 else 'none' if step <= 280 else 'small'
            require(hands == 'Water' and slot == expected, f'Wrong hands or reservation at {step}')
        if step == unload + 4:
            require((hands, slot) == ('empty', 'none'), 'Cargo or reservation survived the refund')
        require(int(source) == 239, 'Disabled source changed stock')
        require(int(small) == (29 if 280 <= step <= unload else 30), 'Small tank changed away from a transfer')
        require(int(free) == int(step == 280), 'Wrong vacancy or reservation at the small tank')

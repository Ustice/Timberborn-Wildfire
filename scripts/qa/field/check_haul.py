"""Identify the worker who restocked the small tank after a successful pour."""
from math import dist
from pathlib import Path
import re
import sys

from check_outage import delivered, readings, records
from worker_paths import identify_worker, require, runner, samples


def restocking(directory):
    trip = runner(directory, require_plan=True)
    log, rows = samples(directory)
    delivered(log, trip)
    actor = identify_worker(log, rows, trip['accepted'], trip['pickup'], trip['pour'], trip['home'])
    route = {int(r['step']): r for r in rows if r['beaver'] == actor}
    require(all(route[t]['post'] == '16' for t in range(trip['accepted'], trip['delivered']+1, 4)),
            'The lumberjack changed posts')
    states = {step: (hands, slot, stock) for step, hands, slot, stock, _ in readings(log, trip['pour'])}
    # Older traces stop the stock observer at 480. They can establish a
    # second walk to the reserved tank, but cannot prove its stock event.
    later = records(log, 'HAUL state')
    if later:
        require(len(later) == 80, 'Incomplete observation after reopening')
        for t, row in zip(range(484, 801, 4), later):
            m = re.fullmatch(r'(\d+) hands=(\w+) slot=(\w+) small=(\d+)', row)
            require(m and int(m[1]) == t, 'Missing native job observation')
            states[t] = m[2], m[3], int(m[4])
        transfer, = records(log, 'HAUL transfer')
        event = re.fullmatch(r'(\d+) None amount=1 small=30', transfer)
        require(event, 'Missing native restock event')
        end = int(event[1])
        require(states[end][2] == 29 and states[end+4][2] == 30, 'Missing stock transition')
    else:
        end = max(t for t in range(trip['home'], trip['resumed'], 4) if route[t]['water'] == '1')
        require(states[480] == ('Water', 'small', 29), 'Missing reservation on the original worker')

    def point(row):
        return float(row['x']), float(row['y'])

    # Stock can change between samples. Require a unique carrier with a
    # matching transition who actually passed the entrance during that window.
    by_worker = {}
    for row in rows:
        by_worker.setdefault(row['beaver'], {})[int(row['step'])] = row

    def unloaded(walk):
        return (all(t in walk for t in (end-4, end, end+4)) and
                walk[end]['water'] == '1' and walk[end+4]['water'] == '0' and
                min(dist(point(walk[t]), (-2.5, 17.5)) for t in (end-4, end, end+4)) < .25)

    carrier, = [key for key, walk in by_worker.items() if unloaded(walk)]
    walk = by_worker[carrier]
    start = end
    while start > trip['home'] and start-4 in walk and walk[start-4]['water'] == '1':
        start -= 4
    require(trip['home'] < start < end < trip['resumed'], 'Expected a separate haul')
    require(dist(point(walk[start]), point(walk[end])) > 5, 'Missing loaded travel')
    for t in range(start, end+1, 4):
        require(walk[t]['slowed'] == '1', 'Missing carrying penalty')
        if t in states:
            hands, slot, stock = states[t]
            require(stock == 29 and (hands == 'Water' and slot == 'small') == (actor == carrier),
                    'Worker and reservation disagree')
    return dict(fireEnded=trip['home'], sameWorker=actor == carrier, firstLoaded=start,
                lastLoaded=end, stockEvent=bool(later), runnerCargo=states[480][0],
                logsDelivered=trip['delivered'])


if __name__ == '__main__':
    print('Verified a separate water haul', restocking(Path(sys.argv[1])))

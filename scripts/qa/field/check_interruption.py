"""Reconcile a paused flag with the native worker, tank and subsequent logging job."""
import re
from math import dist


def require(ok, message):
    if not ok:
        raise ValueError(message)


def reconcile(log, rows, actor, trip, mark, resumed, delivered):
    step, returned = trip['turn'], trip['returned']
    require(step == 220 and returned < 340 <= mark, 'Wrong pause or return window')
    records = [line for line in log.splitlines() if line.startswith('SHIFT ') and not line.startswith('SHIFT transfer ')]
    pattern = (r'SHIFT (\w+) (\d+) paused=(\w+) same=(\w+) workers=(\d+) task=(\w*) '
               r'hands=(\w+) slot=(\w+) stock=(\d+)')
    events = [re.fullmatch(pattern, line) for line in records]
    require(all(events), 'Malformed flag observation')
    expected = [('before', 220), ('pause', 220)] + [
        ('resume' if t == 340 else 'tick', t) for t in range(224,801,4)]
    require([(m[1],int(m[2])) for m in events] == expected, 'Incomplete flag observations')
    require(events[0].groups()[2:5] == ('False','True','1'), 'Missing original employer')
    for m in events:
        t = int(m[2])
        if m[1] != 'before' and t < 340:
            require(m.groups()[2:5] == ('True','False','0'), 'Worker still employed by paused flag')
        if t <= returned:
            require(m.groups()[5:8] == ('RunnerTrip','Water','source'), 'Lost ownership during return')
        else:
            require(m[6]!='RunnerTrip' and m[8]!='source', 'Trip or reservation outlived refund')
        if t == returned+4:
            require(m[7]=='empty', 'Bucket not emptied at tank')
        if t >= 340:
            require(m[3]=='False', 'Flag did not reopen')
    require(re.findall(r'^RUNNER detached (.*)$',log,re.M)==['220 loaded=True'], 'Wrong dismissal')
    require('RUNNER home ' not in log and 'RUNNER walk 220 Refill ' in log, 'Wrong destination')
    require(re.search(r'^SHIFT transfer \w+ amount=1\nRUNNER refund '+str(returned)+
                      r' stock=\d+ after=\d+\nRUNNER released '+str(returned)+r'$',log,re.M),
            'No native stock event at the refund')
    carrier = {int(r['step']):r for r in rows if r['beaver']==actor}
    require(carrier[step-4]['post']=='16' and all(carrier[t]['post']!='16' for t in range(step,340,4)),
            'Traffic disagrees with dismissal')
    require(carrier[returned+4]['water']=='0', 'Water retained after refund')
    jobs = [r for r in rows if mark<=int(r['step'])<=delivered and r['post']=='16']
    require([int(r['step']) for r in jobs]==list(range(mark,delivered+1,4)), 'Missing flag worker')
    logger, = {r['beaver'] for r in jobs}
    require(all(r['flag']=='0' for r in jobs[:-1]) and jobs[-1]['flag']=='2' and
            dist((float(jobs[-1]['x']),float(jobs[-1]['y'])),(-.5,16.1))<.25, 'Missing flag deposit')
    require(mark<resumed<delivered, 'Unexpected logging sequence')
    return logger

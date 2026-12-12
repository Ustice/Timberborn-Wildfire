"""Reconcile a paused flag with the native worker, tank and subsequent logging job."""
import re
from math import dist


def require(ok, message):
    if not ok:
        raise ValueError(message)


def dismissal(log, rows, actor, step, returned, post, restored=False):
    require(step == 220 and returned < 340, 'Wrong pause or return window')
    records = [line for line in log.splitlines() if line.startswith('SHIFT ') and not line.startswith('SHIFT transfer ')]
    pattern = (r'SHIFT (\w+) (\d+) paused=(\w+) same=(\w+) workers=(\d+) task=(\w*) '
               r'hands=(\w+) slot=(\w+) stock=(\d+)')
    events = [re.fullmatch(pattern, line) for line in records]
    require(all(events), 'Malformed flag observation')
    expected = [('before', 220), ('pause', 220)] + [
        ('resume' if t == 340 else 'tick', t) for t in range(224,801,4)]
    if restored:
        expected=expected[2:]
    require([(m[1],int(m[2])) for m in events] == expected, 'Incomplete flag observations')
    if not restored:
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
    if not restored:
        require(re.findall(r'^RUNNER detached (.*)$',log,re.M)==['220 loaded=True'], 'Wrong dismissal')
        require('RUNNER walk 220 Refill ' in log, 'Wrong destination')
    require(re.search(r'^SHIFT transfer \w+ amount=1\nRUNNER refund '+str(returned)+
                      r' stock=\d+ after=\d+\nRUNNER released '+str(returned)+r'$',log,re.M),
            'No native stock event at the refund')
    carrier = {int(r['step']):r for r in rows if r['beaver']==actor}
    if not restored:
        require(carrier[step-4]['post']==post, 'Missing original worker')
    require(all(carrier[t]['post']!=post for t in range(step+4 if restored else step,340,4)),
            'Traffic disagrees with dismissal')
    require(carrier[returned+4]['water']=='0', 'Water retained after refund')


def reconcile(log, rows, actor, trip, mark, resumed, delivered):
    post, = {r['post'] for r in rows if r['beaver']==actor and int(r['step'])==trip['turn']-4}
    require(post in ('16','24'), 'Original carrier has no flag')
    column = 'north' if post=='24' else 'flag'
    dismissal(log, rows, actor, trip['turn'], trip['returned'], post)
    require(mark>=340 and 'RUNNER home ' not in log, 'Premature work after dismissal')
    jobs = [r for r in rows if mark<=int(r['step'])<=delivered and r['post']==post]
    require([int(r['step']) for r in jobs]==list(range(mark,delivered+1,4)), 'Missing flag worker')
    logger, = {r['beaver'] for r in jobs}
    require(all(r[column]=='0' for r in jobs[:-1]) and jobs[-1][column]=='2' and
            dist((float(jobs[-1]['x']),float(jobs[-1]['y'])),(-.5,int(post)+.1))<.25, 'Missing flag deposit')
    require(mark<resumed<delivered, 'Unexpected logging sequence')
    return logger

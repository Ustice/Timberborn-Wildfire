"""Audit two independent native hauls against a single emergency water budget."""
import csv
import re
from math import dist

from check_interruption import dismissal
from worker_paths import check_route, identify_worker, require, runner, samples, track


def first_response(directory, log):
    if not (directory / 'shift').exists():
        return log
    first, _ = log.split('GROVE next incident ', 1)
    return first


def backup(directory):
    log, rows = samples(directory)
    log = first_response(directory, log)

    def events(label, pattern=''):
        entries = [line for line in log.splitlines() if line.startswith('RUNNER '+label+' ')]
        matches = [re.fullmatch(r'RUNNER '+label+r' (\d+)'+pattern,line) for line in entries]
        require(all(matches), 'Malformed '+label)
        return [tuple(map(int,m.groups())) for m in matches]

    (alarm,), = events('alarm')
    (first,), (second,) = events('accepted')
    (turn,), = events('recall',' reason=workplace')
    (refund,before,after), = events('refund',r' stock=(\d+) after=(\d+)')
    (release,), = events('released')
    (retry,), = events('reopened')
    (pour,), = events('poured',r' at=\([^)]+\) tile=110 volume=0\.2')
    (home,), = events('home')
    a, b = events('pickup',r' stock=(\d+) free=(\d+) after=(\d+) slow=True')
    for _,stock,free,left in (a,b):
        require(stock>=free>120 and left==stock-1,'Unauthorized pickup')
    require(alarm==44<=first<=a[0]<turn<refund==release<retry<=second<=b[0]<pour<home,
            'Overlapping trips or incorrect event sequence')
    require(after==before+1, 'Incorrect refund')
    first_log, second_log = log.split('RUNNER reopened ')
    carriers = []
    for text, start, pickup, unload, end, challenge in (
        (first_log, first, a[0], refund, release, 'interrupt'),
        (second_log, second, b[0], pour, home, None)
    ):
        actor = identify_worker(text, rows, start, pickup, unload, end)
        path = track(rows,actor,'water')
        check_route(text,path,pickup,unload,challenge)
        carriers.append(actor)
    original, replacement = carriers
    require(original!=replacement, 'Same carrier took the second job')
    by_worker = {who: {int(r['step']):r for r in rows if r['beaver']==who} for who in carriers}
    post = by_worker[original][turn-4]['post']
    other = by_worker[replacement][second]['post']
    require({post,other}=={'16','24'}, 'Same flag took both jobs')
    dismissal(log,rows,original,turn,refund,post)
    require(all(by_worker[replacement][t]['post']==other for t in range(second,home+1,4)),
            'Second employee changed during the trip')
    with (directory/'trees.csv').open() as f:
        trees = {int(r['step']):r for r in csv.DictReader(f) if r['tile']=='110'}
    wet = min(t for t,r in trees.items() if float(r['water'])>0)
    require(wet==pour+8 and abs(float(trees[wet]['water'])-.2)<.00001 and float(trees[pour]['rate'])>0,
            'Water did not reach the burning pine')
    (mark,), = events('mark')
    (resumed,), = events('resumed',' logs=2')
    require(home<mark<resumed,'Missing return to work')
    deliveries = deposits(rows,mark,other,replacement,resumed)
    return dict(firstPost=int(post),secondPost=int(other),pickup=a[0],turn=turn,refund=refund,
                retry=retry,second=second,refill=b[0],pour=pour,wet=wet,home=home,delivered=deliveries)


def deposits(rows,mark,other=None,replacement=None,resumed=None):
    deliveries = {}
    for flag,column in [('16','flag'),('24','north')]:
        employees = [r for r in rows if r['post']==flag and int(r['step'])>=mark]
        loaded = [r for r in employees if r['logs']=='2']
        logger, = {r['beaver'] for r in loaded}
        start = int(loaded[0]['step'])
        end = int(loaded[-1]['step'])+4
        require([int(r['step']) for r in loaded]==list(range(start,end,4)), 'Interrupted timber load')
        destination, = [r for r in employees if r['beaver']==logger and int(r['step'])==end]
        require(loaded[0][column]=='0' and destination[column]=='2' and destination['logs']=='0'
                and dist((float(destination['x']),float(destination['y'])),(-.5,int(flag)+.1))<.25,
                'Missing delivery to assigned flag')
        if flag==other:
            require(logger==replacement and resumed==start, 'Second worker did not resume logging')
        deliveries[column]=end
    return deliveries


def stood_down(directory):
    log, rows = samples(directory)
    require('RUNNER reopened ' not in log and 'WATCH backup allow=False' in log, 'Unexpected restart')
    trip = runner(directory,challenge='interrupt',require_plan=True)
    trip['deliveries'] = deposits(rows,trip['mark'])
    del trip['path']
    return trip

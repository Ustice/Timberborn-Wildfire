"""Publish event timings and totals from two completed interactive copies."""
import csv
import json
from pathlib import Path
import re
import sys
from zipfile import ZipFile

from check_backup import backup, stood_down
from worker_paths import require, samples


def receipt(directory, enabled):
    log, _ = samples(directory)
    result = backup(directory) if enabled else stood_down(directory)
    require([line for line in log.splitlines() if line.startswith('WATCH ')] == [
        f'WATCH backup allow={enabled}'], 'Wrong panel policy')
    pickups = re.findall(r'^RUNNER pickup (\d+) stock=(\d+) free=(\d+) after=(\d+) slow=True$',log,re.M)
    refund, = re.findall(r'^RUNNER refund (\d+) stock=(\d+) after=(\d+)$',log,re.M)
    donors = re.findall(r'^RUNNER donor \d+ home=\(25\.50, 4\.00, (15|23)\.50\)$',log,re.M)
    names = ['North' if y=='23' else 'South' for y in donors]
    times = re.findall(r'^ROUTE selected .* paths=(\d+) ms=([.\d]+)$',log,re.M)
    require(len(pickups)==len(donors)==len(times)==1+int(enabled),'Missing dispatch')
    require(not enabled or names[0]!=names[1], 'Repeated flag')
    losses = [[int(t),int(tile)] for t,tile in re.findall(r'^GROVE death (\d+) (\d+) \d+$',log,re.M)]
    require(len(losses)==len({tile for _,tile in losses}) and f' deaths={len(losses)} alreadyDead=0' in log,
            'Wrong number of deaths')
    transactions = [[int(t),int(stock),int(after)] for t,stock,free,after in pickups]
    transactions.insert(1,list(map(int,refund)))
    require(sum(after-before for _,before,after in transactions)==-int(enabled),'Wrong net cost')
    print('Backup' if enabled else 'Stand down', names, transactions, times, 'losses',len(losses))
    return dict(donors=names,transactions=transactions,turn=result['turn'],
                retry=result.get('retry'),pour=result.get('pour'),wet=result.get('wet'),
                losses=losses,deliveries=result['delivered'] if enabled else result['deliveries'])


def export(off,on,output):
    def world(path):
        with ZipFile(path/'copy'/(path.name+'.timber')) as archive:
            return json.loads(archive.read('world.json'))
    require(world(off)==world(on),'Different settlements')
    for name in ['field','wind.csv','weather-start','spark-tile']:
        require((off/name).read_bytes()==(on/name).read_bytes(),f'Different input {name}')
    def wind(folder):
        return [row for row in (folder/'game.log').read_text().splitlines() if row.startswith('GROVE wind ')]
    weather=wind(off)
    require(len(weather)==800 and wind(on)==weather,'Different live wind samples')
    hold, send = receipt(off,False), receipt(on,True)
    def before(folder):
        with (folder/'trees.csv').open() as f:
            return [r for r in csv.DictReader(f) if int(r['step'])<send['wet']]
    readings=before(off)
    require(len(readings)==140*(send['wet']//4-1) and readings==before(on),'Changed trees before contact')
    print(len(readings),'matching tree observations')
    payload = dict(hold=hold,send=send,matched=len(readings))
    output.write_text('const response='+json.dumps(payload,separators=(',',':'))+'\n')


if __name__=='__main__':
    export(*map(Path,sys.argv[1:]))

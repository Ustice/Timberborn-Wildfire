"""Export only anonymous local coordinates, cargo and event times."""
import csv
import json
import re
import sys
from pathlib import Path
from zipfile import ZipFile

from worker_paths import require, runner, samples


def trace(directory, mode):
    trip = runner(directory, pair=mode, require_plan=True)
    log, rows = samples(directory)
    require(f'RUNNER early timber marked {1 if mode=="pair" else 2}' in log, 'Wrong initial logging order')
    require(log.count('RUNNER prepared 435')==1, 'Unexpected preparation')
    require(log.count('GROVE death ')==1 and 'deaths=1 alreadyDead=0' in log, 'Wrong fire outcome')
    winds = [r for r in log.splitlines() if r.startswith('GROVE wind ')]
    require(len(winds)==800, 'Incomplete weather')
    paths = {}
    for post, name in (('16','south'), ('24','north')):
        paths[name] = [[round(float(r['x']),2),round(float(r['y']),2),int(r['logs']),int(r['water'])]
                       for r in rows if r['post']==post and int(r['step'])<=max(trip['northDelivery'],trip['flagDelivery'])]
    require(len(paths['north'])==len(paths['south']), 'Different trace lengths')
    timing = re.findall(r'^ROUTE selected .* paths=(\d+) ms=([.\d]+)$',log,re.M)
    (calls, ms), = timing
    print(mode, 'paths', calls, 'ms', ms)
    fields = ['alarm','accepted','pickup','pour','home','delivered','northDelivery','flagDelivery']
    result = dict(paths, **{k:trip[k] for k in fields}, donor='north' if trip['post']==24 else 'south')
    return result, winds


def export(control, busy, out):
    def world(directory):
        with ZipFile(directory/'copy'/(directory.name+'.timber')) as archive:
            return json.loads(archive.read('world.json'))
    require(world(control)==world(busy), 'Different starting settlements')
    for name in ['wind.csv','field','weather-start','spark-tile']:
        require((control/name).read_bytes()==(busy/name).read_bytes(), f'Changed input {name}')
    single, weather = trace(control,'pair')
    double, other = trace(busy,'busy')
    require(weather==other, 'Weather changed')
    require(double['donor']=='south', 'Unexpected responder in the screenshot run')
    require(double['north'][34][2:]==[2,0] and double['south'][34][2:]==[0,1],
            'The 21-second screenshot is not a simultaneous trip')
    stop = min(single['pour'], double['pour'])+4
    with (control/'trees.csv').open() as one, (busy/'trees.csv').open() as two:
        def before(f):
            return [row for row in csv.DictReader(f) if int(row['step'])<=stop]
        readings = before(one)
        require(len(readings)==140*stop//4 and readings==before(two), 'Fire changed before water arrived')
        print(len(readings),'matching tree readings')
        trees = sorted({int(r['tile']) for r in readings})
        require(len(trees)==140, 'Missing pines')
    out.write_text('const pines='+json.dumps(trees,separators=(',',':'))+'\nconst trials='+json.dumps([single,double],separators=(',',':'))+'\n')


if __name__=='__main__':
    export(*map(Path,sys.argv[1:]))

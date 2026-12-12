"""Match disposable Forest Watch starts and tree observations before water arrived."""
import csv
import json
from zipfile import ZipFile

from worker_paths import require


def match_start(off, on):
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


def match_trees(off, on, wet):
    def before(folder):
        with (folder/'trees.csv').open() as f:
            return [r for r in csv.DictReader(f) if int(r['step'])<wet]
    readings=before(off)
    require(len(readings)==140*(wet//4-1) and readings==before(on),'Changed trees before contact')
    print(len(readings),'matching tree observations')
    return len(readings)

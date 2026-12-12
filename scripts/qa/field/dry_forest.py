"""Create a dry-start control from the private pine fixture. Never edit a save in place."""
import hashlib
import json
from pathlib import Path
import sys
from zipfile import ZipFile, ZIP_DEFLATED

FIXTURE='47721b5c6f9ab31db62d9491ab8ee10b90360d56ce15a4b995047c788b7b9842'


def drained(source,output):
    if hashlib.sha256(source.read_bytes()).hexdigest()!=FIXTURE:
        raise ValueError('Expected the isolated pine fixture')
    with ZipFile(source) as archive:
        world=json.loads(archive.read('world.json'))
        data=world['Singletons']
        for name,field in [('WaterMapNew','WaterColumns'),('WaterMapNew','ColumnOutflows'),
                           ('SoilMoistureSimulator','MoistureLevels')]:
            array=data[name][field]
            if len(array['Array'].split())!=10000:
                raise ValueError('Wrong fixture size')
            array['Array']=' '.join(['0']*10000)
        with ZipFile(output,'x',compression=ZIP_DEFLATED) as copy:
            for name in archive.namelist():
                raw=archive.read(name)
                if name=='world.json':
                    raw=json.dumps(world,separators=(',',':')).encode()
                copy.writestr(name,raw)
    with ZipFile(output) as copy:
        if json.loads(copy.read('world.json'))!=world:
            raise ValueError('Roundtrip mismatch')
    print('Created a dry control. Terrain, weather, trees, water sources and tank stock are unchanged.')


if __name__=='__main__':
    drained(*map(Path,sys.argv[1:]))

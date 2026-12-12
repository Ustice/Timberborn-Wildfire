"""Create a dry-start control from the private pine fixture. Never edit a save in place."""
import hashlib
import json
from pathlib import Path
import sys
from zipfile import ZipFile, ZIP_DEFLATED

FIXTURE='47721b5c6f9ab31db62d9491ab8ee10b90360d56ce15a4b995047c788b7b9842'


def drained(source,output,water="river"):
    if water not in ("river","isolated"):
        raise ValueError("Expected river or isolated")
    if hashlib.sha256(source.read_bytes()).hexdigest()!=FIXTURE:
        raise ValueError('Expected the isolated pine fixture')
    with ZipFile(source) as archive:
        world=json.loads(archive.read('world.json'))
        if water=="isolated":
            sources=[e for e in world["Entities"] if e["Template"]=="WaterSource"]
            if len(sources)!=3 or any(json.dumps(world).count(s["Id"])!=1 for s in sources):
                raise ValueError("Expected three independent water sources")
            world["Entities"]=[e for e in world["Entities"] if e["Template"]!="WaterSource"]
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
    print("Created a dry copy.", "Three springs removed." if water=="isolated" else "Springs intact.")


if __name__=='__main__':
    drained(Path(sys.argv[1]),Path(sys.argv[2]),*sys.argv[3:])

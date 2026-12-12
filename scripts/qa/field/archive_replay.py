"""Replay an earlier copied-save incident without starting a game."""
import base64
import hashlib
import json
from pathlib import Path
import shutil
import struct
import sys
from zipfile import ZipFile

grove=Path(__file__).resolve().parents[3]/'docs/research/grove'


def archive(first,last):
    for folder,marker in [(first,'GROVE incident captured in Save at 3400'),(last,'GROVE incident resumed at 3400')]:
        log=(folder/'game.log').read_text()
        assert marker in log and 'STAND done' in log and 'Exception:' not in log
    assert (first/'incident.timber').read_bytes()==(last/'copy'/(last.name+'.timber')).read_bytes()
    with ZipFile(first/'incident.timber') as f:
        state=json.loads(f.read('world.json'))['Singletons']['WildfireGroveResearch']
    assert state['BurnPlanV1']=='240,142'
    raw=base64.b64decode(state['LivingWindV1'],validate=True)
    assert struct.unpack_from('<ii',raw)==(-1,350)
    assert raw[8:40]==hashlib.sha256((grove/'wind.csv').read_bytes()).digest()
    assert struct.unpack_from('<iiHH',raw,40+512*17)==(0x08465247,3400,32,16)
    return raw


def prepare(first,last,output):
    raw=archive(first,last)
    output.mkdir(parents=True,exist_ok=False)
    (output/'incident.bin').write_bytes(raw)
    for file in ('wind.csv','forest.csv'):
        shutil.copyfile(grove/file,output/file)


def audit(first,last,output):
    raw=archive(first,last)
    assert (output/'incident.bin').read_bytes()==raw
    log=(output/'run.log').read_text()
    assert 'Exiting batchmode successfully' in log and 'Exception:' not in log
    assert f'ARCHIVE matched {len(raw)} bytes, continued to 6400' in log
    for file in ('wind.csv','forest.csv'):
        assert (output/file).read_bytes()==(grove/file).read_bytes()
    for file,count in [('trees.csv',750*139),('deposits.csv',15*512)]:
        reference=(last/file).read_bytes()
        assert len(reference.splitlines())==count+1
        assert reference==(output/'resumed'/file).read_bytes(),file
        print(file,count,'samples matched the game exactly')


if __name__=='__main__':
    if not __debug__:
        raise RuntimeError('Enable assertions')
    {'prepare':prepare,'audit':audit}[sys.argv[1]](*map(Path,sys.argv[2:]))

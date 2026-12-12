"""Check the terrain study against a native dry, recorded-wind copy."""
import csv
import re
import statistics
import sys
from pathlib import Path
from check_aftermath import compare, pines
from check_scars import fuel_records
from check_trace import samples


def cases(root, file, length):
    with (root/file).open() as f:
        rows=list(csv.DictReader(f))
    by_name={k:[] for k in ('flat','zero','clipped','raised','relief')}
    for row in rows:
        by_name[row.pop('case')].append(row)
    assert all(len(rows)==length for rows in by_name.values())
    assert by_name['flat']==by_name['zero']==by_name['raised']
    return by_name


def validate(original, path, study):
    log=(path/'game.log').read_text()
    assert 'STAND done' in log and 'Exception:' not in log and 'Shader error' not in log
    before=pines(original,original=True)
    archive=path/'aftermath.timber'
    after=pines(archive)
    compare(before,after,log,final_step=3200)
    scars=fuel_records(before,archive,after)
    assert len(list(samples(path)))==47200
    assert (path/'trees.csv').read_bytes()==(study/'relief-trees.csv').read_bytes()
    wind=[s.split()[3:] for s in log.splitlines() if s.startswith("GROVE wind ")]
    with (study/'wind.csv').open() as f:
        expected=[r[1:6] for r in list(csv.reader(f))[401:]]
    assert wind==expected and len(wind)==800
    with (study/'relief.csv').open() as f:
        heights=[int(r['height']) for r in csv.DictReader(f)]
    [actual]=re.findall(r'^GROVE heights ([0-9,]+)$',log,re.M)
    assert list(map(int,actual.split(',')))==heights
    assert len(heights)==128 and heights.count(0)==7
    history=cases(study,'heights.csv',80)
    maps=cases(study,'landings.csv',2048)
    last=history['relief'][-1]
    assert abs(sum(a-b for a,b in scars.values())-float(last['spent']))<1e-8
    errors=[]
    for rows in history.values():
        for r in rows:
            errors.append(abs(float(r['spent'])-sum(float(r[k]) for k in ('air','ground','pit','escaped'))))
            errors.append(abs(float(r['tracerError'])))
    assert max(errors)<.001
    lost={int(s):(float(m),float(tag)) for s,m,tag in re.findall(r'^GROVE below (\d+) (\S+) (\S+)$',log,re.M)}
    with (path/'deposits.csv').open() as f:
        rows=list(csv.DictReader(f))
    assert len(rows)==2048
    for t in range(16):
        dust=tagged=0.
        for i,height in enumerate(heights):
            k=t*128+i
            obs,ref=rows[k],maps['relief'][k]
            for key,n in zip(('tick','x','y'),((t+1)*50,i%16,i//16)):
                assert int(obs[key])==int(ref[key])==n
            mass,part=float(ref['deposit']),float(ref['tagged'])
            if height==0:
                dust+=mass
                tagged+=part
                mass=part=0.
            assert (float(obs['ash']),float(obs['tagged']))==(mass,part)
        assert lost.get(50*(t+1),(0,0))==(dust,tagged)
    timings=[float(s.split()[-1]) for s in log.splitlines() if s.startswith('STAND data ')]
    assert len(timings)==800
    print('All 128 heights, 47,200 tree readings and 2,048 deposit pairs matched. Worst balance',max(errors))
    print(last)
    print('Native step group median / p95',statistics.median(timings),statistics.quantiles(timings,n=100)[94])


if __name__=='__main__':
    validate(*map(Path,sys.argv[1:]))

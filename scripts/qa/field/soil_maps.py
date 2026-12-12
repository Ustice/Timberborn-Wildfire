"""Export only local tile numbers and time series from two audited trials."""
import csv
import json
import re
import sys
from pathlib import Path

from check_pool import audit, mortality, pines
from check_trace import samples


def collect(before, path, replay):
    audit(path, replay)
    host, fire = mortality(before, path)
    log = (path/'game.log').read_text()
    # Root samples before the solver, deaths applied by fire after the solver.
    masks = [[int(step)//4+1, [i for i, bit in enumerate(bits) if bit=='1']]
             for step, bits in re.findall(r'^GROVE sources (\d+) ([01]{128})$', log, re.M)]
    result = dict(native={i:s//4+1 for i,s in host.items()}, fire={i:s//4 for i,s in fire.items()}, roots=masks)
    with (replay/'ash.csv').open() as f:
        result['ash'] = [[round(float(row[k]),5) for k in ('ash','tagged_ash')]
                         for row in csv.DictReader(f) if row['case']=='soil']
    return result


def export(archive, clean, bad, clear_replay, bad_replay, output):
    assert (clean/'soil-pool').read_text().strip()=='clean'
    assert (bad/'soil-pool').read_text().strip()=='badwater'
    before=pines(archive,original=True)
    pair=[collect(before,clean,clear_replay), collect(before,bad,bad_replay)]
    assert (clean/'trees.csv').read_bytes()==(bad/'trees.csv').read_bytes()
    wet=[]
    flames={}
    for step,i,r in samples(clean):
        if i==103:
            wet.append(round(float(r['water']),5))
        if float(r['rate'])>0:
            spans=flames.setdefault(i,[])
            t=step//4
            if spans and spans[-1][1]+1==t:
                spans[-1][1]=t
            else:
                spans.append([t,t])
    assert len(wet)==800 and not pair[0]['native']
    assert set(pair[0]['fire'])==flames.keys()
    for r in pair:
        assert len(r['ash'])==80
        print('Deaths by host',len(r['native']),'by fire',len(r['fire']),'Ash',r['ash'][-1])
    print('Burned pines',len(flames),'first native loss',min(pair[1]['native'].values()))
    data=dict(sites=sorted(before),flames=flames,water=wet,runs=pair)
    output.write_text('const soilTrials = '+json.dumps(data,separators=(',',':'))+';\n')


if __name__=='__main__':
    export(*map(Path,sys.argv[1:]))

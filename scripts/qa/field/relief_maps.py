"""Export the two matched control maps without exposing native identifiers."""
import csv
import json
import re
import sys
from pathlib import Path

from check_relief import cases, validate


def export(original, game, study, out):
    validate(original, game, study)
    with (study/'relief.csv').open() as f:
        land=list(csv.DictReader(f))
    heights=[int(r['height']) for r in land]
    trees=[i for i,r in enumerate(land) if r['included']=='1']
    deaths={int(i):int(t)//4 for t,i in re.findall(r'^GROVE death (\d+) (\d+) ',(game/'game.log').read_text(),re.M)}
    assert len(trees)==59 and len(deaths)==34 and set(deaths)<=set(trees)
    flames={t:[] for t in range(50,801,50)}
    with (game/'trees.csv').open() as f:
        for r in csv.DictReader(f):
            t=int(r['step'])//4
            if t in flames and float(r['rate'])>0:
                flames[t].append(int(r['tile']))
    landings=cases(study,'landings.csv',2048)
    history=cases(study,'heights.csv',80)
    frames=[]
    for tick,burning in flames.items():
        frame={'burning':burning}
        for case in ('flat','relief'):
            totals=history[case][tick//10-1]
            field=[float(r['deposit']) for r in landings[case] if int(r['tick'])==tick]
            if case=='relief':
                field=[v if heights[i] else 0 for i,v in enumerate(field)]
                assert len([t for t in deaths.values() if t<=tick])==int(totals['dead'])
            assert len(field)==128 and abs(sum(field)-float(totals['ground']))<1e-6
            frame[case]=[round(m,6) for m in field]
            frame[case+'Total']=round(sum(field),6)
        frames.append(frame)
    data=dict(heights=heights,trees=trees,deaths=deaths,frames=frames)
    out.write_text('const terrainData = '+json.dumps(data,separators=(',',':'))+'\n')


if __name__=='__main__':
    export(*map(Path,sys.argv[1:]))

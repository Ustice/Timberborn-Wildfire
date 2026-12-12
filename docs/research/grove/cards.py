"""Validate two full replay profiles and export billboard counts in game time."""
import csv
import json
from pathlib import Path
from statistics import median
import sys


def export(first,second):
    rows=[]
    for directory in first,second:
        with (directory/'cards.csv').open() as f:
            samples=list(csv.DictReader(f))
        assert [int(s['step']) for s in samples]==list(range(4,3201,4))
        counts=[int(s['drawn']) for s in samples]
        assert counts==[int(s['smoke'])+200*int(s['trees']) for s in samples]
        assert all(0<=count<=77152 for count in counts)
        assert first==directory or counts==rows
        rows=counts
        with (directory/'times.csv').open() as f:
            pairs=list(csv.DictReader(f))
        assert [(int(r['step']),int(r['pair'])) for r in pairs]==[
            (t,i) for t in [40,320,1008,1264,1600,2944,3200] for i in range(20)]
        times=[(float(r['mesh_ms']),float(r['cards_ms'])) for r in pairs]
        print('Median',*[median(series) for series in zip(*times)],'faster in',sum(a>b for a,b in times))
        assert (directory/'run.log').read_text().count('matched 3 renders')==7
    print('Average',sum(rows)/len(rows),'peak',max(rows),'at tick',rows.index(max(rows))+1)
    Path(__file__).with_name('cards-data.js').write_text('const drawnCards = '+json.dumps([0,*rows],separators=(',',':'))+'\n')


if __name__=='__main__':
    export(*map(Path,sys.argv[1:]))

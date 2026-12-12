"""Compare paired host calls including the cost of collecting a queued packet."""
import csv
from pathlib import Path
import statistics
import sys


def summary(items):
    return (round(statistics.median(items),3),
            round(statistics.quantiles(items,n=100,method="inclusive")[94],3))


def profile(game):
    with (game/'exchange.csv').open() as f:
        rows=list(csv.DictReader(f))
    assert len(rows)==800
    now=[]
    later=[]
    waits=[]
    differences=[]
    for start in range(0,800,2):
        pair={}
        for i in (start,start+1):
            r=rows[i]
            assert int(r['step'])==4*(i+1)
            deferred=int(r['deferred'])
            assert deferred==int(i%4 in (1,2))
            submit=float(r['submit_ms'])
            collect=float(r['collect_ms'])
            assert submit>0 and collect>=0 and (deferred or collect==0)
            pair[deferred]=submit+collect
            if deferred:
                wait=collect
        # Skip warmup and pairs including a forced ash readback.
        if start<16 or (start+2)%50==0:
            continue
        now.append(pair[0])
        later.append(pair[1])
        waits.append(wait)
        differences.append(1-pair[1]/pair[0])
    assert len(differences)==376
    print('Paired exchange calls',len(differences),'median and p95 ms')
    print('Immediate',summary(now),'queued + collection',summary(later),'collection',summary(waits))
    print('Median paired reduction',round(100*statistics.median(differences),2),
          'percent, faster',sum(x>0 for x in differences))


if __name__=='__main__':
    profile(Path(sys.argv[1]))

"""Extract visible changes at each native tick. Align all trials at the spark."""
import csv
import json
from pathlib import Path
import sys
from ignition import outcomes, start


def run(folder,plan,wait,extra=0,depths=None):
    with (folder/'result.csv').open() as f:
        cells=[r for r in csv.DictReader(f) if r['plan']==plan]
    roster={i:float(r['initial']) for i,r in enumerate(cells) if float(r['initial'])}
    dead={i for i in roster if cells[i]['dead']=='True'}
    assert len(roster)==140-(plan!='none') and len(dead)==20
    spark=wait+10
    flags=dict.fromkeys(roster,0)
    changes=[]
    with (folder/plan/'trees.csv').open() as f:
        rows=csv.reader(f)
        assert next(rows)==['step','tile','water','heat','moisture','rate','spent','next_dose']
        for t in range(1,spark+791+extra):
            for i,size in roster.items():
                step,tile,water,heat,moisture,rate,spent,dose=next(rows)
                assert int(step)==4*t and int(tile)==i
                expected=0 if depths is None else depths.get((t-1,i),0)
                assert float(water)==expected, (t,i,water,expected)
                amount=float(spent)
                assert 0<=amount<=size
                flag=(2 if amount==size else int(amount>0)) + (4 if float(rate)>0 else 0)
                if flag==flags[i]:
                    continue
                assert t>spark
                flags[i]=flag
                changes.append([t-spark,i,flag])
        assert next(rows,None) is None
    assert changes[0][:2]==[1,110]
    lost,old,active=outcomes(folder,plan)
    assert {i for i,b in flags.items() if b&2}==lost|old
    assert {i for i,b in flags.items() if b&4}==active
    return dict(events=changes,lost=len(lost),burning=len(active),old=len(old))


def export(series,follow,target):
    data=[]
    for wait in range(0,51,10):
        folder=series/f'wait-{wait}'
        values={plan:run(folder,plan,wait) for plan in ['none','east','north']}
        data.append(dict(moisture=round(start(folder,'none',wait),5),**values))
        print(wait,[v['lost'] for v in values.values()])
    late=data[-1]['north']
    resumed=run(follow,'north',50,750)
    assert [r for r in resumed['events'] if r[0]<=790]==late['events']
    assert (resumed['lost'],resumed['burning'],resumed['old'])==(94,0,6)
    data[-1]['continued']=[r for r in resumed['events'] if r[0]>790]
    print("Last change",data[-1]['continued'][-1])
    target.write_text("const burnData = "+json.dumps(data,separators=(',',':'))+'\n')


if __name__=='__main__':
    export(*map(Path,sys.argv[1:]))

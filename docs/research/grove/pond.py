"""Build the small public event stream from verified reservoir drills."""
import csv
import json
from pathlib import Path
import re
import sys
from burn import run


def scenario(path,editor):
    # burn.run reads one final record per tick and checks it against the
    # editor summary. Restore the ten ticks before ignition in this view.
    trace=run(editor,'none',0)
    for file in ('trees.csv','deposits.csv'):
        assert (path/file).read_bytes()==(editor/'none'/file).read_bytes()
    roots=[]
    with (path/'roots.csv').open() as f:
        for r in csv.DictReader(f):
            assert r['moist']==r['soil']
            step,tile=int(r['step']),int(r['tile'])
            if step==0:
                assert r['moist']=='False'
                continue
            roots.append([step//4+1,tile,int(r['moist']=='True')])
    log=(path/'game.log').read_text()
    [before,after]=map(int,re.findall(r'GROVE tank stock=(\d+) .*?after=(\d+)',log)[0])
    assert before==177 and after in (147,177)
    assert trace['lost']==log.count('GROVE death ')
    assert trace['burning']==0
    events=[[t+10,i,v] for t,i,v in trace['events']]
    print(after,'left,',trace['lost'],'deaths,',len(roots),'root changes')
    return dict(roots=roots,events=events,after=after)


def pair(fill,wet,hold,dry):
    runs=[scenario(fill,wet),scenario(hold,dry)]
    assert [run['after'] for run in runs]==[147,177]
    return runs


def export(fill,wet,hold,dry,paid,pond,saved,empty,target):
    runs=[pair(paid,pond,saved,empty),pair(fill,wet,hold,dry)]
    target.write_text('const pondData = '+json.dumps(runs,separators=(',',':'))+'\n')


if __name__=='__main__':
    export(*map(Path,sys.argv[1:]))

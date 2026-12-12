"""Reconcile native movement with station coordinates, cargo, taps and recorded arrivals."""
import csv
from pathlib import Path
import sys


def inspect(file, length, duration):
    def unpack(row):
        return [(float(row[i]),int(row[i+1]),row[i+2]) for i in (2,5,8)]

    leg=(length-2)//3
    home=[i*(leg+1) if duration else 0 for i in range(3)]
    goal=[x+leg if duration else length for x in home]
    sent=delivered=0
    arrivals=[]
    history=[]
    with file.open() as stream:
        rows=csv.reader(stream)
        first=next(rows)
        last=unpack(first)
        assert last==[(0,0,'-')]*3 and first[:2]==['30','0']
        history.append(last)
        for tick,row in enumerate(rows,1):
            current=unpack(row)
            actions=''.join(c for _,_,c in current)
            assert len(actions)==3 and actions.count('F')<=1 and actions.count('D')<=1
            assert actions.count('P')==actions.count('R')==actions.count('PR')
            assert actions.count('H')==2*actions.count('HH')
            for i,((x,load,action),(prev,held,old)) in enumerate(zip(current,last)):
                target=goal[i] if held else home[i]
                assert held in (0,1) and load in (0,1) and action in 'FWHDPR-'
                assert load-held==int(action in 'FR')-int(action in 'DP')
                if action=='W':
                    assert abs(prev-target)>=.1-1e-5
                    assert abs(x-target)<abs(prev-target) and 0<abs(x-prev)<=2+1e-5
                else:
                    assert x==prev and abs(x-target)<.1+1e-5
                if action=='F':
                    assert target==0
                    sent+=1
                if action=='D':
                    assert target==length
                    delivered+=1
                    arrivals.append(tick)
                if action=='H':
                    assert duration==2 and old!='H'
                if old=='H':
                    assert action in 'PR'
                if action in 'PR':
                    assert duration==1 or (duration==2 and old=='H')
                if action=='P' or (action=='H' and held):
                    assert held and i<2 and not last[i+1][1]
                    assert actions[i+1]==('R' if action=='P' else 'H')
                    assert abs(current[i+1][0]-x-1)<.201
            assert 0<=delivered<=sent<=30
            assert sent-delivered==sum(load for _,load,_ in current)
            assert list(map(int,row[:2]))==[30-sent,delivered]
            history.append(current)
            last=current
    assert delivered==30 and arrivals[-1]==len(history)-1
    return arrivals,history


def audit_courses(folder):
    assert __debug__
    traces={}
    results={}
    ticks=0
    for length in range(5,60,3):
        results[length]={}
        for carrier in ('bucket','hands'):
            for duration in range(3):
                name=carrier+str(duration)
                arrivals,history=inspect(folder/f'{length}-{name}.csv',length,duration)
                ticks+=arrivals[-1]
                results[length][name]=arrivals
                if length==23:
                    traces[name]=history
    with (folder/'arrivals.csv').open() as file:
        assert list(csv.reader(file))==[[str(length),key,*map(str,times)]
            for length,courses in results.items() for key,times in courses.items()]
    print(f'Checked {ticks:,} native movement ticks across 114 runs, including every transfer.')
    return results,traces


if __name__=='__main__':
    audit_courses(Path(sys.argv[1]))

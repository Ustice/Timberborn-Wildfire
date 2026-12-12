"""Verify the 32 by 16 pine fixture against its starting save and editor replay."""
import csv
from pathlib import Path
import re
import statistics
import sys
from check_felled import world, log_stock
from check_clearing import verify_delivery
from check_ground import check
from check_scars import fuel_records
from check_stumps import single
from check_trace import samples


def trees(path):
    stand={}
    for entity in world(path)['Entities']:
        if entity['Template']!='Pine':
            continue
        c=entity['Components']
        p=c['BlockObject']['Coordinates']
        x,y=p['X']-26,p['Y']
        if not (0<x<31 and 0<y<15):
            continue
        i=x+32*y
        assert i not in stand
        dead=c.get('LivingNaturalResource',{}).get('IsDead',False)
        size=single(c.get('Growable',{}).get('GrowthProgress',1))
        # The native serializer omits unchanged default yields.
        amount=c.get('Yielder:Cuttable',{}).get('Yield',{}).get('Amount')
        stand[i]=(entity['Id'],dead,p['Z'],size,amount)
    return stand


def compare(original,game,study,reload=None):
    archive=game/'aftermath.timber'
    before=trees(original)
    after=trees(archive)
    assert len(before)==140
    prior={i for i,r in before.items() if r[1]}
    assert len(prior)==20
    log=(game/'game.log').read_text()
    assert 'STAND done' in log and 'Exception:' not in log and 'Shader error' not in log
    [spark]=map(int,re.findall(r'^GROVE ignition tile (\d+)$',log,re.M))
    plan=(game/'clearing').read_text().strip() if (game/'clearing').exists() else 'upper' if spark==109 else 'none'
    if (game/'plan-break').exists():
        [plan]=re.findall(r'^GROVE selected (none|east|north)$',log,re.M)
        assert not (game/'clearing').exists()
        if plan=='none':
            verify_delivery(game,world(archive),plan,0,0)
    assert spark==(109 if plan=='upper' else 110)
    cuts={'none':set(),'upper':set(),'east':{111},'north':{142}}[plan]
    lead=None
    harvested=None
    if (game/'preparation').exists():
        assert plan=='east'
        lead=int((game/'preparation').read_text())*5//3
        assert not log_stock(world(original))
        if 'GROVE cancelled' in log:
            assert 'GROVE cancelled 111 at 568' in log and 'GROVE cleared' not in log
            cuts=set()
            plan='none'
            verify_delivery(game,world(archive),plan,0,0,lead=lead)
    assert set(map(int,re.findall(r'^GROVE cut (\d+)$',log,re.M)))==cuts
    if cuts:
        [ticks]=map(int,re.findall(r'^GROVE cleared 1 trees after (\d+) ticks$',log,re.M))
        assert not log_stock(world(original))
        verify_delivery(game,world(archive),plan,len(cuts),ticks,lead=lead)
        if lead is not None and ticks>lead+1:
            tick=ticks-lead-1
            assert f'GROVE pickup before step {tick*4+1}\n' in log
            plan=f'pickup-{tick}'
            harvested=111,tick*4
    for i in cuts:
        assert after[i][0]==before[i][0] and after[i][1] and after[i][4]==0
        del before[i]
    [row]=re.findall(r'^GROVE heights ([0-9,]+)$',log,re.M)
    heights=list(map(int,row.split(',')))
    with (study/'result.csv').open() as f:
        rows=[r for r in csv.DictReader(f) if r['scene']=='Full' and r['plan']==plan]
    assert len(rows)==len(heights)==512
    expected={}
    for i,r in enumerate(rows):
        assert (int(r['x'])+8,int(r['y'])+2)==(i%32,i//32)
        assert int(r['height'])==heights[i]
        assert (i in before)==(float(r['initial'])>0)
        if i in before:
            owner,dead,z,size,amount=before[i]
            assert amount==2 and heights[i]==z and dead==(r['dead']=='True')
            assert float(r['initial'])==14*size
            expected[i]=float(r['spent'])
    latest={}
    for step,i,r in samples(game,count=len(before),width=32,harvested=harvested):
        assert float(r['water'])==0
        if i not in before:
            assert harvested and i==111 and step<=harvested[1] and not float(r['spent'])
            continue
        latest[i]=float(r['spent'])
    assert step==3200 and latest==expected
    exhausted={i for i,r in enumerate(rows) if r['exhausted']=='True'}
    killed={int(i):int(step) for step,i in re.findall(r'^GROVE death (\d+) (\d+) ',log,re.M)}
    assert exhausted==killed.keys() and exhausted.isdisjoint(prior)
    assert all(t==4*((int(rows[i]['last'])+3)//4) for i,t in killed.items())
    replaced={i for i in before if i not in after or after[i][0]!=before[i][0]}
    assert replaced<=exhausted
    assert {i for i in before if after[i][1]}|replaced==prior|exhausted
    scars=fuel_records({i:v[:2] for i,v in before.items()},archive,
                       {i:v[:2] for i,v in after.items()},prior=prior,replaced=replaced)
    assert {i:v for i,v in latest.items() if v}=={i:a-b for i,(a,b) in scars.items()}
    with (game/'deposits.csv').open() as f:
        ground=list(csv.DictReader(f))
    assert len(ground)==8192
    for i,r in enumerate(ground[-512:]):
        for key in ['ash','tagged']:
            assert float(r[key])==(float(rows[i][key]) if heights[i] else 0)
    costs=[float(line.split()[-1]) for line in log.splitlines() if line.startswith('STAND data False ')]
    if (game/'exchange.csv').exists():
        with (game/'exchange.csv').open() as f:
            waits=list(csv.DictReader(f))
        assert [int(r['step']) for r in waits]==list(range(4,3201,4))
        costs=[float(r['submit_ms'])+float(r['collect_ms']) for r in waits]
    for file in ('trees.csv','deposits.csv'):
        assert (game/file).read_bytes()==(study/plan/file).read_bytes(),file
    print(plan,len(before)*800+(harvested[1]//4 if harvested else 0),'samples verified,',len(prior),'prior dead,',len(killed),'killed,',len(scars),'scars')
    print('New pine tiles',sorted(after.keys()-before.keys()-cuts),'replaced',sorted(replaced))
    print('4-step groups median / p95 ms', statistics.median(costs),statistics.quantiles(costs,n=100)[94])
    if reload:
        check(game,reload)
        report=(reload/'game.log').read_text()
        fresh={int(i):(single(size),float(value),dead=='True') for i,size,value,dead in
               re.findall(r'^GROVE fresh tile=(\d+) growth=(\S+) available=(\S+) dead=(\w+)$',report,re.M)}
        restored={int(i):(float(initial),float(left)) for i,initial,left in
                  re.findall(r'^GROVE scar tile=(\d+) initial=(\S+) remaining=(\S+)$',report,re.M)}
        assert restored.keys()==scars.keys()-replaced
        assert fresh.keys()==after.keys()-restored.keys()-cuts
        assert set(map(int,re.findall(r'^GROVE stump (\d+)$',report,re.M)))==cuts
        for i,(owner,dead,z,size,amount) in after.items():
            if i in fresh:
                assert fresh[i]==(size,14*size,dead)
            if i in restored:
                a,b=scars[i]
                extra=0 if dead else max(0,14*size-a)
                assert restored[i]==(a+extra,b+extra)
        print('Reload matched',len(fresh),'fresh,',len(restored),'scarred,',len(cuts),'harvested')


if __name__=='__main__':
    compare(*map(Path,sys.argv[1:]))

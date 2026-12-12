"""Separate direct water from root uptake, then shift the dispatch time."""
from pathlib import Path
import json
import sys
from splash import contacts,roots,checked_runs,run
from pond_winds import same_history

delays=(0,50,*range(100,176,5))
controls=(0,50,100)


def variants(timing,dry):
    for delay in controls:
        base=timing/f'delay{delay}'
        yield f'contact{delay}',(dry/'roots.csv').read_bytes(),(base/'contacts.csv').read_bytes()
        yield f'root{delay}',(base/'roots.csv').read_bytes(),b'step,tile,depth\n'
    yield 'dry',(dry/'roots.csv').read_bytes(),b'step,tile,depth\n'


def inputs(timing,splash):
    for i,delay in enumerate(controls):
        for file in ('contacts.csv','roots.csv'):
            assert (timing/f'delay{delay}'/file).read_bytes()==(splash/f'plan{12*i}'/file).read_bytes()


def prepare(timing,splash,dry):
    inputs(timing,splash)
    for case,soil,water in variants(timing,dry):
        folder=timing/case
        folder.mkdir()
        (folder/'roots.csv').write_bytes(soil)
        (folder/'contacts.csv').write_bytes(water)


def audit(timing,splash,dry,target):
    inputs(timing,splash)
    cases=list(variants(timing,dry))
    counts=checked_runs(timing,[f'delay{d}' for d in delays]+[c[0] for c in cases])
    values={}
    def check(name,arrivals):
        p=timing/name
        depth,spread=contacts(p,arrivals) if arrivals else ({},[])
        fire=run(p,'none',0,extra=800,depths=depth)
        assert counts[name]==(str(fire['lost']),str(fire['burning']))
        assert not fire['burning']
        print(name,fire['lost'],fire['events'][-1][0]+10,flush=True)
        values[name]=dict(**fire,arrivals=arrivals,spread=spread,roots=roots(p))
        return depth
    baseline=None
    for delay in delays:
        name=f'delay{delay}'
        depths=check(name,[27+delay])
        shifted={(t-delay,i):v for (t,i),v in depths.items()}
        if baseline is None:
            baseline=shifted
        assert shifted==baseline
        assert [[t-delay,i,v] for t,i,v in values[name]['roots']]==values['delay0']['roots']
        if delay in controls:
            same_history(timing/name,splash/f'plan{12*controls.index(delay)}',True)
    for name,soil,water in cases:
        p=timing/name
        assert (p/'roots.csv').read_bytes()==soil and (p/'contacts.csv').read_bytes()==water
        check(name,[27+int(name[7:])] if name.startswith('contact') else [])
    same_history(timing/'dry',dry,True)
    target.write_text('const responseStudy='+json.dumps(dict(delays=delays,cases=values),separators=(',',':'))+'\n')


if __name__=='__main__':
    if not __debug__:
        raise RuntimeError('Enable assertions')
    {'prepare':prepare,'audit':audit}[sys.argv[1]](*map(Path,sys.argv[2:]))

"""Export original living tree outcomes, with no save names, player data or native IDs."""
import json
from pathlib import Path
import re
import sys

qa=Path(__file__).resolve().parents[3]/'scripts'/'qa'
sys.path[:0]=[str(qa/'field'),str(qa/'native')]
from audit import audit
from check_forest import trees
from check_felled import world


def study(folder,expected_sources,expected_reserve):
    copies=folder/('copy' if (folder/'copy').exists() else 'save')
    [source]=copies.glob('QA-*.timber')
    assert sum(e['Template']=='WaterSource' for e in world(source)['Entities'])==expected_sources
    initial=trees(source)
    final=trees(folder/'aftermath.timber')
    log=(folder/'game.log').read_text()
    assert 'Exception:' not in log and 'STAND done' in log
    assert f'after={expected_reserve} volume=' in log
    deaths=[int(i) for i in re.findall(r'^GROVE death \d+ (\d+) ',log,re.M)]
    assert len(deaths)==len(set(deaths))
    living={}
    for i,(owner,dead,z,size,stock) in initial.items():
        current,gone,height,growth,remaining=final[i]
        assert current==owner and height==z and (growth==1)==(size==1)
        assert stock==2 and remaining is None  # Original save predates the native opt-out.
        assert gone==(dead or i in deaths)
        if not dead:
            living[i]=int(size==1)
    assert set(deaths)<=living.keys()
    assert len(living)==120 and sum(living.values())==66
    print(expected_sources,expected_reserve,len(deaths),'deaths,',sum(living[i] for i in deaths),'mature')
    return living,deaths


def export(bench,isolated_fill,isolated_hold,river_fill,river_hold,target):
    audit(bench)
    cases=[study(path,sources,reserve) for path,sources,reserve in [
        (isolated_fill,0,147),(isolated_hold,0,177),(river_fill,3,147),(river_hold,3,177)]]
    stand=cases[0][0]
    assert all(living==stand for living,_ in cases)
    data=dict(trees=sorted(stand.items()),lost=[events for _,events in cases])
    target.write_text('const timberData = '+json.dumps(data,separators=(',',':'))+'\n')


if __name__=='__main__':
    if not __debug__:
        raise RuntimeError('Run with assertions enabled')
    export(*map(Path,sys.argv[1:]))

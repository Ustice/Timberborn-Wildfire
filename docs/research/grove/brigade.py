"""Publish only aggregate Water receipts, actions and local path distances."""
import json
from pathlib import Path
import sys

sys.path.insert(0,str(Path(__file__).resolve().parents[3]/'scripts'/'qa'/'native'))
from audit import audit_brigade, audit_relay, audit_water
from course import audit_courses


def export(folder):
    audit_water(folder)
    audit_relay(folder)
    stock=audit_brigade(folder)
    arrivals,history=audit_courses(folder)
    # Hundredths of a tile for display only. Verify unrounded positions first.
    tracks={key:[[[round(x*100),load,action] for x,load,action in row] for row in rows]
            for key,rows in history.items()}
    return dict(stock=stock,arrivals=arrivals,tracks=tracks)


if __name__=='__main__':
    if not __debug__:
        raise RuntimeError('Enable assertions')
    first,second=map(Path,sys.argv[1:])
    data=export(first)
    assert data==export(second)
    paths=sorted(f.name for f in first.glob('*.csv'))
    assert len(paths)==119 and paths==sorted(f.name for f in second.glob('*.csv'))
    assert all((first/name).read_bytes()==(second/name).read_bytes() for name in paths)
    Path(__file__).with_name('brigade-data.js').write_text('const brigade='+json.dumps(data,separators=(',',':'))+'\n')

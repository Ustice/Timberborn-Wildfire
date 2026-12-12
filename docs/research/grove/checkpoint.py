"""Export anonymous samples and calculate temporary array sizes separately."""
import csv
from pathlib import Path
from statistics import median
import sys


def audit(folder,target):
    reference=(folder/'uptake/plan13-cap0/fire-3200.bin').read_bytes()
    assert len(reference)==13904365
    inputs=[('capture',0,'cap-1-0'),('capture',0,'cap-7-0'),('capture',32768,'cap-5-32768'),
            ('capture',32768,'cap-final'),('restore',0,'load-base1'),('restore',0,'upload-4-0'),
            ('restore',131072,'upload-2-131072'),('restore',131072,'upload-6-131072'),('restore',131072,'load-final')]
    result=[]
    for op,block,key in inputs:
        case=folder/key
        assert (case/'fire-3200.bin').read_bytes()==reference
        log=(case/'run.log').read_text()
        assert 'Exiting batchmode successfully' in log and 'Exception:' not in log
        if op=='capture':
            assert 'CAPTURE gas 491520 8 tags 491520 columns 8192 16' in log
            assert 'CAPTURE verified 25 snapshots of 13904365 bytes + 8744 prefix' in log
            size=len(reference)+8744
        else:
            assert 'CAPTURE verified 25 reloads of 13904365 bytes' in log
            size=len(reference)
        with (case/'measure.csv').open() as f:
            samples=list(csv.DictReader(f))
        assert [int(r['sample']) for r in samples]==list(range(25))
        assert all(int(r['bytes'])==size and 0<float(r['ms'])<1000 for r in samples)
        # Gas, velocity, pressure, smoke origin and ground columns, in order.
        bound=block or 491520
        others=bound if op=='capture' else 491520
        temporary=8*others+12*bound+4*bound+4*others+16*8192
        times=[float(r['ms']) for r in samples]
        print(key,temporary,median(times),sorted(times)[23])
        for i,row in enumerate(samples):
            result.append((op,block,key,i,temporary,row['ms']))
    with target.open('w',newline='') as f:
        out=csv.writer(f,lineterminator='\n')
        out.writerow(('operation','elements_per_block','run','sample','temporary_array_bytes','ms'))
        out.writerows(result)


if __name__=='__main__':
    if not __debug__:
        raise RuntimeError('Enable assertions')
    audit(*map(Path,sys.argv[1:]))

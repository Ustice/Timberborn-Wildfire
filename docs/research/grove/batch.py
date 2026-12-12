"""Compare four-step bursts after ten warmup pairs per grove count."""
from pathlib import Path
from statistics import median,quantiles
import csv

with Path(__file__).with_name("batch.csv").open() as source:
    rows = list(csv.DictReader(source))
assert len(rows)==1200
for n in (1,2,4,8):
    sample = [r for r in rows if int(r["patches"])==n]
    assert [int(r["tick"]) for r in sample]==list(range(4,1201,4))
    assert [r["first"] for r in sample]==["batch","separate"]*150
    for key in ("separate_ms","batch_ms"):
        x = [float(r[key]) for r in sample[20:]]
        assert min(x)>0
        print(n,key,"median %.3f p95 %.3f" % (median(x),quantiles(x,n=20)[-1]))

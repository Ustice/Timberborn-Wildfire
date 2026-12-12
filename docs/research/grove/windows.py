"""Summarize the measured weather windows and validate the matching replay."""
from pathlib import Path
import csv
import sys

folder = Path(__file__).parent
with (folder/"wind.csv").open() as source:
    native = list(csv.DictReader(source))
assert len(native)==1200
with Path(sys.argv[1]).open() as source:
    rows = list(csv.DictReader(source))
assert len(rows)==18*500
with (folder/"windows.csv").open("w") as output:
    writer=csv.writer(output,lineterminator="\n")
    writer.writerow(["source","offset_s","ignited","exhausted","burning_at_300s","peak_burning","spent"])
    for i in range(18):
        block=rows[i*500:i*500+500]
        last=block[-1]
        mode=last['source']
        offset=int(last['offset_s'])
        assert (mode,offset)==(('native',30*i) if i<15 else (['calm','fixed','legacy'][i-15],0))
        for j,row in enumerate(block):
            assert float(row['elapsed_s'])==round((j+1)*.6,1)
            assert int(row['burning'])<=int(row['ignited'])<=59
            if mode=='native':
                observed=native[j+offset*5//3]
                assert (row['wind_x'],row['wind_z'])==(observed['wind_x'],observed['wind_z'])
                if not offset:
                    assert row['spent']==observed['spent'] and row['burning']==observed['burning']
        writer.writerow([mode,offset,last['ignited'],last['exhausted'],last['burning'],
                         max(int(r['burning']) for r in block),last['spent']])

# The mobile viewer needs only the 15 native windows and the times at
# which the underlying wind changes. Each sample represents 0.6 game s.
import json
changes=[]
for i,r in enumerate(native):
    flow = [float(r["wind_x"]),float(r["wind_z"])]
    if not changes or changes[-1][1:]!=flow:
        changes.append([round(.6*i,1),*flow])
summary=[]
for i in range(15):
    block=rows[i*500:(i+1)*500]
    summary.append([int(block[-1]['ignited']),int(block[-1]['exhausted']),
                    [int(r['burning']) for r in block]])
(folder/"weather-data.js").write_text("const weatherData = " +
    json.dumps({"flow":changes,"windows":summary},separators=(',',':'))+"\n")

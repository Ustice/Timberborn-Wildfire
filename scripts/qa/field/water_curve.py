"""Build paced water comparisons from measured trunk depths."""
from pathlib import Path
import csv
import sys

folder=Path(__file__).resolve().parents[3]/"docs/research/grove"
with (folder/"living.csv").open() as f:
    drain=[float(r["strip_mean_depth"]) for r in csv.DictReader(f) if r["trial"]=="channel"][40:]
hold=[float(line.split()[4])/5 for line in Path(sys.argv[1]).read_text().splitlines()
      if line.startswith("STAND data True ") and int(line.split()[3])>600]
assert len(hold)==175 and len(drain)==160
assert hold[0]==drain[0]==1 and hold[:20]==drain[:20] and max(drain[38:])==0
# Reuse the measured fractional drain after delaying the outlet. The longer
# prefix is native, the shifted drainage is an estimate for the editor only.
late=hold[:120]+[v*hold[119]/drain[19] for v in drain[20:40]]
with (folder/"water-curve.csv").open("w") as f:
    writer=csv.writer(f,lineterminator="\n")
    writer.writerow(["elapsed_s","open_12","open_72"])
    for i,(a,b) in enumerate(zip(drain,late)):
        writer.writerow([round((i+1)*.6,1),round(a,9),round(b,9)])

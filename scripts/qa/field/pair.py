"""Pair native grove captures by simulation step, keeping one frame per game tick."""
from pathlib import Path
import subprocess
import sys

folders = [Path(arg).resolve() for arg in sys.argv[1:]]
if len(folders) not in (1,2):
    raise SystemExit("Pass one paired run or separate dry and wet living grove directories")
living = len(folders) == 2
trials = []
for folder in folders:
    for line in (folder / "game.log").read_text().splitlines():
        if line.startswith("STAND start "):
            assert line == f"STAND start wet={bool(trials)} pines={59 if living else 47}"
            trials.append((folder,{}))
        if line.startswith("FIELD capture "):
            _, _, number, _, tick = line.split()
            frame = folder / f"frame-{int(number)-1:04}.png"
            if frame.exists():
                trials[-1][1][int(tick)] = frame.name

dry, wet = trials
# End the living comparison at 66 seconds, after the last observed flames.
ticks = range(0,2641,24) if living else range(48,2401,24)
lists = []
for name, (folder, frames) in zip(("dry", "wet"), (dry, wet)):
    path = folder / f"{name}.txt"
    with path.open("w") as output:
        for tick in ticks:
            print(f"file '{frames[tick]}'", file=output)
    lists.append(str(path))
crop = "crop=1344:804:332:154,scale=1120:670" if living else "crop=1728:720:96:192,scale=1152:480"
subprocess.run([
    "ffmpeg", "-loglevel", "error", "-y",
    "-f", "concat", "-i", lists[0], "-f", "concat", "-i", lists[1],
    "-filter_complex", f"[0:v]{crop}[d];"
    f"[1:v]{crop}[w];"
    "[d][w]vstack,settb=1/5,setpts=N", "-r", "5", "-c:v", "libx264",
    "-pix_fmt", "yuv420p", "-movflags", "+faststart", "-crf", "22" if living else "17", "living.mp4" if living else "pair.mp4"
], cwd=folder, check=True)

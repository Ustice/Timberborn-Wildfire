"""Pair native grove captures by simulation step, keeping one frame per game tick."""
from pathlib import Path
import subprocess
import sys

folder = Path(sys.argv[1])
trials = []
for line in (folder / "game.log").read_text().splitlines():
    if line.startswith("STAND start "):
        assert line == f"STAND start wet={bool(trials)} pines=47"
        trials.append({})
    if line.startswith("FIELD capture "):
        _, _, number, _, tick = line.split()
        frame = folder / f"frame-{int(number)-1:04}.png"
        if frame.exists():
            trials[-1][int(tick)] = frame

dry, wet = trials
for name, frames in zip(("dry", "wet"), (dry, wet)):
    with (folder / f"{name}.txt").open("w") as output:
        for tick in range(48, 2401, 24):
            print(f"file '{frames[tick].name}'", file=output)
subprocess.run([
    "ffmpeg", "-loglevel", "error", "-y",
    "-f", "concat", "-i", "dry.txt", "-f", "concat", "-i", "wet.txt",
    "-filter_complex", "[0:v]crop=1728:720:96:192,scale=1152:480[d];"
    "[1:v]crop=1728:720:96:192,scale=1152:480[w];"
    "[d][w]vstack,settb=1/5,setpts=N", "-r", "5", "-c:v", "libx264",
    "-pix_fmt", "yuv420p", "-movflags", "+faststart", "-crf", "17", "pair.mp4"
], cwd=folder, check=True)

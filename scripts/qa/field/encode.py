"""Encode the optional in-game capture using unscaled render timestamps."""
from pathlib import Path
import subprocess
import sys

folder = Path(sys.argv[1])
lines = (folder / "game.log").read_text().splitlines()
frames = [r.split() for r in lines if r.startswith("FIELD capture ")]
with (folder / "sequence.txt").open("w") as output:
    for n, row in enumerate(frames):
        image = folder / f"frame-{n:04}.png"
        assert image.exists() and int(row[2]) == n + 1
        print(f"file '{image.name}'", file=output)
        if n+1 < len(frames):
            duration = float(frames[n+1][3])-float(row[3])
            assert duration > 0
            print(f"duration {duration:.6f}", file=output)
subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-f", "concat", "-i", "sequence.txt",
                "-vf", "fps=25,scale=1280:-2", "-c:v", "libx264", "-pix_fmt", "yuv420p",
                "-movflags", "+faststart", "-crf", "17", "field.mp4"], cwd=folder, check=True)

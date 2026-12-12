"""Encode verified, cropped Unity frames at their measured times."""
import bisect
import re
import subprocess


def require(ok, message):
    if not ok:
        raise ValueError(message)


FPS = 30


def encode(folder, segment, impact, filename):
    log = (folder / "game.log").read_text()
    frames = re.findall(rf"^{segment} (\d+) ([\d.]+)$", log, re.M)
    require(12 <= len(frames) <= 112, "Missing capture")
    times = [float(seconds) for _, seconds in frames]
    # A loaded settlement can render several frames at the paused starting time.
    # bisect_right selects the last of those frames for the start of the clip.
    require(all(b > a or a == b == times[0] for a, b in zip(times, times[1:])), "Non-increasing frame time")
    require(all(int(index) == i for i, (index, _) in enumerate(frames)), "Missing frame")
    pours = re.findall(impact, log, re.M)
    require(pours and times[0] < float(pours[0]) < times[-1], "Impact outside recording")

    # Hold individual frames to retain measured timing, including any stalls.
    output = folder / filename
    if segment == "CROWN":
        folder = folder / "crown"
    command = ["ffmpeg", "-hide_banner", "-loglevel", "error", "-n", "-f", "image2pipe",
               "-framerate", str(FPS), "-vcodec", "mjpeg", "-i", "-", "-an", "-map_metadata", "-1",
               "-c:v", "libx264", "-threads", "4", "-crf", "16", "-pix_fmt", "yuv420p",
               "-movflags", "+faststart", str(output)]
    with subprocess.Popen(command, stdin=subprocess.PIPE) as process:
        for i in range(round((times[-1] - times[0]) * FPS) + 1):
            frame = bisect.bisect_right(times, times[0] + i / FPS) - 1
            process.stdin.write((folder / f"pour-{frame:03d}.jpg").read_bytes())
    require(process.returncode == 0, "Encoding failed")
    print(output)

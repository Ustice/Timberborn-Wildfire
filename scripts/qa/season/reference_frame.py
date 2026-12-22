"""Decode one unscaled Mac reference screenshot with FFmpeg."""
import struct
import subprocess

WIDTH = 1920
HEIGHT = 1080


def read_rgb(path):
    with path.open("rb") as source:
        header = source.read(24)
    if header[:8] != b"\x89PNG\r\n\x1a\n" or struct.unpack(">II", header[16:]) != (WIDTH, HEIGHT):
        raise ValueError("Expected the 1920×1080 Mac reference PNG")
    rgb = subprocess.check_output(["ffmpeg", "-v", "error", "-threads", "1", "-i", str(path),
                                   "-frames:v", "1", "-pix_fmt", "rgb24", "-threads", "1", "-f", "rawvideo", "-"])
    if len(rgb) != WIDTH * HEIGHT * 3:
        raise ValueError("Incomplete reference frame")
    return rgb

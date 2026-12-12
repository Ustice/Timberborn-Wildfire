#!/bin/sh
set -eu
# Run inside the AIR_OUTPUT folder after GroveWindFilm.Run.
test "$(wc -c <gusts.rgba)" -eq 720896000
ffmpeg -loglevel error -y -f rawvideo -pix_fmt rgba -s 640x640 -r 20 -i gusts.rgba \
    -c:v libx264 -crf 16 -preset medium -pix_fmt yuv420p -movflags +faststart gusts.mp4
ffmpeg -loglevel error -y -ss 7.2 -i gusts.mp4 -frames:v 1 -q:v 2 gusts.jpg

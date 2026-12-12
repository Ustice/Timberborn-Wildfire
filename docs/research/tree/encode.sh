set -eu
for scene in Overhead Shallow Immersion; do
  for lens in close wide; do
    name="$scene-$lens"
    ffmpeg -v error -y -f rawvideo -pix_fmt rgba -s 576x432 -r 20 -i "$name.rgba" -c:v libx264 -crf 16 -pix_fmt yuv420p -movflags +faststart "$name.mp4"
    ffmpeg -v error -y -ss 5.5 -i "$name.mp4" -frames:v 1 -q:v 2 "$name.jpg"
  done
done

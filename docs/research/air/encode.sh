set -eu
>list.txt
for scene in Shelf Vent Still Crosswind Channel Sealed; do
magick -size 1152x74 xc:'#0d1721' -font /System/Library/Fonts/Helvetica.ttc -pointsize 17 -fill '#e5b979' -annotate +40+26 "WILDFIRE    /    $scene" -annotate +616+26 "WILDFIRE    /    $scene" -pointsize 24 -fill white -annotate +40+59 'Buoyancy alone' -annotate +616+59 'Buoyancy + pressure' header.png
ffmpeg -loglevel error -y -loop 1 -framerate 10 -i header.png -f rawvideo -pix_fmt rgba -s 576x432 -r 10 -i "$scene-4-0.rgba" -f rawvideo -pix_fmt rgba -s 576x432 -r 10 -i "$scene-4-24.rgba" -filter_complex '[1:v][2:v]hstack=inputs=2[s];[0:v][s]vstack=inputs=2,format=yuv420p[out]' -map '[out]' -frames:v 100 -c:v libx264 -crf 16 -movflags +faststart "$scene.mp4"
echo "file '$scene.mp4'" >>list.txt
done
ffmpeg -loglevel error -y -f concat -i list.txt -c copy -movflags faststart airflow.mp4

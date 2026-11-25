cd /c/Users/PC/Desktop/EmberfrontTrailer/remotion
for r in 0-1799 1800-3599 3600-5399; do
  npx remotion render Trailer ../work/part_$r.mp4 --codec=h264 --crf=18 --audio-bitrate=320k --timeout=240000 --concurrency=3 --frames=$r > ../work/render_$r.log 2>&1 || echo "FAIL $r" >> ../work/chunks.status
  echo "done $r" >> ../work/chunks.status
done
echo ALLDONE >> ../work/chunks.status

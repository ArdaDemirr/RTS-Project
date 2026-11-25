"""Generate placeholder shots S1..S8 (testsrc + shot name + tone) so build_trailer.py can be developed without footage."""
import subprocess, sys
from pathlib import Path
import imageio_ffmpeg

OUT = Path(r"C:\Users\PC\Desktop\EmberfrontTrailer\placeholders")
LEN = {"S1": 8, "S2": 10, "S3": 16, "S4": 14, "S5": 18, "S6": 22, "S7": 10}
FONT = r"C\:/Windows/Fonts/arial.ttf"

def main():
    ff = imageio_ffmpeg.get_ffmpeg_exe()
    (OUT / "shots").mkdir(parents=True, exist_ok=True)
    for i, (name, d) in enumerate(LEN.items()):
        hue = i * 40
        vf = (f"testsrc2=s=1920x1080:r=60:d={d},hue=h={hue},"
              rf"drawtext=fontfile='{FONT}':text='{name}  %{{pts\:hms}}':fontcolor=white:fontsize=120:x=60:y=60:box=1:boxcolor=black@0.5")
        cmd = [ff, "-y", "-v", "error", "-f", "lavfi", "-i", vf]
        if i % 2 == 0:  # some shots carry game audio
            cmd += ["-f", "lavfi", "-i", f"sine=f={220 + 60 * i}:d={d}:r=48000", "-c:a", "aac", "-b:a", "128k"]
        cmd += ["-c:v", "libx264", "-preset", "ultrafast", "-crf", "30", "-pix_fmt", "yuv420p", str(OUT / "shots" / f"{name}.mp4")]
        subprocess.run(cmd, check=True)
        print("wrote", name)

if __name__ == "__main__":
    main()

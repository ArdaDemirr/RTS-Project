#!/usr/bin/env python
"""War of Toys gameplay showcase: gameplay.json (EDL) -> 1080p H.264/AAC mp4 + README media, one ffmpeg graph.

Usage (from repo root):
  ai\\.venv\\Scripts\\python tools\\gameplay_video\\build_gameplay.py            # full video (prints shot start times)
  ai\\.venv\\Scripts\\python tools\\gameplay_video\\build_gameplay.py --preview  # 640x360@30, fast
  ai\\.venv\\Scripts\\python tools\\gameplay_video\\build_gameplay.py --media    # docs/media from the built video
Footage: TrailerRecorder.Run("G1") etc. in Play mode (see Assets/_Project/Scripts/Trailer/TrailerTakesGameplay.cs).
Caption cards: a dark box under the HUD top bar, left of where the AI panel opens; gold title + cream line.
"""
import argparse, json, re, shutil, subprocess, sys
from pathlib import Path
import imageio_ffmpeg

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
FF = imageio_ffmpeg.get_ffmpeg_exe()


def probe(path):
    r = subprocess.run([FF, "-hide_banner", "-i", str(path)], capture_output=True, text=True, encoding="utf-8", errors="replace")
    m = re.search(r"Duration: (\d+):(\d+):([\d.]+)", r.stderr)
    dur = int(m[1]) * 3600 + int(m[2]) * 60 + float(m[3]) if m else 0.0
    return dur, bool(re.search(r"Stream #.*Audio:", r.stderr))


def fade(s, e, f):
    return (f"if(lt(t,{s:.3f}),0,if(lt(t,{s + f:.3f}),(t-{s:.3f})/{f:.3f},"
            f"if(lt(t,{e - f:.3f}),1,if(lt(t,{e:.3f}),({e:.3f}-t)/{f:.3f},0))))")


class Build:
    def __init__(self, cfg, low):
        self.cfg, self.low = cfg, low
        v = cfg["video"]
        self.W, self.H, self.fps = (640, 360, 30) if low else (v["width"], v["height"], v["fps"])
        self.k = self.H / 1080.0
        self.tmp = Path(cfg["tmp_dir"])
        self.st = cfg["style"]
        self.n = 0

    def txt(self, text):
        self.n += 1
        name = f"t{self.n}.txt"
        (self.tmp / name).write_text(text, encoding="utf-8")
        return name

    def text(self, text, font, size, color, x, y, alpha, border=True):
        fs = max(8, round(size * self.k))
        sh = max(1, round(2 * self.k))
        return (f"drawtext=fontfile={font}:textfile={self.txt(text)}:expansion=none:fontsize={fs}:fontcolor={color}:x={x}:y={y}:"
                f"shadowx={sh}:shadowy={sh}:shadowcolor=black@0.6:alpha='{alpha}'")

    def captions(self, shot):
        st, k, out = self.st, self.k, []
        bx, bw, by, bh = (round(st[n] * k) for n in ("box_x", "box_w", "box_y", "box_h"))
        cx = bx + bw // 2
        for c in shot.get("cards", []):
            s, e = c["start"], c["start"] + c["dur"]
            by = round(c.get("box_y", st["box_y"]) * k)   # per-card override (e.g. the main menu, whose title sits at the top)
            out.append(f"drawbox=x={bx}:y={by}:w={bw}:h={bh}:color={st['box']}:t=fill:enable='between(t,{s:.3f},{e:.3f})'")
            out.append(f"drawbox=x={bx}:y={by}:w={max(2, round(5 * k))}:h={bh}:color={st['title_color']}@0.95:t=fill:enable='between(t,{s:.3f},{e:.3f})'")
            a = fade(s, e, 0.25)
            out.append(self.text(c["title"].upper(), "title.ttf", st["title_size"], st["title_color"], f"{cx}-text_w/2", by + round(12 * k), a))
            if c.get("sub"):
                out.append(self.text(c["sub"], "sub.ttf", st["sub_size"], st["sub_color"], f"{cx}-text_w/2", by + round(70 * k), a))
        return out

    def card(self, shot, need):
        c = shot["card"]
        ch = [f"color=c=0x1a130e:s={self.W}x{self.H}:r={self.fps}:d={need:.3f}", "vignette=angle=PI/3.4:eval=init", "format=yuv420p"]
        ch.append(self.text(c["title"], "title.ttf", 150, self.st["title_color"], "(w-text_w)/2", f"(h/2)-{round(170 * self.k)}", fade(0.2, need + 1, 0.5)))
        for i, line in enumerate(c.get("lines", [])):
            ch.append(self.text(line, "sub.ttf", 38 if i == 0 else 32, self.st["sub_color"], "(w-text_w)/2",
                                f"(h/2)+{round((30 + i * 62) * self.k)}", fade(0.6 + i * 0.3, need + 1, 0.5)))
        ch += ["fade=t=in:st=0:d=0.4", "settb=1/60000"]
        return ",".join(ch)

    def timeline(self):
        shots, t0 = self.cfg["shots"], 0.0
        for i, s in enumerate(shots):
            s["_start"] = t0
            tr = "none" if i == len(shots) - 1 else s.get("transition", "cut")
            s["_d"] = s.get("transition_dur", 0.3) if tr == "crossfade" else 0.0
            s["_need"] = s["target"] + s["_d"]
            t0 += s["target"]
        return shots, t0

    def remux_audio(self, out):
        """Rebuild only the sound track and put it under the existing video (no re-encode of the picture)."""
        shots, total = self.timeline()
        self.audio(shots, total)
        tmp_out = self.tmp / "remux.mp4"
        subprocess.run([FF, "-y", "-v", "error", "-i", str(out), "-i", "audio.wav", "-map", "0:v", "-map", "1:a", "-c:v", "copy",
                        "-c:a", "aac", "-b:a", self.cfg["audio"]["bitrate"], "-t", f"{total:.3f}", "-movflags", "+faststart", str(tmp_out)],
                       cwd=self.tmp, check=True)
        shutil.move(str(tmp_out), str(out))
        return total

    def build(self, out):
        cfg = self.cfg
        shots, total = self.timeline()
        print(f"building {out.name}: {len(shots)} shots, {total:.1f}s, {self.W}x{self.H}@{self.fps}")
        for s in shots:
            print(f"  {s['id']:>5} starts {s['_start']:6.2f}s  ({s['target']}s)")
        # pass 1: every shot on its own (trim, captions) -> lossless-ish mezzanine; one 1080p stream at a time keeps memory low
        mez = "-c:v libx264 -preset ultrafast -crf 10 -pix_fmt yuv420p".split()
        for i, s in enumerate(shots):
            seg = self.tmp / f"seg{i}.mkv"
            if s.get("type") == "card":
                g = f"{self.card(s, s['_need'])}[v]"
                cmd = [FF, "-y", "-v", "error", "-/filter_complex", self.graph(g, i), "-map", "[v]", *mez, "-r", str(self.fps), str(seg)]
            else:
                p = Path(cfg["footage_dir"]) / s["file"]
                if not p.exists():
                    sys.exit(f"missing footage: {p}")
                dur, has_a = probe(p)
                i0 = s.get("in", 0.0)
                if dur - i0 < s["_need"] - 0.05:
                    print(f"WARN {s['id']}: {dur - i0:.2f}s after trim, need {s['_need']:.2f}s (last frame held)")
                ch = [f"trim=start={i0}:duration={s['_need']:.3f}", "setpts=PTS-STARTPTS", f"fps={self.fps}"]
                if s.get("delogo") and not self.low:
                    x, y, w, h, frm = s["delogo"]
                    ch.append(f"delogo=x={x}:y={y}:w={w}:h={h}:enable='gte(t,{frm - i0:.3f})'")
                ch += [f"scale={self.W}:{self.H}:flags=lanczos", "setsar=1", "format=yuv420p",
                       f"tpad=stop_mode=clone:stop_duration={s['_need']:.3f}", f"trim=duration={s['_need']:.3f}", "setpts=PTS-STARTPTS"]
                ch += self.captions(s)
                cmd = [FF, "-y", "-v", "error", "-i", str(p), "-/filter_complex", self.graph(f"[0:v]{','.join(ch)}[v]", i),
                       "-map", "[v]", *mez, "-r", str(self.fps), str(seg)]
            subprocess.run(cmd, cwd=self.tmp, check=True)
            print(f"  segment {s['id']} ok")
        # pass 2: bodies and short crossfade pieces, each encoded with the final settings, then stream-copied together
        v = cfg["video"]
        venc = ["-c:v", "libx264", "-profile:v", "high", "-pix_fmt", "yuv420p", "-r", str(self.fps)] + (["-preset", "ultrafast", "-crf", "30"] if self.low else ["-preset", v["preset"], "-crf", str(v["crf"])])
        pieces = []
        for i, s in enumerate(shots):
            a = shots[i - 1]["_d"] if i > 0 else 0.0
            body = self.tmp / f"body{i}.mp4"
            subprocess.run([FF, "-y", "-v", "error", "-i", f"seg{i}.mkv", "-vf", f"trim=start={a:.4f}:end={s['target']:.4f},setpts=PTS-STARTPTS",
                            *venc, str(body)], cwd=self.tmp, check=True)
            pieces.append(body.name)
            if s["_d"] > 0:
                x = self.tmp / f"xf{i}.mp4"
                d = s["_d"]
                g = (f"[0:v]trim=start={s['target']:.4f}:duration={d:.4f},setpts=PTS-STARTPTS[a];"
                     f"[1:v]trim=start=0:duration={d:.4f},setpts=PTS-STARTPTS[b];[a][b]xfade=transition=fade:duration={d:.4f}:offset=0[v]")
                subprocess.run([FF, "-y", "-v", "error", "-i", f"seg{i}.mkv", "-i", f"seg{i + 1}.mkv", "-filter_complex", g,
                                "-map", "[v]", *venc, str(x)], cwd=self.tmp, check=True)
                pieces.append(x.name)
        (self.tmp / "pieces.txt").write_text("".join(f"file '{p}'\n" for p in pieces), encoding="utf-8")
        subprocess.run([FF, "-y", "-v", "error", "-f", "concat", "-safe", "0", "-i", "pieces.txt", "-c", "copy", "video.mp4"], cwd=self.tmp, check=True)
        self.audio(shots, total)
        subprocess.run([FF, "-y", "-v", "error", "-i", "video.mp4", "-i", "audio.wav", "-map", "0:v", "-map", "1:a", "-c:v", "copy",
                        "-c:a", "aac", "-b:a", cfg["audio"]["bitrate"], "-t", f"{total:.3f}", "-movflags", "+faststart", str(out)],
                       cwd=self.tmp, check=True)
        return total

    def audio(self, shots, total):
        """Each shot's own game sound, cut to its timeline slot (silence for cards / muted shots), joined, then loudness."""
        cfg, cmd, fc, labels, n = self.cfg, [FF, "-y", "-v", "error"], [], [], 0
        for i, s in enumerate(shots):
            t = s["target"]
            p = Path(cfg["footage_dir"]) / s["file"] if s.get("file") else None
            vol = s.get("audio_volume", 0)
            if p is not None and vol > 0 and probe(p)[1]:
                cmd += ["-i", str(p)]
                fc.append(f"[{n}:a]aformat=sample_rates=48000:channel_layouts=stereo,atrim=start={s.get('in', 0.0)}:duration={t:.3f},"
                          f"asetpts=PTS-STARTPTS,apad=whole_dur={t:.3f},atrim=duration={t:.3f},afade=t=in:d=0.08,"
                          f"afade=t=out:st={max(0, t - 0.12):.3f}:d=0.12,volume={vol}[a{i}]")
                n += 1
            else:
                fc.append(f"anullsrc=r=48000:cl=stereo,atrim=duration={t:.3f},aformat=sample_rates=48000:channel_layouts=stereo[a{i}]")
            labels.append(f"[a{i}]")
        ln = cfg["audio"]["loudnorm"]
        fc.append(f"{''.join(labels)}concat=n={len(labels)}:v=0:a=1,afade=t=out:st={total - 2:.3f}:d=2,"
                  f"loudnorm=I={ln['I']}:TP={ln['TP']}:LRA={ln['LRA']},aformat=sample_rates=48000:channel_layouts=stereo[a]")
        (self.tmp / "audio.txt").write_text(";\n".join(fc), encoding="utf-8")
        subprocess.run(cmd + ["-/filter_complex", "audio.txt", "-map", "[a]", "-c:a", "pcm_s16le", "audio.wav"], cwd=self.tmp, check=True)

    def graph(self, g, i):
        name = f"graph{i}.txt"
        (self.tmp / name).write_text(g, encoding="utf-8")
        return name


def media(cfg, video):
    m = cfg["media"]
    d = REPO / m["dir"]
    d.mkdir(parents=True, exist_ok=True)
    tmp = Path(cfg["tmp_dir"])
    tmp.mkdir(parents=True, exist_ok=True)
    v = m["video"]
    out = d / v["file"]
    subprocess.run([FF, "-y", "-v", "error", "-i", str(video), "-vf", "scale=1920:1080:flags=lanczos",
                    "-c:v", "libx264", "-profile:v", "high", "-preset", "slow", "-crf", str(v["crf"]), "-maxrate", v["maxrate"],
                    "-bufsize", "8M", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", str(out)], check=True)
    print(f"{out.name}: {out.stat().st_size / 1e6:.1f} MB" + ("  OVER LIMIT" if out.stat().st_size > v["max_mb"] * 1e6 else ""))
    src = Path(m["trailer_src"])
    tr = d / m["trailer_file"]
    if src.exists():
        # GitHub rejects files over 100 MB: re-encode the 1080p master (~45 MB)
        subprocess.run([FF, "-y", "-v", "error", "-i", str(src), "-c:v", "libx264",
                        "-profile:v", "high", "-preset", "slow", "-crf", "23", "-maxrate", "4M", "-bufsize", "8M", "-pix_fmt", "yuv420p",
                        "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", str(tr)], check=True)
        print(f"{tr.name}: {tr.stat().st_size / 1e6:.1f} MB")
    g = m["gif"]
    parts = []
    for i, (s, dur) in enumerate(g["segments"]):
        p = tmp / f"gif{i}.mp4"
        subprocess.run([FF, "-y", "-v", "error", "-ss", str(s), "-t", str(dur), "-i", str(video), "-an",
                        "-vf", f"fps={g['fps']},scale={g['width']}:-2:flags=lanczos", "-c:v", "libx264", "-crf", "12", str(p)], check=True)
        parts.append(p)
    (tmp / "gif.txt").write_text("".join(f"file '{p.name}'\n" for p in parts), encoding="utf-8")
    subprocess.run([FF, "-y", "-v", "error", "-f", "concat", "-safe", "0", "-i", "gif.txt", "-c", "copy", "gifsrc.mp4"], cwd=tmp, check=True)
    gif = d / g["file"]
    for colors in (128, 96, 64, 48):
        subprocess.run([FF, "-y", "-v", "error", "-i", "gifsrc.mp4", "-filter_complex",
                        f"[0:v]split[a][b];[a]palettegen=max_colors={colors}:stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=4:diff_mode=rectangle",
                        "-loop", "0", str(gif)], cwd=tmp, check=True)
        if gif.stat().st_size <= g["max_mb"] * 1e6:
            break
    print(f"{gif.name}: {gif.stat().st_size / 1e6:.1f} MB ({colors} colors)")
    for s in m["stills"]:
        p = d / s["file"]
        for q in (4, 6, 8, 10):
            subprocess.run([FF, "-y", "-v", "error", "-ss", str(s["t"]), "-i", str(video), "-frames:v", "1",
                            "-vf", "scale=1280:-2:flags=lanczos", "-q:v", str(q), str(p)], check=True)
            if p.stat().st_size <= 600e3:
                break
        print(f"{p.name}: {p.stat().st_size / 1e3:.0f} KB")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--config", default=str(HERE / "gameplay.json"))
    ap.add_argument("--preview", action="store_true", help="fast 640x360@30 build")
    ap.add_argument("--media", action="store_true", help="only (re)build docs/media from the existing full video")
    ap.add_argument("--audio-only", action="store_true", help="rebuild only the sound track of the existing full video")
    ap.add_argument("--keep-tmp", action="store_true")
    a = ap.parse_args()
    cfg = json.loads(Path(a.config).read_text(encoding="utf-8"))
    out = Path(cfg["output"])
    tmp = Path(cfg["tmp_dir"])
    tmp.mkdir(parents=True, exist_ok=True)
    if a.media:
        media(cfg, out)
    elif a.audio_only:
        Build(cfg, False).remux_audio(out)
    else:
        for k, n in (("title", "title.ttf"), ("sub", "sub.ttf")):
            shutil.copy(REPO / cfg["fonts"][k], tmp / n)
        if a.preview:
            out = out.with_name(out.stem + "_preview.mp4")
        total = Build(cfg, a.preview).build(out)
        dur, _ = probe(out)
        lo, hi = cfg["expected_duration"]
        print(f"output: {out}  {dur:.2f}s  {out.stat().st_size / 1e6:.1f} MB" + ("" if lo <= dur <= hi else f"  WARNING outside {lo}-{hi}s"))
    if not a.keep_tmp:
        shutil.rmtree(tmp, ignore_errors=True)


if __name__ == "__main__":
    main()

#!/usr/bin/env python
"""Emberfront trailer builder: trailer.json (EDL) -> H.264/AAC mp4 via one ffmpeg filter graph.

Usage (from repo root):
  ai\\.venv\\Scripts\\python tools\\trailer\\build_trailer.py [--preview] [--only S3] [--placeholders] [--keep-tmp]
"""
import argparse, json, re, shutil, subprocess, sys
from pathlib import Path
import imageio_ffmpeg

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
FF = imageio_ffmpeg.get_ffmpeg_exe()
XFADE = {"crossfade": "fade", "dip": "fadeblack"}
HAIR = " "  # hair space for letter-spacing look


def probe(path):
    """Return (duration_s, has_audio) by parsing ffmpeg -i output."""
    r = subprocess.run([FF, "-hide_banner", "-i", str(path)], capture_output=True, text=True, encoding="utf-8", errors="replace")
    m = re.search(r"Duration: (\d+):(\d+):([\d.]+)", r.stderr)
    dur = int(m[1]) * 3600 + int(m[2]) * 60 + float(m[3]) if m else 0.0
    return dur, bool(re.search(r"Stream #.*Audio:", r.stderr))


def track(text, n):
    return (HAIR * n).join(text) if n else text


def alpha_expr(s, e, f):
    return (f"if(lt(t,{s:.3f}),0,if(lt(t,{s + f:.3f}),(t-{s:.3f})/{f:.3f},"
            f"if(lt(t,{e - f:.3f}),1,if(lt(t,{e:.3f}),({e:.3f}-t)/{f:.3f},0))))")


class Build:
    placeholders = False

    def __init__(self, cfg, a):
        self.cfg, self.a = cfg, a
        v = cfg["video"]
        self.low = a.preview or (a.only and not a.full)
        self.W, self.H, self.fps = (640, 360, 30) if self.low else (v["width"], v["height"], v["fps"])
        self.s = self.H / 1080.0
        self.tmp = Path(cfg["tmp_dir"])
        self.n_txt = 0
        self.st = cfg["style"]

    def rel(self, p):
        p = Path(p)
        return p if p.is_absolute() else REPO / p

    def textfile(self, text):
        self.n_txt += 1
        name = f"t{self.n_txt}.txt"
        (self.tmp / name).write_text(text, encoding="utf-8")
        return name

    def drawtext(self, text, font, size, color, x, y, s, e, f):
        fs = max(8, round(size * self.s))
        sh = max(1, round(3 * self.s))
        return (f"drawtext=fontfile={font}:textfile={self.textfile(text)}:expansion=none:fontsize={fs}:fontcolor={color}:"
                f"x={x}:y={y}:shadowx={sh}:shadowy={sh}:shadowcolor={self.st['shadow']}:borderw={max(1, round(2 * self.s))}:bordercolor=black@0.25:"
                f"alpha='{alpha_expr(s, e, f)}'")

    def cards(self, shot):
        out = []
        for c in shot.get("cards", []):
            s, e, f = c["start"], c["start"] + c["dur"], c.get("fade", 0.4)
            tsize = c.get("size", self.st["title_size"])
            title = track(c["text"].upper(), c.get("tracking", 1))
            if c.get("pos", "lower") == "center":
                out.append(self.drawtext(title, "title.ttf", tsize, self.st["color"], "(w-text_w)/2", "(h-text_h)/2", s, e, f))
                if c.get("sub"):
                    out.append(self.drawtext(c["sub"], "sub.ttf", self.st["sub_size"], self.st["sub_color"], "(w-text_w)/2",
                                             f"(h/2)+{round(tsize * 0.6 * self.s)}", s, e, f))
            else:
                x, y = "w*0.07", "h*0.74"
                out.append(self.drawtext(title, "title.ttf", tsize, self.st["color"], x, y, s, e, f))
                if c.get("sub"):
                    out.append(self.drawtext(c["sub"], "sub.ttf", self.st["sub_size"], self.st["sub_color"], x,
                                             f"h*0.74+{round(tsize * 1.35 * self.s)}", s, e, f))
        return out

    def endcard(self, shot, need):
        ec = shot["endcard"]
        chain = [f"color=c=0x2e2016:s={self.W}x{self.H}:r={self.fps}:d={need:.3f}", "vignette=angle=PI/3.2:eval=init", "format=yuv420p"]
        f = 0.6
        chain.append(self.drawtext(track(ec["title"], 3), "title.ttf", 190, self.st["color"], "(w-text_w)/2",
                                   "(h/2)-" + str(round(190 * self.s)), ec.get("title_start", 0.4), need, f))
        for k, line in enumerate(ec["lines"]):
            st = ec.get("lines_start", 1.4) + k * ec.get("line_gap", 0.45)
            chain.append(self.drawtext(line, "sub.ttf", 40 if k < 2 else 32, self.st["sub_color"], "(w-text_w)/2",
                                       f"(h/2)+{round((20 + k * 62) * self.s)}", st, need, f))
        chain.append(f"fade=t=in:st=0:d={ec.get('fade_in', 0.8)}")
        chain.append("settb=1/60000")
        return ",".join(chain)

    def build(self):
        cfg, a = self.cfg, self.a
        fdir = Path(cfg["footage_dir"]) / ("placeholders" if self.placeholders else "")
        shots = [s for s in cfg["shots"] if not a.only or s["id"] == a.only]
        if not shots:
            sys.exit(f"unknown shot {a.only}")
        t0 = 0.0
        for k, s in enumerate(shots):
            s["_start"] = t0
            tr = "none" if k == len(shots) - 1 else s.get("transition", "cut")
            s["_d"] = s.get("transition_dur", 0.4) if tr in XFADE else 0.0
            s["_need"] = s["target"] + s["_d"]
            t0 += s["target"]
        total = t0
        cmd, fc, vlabels, game = [FF, "-y", "-hide_banner", "-v", "warning", "-stats"], [], [], []
        idx = 0
        for s in shots:
            if s.get("type") == "endcard":
                fc.append(f"{self.endcard(s, s['_need'])}[v{idx}]")
                vlabels.append(f"[v{idx}]")
                idx += 1
                continue
            p = fdir / s["file"]
            if not p.exists():
                sys.exit(f"missing footage: {p}")
            dur, has_a = probe(p)
            i0 = s.get("in", 0.0)
            avail = (s.get("out") or dur) - i0
            if avail < s["_need"] - 0.05:
                print(f"WARN {s['id']}: only {avail:.2f}s of footage after trim, need {s['_need']:.2f}s (last frame will be held)")
            cmd += ["-i", str(p)]
            ch = [f"trim=start={i0}:duration={s['_need']:.3f}", "setpts=PTS-STARTPTS", f"fps={self.fps}",
                  f"scale={self.W}:{self.H}:force_original_aspect_ratio=decrease:flags=lanczos",
                  f"pad={self.W}:{self.H}:(ow-iw)/2:(oh-ih)/2", "setsar=1", "format=yuv420p",
                  f"tpad=stop_mode=clone:stop_duration={s['_need']:.3f}", f"trim=duration={s['_need']:.3f}", "setpts=PTS-STARTPTS"]
            ch += self.cards(s)
            ch.append("settb=1/60000")
            fc.append(f"[{len(vlabels)}:v]{','.join(ch)}[v{idx}]")
            vlabels.append(f"[v{idx}]")
            vol = s.get("audio_volume", 0)
            if has_a and vol > 0:
                ms = round(s["_start"] * 1000)
                fc.append(f"[{len(vlabels) - 1}:a]aformat=sample_rates=48000:channel_layouts=stereo,atrim=start={i0}:duration={s['target']:.3f},"
                          f"asetpts=PTS-STARTPTS,afade=t=in:d=0.03,afade=t=out:st={max(0, s['target'] - 0.1):.3f}:d=0.1,volume={vol},"
                          f"adelay={ms}|{ms}[g{idx}]")
                game.append(f"[g{idx}]")
            idx += 1
        acc = vlabels[0]
        for k in range(1, len(shots)):
            prev, lab = shots[k - 1], f"[j{k}]"
            if prev["_d"] > 0:
                fc.append(f"{acc}{vlabels[k]}xfade=transition={XFADE[prev['transition']]}:duration={prev['_d']}:offset={shots[k]['_start']:.3f},settb=1/60000{lab}")
            else:
                fc.append(f"{acc}{vlabels[k]}concat=n=2:v=1:a=0,settb=1/60000{lab}")
            acc = lab
        fc.append(f"{acc}format=yuv420p[vout]")
        au = cfg["audio"]
        mp = self.rel(au["music"])
        if not mp.exists():
            sys.exit(f"missing music: {mp}")
        n_video_inputs = sum(1 for s in shots if s.get("type") != "endcard")
        cmd += ["-ss", str(au.get("music_offset", 0)), "-i", str(mp)]
        fi, fo = au.get("fade_in", 1.5), au.get("fade_out", 3.0)
        fc.append(f"[{n_video_inputs}:a]aformat=sample_rates=48000:channel_layouts=stereo,atrim=duration={total:.3f},asetpts=PTS-STARTPTS,"
                  f"volume={au.get('music_volume', 1.0)},afade=t=in:d={fi},afade=t=out:st={total - fo:.3f}:d={fo}[mus]")
        ln = au["loudnorm"]
        fin = f"loudnorm=I={ln['I']}:TP={ln['TP']}:LRA={ln['LRA']},aformat=sample_rates=48000:channel_layouts=stereo[aout]"
        if game:
            fc.append(f"{''.join(game)}amix=inputs={len(game)}:normalize=0:duration=longest,apad=whole_dur={total:.3f},atrim=duration={total:.3f}[gm]")
            d = au.get("duck", {})
            if d.get("enabled", True):
                fc.append("[gm]asplit[gm1][gm2]")
                fc.append(f"[mus][gm1]sidechaincompress=threshold={d.get('threshold', 0.03)}:ratio={d.get('ratio', 6)}:"
                          f"attack={d.get('attack', 20)}:release={d.get('release', 400)}[musd]")
                fc.append(f"[musd][gm2]amix=inputs=2:normalize=0:duration=first,{fin}")
            else:
                fc.append(f"[mus][gm]amix=inputs=2:normalize=0:duration=first,{fin}")
        else:
            fc.append(f"[mus]{fin}")
        (self.tmp / "graph.txt").write_text(";\n".join(fc), encoding="utf-8")
        v = cfg["video"]
        out_dir = Path(cfg["output_dir"])
        base = "Emberfront_Trailer_EN" + ("_PLACEHOLDER" if self.placeholders else "")
        if a.only:
            outp = out_dir / f"{base}_only_{a.only}.mp4"
        elif self.low:
            outp = out_dir / f"{base}_fastpreview.mp4"
        else:
            outp = out_dir / f"{base}.mp4"
        venc = ["-preset", "ultrafast", "-crf", "30"] if self.low else ["-preset", v.get("preset", "medium"), "-crf", str(v.get("crf", 17))]
        cmd += ["-/filter_complex", "graph.txt", "-map", "[vout]", "-map", "[aout]", "-t", f"{total:.3f}",
                "-c:v", "libx264", "-profile:v", "high", *venc, "-pix_fmt", "yuv420p", "-r", str(self.fps),
                "-c:a", "aac", "-b:a", "128k" if self.low else au.get("bitrate", "320k"), "-ar", "48000",
                "-movflags", "+faststart", str(outp)]
        print(f"building {outp.name}: {len(shots)} shots, timeline {total:.1f}s, {self.W}x{self.H}@{self.fps}")
        subprocess.run(cmd, cwd=self.tmp, check=True)
        return outp, total


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--config", default=str(HERE / "trailer.json"))
    ap.add_argument("--preview", action="store_true", help="fast low-res (640x360@30) build")
    ap.add_argument("--only", metavar="SHOT", help="build a single shot (e.g. S3), low-res unless --full")
    ap.add_argument("--full", action="store_true", help="with --only: full quality")
    ap.add_argument("--placeholders", action="store_true", help="use footage_dir/placeholders")
    ap.add_argument("--keep-tmp", action="store_true")
    a = ap.parse_args()
    cfg = json.loads(Path(a.config).read_text(encoding="utf-8"))
    b = Build(cfg, a)
    b.placeholders = a.placeholders or cfg.get("use_placeholders", False)
    b.tmp.mkdir(parents=True, exist_ok=True)
    Path(cfg["output_dir"]).mkdir(parents=True, exist_ok=True)
    shutil.copy(b.rel(cfg["fonts"]["title"]), b.tmp / "title.ttf")
    shutil.copy(b.rel(cfg["fonts"]["sub"]), b.tmp / "sub.ttf")
    outp, total = b.build()
    dur, _ = probe(outp)
    lo, hi = cfg["expected_duration"]
    print(f"output: {outp}  duration {dur:.2f}s  size {outp.stat().st_size / 1e6:.1f} MB")
    if not a.only and not (lo <= dur <= hi):
        print(f"WARNING: duration {dur:.1f}s outside {lo}-{hi}s")
    if not a.only and not b.low:
        p720 = outp.with_name(outp.stem + "_720p.mp4")
        subprocess.run([FF, "-y", "-v", "error", "-i", str(outp), "-vf", "scale=1280:720:flags=lanczos", "-c:v", "libx264",
                        "-preset", "fast", "-crf", "23", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k",
                        "-movflags", "+faststart", str(p720)], check=True)
        print(f"720p preview: {p720}  {p720.stat().st_size / 1e6:.1f} MB")
    if not a.keep_tmp:
        shutil.rmtree(b.tmp, ignore_errors=True)


if __name__ == "__main__":
    main()

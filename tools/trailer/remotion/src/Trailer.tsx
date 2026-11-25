import React from "react";
import { Audio, Video } from "@remotion/media";
import {
  AbsoluteFill,
  Easing,
  interpolate,
  random,
  Sequence,
  staticFile,
  useCurrentFrame,
  useVideoConfig,
} from "remotion";
import edlJson from "./edl.json";
import { Edl, layout, SfxCue, Timed, Overlay } from "./edl";
import { EmberBackdrop, BeatPulse, GradeTint, Grain, Letterbox, Vignette } from "./kit/Overlays";
import { Embers } from "./kit/Embers";
import { EndCard } from "./kit/EndCard";
import { FeatureCallout } from "./kit/FeatureCallout";
import { CornerLogo, LogoSting } from "./kit/LogoSting";
import { TitleCard } from "./kit/TitleCard";

export const EDL = edlJson as unknown as Edl;
export const trailerFrames = (edl: Edl = EDL) => layout(edl).total;

const clamp = { extrapolateLeft: "clamp", extrapolateRight: "clamp" } as const;
const easeIO = Easing.bezier(0.45, 0, 0.2, 1);

/** Camera: slow drift + punch keyframes + decaying shake, applied to footage only. */
const Camera: React.FC<{ seg: Timed; children: React.ReactNode }> = ({ seg, children }) => {
  const frame = useCurrentFrame();
  const { fps } = useVideoConfig();
  const t = frame / fps;
  const drift = seg.drift ?? 0.03;
  let scale = 1.04 + drift * (frame / seg.frames);
  let px = 0;
  let py = 0;
  if (seg.punch && seg.punch.length > 0) {
    const keys = [...seg.punch].sort((a, b) => a.t - b.t);
    const times = keys.map((k) => k.t);
    const ex = { ...clamp, easing: easeIO };
    scale *= interpolate(t, times, keys.map((k) => k.scale), ex);
    px = interpolate(t, times, keys.map((k) => k.x ?? 0), ex);
    py = interpolate(t, times, keys.map((k) => k.y ?? 0), ex);
  }
  if (seg.shake) {
    const { at, dur, amp } = seg.shake;
    const k = interpolate(t, [at, at + dur], [1, 0], clamp) * (t >= at ? 1 : 0);
    px += (random(`sx-${frame}`) - 0.5) * 2 * amp * k;
    py += (random(`sy-${frame}`) - 0.5) * 2 * amp * k;
  }
  return (
    <AbsoluteFill style={{ scale: String(scale), translate: `${px}px ${py}px` }}>{children}</AbsoluteFill>
  );
};

/** Whip-pan treatment on enter/exit (movement + blur). */
const WhipWrap: React.FC<{ seg: Timed; children: React.ReactNode }> = ({ seg, children }) => {
  const frame = useCurrentFrame();
  const { width } = useVideoConfig();
  let x = 0;
  let blur = 0;
  const eh = Math.round(seg.enterFrames / 2);
  const xh = Math.round(seg.exitFrames / 2);
  if (seg.enterType === "whip" && eh > 0 && frame < eh) {
    const p = Easing.out(Easing.cubic)(interpolate(frame, [0, eh], [0, 1], clamp));
    x += (1 - p) * width * 0.16;
    blur = Math.max(blur, (1 - p) * 34);
  }
  if (seg.exitType === "whip" && xh > 0 && frame > seg.frames - xh) {
    const p = Easing.in(Easing.cubic)(interpolate(frame, [seg.frames - xh, seg.frames], [0, 1], clamp));
    x -= p * width * 0.16;
    blur = Math.max(blur, p * 34);
  }
  return (
    <AbsoluteFill style={{ translate: `${x}px 0px`, filter: blur > 0.5 ? `blur(${blur}px)` : undefined }}>
      {children}
    </AbsoluteFill>
  );
};

const SegmentBody: React.FC<{ seg: Timed }> = ({ seg }) => {
  const { fps } = useVideoConfig();
  const frame = useCurrentFrame();
  const speed = seg.speed ?? 1;
  // take audio: low bed under the music, short fades so cuts never click
  const gaDb = seg.ga ?? -24;
  const gaVol = speed === 1 && gaDb > -60 ? Math.pow(10, gaDb / 20) : 0;
  const af = Math.min(4, Math.floor(seg.frames / 3));
  const vol = (f: number) =>
    gaVol * interpolate(f, [0, af, seg.frames - af, seg.frames], [0, 1, 1, 0], clamp);
  const fi = seg.fadeInSec ? 1 - interpolate(frame, [0, seg.fadeInSec * fps], [0, 1], clamp) : 0;
  const fo = seg.fadeOutSec ? interpolate(frame, [seg.frames - seg.fadeOutSec * fps, seg.frames], [0, 1], clamp) : 0;
  const wo = seg.whiteout ? interpolate(frame, [seg.whiteout.at * fps, (seg.whiteout.at + seg.whiteout.dur) * fps], [0, 1], { ...clamp, easing: Easing.in(Easing.quad) }) : 0;
  const fl = seg.flashIn ? interpolate(frame, [0, seg.flashIn * fps], [1, 0], { ...clamp, easing: Easing.out(Easing.cubic) }) : 0;
  return (
    <AbsoluteFill style={{ background: "#000" }}>
      <WhipWrap seg={seg}>
        {seg.type === "clip" && seg.src ? (
          <Camera seg={seg}>
            <Video
              src={staticFile(seg.src)}
              trimBefore={Math.round((seg.trimIn ?? 0) * fps)}
              playbackRate={speed}
              muted={gaVol === 0}
              volume={vol}
              objectFit="cover"
              style={{ width: "100%", height: "100%" }}
            />
          </Camera>
        ) : null}
        {seg.type === "title" ? (
          <>
            <EmberBackdrop glow={0.7} />
            <Embers count={40} intensity={0.8} seed={seg.id ?? "t"} />
          </>
        ) : null}
        {seg.type === "logo" ? <LogoSting /> : null}
        {seg.type === "end" && seg.plate ? (
          <>
            <Camera seg={{ ...seg, drift: seg.drift ?? 0.05 }}>
              <Video
                src={staticFile(seg.plate.src)}
                trimBefore={Math.round((seg.plate.trimIn ?? 0) * fps)}
                muted
                objectFit="cover"
                style={{ width: "100%", height: "100%" }}
              />
            </Camera>
            <AbsoluteFill style={{ background: "radial-gradient(ellipse at 50% 50%, rgba(5,4,6,0.78) 0%, rgba(5,4,6,0.5) 70%, rgba(5,4,6,0.7) 100%)" }} />
            <Embers count={50} intensity={0.9} seed="end" />
          </>
        ) : null}
        {seg.type === "end" ? <EndCard {...seg.end} plate={!!seg.plate} /> : null}
        {seg.title ? (
          <TitleCard
            {...seg.title}
            delay={Math.round((seg.title.delaySec ?? (seg.type === "title" ? 0.1 : 0.25)) * fps)}
            scrim={seg.title.scrim ?? seg.type === "clip"}
          />
        ) : null}
        {seg.callout ? (
          <FeatureCallout {...seg.callout} delay={Math.round((seg.callout.delaySec ?? 0.4) * fps)} />
        ) : null}
        {seg.cornerLogo ? <CornerLogo corner={seg.cornerLogo} /> : null}
      </WhipWrap>
      {wo > 0 ? <AbsoluteFill style={{ background: "#fff8e8", opacity: wo }} /> : null}
      {fl > 0 ? <AbsoluteFill style={{ background: "#fff8e8", opacity: fl }} /> : null}
      {fi > 0 ? <AbsoluteFill style={{ background: "#000", opacity: fi }} /> : null}
      {fo > 0 ? <AbsoluteFill style={{ background: "#000", opacity: fo }} /> : null}
    </AbsoluteFill>
  );
};

/** Flash / dip / whip streak overlay centred on a boundary. */
const TransitionOverlay: React.FC<{ type: "flash" | "dip" | "whip" }> = ({ type }) => {
  const frame = useCurrentFrame();
  const { durationInFrames } = useVideoConfig();
  const peak = interpolate(frame, [0, durationInFrames / 2, durationInFrames], [0, 1, 0], clamp);
  if (type === "flash") {
    return (
      <AbsoluteFill
        style={{
          background: "radial-gradient(circle at 50% 50%, #fff6dc 0%, #ffb347 55%, #ff6a1f 100%)",
          opacity: Math.pow(peak, 1.5) * 0.95,
          mixBlendMode: "screen",
        }}
      />
    );
  }
  if (type === "dip") {
    const plateau = interpolate(frame, [0, durationInFrames * 0.4, durationInFrames * 0.6, durationInFrames], [0, 1, 1, 0], clamp);
    return <AbsoluteFill style={{ background: "#050406", opacity: plateau }} />;
  }
  return (
    <AbsoluteFill
      style={{
        background: "linear-gradient(90deg, rgba(5,4,6,0) 0%, rgba(255,160,80,0.5) 50%, rgba(5,4,6,0) 100%)",
        opacity: peak * 0.8,
        scale: `${1 + peak * 0.4} 1`,
      }}
    />
  );
};

const Music: React.FC<{ edl: Edl; total: number }> = ({ edl, total }) => {
  const frame = useCurrentFrame();
  const { fps } = useVideoConfig();
  const m = edl.music;
  if (!m) return null;
  const fi = (m.fadeIn ?? 0) * fps;
  const fo = (m.fadeOut ?? 0) * fps;
  const vol =
    (m.volume ?? 0.8) *
    interpolate(frame, [0, Math.max(1, fi), total - Math.max(1, fo), total], [0, 1, 1, 0], clamp);
  return <Audio src={staticFile(m.src)} trimBefore={Math.round((m.trimIn ?? 0) * fps)} volume={vol} />;
};

const OverlayLayer: React.FC<{ o: Overlay }> = ({ o }) => {
  const { fps } = useVideoConfig();
  return (
    <AbsoluteFill>
      {o.title ? (
        <TitleCard {...o.title} delay={Math.round((o.title.delaySec ?? 0.1) * fps)} scrim={o.title.scrim ?? true} />
      ) : null}
      {o.callout ? <FeatureCallout {...o.callout} delay={Math.round((o.callout.delaySec ?? 0.3) * fps)} /> : null}
    </AbsoluteFill>
  );
};

const SfxLayer: React.FC<{ cue: SfxCue; at: number }> = ({ cue, at }) => {
  const { fps } = useVideoConfig();
  return (
    <Sequence from={at + Math.round(cue.t * fps)} layout="none" name={`SFX ${cue.src}`}>
      <Audio src={staticFile(cue.src)} volume={cue.volume ?? 0.8} />
    </Sequence>
  );
};

export const Trailer: React.FC = () => {
  const edl = EDL;
  const { timed, total } = layout(edl);
  const g = edl.grade ?? {};
  const filter = `contrast(${g.contrast ?? 1.1}) saturate(${g.saturate ?? 1.1}) brightness(${g.brightness ?? 0.97}) sepia(0.06)`;
  return (
    <AbsoluteFill style={{ background: "#000" }}>
      <AbsoluteFill style={{ filter }}>
        {timed.map((s, i) => (
          <Sequence key={i} from={s.from} durationInFrames={s.frames} name={s.id ?? `${s.type} ${i}`} premountFor={60}>
            <SegmentBody seg={s} />
          </Sequence>
        ))}
        {(edl.overlays ?? []).map((o, i) => (
          <Sequence key={`ov-${i}`} from={Math.round(o.t * edl.fps)} durationInFrames={Math.round(o.dur * edl.fps)} name={`Overlay ${o.id ?? i}`}>
            <OverlayLayer o={o} />
          </Sequence>
        ))}
      </AbsoluteFill>

      {timed.map((s, i) =>
        s.enterType !== "cut" && s.enterFrames > 0 && i > 0 ? (
          <Sequence
            key={`tr-${i}`}
            from={s.from - Math.round(s.enterFrames / 2)}
            durationInFrames={s.enterFrames}
            layout="none"
            name={`Transition ${s.enterType}`}
          >
            <TransitionOverlay type={s.enterType as "flash" | "dip" | "whip"} />
          </Sequence>
        ) : null,
      )}

      <GradeTint amount={g.tint ?? 0.2} />
      {edl.beats ? <BeatPulse beats={edl.beats} strength={g.beatPulse ?? 0.05} /> : null}
      <Vignette strength={g.vignette ?? 0.65} />
      <Grain amount={g.grain ?? 0.09} />
      {g.letterbox ? <Letterbox ratio={g.letterbox} /> : null}

      <Music edl={edl} total={total} />
      {edl.mix?.stem ? <Audio src={staticFile(edl.mix.stem)} volume={edl.mix.stemVol ?? 1} /> : null}
      {timed.flatMap((s, i) => (s.sfx ?? []).map((c, j) => <SfxLayer key={`${i}-${j}`} cue={c} at={s.from} />))}
      {(edl.sfx ?? []).map((c, j) => (
        <SfxLayer key={`g-${j}`} cue={c} at={0} />
      ))}
    </AbsoluteFill>
  );
};

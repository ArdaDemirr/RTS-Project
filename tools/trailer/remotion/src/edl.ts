import type { CalloutProps } from "./kit/FeatureCallout";
import type { TitleProps } from "./kit/TitleCard";

export type TransitionType = "cut" | "flash" | "dip" | "whip";

export type SfxCue = {
  /** seconds from segment start (or from trailer start for top-level `sfx`) */
  t: number;
  /** path under public/, e.g. "sfx/whoosh.wav" */
  src: string;
  volume?: number;
};

export type PunchKey = {
  /** seconds from segment start */
  t: number;
  scale: number;
  /** pixel offset of the frame centre */
  x?: number;
  y?: number;
};

export type Segment = {
  id?: string;
  type: "clip" | "title" | "logo" | "black" | "end";
  /** clip only: path under public/, e.g. "shots/S1.mp4" */
  src?: string;
  /** clip only: start offset in the SOURCE file, seconds */
  trimIn?: number;
  /** length on the timeline, seconds */
  duration: number;
  /** playbackRate: 0.5 = half-speed slow-mo. source consumed = duration * speed */
  speed?: number;
  /** how this segment is entered from the previous one */
  transition?: TransitionType;
  /** transition length in seconds (default flash .25, dip .5, whip .35) */
  transitionDur?: number;
  /** kinetic title overlay (also the main content of a `title` segment) */
  title?: Omit<TitleProps, "delay"> & { delaySec?: number };
  /** FeatureCallout overlay */
  callout?: Omit<CalloutProps, "delay"> & { delaySec?: number };
  /** camera punch-in keyframes (eased between keys) */
  punch?: PunchKey[];
  /** decaying camera shake */
  shake?: { at: number; dur: number; amp: number };
  /** slow push-in over the whole segment, e.g. 0.05 = +5% (default 0.03) */
  drift?: number;
  cornerLogo?: "tl" | "tr" | "bl" | "br";
  /** end segment overrides */
  end?: { tagline?: string; sub?: string; credit?: string; cta?: string; ctaAt?: number };
  sfx?: SfxCue[];
  /** take-audio level in dB (default -24); omit/very low = silent */
  ga?: number;
  /** fade from black at segment start / to black at segment end (seconds) */
  fadeInSec?: number;
  fadeOutSec?: number;
  /** ramp to white: {at, dur} seconds from segment start */
  whiteout?: { at: number; dur: number };
  /** white flash decaying over this many seconds at segment start */
  flashIn?: number;
  /** end segment: footage plate behind the end card */
  plate?: { src: string; trimIn?: number };
};

export type Overlay = {
  /** absolute seconds from trailer start */
  t: number;
  dur: number;
  title?: Segment["title"];
  callout?: Segment["callout"];
  id?: string;
};

export type Edl = {
  fps: number;
  width: number;
  height: number;
  music?: {
    src: string;
    /** offset into the music file, seconds */
    trimIn?: number;
    volume?: number;
    fadeIn?: number;
    fadeOut?: number;
  };
  /** beat markers, seconds from trailer start (subtle ember pulse + for editing reference) */
  beats?: number[];
  /** trailer-level SFX with absolute times */
  sfx?: SfxCue[];
  grade?: {
    contrast?: number;
    saturate?: number;
    brightness?: number;
    /** teal-orange tint strength 0..0.5 */
    tint?: number;
    vignette?: number;
    grain?: number;
    letterbox?: number | null;
    beatPulse?: number;
  };
  overlays?: Overlay[];
  /** music + stem gains (linear) */
  mix?: { music: number; stem?: string; stemVol?: number };
  segments: Segment[];
};

export const DEFAULT_TRANSITION_SEC: Record<TransitionType, number> = {
  cut: 0,
  flash: 0.25,
  dip: 0.5,
  whip: 0.35,
};

export type Timed = Segment & {
  from: number;
  frames: number;
  enterFrames: number;
  enterType: TransitionType;
  exitFrames: number;
  exitType: TransitionType;
};

export const layout = (edl: Edl): { timed: Timed[]; total: number } => {
  const fps = edl.fps;
  let cursor = 0;
  const base = edl.segments.map((s) => {
    const frames = Math.max(1, Math.round(s.duration * fps));
    const t = s.transition ?? "cut";
    const d = t === "cut" ? 0 : Math.round((s.transitionDur ?? DEFAULT_TRANSITION_SEC[t]) * fps);
    const o = { ...s, from: cursor, frames, enterFrames: d, enterType: t };
    cursor += frames;
    return o;
  });
  const timed: Timed[] = base.map((s, i) => {
    const next = base[i + 1];
    return {
      ...s,
      exitFrames: next ? next.enterFrames : 0,
      exitType: next ? next.enterType : "cut",
    };
  });
  return { timed, total: cursor };
};

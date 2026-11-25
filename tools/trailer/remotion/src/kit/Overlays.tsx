import React from "react";
import { AbsoluteFill, interpolate, random, useCurrentFrame, useVideoConfig } from "remotion";

const NOISE_SVG = (seed: number) =>
  `url("data:image/svg+xml;utf8,${encodeURIComponent(
    `<svg xmlns='http://www.w3.org/2000/svg' width='400' height='400'><filter id='n'><feTurbulence type='fractalNoise' baseFrequency='0.9' numOctaves='2' seed='${seed}' stitchTiles='stitch'/><feColorMatrix values='0 0 0 0 1  0 0 0 0 1  0 0 0 0 1  0 0 0 1.1 -0.35'/></filter><rect width='100%' height='100%' filter='url(#n)'/></svg>`,
  )}")`;

/** Subtle animated film grain (4 pre-seeded tiles, jittered per frame). */
export const Grain: React.FC<{ amount?: number }> = ({ amount = 0.09 }) => {
  const frame = useCurrentFrame();
  const variant = Math.floor(frame / 2) % 4;
  const ox = Math.floor(random(`gx-${frame}`) * 400);
  const oy = Math.floor(random(`gy-${frame}`) * 400);
  return (
    <>
      {[0, 1, 2, 3].map((v) => (
        <AbsoluteFill
          key={v}
          style={{
            display: v === variant ? "block" : "none",
            backgroundImage: NOISE_SVG(v + 3),
            backgroundPosition: `${ox}px ${oy}px`,
            opacity: amount,
            mixBlendMode: "overlay",
            pointerEvents: "none",
          }}
        />
      ))}
    </>
  );
};

export const Vignette: React.FC<{ strength?: number }> = ({ strength = 0.7 }) => (
  <AbsoluteFill
    style={{
      background: `radial-gradient(ellipse at 50% 48%, rgba(0,0,0,0) 45%, rgba(0,0,0,${strength}) 100%)`,
      pointerEvents: "none",
    }}
  />
);

/** Fake teal-orange grade: teal in shadows (bottom), warm in highlights (top). */
export const GradeTint: React.FC<{ amount?: number }> = ({ amount = 0.22 }) => (
  <>
    <AbsoluteFill
      style={{
        background: "linear-gradient(180deg, #ff9d4d 0%, rgba(0,0,0,0) 55%, #0f5c6b 100%)",
        mixBlendMode: "soft-light",
        opacity: amount * 2,
        pointerEvents: "none",
      }}
    />
    <AbsoluteFill
      style={{ background: "#ffb067", mixBlendMode: "color", opacity: amount * 0.25, pointerEvents: "none" }}
    />
  </>
);

export const Letterbox: React.FC<{ ratio?: number }> = ({ ratio = 2.39 }) => {
  const { width, height } = useVideoConfig();
  const bar = Math.max(0, (height - width / ratio) / 2);
  return (
    <>
      <div style={{ position: "absolute", left: 0, right: 0, top: 0, height: bar, background: "#000" }} />
      <div style={{ position: "absolute", left: 0, right: 0, bottom: 0, height: bar, background: "#000" }} />
    </>
  );
};

/** Subtle brightness kick on beat markers (seconds). */
export const BeatPulse: React.FC<{ beats: number[]; strength?: number }> = ({ beats, strength = 0.07 }) => {
  const frame = useCurrentFrame();
  const { fps } = useVideoConfig();
  const t = frame / fps;
  let v = 0;
  for (const b of beats) {
    const d = t - b;
    if (d >= 0 && d < 0.25) v = Math.max(v, interpolate(d, [0, 0.25], [1, 0]));
  }
  if (v <= 0) return null;
  return (
    <AbsoluteFill
      style={{
        background: "radial-gradient(circle at 50% 55%, #ffb347, rgba(255,106,31,0))",
        mixBlendMode: "screen",
        opacity: v * strength * 4,
        pointerEvents: "none",
      }}
    />
  );
};

/** Dark background with warm glow, used for title-on-black / logo / end cards. */
export const EmberBackdrop: React.FC<{ glow?: number }> = ({ glow = 1 }) => {
  const frame = useCurrentFrame();
  const breathe = 0.85 + 0.15 * Math.sin(frame / 22);
  return (
    <AbsoluteFill
      style={{
        background: `radial-gradient(ellipse at 50% 62%, rgba(255,106,31,${0.22 * glow * breathe}) 0%, rgba(120,40,10,${0.1 * glow}) 35%, #0b0a0c 75%)`,
        backgroundColor: "#0b0a0c",
      }}
    />
  );
};

import React from "react";
import { AbsoluteFill, Easing, interpolate, useCurrentFrame } from "remotion";
import { Embers } from "./Embers";
import { Emblem } from "./Emblem";
import { Wordmark } from "./LogoSting";
import { EmberBackdrop } from "./Overlays";
import { COLOR, FONT } from "./theme";

const ease = Easing.bezier(0.16, 1, 0.3, 1);
const clamp = { extrapolateLeft: "clamp", extrapolateRight: "clamp" } as const;

export const EndCard: React.FC<{
  tagline?: string;
  sub?: string;
  credit?: string;
  cta?: string;
  /** frame at which the CTA button reveals */
  ctaAt?: number;
  /** skip the built-in backdrop (a footage plate sits behind) */
  plate?: boolean;
}> = ({
  tagline = "CONQUER THE TABLETOP",
  sub = "2-player online RTS  ·  LLM + Laya AI Commander",
  credit = "ArCa Team  ·  CSE-377  ·  Akdeniz University",
  cta = "COMING SOON",
  ctaAt = 52,
  plate = false,
}) => {
  const frame = useCurrentFrame();
  const rise = (s: number) => interpolate(frame, [s, s + 22], [0, 1], { ...clamp, easing: ease });
  const shine = interpolate(frame, [ctaAt + 18, ctaAt + 58], [-20, 120], clamp);
  return (
    <AbsoluteFill>
      {plate ? null : <EmberBackdrop />}
      <Embers count={55} intensity={0.9} seed="end" />
      <AbsoluteFill style={{ alignItems: "center", justifyContent: "center", flexDirection: "column" }}>
        <div style={{ opacity: rise(0), filter: `drop-shadow(0 0 22px ${COLOR.ember})` }}>
          <Emblem size={74} />
        </div>
        <Wordmark size={150} />
        <div
          style={{
            fontFamily: FONT.title,
            fontWeight: 600,
            fontSize: 38,
            letterSpacing: "0.42em",
            color: COLOR.gold,
            marginTop: 14,
            opacity: rise(34),
            translate: `0px ${(1 - rise(34)) * 16}px`,
          }}
        >
          {tagline}
        </div>
        <div
          style={{
            marginTop: 40,
            padding: "16px 62px",
            border: `2px solid ${COLOR.gold}`,
            fontFamily: FONT.title,
            fontWeight: 800,
            fontSize: 44,
            letterSpacing: "0.3em",
            color: COLOR.cream,
            opacity: rise(ctaAt),
            scale: String(0.94 + rise(ctaAt) * 0.06),
            background: `linear-gradient(105deg, rgba(255,255,255,0) ${shine - 12}%, rgba(255,230,170,0.35) ${shine}%, rgba(255,255,255,0) ${shine + 12}%), linear-gradient(180deg, rgba(255,106,31,0.28), rgba(120,40,10,0.35))`,
            boxShadow: "0 0 40px rgba(255,106,31,0.35)",
          }}
        >
          {cta}
        </div>
        <div
          style={{
            marginTop: 48,
            fontFamily: FONT.body,
            fontWeight: 600,
            fontSize: 30,
            letterSpacing: "0.08em",
            color: COLOR.cream,
            opacity: rise(ctaAt + 14),
          }}
        >
          {sub}
        </div>
        <div
          style={{
            marginTop: 14,
            fontFamily: FONT.body,
            fontWeight: 400,
            fontSize: 26,
            letterSpacing: "0.12em",
            color: "rgba(255,243,214,0.62)",
            opacity: rise(ctaAt + 26),
          }}
        >
          {credit}
        </div>
      </AbsoluteFill>
    </AbsoluteFill>
  );
};

import React from "react";
import { AbsoluteFill, Easing, interpolate, useCurrentFrame, useVideoConfig } from "remotion";
import { Embers } from "./Embers";
import { Emblem } from "./Emblem";
import { EmberBackdrop } from "./Overlays";
import { COLOR, FONT, GOLD_GRADIENT } from "./theme";

const ease = Easing.bezier(0.16, 1, 0.3, 1);
const clamp = { extrapolateLeft: "clamp", extrapolateRight: "clamp" } as const;

/** "EMBERFRONT" wordmark with glow sweep. Reusable as the end-card logo. */
export const Wordmark: React.FC<{ size?: number; sweepFrame?: number }> = ({ size = 170, sweepFrame = 0 }) => {
  const frame = useCurrentFrame();
  const f = frame - sweepFrame;
  const reveal = interpolate(f, [0, 34], [0, 1], { ...clamp, easing: ease });
  const sweep = interpolate(f, [20, 80], [-30, 130], clamp);
  const letters = "EMBERFRONT".split("");
  return (
    <div style={{ position: "relative", display: "flex", marginLeft: size * 0.1 }}>
      <div
        style={{
          position: "absolute",
          inset: 0,
          display: "flex",
          fontFamily: FONT.logo,
          fontWeight: 900,
          fontSize: size,
          letterSpacing: "0.1em",
          lineHeight: 1.1,
          color: COLOR.ember,
          filter: "blur(26px)",
          opacity: 0.55 * reveal,
        }}
      >
        EMBERFRONT
      </div>
      <div style={{ display: "flex" }}>
        {letters.map((ch, i) => {
          const p = interpolate(f, [i * 2.2, i * 2.2 + 22], [0, 1], { ...clamp, easing: ease });
          return (
            <span
              key={i}
              style={{
                fontFamily: FONT.logo,
                fontWeight: 900,
                fontSize: size,
                letterSpacing: "0.1em",
                lineHeight: 1.1,
                display: "inline-block",
                opacity: p,
                translate: `0px ${(1 - p) * 30}px`,
                filter: `blur(${(1 - p) * 14}px)`,
                backgroundImage: `linear-gradient(105deg, transparent ${sweep - 14}%, rgba(255,255,255,0.95) ${sweep}%, transparent ${sweep + 14}%), ${GOLD_GRADIENT}`,
                WebkitBackgroundClip: "text",
                backgroundClip: "text",
                color: "transparent",
                WebkitTextFillColor: "transparent",
              }}
            >
              {ch}
            </span>
          );
        })}
      </div>
    </div>
  );
};

export const LogoSting: React.FC<{ tagline?: string }> = ({ tagline = "A TOY SOLDIER WAR" }) => {
  const frame = useCurrentFrame();
  const { durationInFrames, width, height } = useVideoConfig();
  const tag = interpolate(frame, [50, 75], [0, 1], { ...clamp, easing: ease });
  const out = interpolate(frame, [durationInFrames - 12, durationInFrames], [0, 1], clamp);
  const emblem = interpolate(frame, [0, 24], [0, 1], { ...clamp, easing: ease });
  const flash = interpolate(frame, [18, 24, 50], [0, 0.55, 0], clamp);
  return (
    <AbsoluteFill style={{ opacity: 1 - out }}>
      <EmberBackdrop glow={1 + flash} />
      <Embers count={90} burstFrom={{ x: width / 2, y: height / 2 + 40 }} seed="logo" />
      <AbsoluteFill style={{ alignItems: "center", justifyContent: "center", flexDirection: "column" }}>
        <div style={{ opacity: emblem, scale: String(0.8 + emblem * 0.2), filter: `drop-shadow(0 0 24px ${COLOR.ember})` }}>
          <Emblem size={96} />
        </div>
        <Wordmark />
        <div
          style={{
            marginTop: 6,
            width: 760 * tag,
            height: 2,
            background: `linear-gradient(90deg, transparent, ${COLOR.gold}, transparent)`,
          }}
        />
        <div
          style={{
            fontFamily: FONT.title,
            fontWeight: 600,
            fontSize: 34,
            letterSpacing: "0.5em",
            color: COLOR.gold,
            opacity: tag,
            marginTop: 10,
            translate: `0px ${(1 - tag) * 14}px`,
          }}
        >
          {tagline}
        </div>
      </AbsoluteFill>
      <AbsoluteFill style={{ background: "#fff3d6", opacity: flash * 0.5, mixBlendMode: "screen" }} />
    </AbsoluteFill>
  );
};

/** Small watermark logo for corners. */
export const CornerLogo: React.FC<{ corner?: "tl" | "tr" | "bl" | "br"; opacity?: number }> = ({
  corner = "tr",
  opacity = 0.9,
}) => {
  const frame = useCurrentFrame();
  const p = interpolate(frame, [0, 20], [0, 1], { ...clamp, easing: ease });
  const pos: React.CSSProperties = {
    position: "absolute",
    top: corner[0] === "t" ? 56 : undefined,
    bottom: corner[0] === "b" ? 56 : undefined,
    left: corner[1] === "l" ? 72 : undefined,
    right: corner[1] === "r" ? 72 : undefined,
  };
  return (
    <div
      style={{
        ...pos,
        opacity: opacity * p,
        display: "flex",
        alignItems: "center",
        gap: 14,
        filter: "drop-shadow(0 2px 10px rgba(0,0,0,0.8))",
      }}
    >
      <Emblem size={34} />
      <span
        style={{
          fontFamily: FONT.logo,
          fontWeight: 900,
          fontSize: 34,
          letterSpacing: "0.14em",
          backgroundImage: GOLD_GRADIENT,
          WebkitBackgroundClip: "text",
          backgroundClip: "text",
          WebkitTextFillColor: "transparent",
        }}
      >
        EMBERFRONT
      </span>
    </div>
  );
};

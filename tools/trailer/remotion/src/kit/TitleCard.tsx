import React from "react";
import { AbsoluteFill, Easing, interpolate, useCurrentFrame, useVideoConfig } from "remotion";
import { COLOR, FONT } from "./theme";

export type TitleProps = {
  text: string;
  /** center | lower | upper */
  position?: "center" | "lower" | "upper";
  fontSize?: number;
  /** darken background behind the text so it reads over footage */
  scrim?: boolean;
  /** accent word indexes tinted ember-gold */
  accentWords?: number[];
  /** frames before the animation starts (inside the Sequence) */
  delay?: number;
  /** left-aligned block in the lower-left (keeps clear of right-side HUD) */
  left?: boolean;
};

const ease = Easing.bezier(0.16, 1, 0.3, 1);
const clamp = { extrapolateLeft: "clamp", extrapolateRight: "clamp" } as const;

export const TitleCard: React.FC<TitleProps> = ({
  text,
  position = "center",
  fontSize,
  scrim = true,
  accentWords = [],
  delay = 0,
  left = false,
}) => {
  const frame = useCurrentFrame() - delay;
  const { fps, durationInFrames } = useVideoConfig();
  const words = text.split(" ");
  const total = text.replace(/ /g, "").length;
  const size = fontSize ?? (total > 17 ? 100 : total > 11 ? 132 : 150);
  const outStart = durationInFrames - delay - Math.round(0.28 * fps);
  const out = interpolate(frame, [outStart, outStart + Math.round(0.25 * fps)], [0, 1], clamp);
  const stagger = 1.7;
  let letterIdx = 0;
  const lineStart = words.join("").length * stagger + 6;
  const lineP = interpolate(frame, [lineStart, lineStart + 18], [0, 1], { ...clamp, easing: ease });
  const justify = position === "lower" ? "flex-end" : position === "upper" ? "flex-start" : "center";
  const pad = position === "lower" ? { paddingBottom: 150 } : position === "upper" ? { paddingTop: 150 } : {};

  return (
    <AbsoluteFill>
      {scrim ? (
        <AbsoluteFill
          style={{
            opacity: interpolate(frame, [0, 10], [0, 1], clamp) * (1 - out),
            background: left
              ? "radial-gradient(ellipse at 18% 88%, rgba(5,4,6,0.85) 0%, rgba(5,4,6,0) 62%)"
              : position === "lower"
                ? "linear-gradient(0deg, rgba(5,4,6,0.82) 0%, rgba(5,4,6,0) 55%)"
                : "radial-gradient(ellipse at 50% 50%, rgba(5,4,6,0.62) 0%, rgba(5,4,6,0) 62%)",
          }}
        />
      ) : null}
      <AbsoluteFill
        style={{
          alignItems: left ? "flex-start" : "center",
          justifyContent: justify,
          ...(left ? { paddingLeft: 110 } : {}),
          ...pad,
          opacity: 1 - out,
          filter: `blur(${out * 10}px)`,
        }}
      >
        <div
          style={{
            display: "flex",
            flexWrap: "wrap",
            justifyContent: left ? "flex-start" : "center",
            gap: `0 ${size * 0.34}px`,
            maxWidth: left ? 1000 : 1760,
            scale: String(1 + out * 0.06),
          }}
        >
          {words.map((w, wi) => (
            <div key={wi} style={{ display: "flex", whiteSpace: "nowrap" }}>
              {w.split("").map((ch, ci) => {
                const i = letterIdx++;
                const p = interpolate(frame, [i * stagger, i * stagger + 16], [0, 1], { ...clamp, easing: ease });
                const accent = accentWords.includes(wi);
                return (
                  <span
                    key={ci}
                    style={{
                      display: "inline-block",
                      fontFamily: FONT.title,
                      fontWeight: 800,
                      fontSize: size,
                      lineHeight: 1.12,
                      letterSpacing: "0.06em",
                      color: accent ? COLOR.emberHot : COLOR.cream,
                      opacity: p,
                      translate: `0px ${(1 - p) * 46}px`,
                      scale: String(1.18 - p * 0.18),
                      filter: `blur(${(1 - p) * 12}px)`,
                      textShadow: `0 4px 28px rgba(0,0,0,0.85), 0 0 ${accent ? 46 : 26}px ${
                        accent ? "rgba(255,106,31,0.7)" : "rgba(243,201,105,0.35)"
                      }`,
                    }}
                  >
                    {ch}
                  </span>
                );
              })}
            </div>
          ))}
        </div>
        {/* accent underline with travelling flare */}
        <div style={{ position: "relative", marginTop: 18, width: Math.min(1300, size * 5.2), height: 4 }}>
          <div
            style={{
              position: "absolute",
              inset: 0,
              background: `linear-gradient(90deg, rgba(185,133,44,0), ${COLOR.gold} 20%, ${COLOR.ember} 80%, rgba(185,72,42,0))`,
              scale: `${lineP} 1`,
              boxShadow: `0 0 18px ${COLOR.ember}`,
            }}
          />
          <div
            style={{
              position: "absolute",
              top: -9,
              left: `${lineP * 100}%`,
              width: 22,
              height: 22,
              borderRadius: "50%",
              marginLeft: -11,
              background: "#fff",
              opacity: interpolate(lineP, [0, 0.1, 0.9, 1], [0, 1, 1, 0]),
              boxShadow: `0 0 30px 12px ${COLOR.emberHot}`,
            }}
          />
        </div>
      </AbsoluteFill>
    </AbsoluteFill>
  );
};

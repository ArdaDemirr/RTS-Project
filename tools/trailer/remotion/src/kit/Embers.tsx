import React from "react";
import { AbsoluteFill, random, useCurrentFrame, useVideoConfig } from "remotion";
import { COLOR } from "./theme";

/** Drifting ember particles. Deterministic (seeded) so renders are stable. */
export const Embers: React.FC<{
  count?: number;
  intensity?: number;
  /** burst: particles spawn from a point (px) and fly outward instead of rising */
  burstFrom?: { x: number; y: number };
  seed?: string;
}> = ({ count = 70, intensity = 1, burstFrom, seed = "ember" }) => {
  const frame = useCurrentFrame();
  const { width, height, fps } = useVideoConfig();
  const t = frame / fps;

  return (
    <AbsoluteFill style={{ pointerEvents: "none", mixBlendMode: "screen" }}>
      {Array.from({ length: count }).map((_, i) => {
        const r = (k: string) => random(`${seed}-${i}-${k}`);
        const size = 3 + r("s") * 9;
        const speed = 40 + r("v") * 120;
        const life = 3 + r("l") * 4;
        const phase = r("p") * life;
        const age = (t + phase) % life;
        const k = age / life;
        let x: number;
        let y: number;
        if (burstFrom) {
          const ang = r("a") * Math.PI * 2;
          const dist = (30 + r("d") * 420) * (1 - Math.pow(1 - Math.min(1, t / 1.8), 3));
          x = burstFrom.x + Math.cos(ang) * dist;
          y = burstFrom.y + Math.sin(ang) * dist * 0.6 - t * speed * 0.3;
        } else {
          x = r("x") * width + Math.sin(t * (0.6 + r("w")) + r("o") * 6) * 60;
          y = height + 40 - age * speed * 1.4;
        }
        const fade = Math.sin(Math.PI * k);
        const flicker = 0.7 + 0.3 * Math.sin(t * 9 + i * 1.7);
        const opacity = Math.max(0, fade * flicker * intensity * (0.35 + r("b") * 0.65));
        const col = r("c") > 0.5 ? COLOR.ember : COLOR.emberHot;
        return (
          <div
            key={i}
            style={{
              position: "absolute",
              left: x,
              top: y,
              width: size,
              height: size,
              borderRadius: "50%",
              background: col,
              opacity,
              boxShadow: `0 0 ${size * 3}px ${size}px ${col}`,
            }}
          />
        );
      })}
    </AbsoluteFill>
  );
};

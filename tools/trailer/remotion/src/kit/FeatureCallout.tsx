import React from "react";
import { AbsoluteFill, Easing, interpolate, useCurrentFrame, useVideoConfig } from "remotion";
import { COLOR, FONT } from "./theme";

export type CalloutProps = {
  /** UI element to point at, in 1920x1080 composition pixels */
  target: { x: number; y: number; w: number; h: number };
  label: string;
  sub?: string;
  /** where the label box sits relative to the target */
  side?: "left" | "right" | "below" | "above";
  /** frames before the animation starts (inside the Sequence) */
  delay?: number;
};

const ease = Easing.bezier(0.16, 1, 0.3, 1);
const clamp = { extrapolateLeft: "clamp", extrapolateRight: "clamp" } as const;

const Corner: React.FC<{ x: number; y: number; dx: number; dy: number; p: number }> = ({ x, y, dx, dy, p }) => {
  const L = 22 * p;
  return (
    <path
      d={`M ${x + dx * L} ${y} L ${x} ${y} L ${x} ${y + dy * L}`}
      stroke={COLOR.gold}
      strokeWidth={3}
      fill="none"
      strokeLinecap="square"
    />
  );
};

export const FeatureCallout: React.FC<CalloutProps> = ({ target, label, sub, side = "left", delay = 0 }) => {
  const frame = useCurrentFrame() - delay;
  const { fps, durationInFrames } = useVideoConfig();
  const p = interpolate(frame, [0, 18], [0, 1], { ...clamp, easing: ease });
  const out = interpolate(frame, [durationInFrames - delay - 14, durationInFrames - delay], [0, 1], clamp);
  const box = interpolate(frame, [10, 28], [0, 1], { ...clamp, easing: ease });
  const pad = 10 + (1 - p) * 40;
  const { x, y, w, h } = target;
  const x0 = x - pad;
  const y0 = y - pad;
  const x1 = x + w + pad;
  const y1 = y + h + pad;
  const cx = x + w / 2;
  const cy = y + h / 2;

  const boxW = 360;
  const boxH = sub ? 96 : 66;
  let bx = x0 - boxW - 70;
  let by = cy - boxH / 2;
  let ax = x0;
  let ay = cy;
  if (side === "right") {
    bx = x1 + 70;
    ax = x1;
  } else if (side === "below") {
    bx = cx - boxW / 2;
    by = y1 + 60;
    ax = cx;
    ay = y1;
  } else if (side === "above") {
    bx = cx - boxW / 2;
    by = y0 - 60 - boxH;
    ax = cx;
    ay = y0;
  }
  const bcx = side === "left" ? bx + boxW : side === "right" ? bx : bx + boxW / 2;
  const bcy = side === "below" ? by : side === "above" ? by + boxH : by + boxH / 2;

  const pulse = ((frame / fps) * 1.1) % 1;
  return (
    <AbsoluteFill style={{ opacity: 1 - out }}>
      <svg width="1920" height="1080" style={{ position: "absolute", inset: 0 }}>
        <Corner x={x0} y={y0} dx={1} dy={1} p={p} />
        <Corner x={x1} y={y0} dx={-1} dy={1} p={p} />
        <Corner x={x0} y={y1} dx={1} dy={-1} p={p} />
        <Corner x={x1} y={y1} dx={-1} dy={-1} p={p} />
        <line
          x1={ax}
          y1={ay}
          x2={ax + (bcx - ax) * box}
          y2={ay + (bcy - ay) * box}
          stroke={COLOR.gold}
          strokeWidth={2}
        />
        {[0, 0.5].map((o) => {
          const k = (pulse + o) % 1;
          return (
            <circle
              key={o}
              cx={ax}
              cy={ay}
              r={8 + k * 46}
              fill="none"
              stroke={COLOR.ember}
              strokeWidth={3}
              opacity={(1 - k) * p}
            />
          );
        })}
        <circle cx={ax} cy={ay} r={6} fill={COLOR.emberHot} opacity={p} />
      </svg>
      <div
        style={{
          position: "absolute",
          left: bx,
          top: by,
          width: boxW,
          height: boxH,
          opacity: box,
          translate: `${(1 - box) * (side === "left" ? 24 : -24)}px 0px`,
          background: "linear-gradient(135deg, rgba(20,14,10,0.92), rgba(32,20,12,0.82))",
          border: `1.5px solid ${COLOR.gold}`,
          boxShadow: "0 0 34px rgba(255,106,31,0.35), inset 0 0 22px rgba(0,0,0,0.5)",
          padding: "10px 22px",
          display: "flex",
          flexDirection: "column",
          justifyContent: "center",
        }}
      >
        <div style={{ fontFamily: FONT.title, fontWeight: 800, fontSize: 38, letterSpacing: "0.08em", color: COLOR.cream }}>
          {label}
        </div>
        {sub ? (
          <div style={{ fontFamily: FONT.body, fontWeight: 400, fontSize: 24, color: COLOR.gold, marginTop: 4 }}>{sub}</div>
        ) : null}
      </div>
    </AbsoluteFill>
  );
};

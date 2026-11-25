import React from "react";
import { COLOR } from "./theme";

/** Small flame-on-shield emblem. */
export const Emblem: React.FC<{ size?: number }> = ({ size = 80 }) => (
  <svg width={size} height={size * 1.15} viewBox="0 0 100 115">
    <defs>
      <linearGradient id="eg" x1="0" y1="0" x2="0" y2="1">
        <stop offset="0" stopColor="#fff3d6" />
        <stop offset="0.5" stopColor={COLOR.gold} />
        <stop offset="1" stopColor="#b9482a" />
      </linearGradient>
    </defs>
    <path
      d="M50 4 L92 20 V58 C92 84 72 102 50 111 C28 102 8 84 8 58 V20 Z"
      fill="#120d0a"
      stroke="url(#eg)"
      strokeWidth="4"
    />
    <path
      d="M50 26 C58 40 70 46 66 64 C64 74 58 80 50 82 C42 80 36 74 34 64 C32 54 40 50 42 40 C46 46 48 44 50 26 Z"
      fill="url(#eg)"
    />
    <path
      d="M50 52 C54 60 58 62 56 70 C55 74 52 76 50 77 C48 76 45 74 44 70 C43 64 48 62 50 52 Z"
      fill="#fff3d6"
      opacity="0.9"
    />
  </svg>
);

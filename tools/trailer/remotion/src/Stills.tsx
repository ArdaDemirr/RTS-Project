import React from "react";
import { Video } from "@remotion/media";
import { AbsoluteFill, staticFile } from "remotion";
import { EndCard } from "./kit/EndCard";
import { FeatureCallout } from "./kit/FeatureCallout";
import { LogoSting } from "./kit/LogoSting";
import { Grain, GradeTint, Vignette } from "./kit/Overlays";
import { TitleCard } from "./kit/TitleCard";

const Finish: React.FC = () => (
  <>
    <GradeTint amount={0.2} />
    <Vignette strength={0.65} />
    <Grain amount={0.09} />
  </>
);

export const LogoStill: React.FC = () => (
  <AbsoluteFill style={{ background: "#000" }}>
    <LogoSting />
    <Finish />
  </AbsoluteFill>
);

export const TitleOverFootageStill: React.FC = () => (
  <AbsoluteFill style={{ background: "#000" }}>
    <AbsoluteFill style={{ filter: "contrast(1.1) saturate(1.1) brightness(0.97)" }}>
      <Video src={staticFile("shots/S5.mp4")} trimBefore={4 * 60} muted objectFit="cover" style={{ width: "100%", height: "100%" }} />
      <TitleCard text="DECIDES IN 0.1 SECONDS" position="lower" accentWords={[2]} />
      <FeatureCallout target={{ x: 1385, y: 180, w: 130, h: 26 }} label="Laya · 0.1 s" sub="Fast decision layer" side="left" delay={4} />
    </AbsoluteFill>
    <Finish />
  </AbsoluteFill>
);

export const EndStill: React.FC = () => (
  <AbsoluteFill style={{ background: "#000" }}>
    <EndCard />
    <Finish />
  </AbsoluteFill>
);

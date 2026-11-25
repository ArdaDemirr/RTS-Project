import React from "react";
import { Composition } from "remotion";
import { EDL, Trailer, trailerFrames } from "./Trailer";
import { EndStill, LogoStill, TitleOverFootageStill } from "./Stills";

export const RemotionRoot: React.FC = () => {
  return (
    <>
      <Composition
        id="Trailer"
        component={Trailer}
        durationInFrames={trailerFrames()}
        fps={EDL.fps}
        width={EDL.width}
        height={EDL.height}
      />
      <Composition id="Still-Logo" component={LogoStill} durationInFrames={240} fps={60} width={1920} height={1080} />
      <Composition id="Still-TitleOverFootage" component={TitleOverFootageStill} durationInFrames={240} fps={60} width={1920} height={1080} />
      <Composition id="Still-End" component={EndStill} durationInFrames={240} fps={60} width={1920} height={1080} />
    </>
  );
};



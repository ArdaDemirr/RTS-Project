# Emberfront trailer v3: Remotion sources

Source for the v3 Emberfront trailer. Only the editing sources live in the repo. Media (Unity takes, audio, final MP4s) and the video itself are not committed.

## How it was made

1. **Footage:** Unity Recorder takes, captured from the in-game sequences using the trailer scripts in `Assets/_Project/Scripts/Trailer`.
2. **Edit:** Remotion 4 project (this folder). Agent skills from the official repo were installed with `npx skills add remotion-dev/skills`.
3. **Timeline:** `scripts/gen.py` reads `audio/beats.json` and writes the edit decision list (`src/edl.json`, consumed by `src/edl.ts`). Cuts sit on the 140 BPM grid of the music.
4. **Render:** `scripts/chunks.sh` renders the `Trailer` composition in three frame chunks (`npx remotion render`) so long renders can be retried per chunk.
5. **Master:** ffmpeg loudness normalisation to -14 LUFS for the final MP4.

Music: Fantasy Battle Music Free Pack, from `Assets/_Project/Audio/Music` in the Unity project. Sound effects are listed in `audio/sfx_cues.json`. Audio notes are in `audio_README.md`.

## Where the media lives

Outside the repo, in `C:\Users\PC\Desktop\EmberfrontTrailer`:

- `shots_v2/`: source takes
- `audio/`: music edit, mix preview, SFX
- `Emberfront_Trailer_v3.mp4` and `Emberfront_Trailer_v3_720p.mp4`: final renders

The final video is not committed to git because it is too large.

## Re-rendering

```
cd tools/trailer/remotion
npm install
```

Copy the takes into `public/v2/` and the audio into `public/audio/` (these folders are git-ignored). Then:

```
npx remotion render Trailer out/Emberfront_Trailer_v3.mp4
```

For the chunked render, run `scripts/chunks.sh` from a Git Bash shell. Its paths assume the original working folder layout, so adjust them if you run it from the repo.

`npx remotion studio` opens the preview.

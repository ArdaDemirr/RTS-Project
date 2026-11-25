# Emberfront trailer: music and sound design (90.0 s)

Everything is locked to one grid: **140 BPM, 4/4, bar = 1.714286 s, beat = 0.428571 s**, bar 0 starts at t = 0.
`t(bar, beat) = bar * 1.714286 + (beat - 1) * 0.428571` (bar 0-indexed). Cut on these times and the picture will hit with the music.

## Files

| File | What |
|---|---|
| `music_edit.wav` | 90.000 s, 48 kHz, 24-bit stereo. -14.3 LUFS integrated, true peak -1.7 dBTP. Baked in: swell into the logo, 1-beat vacuum before the drop, final BRAAM at 85.714 s, ring-out, fade to silence at 90.0 s. |
| `beats.json` | all 211 beats, downbeats, markers, 10 sections, 109 suggested cuts (seconds + frame30 + frame60), source-track analysis. |
| `sfx_cues.json` | 240 cues: `time`, `file`, `gain_db`, `layer`, `section`, `purpose` (+ `loop/until/fade_*` for beds). |
| `sfx_catalog.json` | which repo clips cover which need, plus gaps and the designed replacements. |
| `designed/` | 10 designed sounds (below). |
| `sfx/` | 108 repo clips, 48 kHz WAV, peak-normalised to -6 dBFS (so `gain_db 0` = -6 dBFS peak). |
| `mix_preview.wav` | reference render of music + all cues, -14.1 LUFS, TP -1.1 dBTP. Use it to check your Remotion output. |
| `_work/*.py` | scripts that generated everything (`.venv` here holds librosa; not in `ai/.venv`). |

## Music choice

All 14 tracks of the pack were analysed (list in `beats.json -> tracks_analysed`). The only track with a real arc is
**Battle Theme 2 "The Battle Begins"** (140 BPM; librosa guessed 136, a linear fit over 140 beats gives 139.999):
a flat calm/tension bed (-24 dB), then an epic section 7 dB louder, repeated twice, with a natural ring-out ending.
Every other track is flat or loops with no drop. A 2-track edit was not needed (Loop 1 Tension is also ~136 BPM if you want an alternate cold-open bed).

Edit map (one contiguous source stretch, no splice except the end):

| Output | Source (Theme 2) |
|---|---|
| 0.0 - 85.714 s (bars 0-49) | 137.19 - 222.90 s (source bars 80-129): calm bed, then the 2nd epic section entering at source 192.045 = **out 54.857 s** |
| 85.714 - 90.0 s | source 233.19 s (bar 136, the track's own ring-out) + baked BRAAM hit, fade 87.5 - 90.0 |

Shaping: bars 0-1 low-passed (450 Hz) and quiet, swelling into the logo hit; +3.5 dB slow build bars 2-31; last beat of bar 31 muted (54.43 - 54.857 s) so the drop lands in a vacuum; +1.5 dB lift in bars 42-46.

## Arc and timing table

| Time | Bars | Section | On screen | Cut rhythm |
|---|---|---|---|---|
| 0.00 - 3.43 | 0-1 | Cold open | Dark tabletop, dust, one ember, lone toy soldier. Slow push-ins, no UI. | 2 shots x 1.71 s |
| **3.43** | 2 | **Logo sting** | EMBERFRONT card slams in on the downbeat, sparks. | 1 held shot 1.71 s |
| 5.14 - 18.86 | 3-10 | Build 1: economy and building | Chopping, mining, farms, buildings rising, resource counters, build menu. | 1 shot per bar (1.71 s) |
| 18.86 - 32.57 | 11-18 | Build 2: armies, formations | Horn call, barracks output, march, formation boxes, cavalry. | bars 11-14: 1.71 s; bars 15-18: 0.86 s |
| 32.57 - 44.57 | 19-25 | Build 3: walls, gates, enemy approach | Gate slam on 32.57, torches, enemy on the horizon, sub pulse each bar. | bars 19-20: 1.71 s; bars 21-25: 0.86 s |
| 44.57 - 54.86 | 26-31 | Lift: AI Commander answers in 0.1 s | Order typed, answer in 2 beats, then 1 beat, then 1/4 beat; "0.1 s" stat flash; units obey. Beds drop out, UI sounds only. Bar 31: three 0.43 s shots, then beat 4 (54.43) freeze/black hold. | 1.71 s, then 0.86, then 0.43 |
| **54.86** | 32 | **DROP: battle** | Armies collide. Hard cut + white flash exactly on the downbeat. | bars 32-35: 0.86 s; bars 36-41: 0.43 s |
| 72.00 - 78.86 | 42-45 | Climax | Fire, charges, collapses, last stands, shake on downbeats. | bars 42-43: 0.43 s; bars 44-45: 0.21 s (eighths) |
| 78.86 - 85.71 | 46-49 | Wonder victory | Wonder completes, gold light, banner. Slows down: 0.86 s, 0.86 s, 1 bar, 3-beat hold. Beat 4 of bar 49 (85.29) = white-out and all game beds muted. | 0.86 s -> 1.71 s -> 1.29 s |
| **85.71** | 50 | **Final hit** | Logo slam (music has a baked BRAAM here, plus sub boom cue). | hold |
| 87.43 | 51 | Logo button | Tagline / platform / wishlist reveal, soft ping. | no cuts |
| 87.5 - 90.0 | 51-52 | Tail | Embers drift, fade to black at 90.0. | |

Notes: 140 BPM is not a whole number of frames at 30/60 fps (beat = 12.857 frames @30). `cuts[].frame30` / `frame60` are rounded (max error half a frame); if the EDL takes seconds, use `t`. Cuts on the beat marked `on_downbeat` get the strongest sound hits.

`beats.json` layout: `beats[{t,bar,beat,downbeat}]`, `downbeats[]`, `markers[{t,name,kind}]` (LOGO_STING, AI_SEGMENT_START, RISER_START, PRE_DROP_VACUUM, DROP, CLIMAX_START, WONDER_START, FINAL_VACUUM, FINAL_HIT, LOGO_BUTTON, TAIL_FADE_START), `sections[{id,start,end,bars,onscreen,cut_rhythm,shots,avg_shot_s,recommended_shot_s}]`, `cuts[{t,section,shot_beats,shot_s,bar_beat,frame30,frame60,on_downbeat}]`.

## Designed sounds (`designed/`, all peak -6 dBFS)

| File | Length | Built from | Use |
|---|---|---|---|
| `braam_hit.wav` | 6.9 s | detuned saw stack E1/E2/B2/E3 + sub drop + Spell Impact and Rock Meteor pitched down (asetrate 0.55/0.6) + reverb | logo, drop, climax |
| `sub_boom_title.wav` | 4.7 s | sine glide 120 -> 30 Hz + Gate Close at half speed + low noise burst | title slams, pulses |
| `riser_reverse_4bar.wav` / `_1bar.wav` | 6.857 / 1.714 s | swept band-pass noise + sine sweep + reversed Wave Attack and Firespray; **peak is the last sample** | place so the end lands on the hit |
| `whoosh_cut.wav` | 0.7 s | pitched Sword Swish + swept noise; **peak at 0.434 s** | in front of every cut |
| `war_horn.wav` | 5.2 s | synthesized (repo has no horn); swell peaks ~0.35 s | rally, charge, Wonder |
| `victory_fanfare.wav` | 6.1 s | synthesized brass chords (repo has no fanfare); chord lands at 0.857 s | Wonder |
| `collapse_rumble.wav` | 4.6 s | Rock Wall + Meteor Swarm pitched down + sub rumble + pitched mine/chop debris | building collapse |
| `ui_click.wav`, `ui_ping_ai.wav` | 0.15 / 1.2 s | synthesized (repo has no UI sounds) | AI segment, build menu |

## How to use `sfx_cues.json`

`time` is when to *start* the file (already corrected by `peak_offset_s`; `sync_time` is the moment that must land on the beat). Gain in dB relative to the stored file. Cues with `"loop": true` are beds: loop from `time` to `until` with `fade_in_s` / `fade_out_s`. In Remotion, `<Sequence from={Math.round(time*fps)}>` + `<Audio src volume={10**(gain_db/20)} />`; for beds use `loop` plus a volume callback for the fades.

Key cues: 3.43 logo (sub + braam + fire), 18.86 horn, 32.57 gate slam, 48.0 -> 54.857 four-bar riser, 54.857 drop (braam + sub + clash), 61.71 fireball, 65.14 and 75.43 collapses, 78.86 Wonder horn + final 4-bar riser (ends 85.714), 80.57 fanfare chord, 85.714 final sub + crack, 87.43 button.
Counts by layer: impact 68, foley 52, whoosh 37, arrow 20, ui 17, sub 13, ambience 12, fire 11, riser 5, horn 5.

## Mixing guidance

* Mix chain: `music_edit.wav` at **-2 dB** + every cue at its `gain_db`, sum, then **+1.4 dB** master and a -1 dBTP brickwall limiter. That gives -14.1 LUFS integrated, TP -1.1 dBTP (exactly `mix_preview.wav`). If you lay the mix in Remotion/ffmpeg, finish with `loudnorm=I=-14:TP=-1` to land on target.
* Music is the lead (-14 LUFS target for the final). Game audio (beds, footsteps, foley) sits 5 - 9 dB under the music in RMS (measured per section); the hero hits (logo, drop, final) are the only SFX allowed to poke out, peaks about -6 dBFS before the master.
* No dialogue. If a voice-over is added later, duck music -4 dB and beds -6 dB under it.
* At the two vacuum beats (54.43 and 85.29) game beds and the previous riser tail are muted for one beat; the preview mutes the 85.29 beds. Music is already muted at 54.43.
* Picture hits: flash/shake on `on_downbeat` cuts at 3.43, 54.857, 72.0, 85.714.
* No horn, fanfare, UI or hammer clips exist in the repo (checked `SoundEffectCatalog`/`SoundCatalogBuilder` sources and the folders); the designed files replace them. Ambience clips come from Medieval Action FX Pack 2.0, Free Fantasy SFX Pack (TomMusic) and Nature Essentials.

## Reproduce

`.venv\Scripts\python _work\designed.py`, `_work\music_edit.py`, `_work\build_plan.py`, `_work\build_cues.py`, `_work\render_preview.py -2` (need the intermediate `_work/music` and `_work/sfx` WAVs, which were deleted to save space; `_work/conv.py` and `_work/inv.py` regenerate them).

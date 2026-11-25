# Emberfront trailer v2: storyboard and take list

Music: `audio/music_edit.wav` (The Battle Begins, 140 BPM, 90.0 s). Cut points: `audio/beats.json`. SFX: `audio/sfx_cues.json` + `audio/designed/`.
Look: cinematic, warm golden light, no HUD (except the AI segment), no fog-of-war on cinematic shots, X-ray silhouettes OFF, no selection rings or health bars, no cursor, no IMGUI/debug text. Horses are fixed (MountLegIK), so cavalry hero shots are fine.
Every take is 6-10 s (the editor slices 0.2-1.7 s pieces out of it), 1920x1080, 60 fps. Slow-mo takes use Time.timeScale 0.35-0.5 while recording at 60 fps (smooth real slow motion).
Camera language: slow push-ins, low tracking at toy eye-level, crane reveals, orbit, whip-pans between action, handheld micro-shake on battle, shallow depth of field (URP DoF) on close-ups.

## Takes (record all; names = files in shots_v2/)
| id | section | content | camera | notes |
|---|---|---|---|---|
| C1 | cold open | Dim room, a single blue toy soldier on the tabletop edge, dust motes | slow push-in at eye level, DoF bg blur | darker grade, quiet |
| C2 | cold open | A red army silhouette on the horizon (backlit) | static wide, slight drift | |
| E1 | economy | Workers chopping trees, wood chips | low dolly along workers | |
| E2 | economy | Workers mining stone/gold | close orbit | |
| E3 | economy | Farm build stages (time-lapse) then farmers | top-down slow rotate | timeScale x3 for the stages |
| E4 | economy | Town center + houses rising (construction stages, time-lapse) | crane up | |
| E5 | economy | Market with workers passing, trading | slow push | |
| E6 | economy | Villagers hunting cows | tracking | |
| A1 | armies | Barracks door: spearmen/swordsmen spawn in a stream | low static, units walk past camera | |
| A2 | armies | Stable: cavalry spawning, horses gallop out | low tracking alongside the horses | hero shot |
| A3 | armies | ~80-unit mixed army marching in formation | high side tracking, then crane | |
| A4 | armies | Archer rows nocking/firing a test volley | close, DoF | |
| A5 | armies | Cavalry column at a gallop through a field | very low, ground-level, slight dutch | hero |
| W1 | siege | Wall segments dragged/rising in sequence | top orbit | |
| W2 | siege | Gate opens, army passes through, gate closes | low static at gate | |
| W3 | siege | Watch tower and castle silhouettes, enemy army approaching on horizon | long lens push-in | tension |
| W4 | siege | Defenders garrisoning into town center | close | |
| I1 | AI | HUD ON: press K, the AI panel slides in; type a Turkish question in a state where **Laya is CONFIDENT** (e.g. enemy army just destroyed -> phase ENEMY_ARMY_DESTROYED, or under attack). Laya card appears with high confidence (no "emin değil" line); 1-3 s later the LLM detail appears | screen-space, slight slow push-in on the panel | gateway required (Groq), 1-2 questions max |
| I2 | AI | Click UYGULA: the units obey (raid / defend) | cut back to world, quick | |
| I3 | AI | Press T: the teach panel, change a head, ÖĞRET -> "Laya öğrendi" | panel close-up | |
| B1 | battle | Two big armies collide head-on (wide) | high crane down into the clash | drop hero shot |
| B2 | battle | Cavalry charge hits the spear line | low tracking, SLOW-MO 0.4 | hero |
| B3 | battle | Archer volley arcing over the battlefield | camera follows the arrows | slow-mo 0.5 |
| B4 | battle | Watch tower firing at attackers | close orbit | |
| B5 | battle | Burning house collapsing, smoke, debris | slow push, then shake | slow-mo 0.5 |
| B6 | battle | Horse archers raiding woodcutters | fast tracking | |
| B7 | battle | Swordsmen melee close-ups, units falling | handheld shake, DoF | several angles |
| B8 | battle | Town center under siege, fire | whip-pan into it | |
| B9 | battle | Wide aerial of the whole battle on the tabletop, with room furniture visible | crane out | scale reveal |
| V1 | wonder | Wonder finishing construction, golden light | slow orbit | |
| V2 | wonder | Wonder countdown + ZAFER (victory) screen | HUD on, crop the end feed line | |
| V3 | wonder | Units cheering / standing around the Wonder at sunset | low push-in | |
| P1 | end plate | Slow sunset orbit of the base (end-card background) | orbit | already exists as S8_plate; re-record if better |

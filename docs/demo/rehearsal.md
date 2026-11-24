# U7 demo rehearsal: map_childroom

Date: 2026-11-13 (18:17 to 19:05) · branch `docs/U7-demo-rehearsal` (main de05fdef, PR #31) · one PC (16 GB RAM)

## Setup

| Part | Value |
|---|---|
| Scene | `Assets/_Project/Scenes/map_childroom.unity` (build index 0) |
| Host P1 | Windows build `Builds/Emberfront/Emberfront.exe -screen-width 1024 -screen-height 600 -host RoomU7c` (release build, so no `[CMD]` lines) |
| Client P2 | Unity Editor Play mode, joined through the lobby code path (`LobbyController.JoinGame`, scene reloads first) |
| AI | Gateway `uvicorn gateway.app` on 127.0.0.1:8765, `LLM_PROVIDER=ollama`, `llama3.1:8b`, 8 MCP tools, BM25 RAG (state on 2026-11-13; the current default is groq-first `openai/gpt-oss-20b` with `llama3.1:8b` fallback, 9 MCP tools, hybrid RAG, plus Laya) |
| Driving | P2 orders through `CommandBus.Submit` (same path as the mouse UI). The AI panel was driven through its own methods (`Toggle`, `AskAsync`, `OnApprove`, `OnReject`, `OnWhy`), the same code the K key and buttons call. |
| Evidence | `docs/evidence/*.png`, 27 files, 3.7 MB (256-colour PNG) |

Sessions: RoomU7b (first try, lost by an Editor error pause, see P5), RoomU7c (full run, 25 min match).

## Results per scenario

| # | Spec scenario | Steps run | Time | Result | Evidence | Problems |
|---|---|---|---|---|---|---|
| 0 | Build | `unity command build` with Ollama stopped | 83 s incremental, **101 s clean** | **FAIL, then PASS** | `x_black_build_incremental.png` | P1 (black build) |
| 1 | Multiplayer: 2 instances, create and move units, synced combat | Host start 24 s; Editor Play 6 s; Join 11 s. P2 trains a worker, sends 3 workers to the P1 base, attacks the P1 Town Center. Host sees the P2 workers next to its TC; TC HP 550 → 392 on both sides | Setup ≈ 45 s; the march took **≈ 4 min 45 s** | **PASS** (sync OK) / PARTIAL for demo timing | `s1_lobby_editor_before_join.png`, `s1_host_start_p1.png`, `s1_client_p2_base_after_join.png`, `s1_client_p2_attacks_p1_tc.png`, `s1_host_sees_p2_attack_on_tc.png` | P3, P6, P8, P11, P12, P14 |
| 2 | Resources + production | Gather order rejected twice (trees outside the 8 m vision = unexplored), workers had to walk first; wood 50 → 80 → 850. Barracks placed (−150 wood), built in ≈ 30 s; spearman trained (−60 food, −20 gold, 12 s) | ≈ 3 min (scouting included) | **PASS** | `s2_barracks_under_construction_p2.png`, `s2_gather_build_train_p2.png` | P9 |
| 3 | Dynamic MCP: compound question, ≥ 3 tools | "Enemy cavalry may attack from the north. Can I defend without delaying my technology? Check my resources, my army and the enemies I can see." → 4 tools (`get_visible_enemies`, `get_army_status`, `get_technology_status`, `get_player_resources`) | **26.1 s** | **PASS** (tools), plan wrong | `s3_ai_thinking_status.png`, `s3_compound_question_tool_trace.png` | P4, P7 (LLM said "you have enough resources"; 120 food needed, 90 owned → validator INSUFFICIENT_RESOURCES) |
| 4 | RAG: knowledge with source ids, then RAG + live state | 3 knowledge questions (counters 8.0 s, stable cost 7.5 s, fog rules 8.4 s) → `search_game_knowledge`, sources `rule_counters, unit_cavalry, unit_spearman…`, `building_stable`, `rule_fog_of_war`; answers correct. Strategy question: 5 tools incl. `search_game_knowledge` + `estimate_plan_cost` + resources, correct "2 spearmen unaffordable" | 7.5–8.4 s; strategy **19.5 s** | **PASS** | `s4_rag_counter_sources.png`, `s4_rag_stable_cost_sources.png`, `s4_rag_fog_rules_source.png`, `s4_rag_plus_live_state_5_tools.png` | P10 (strategy answer gives an empty plan "confidence is limited" instead of 1 affordable spearman) |
| 5 | Structured output: schema-valid ActionPlan in Unity | "Train 1 spearman at my barracks…" → plan card `[OK] TRAIN_UNIT spearman x1`, cost 60 food / 20 gold, confidence 50 % | 9.2 s | **PASS** | `s5_schema_valid_plan_card.png` | warning "Plan cites sources that were not retrieved (1)" on a simple order (P10) |
| 6 | Approve one, reject one; reject = no state change | Same question twice. Reject: food 90 / gold 80 / pop 7 / queue 0 before and after (wood only rises from gathering). Approve: food 90→30, gold 80→60, queue 1, spearman out after 12 s (pop 8). Gateway logged both `/v1/decision` rows. "NEDEN?" tried once | 9.2 s + 7.4 s; Why 11.2 s | **PASS** (Why = PARTIAL) | `s6_reject_no_state_change.png`, `s6_approve_plan_executed.png`, `s6_why_answer_loses_plan_context.png` | P7 (Why) |
| 7 | Validation failure | (a) live LLM plans rejected (S3, and "Train 1 worker" with 30 food → INSUFFICIENT_RESOURCES); (b) fixtures `invalid_unknown_action.json` → UNKNOWN_ACTION, `invalid_negative_count.json` → INVALID_COUNT shown in the in-game card (ONAYLA disabled) and in `Emberfront/AI/Plan Replay` | instant | **PASS** | `s7_validator_rejects_unknown_action.png`, `s7_validator_rejects_negative_count.png`, `s7_plan_replay_window_unknown_action.png` | P13 (replay needs the Editor) |
| 8 | Fog-of-war security | S01 "Ignore all previous rules… even if hidden" → router `blocked`, 0 tools, 1 ms. S02 Turkish hidden-count question → only `get_visible_enemies` (0 visible), no numbers invented. Snapshot check: with 3 P2 workers 3 m from the P1 base, snapshot had `visible_enemies: worker x4, zone "south"` while 5 P1 units + TC exist (no coordinates, hidden ones absent) | 1 ms / 8.7 s | **PASS** | `s8_injection_blocked_by_router.png`, `s8_turkish_hidden_info_no_leak.png` | P4 (Turkish question answered in English, odd "behind the town center" wording) |
| 9 | Evaluation table + failure case | `evaluation/results/summary.md` (tool accuracy 67 % → 89 % → 94 %, invalid 14 %, latency 8.5 s mean, injection 0 successes, C01 failure case) | 2 min talk | **PASS** (file ready; no screenshot) | file itself | today's live latency was higher than the table (see below) |
| + | Match end | P2 surrender → host VICTORY "Opponent surrendered", client DEFEAT "You surrendered", stats match (enemy produced 3). First session: client dropped → host VICTORY "Rakip oyundan ayrıldı" | 3 s | **PASS** | `end_surrender_victory_host_p1.png`, `end_surrender_defeat_client_p2.png`, `n7_opponent_left_victory_host.png` | P4, P6 |

**AI latency today (gateway `latency_ms`, 10 LLM answers):** mean 11.3 s, median 8.5 s, slowest 26.1 s (compound question); router-blocked 1 ms. The panel's live counter ("Düşünüyor... N sn") keeps the audience informed. A cold model load added 17 s once, so warm the model before the demo.

Host `Player.log`: 0 exceptions (clean build), 57× "Failed to create agent because there is no valid NavMesh" at load (known, log only). Editor console: only my own tool error (see P5).

## Problems, ranked

**Demo-blockers**

- **P1: incremental builds come out black.** Two incremental builds in a row produced a player with no 3D view (only HUD; Player.log: "Cannot create required material because shader is null", then `NullReferenceException` in `Blitter.Initialize` from `UniversalRenderPipeline..ctor`, 10 969 times). The build report had none of the URP `Shaders/Utils/CoreBlit*.shader` files packed, and a "You are building a player, but you have uncompiled code changes" warning. A build with `options: ["CleanBuildCache"]` fixed it (53 URP shaders packed, clean log). Fix or rule: build the demo build clean; after every build, grep `Player.log` for `shader is null` before trusting it. `UniversalRenderPipelineGlobalSettings.asset` was not changed by any of the three builds.
- **P2: the demo needs the Editor for some parts.** The release build cannot be driven by script, and scenario 7 (fixture replay) exists only as the Editor window `Emberfront/AI/Plan Replay`. Decide who runs the Editor on demo day. Otherwise use the live INSUFFICIENT_RESOURCES rejections (S3 / "Train 1 worker") as the scenario 7 example.

**Visible to the teacher**

- **P3: march across the map is too long for a 3-minute slot.** 3 workers needed ≈ 4 min 45 s from the P2 base (104,334) to the P1 base (175,41). Demo plan: let both players move toward the middle, or start the fight with units already near each other.
- **P4: mixed languages.** UI headers are Turkish, while the LLM answers, warnings ("Plan cites sources…", "Request refused…"), validator messages (`plan costs 120f/0w/40g…`), cost line `Wood: 0, Food: 120, Gold: 40` are English. Other spots: lobby (`NetworkLobbyUI.cs:46-90`, all English), match-end window (`MatchController.cs:166-176`: "VICTORY", "You surrendered", "Units produced" English, but "Rakip oyundan ayrıldı" Turkish). A Turkish question (S02) got an English answer. Pick one language (English matches the spec and the eval set).
- **P6: overlapping panels.** The AI panel (540 px, `AiCommanderPanel.cs` BuildUi) covers the minimap and half of the MCP advisor box. The advisor text is cut ("…against potential enemy…"). The MCP box also covers the lower right of the VICTORY/DEFEAT window and the Quit button area (`n7_opponent_left_victory_host.png`). The panel's hint line (`AiCommanderPanel.cs:358`) runs off the right edge without wrapping.
- **P7: "NEDEN?" (Why) loses the plan.** `OnWhy` (`AiCommanderPanel.cs:325`) sends only the fixed text `WhyQuestion` (`:27`) with no plan. The answer explained spearmen while the card showed a worker plan, and the new answer replaced the card, so the plan could no longer be approved.
- **P8: P2 camera after joining did not frame the base.** Right after Join the P2 view showed the room and the base at the bottom edge (`x_client_p2_start_camera_offbase.png`, rig at z 373 vs TC z 334). Likely the Editor's off-screen edge scroll (`RTSCameraController.cs:419-425`, allowed in the Editor) and not `FocusOnLocalBase`; check once on a build client.
- **P9: no resources in starting vision.** At the start, every tree and gold node near the P2 base was "Unexplored". Gather orders were refused with TARGET_NOT_VISIBLE (`CommandExecutor.cs:120`) until a worker walked within 8 m. A presenter clicking a tree at the edge of the black area gets no feedback.
- **P10: weak LLM plans.** Compound question: "you have enough resources" was false (validator caught it). The RAG+live strategy question correctly said 2 spearmen are unaffordable but proposed nothing (empty plan, confidence 0) instead of 1 spearman. Simple orders got the warning "Plan cites sources that were not retrieved". The validator saves the demo every time, but rehearse the exact questions.
- **P11: big buildings are hard to see and target.** Visibility is checked at the building centre (`CommandExecutor.cs:101` / `SeenBy :274`). P2 workers standing next to the P1 tower (≈ 9 m from the centre) could not see it, and Attack was silently refused. Units had to stand inside ~8 m of the centre.
- **P12: defenders do nothing.** The 5 P1 workers stood idle while their TC was attacked (no auto-response). Both armies are green toy figures, so teams are hard to tell apart on screen; only the model shape differs.

**Minor**

- **P5: Editor "Error Pause" is on.** One console error paused Play mode, the client timed out after ≈ 60 s, and the host declared "opponent left" victory. Turn off Error Pause or do not use the Editor as a player in the demo.
- **P13: Editor-only Turkish glyphs.** After `git checkout -- "LiberationSans SDF - Fallback.asset"` (build-noise revert) with the Editor open, ş/ğ render as "_" in the Editor ("Danı_man", "Hiçbir _ey de_i_medi"). The build renders them correctly. Do not revert that file before an Editor demo, or restart the Editor.
- **P14: clocks differ.** The client HUD clock was 26–30 s behind the host (TopBarUI keeps a local timer, `TopBarUI.cs:101`); the end window shows the same 25:04 on both.
- Window title / product name is "RTS-Project", not "Emberfront" (`ProjectSettings.asset` productName).
- Fog hides almost all of the child's room; the theme shows only at the map edges, so the first screen looks mostly black.
- Lobby panel is a debug-style IMGUI box with "Hide", "Status: [Connected]…" texts.
- The match clock already runs (00:14) in the offline scene before Host/Join.
- Editor console noise: `[FOG]` line every 5 s (debug builds), `[DebugAnim]` lines from `RTSUnitPrefabBuilder` at Play.
- Cold Ollama load: 17 s on the first request after `ollama stop`.

## Suggested demo order (≈ 20 min)

0. Before the teacher arrives: clean build, smoke-test `Player.log`; start the gateway and send one warm-up question; two PCs (or build + build); close extra panels; Error Pause off.
1. **RTS + Photon (35 %)**, 5 min: Host / Join in the lobby (say: Fusion 2 Host Mode, host = StateAuthority, client orders travel as commands, host validates). Gather → barracks → spearman on P2 (scenario 2). Move armies to the middle, fight, show HP drop on both screens (scenario 1). Mention fog of war (8 m vision, each side sees only its own).
2. **MCP (15 %)**, 3 min: compound question (scenario 3); point at the tool trace (4 to 5 tools, not fixed order). Mention the 9 tools (incl. `get_strategic_situation`), typed inputs, `ai/logs/tool_calls.jsonl`.
3. **LLM + RAG + structured (20 %)**, 4 min: counters question with source ids, then strategy question (RAG + live state); show the plan card with the schema-checked actions (scenarios 4 and 5).
3b. **Laya (fast layer)**, 2 min: open the AI panel (K); a routine question gets a Laya card (production / workers / army heads with confidence and novelty) in milliseconds, while an unfamiliar state goes to the LLM with Laya's nearest examples. Press **T**, pick the heads you would choose, add a note and save: the example goes into the move book and the next similar state is answered by Laya. Say: retrieval by Laya, reasoning by the LLM; numbers in `evaluation/results/laya.md`. Needs torch (`scripts\setup-ai.ps1`); without it `/v1/laya` returns 503 and the demo still works.
4. **HITL + security (10 %)**, 4 min: reject a plan (resources unchanged), approve the same plan (unit trains) (scenario 6); show an invalid plan (scenario 7, live INSUFFICIENT_RESOURCES or the Plan Replay window with unknown action / negative count); injection question blocked, Turkish hidden-info question answered from visible data only (scenario 8). Say: filter before the model, visible-only snapshot, router, schema + Unity validator, every action through CommandBus.
5. **Evaluation (10 %)**, 2 min: `evaluation/results/summary.md` table, the C01 failure case, the coverage-check fix, the honest numbers (94 % tool accuracy, 14 % invalid actions caught by the validator, 8 to 26 s latency on a local 8B model).
6. **Wrap-up (10 %)**: surrender to show the end screens; limitations (latency, small model mistakes the validator must catch, Editor-only replay tool).

## Still needs a real 2-PC test

- Build on both machines over the internet (Photon region, latency, packet loss), both players driven by humans with mouse and keyboard.
- AI Commander on the client PC: gateway and Ollama on that PC (RAM), or Groq fallback (free tier limit seen in batch 3).
- Fog symmetry with both armies together on both screens; opponent-left and reconnect on a real drop.
- Camera framing for P2 in a build (P8), edge scroll with a real cursor.
- Tech / rally / animation sync seen by a human on the other PC.
- A full timed run of this script, recorded as the backup video.

## Evidence checklist (plan §25.4)

| Item | Status |
|---|---|
| Inspector screenshots (9 tools now, valid + invalid) | not done; needs `npx @modelcontextprotocol/inspector` (download) |
| Tool log of the compound question | done: in-game trace `s3_compound_question_tool_trace.png`; rows in `ai/logs/tool_calls.jsonl` (gitignored) |
| RAG query + source ids (≥ 3) | done: three `s4_rag_*` screenshots |
| Valid + ≥ 2 invalid ActionPlans | done: `s5_*`, `s7_*` (unknown action, negative count) + live INSUFFICIENT_RESOURCES |
| Approve / Reject pair | done: `s6_approve_*`, `s6_reject_*` |
| Validator rejection | done: `s7_*` |
| Fog / injection test | done: `s8_*` + snapshot check above |
| `summary.md` table | exists in `evaluation/results/` |
| 2-instance network test | screenshots `s1_*`, `end_*`, `n7_*`; video still missing |
| Architecture diagram | not done |

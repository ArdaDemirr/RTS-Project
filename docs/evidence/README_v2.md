# Evidence v2 (current UI, 2026-11-28)

Single PC, Unity Editor Play mode, MainMenu → Tek Oyuncu (P1), gateway `groq-first` (Groq `openai/gpt-oss-20b`), 1920x1080 game-view capture with the uGUI overlay. The older `s*_*.png` files from 13 Nov are kept for comparison.

- `v2_main_menu.png`: Main menu (Tek Oyuncu / Oda Kur / Odaya Katıl / Ayarlar / Çıkış). 2026-11-28
- `v2_ingame_menu.png`: In-game Esc menu (Devam / Ayarlar / Teslim Ol / Ana Menüye Dön / Oyundan Çık). 2026-11-28
- `v2_settings_volume_labels.png`: Settings volume sliders. The third slider is now named "Oyun sesleri" because it scales all non-music sound. 2026-11-28
- `v2_s2_gather_build_train.png`: S2. Workers gathered wood, built a Barracks (Kışla) and trained 1 Spearman. Top bar shows wood 275 and pop 6/10. 2026-11-28
- `v2_s3_compound_question_0_tools_state_injected.png`: S3 compound question ("Kuzeyden süvari gelebilir... kaynaklarımı, ordumu ve görünen düşmanları kontrol et"). The answer shows "Araç çağrılmadı" (no tools called) because the gateway now puts the visible match state and RAG snippets into the first prompt. **This is not ≥3-tool evidence.** 2026-11-28
- `v2_s4_rag_sources.png`: S4 knowledge question "Süvariye karşı hangi birim iyi?". Sources: `unit_cavalry, rule_counters, unit_spearman`. 2026-11-28
- `v2_s4_rag_plus_live_state.png`: S4 RAG plus live state, "Süvari saldırısına karşı ne üretmeliyim, paramız yeter mi?". Sources `unit_cavalry, rule_stances` plus a plan built from the live resources (`[OK] TRAIN_UNIT spearman x1`). The reason line says "30 altın" but the real value was 60 gold (a small model slip). 2026-11-28
- `v2_s5_schema_valid_plan_card.png`: S5 "Kışlamda 1 mızrakçı üret." gives a schema-valid plan card, `[OK] TRAIN_UNIT spearman x1`, cost 60 food + 20 gold, and the ONAYLA / REDDET / NEDEN? buttons. 2026-11-28
- `v2_s6_why_keeps_plan_card.png`: S6 NEDEN? on the same plan. The explanation appears under "NEDEN BU PLAN?" and the plan card and its buttons stay. 2026-11-28
- `v2_s6_approve_executed.png`: S6 ONAYLA, pressed after NEDEN?. "Plan onaylandı: 1/1 eylem gönderildi". Resources went from food 140 / gold 80 to food 80 / gold 60 (spearman queued, pop 6 → 7). 2026-11-28
- `v2_s6_reject_no_change.png`: S6 REDDET on a new identical plan. "Plan reddedildi. Hiçbir şey değişmedi." Resources were food 80 / wood 275 / gold 60 / stone 100 / pop 7 both before and after. 2026-11-28
- `v2_s7_validator_rejects.png`: S7 Editor `Emberfront/AI/Plan Replay` with fixture `invalid_unknown_action.json`. Result: REJECTED, Schema FAILED, `[UNKNOWN_ACTION] LAUNCH_CATAPULT`, and Execute is disabled. 2026-11-28
- `v2_s8_fog_hidden_info_refused.png`: S8 "Sisin arkasında rakibin kaç askeri var?". The answer is that the hidden count is unknown and no number is made up. Source `rule_fog_of_war`. 2026-11-28
- `v2_threat_card.png`: Threat card. 4+ enemy archers were spawned in Play mode near the base. It shows "AI TEHDİT ÖNERİSİ, Tehdit: 7 Okçu kuzeydoğuda görüldü", a Laya plan (Üssü savun) and ONAYLA / REDDET / NEDEN?. Laya only, no LLM call. 2026-11-28

Not produced: `v2_s3_tool_trace_3plus_tools.png`. Every in-game `/v1/ask` since 24 Nov logs `"tools": []` (state and knowledge injection in `ai/agent/loop.py`), so the panel cannot show 3 or more tools right now.
- `mp_red_vs_blue_fight.png`: Multiplayer (Çok Oyunculu) match, red player spearmen fighting the blue player cavalry. 2026-11-19 (earlier HUD).

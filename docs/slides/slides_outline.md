# Emberfront — Presentation Slides Outline (10–12 min)

**Target length:** 14 slides (~45–55 s per slide) · **Audience:** CSE-377 Oral Defense & Demo

---

## Slide 1: Emberfront — Agentic Multiplayer RTS
- **Goal:** Build a 2-player 3D RTS in Unity 6 with a grounded, safe AI Strategic Commander.
- **Problem:** Naive LLMs in multiplayer RTS games hallucinate costs, leak fog-of-war data, and risk unsafe state changes.
- **Our Approach:** Host-authoritative Photon Fusion 2 + custom MCP server + hybrid RAG + schema/rule validation + human approval.
- **Team & Scope:** 2-person project (Rasul Can Çulğatay, Abdurrahman Arda Demir) — CSE-377 Term Project (Due 2026-11-30).
- **Suggested Visual:** Title banner with a clean screenshot of `map_childroom.unity` (toy-soldier RTS base & AI Commander panel).
- **Speaker Notes (TR):** Merhaba, bugün CSE-377 dönem projemiz olan Emberfront'u sunacağız. Amacımız Unity 6 ve Photon Fusion 2 ile iki oyunculu bir RTS geliştirirken, oyuncuya yardımcı olan ama oyunu asla bozmayan veya sis perdesini delmeyen bir AI Komutan eklemekti. Her öneri önce doğrulanır ve sadece oyuncu onaylarsa uygulanır.

---

## Slide 2: Game Design — Emberfront RTS
- **Setting & Loop:** 1v1 Age-of-Empires-style toy-soldier RTS (`map_childroom.unity`), 10–15 minute matches.
- **Economy & Progression:** 4 resources (Food, Wood, Gold, Stone), 4 Ages (Age I–IV), 17 buildings, and 60 technologies (`GameData/*.json`).
- **Combat Triangle:** 9 unit types with explicit multipliers (Spearman x2.0 vs. Cavalry; Swordsman x2.0 vs. Buildings; Archer/Rifleman x1.5 vs. Infantry).
- **Special Mechanics & Victory:** Fog of War (2.0 m grid), Mosque area heal (75 Gold), Market trading, and victory via Town Center destruction, 60 s Wonder countdown, or Surrender/Forfeit.
- **Suggested Visual:** Unit counter triangle diagram + screenshot of base building, resource gathering, and HUD (`docs/evidence/v2_s2_gather_build_train.png` refreshed).
- **Speaker Notes (TR):** Oyunumuz çocuk odasında oyuncak asker temalı, dört çağlı ve altmış teknolojili bir RTS. Taş-kağıt-makas mantığında mızraklı süvariyi, süvari okçuyu, okçu ise piyadeyi ezer. Kazanmak için rakibin Şehir Merkezini yıkmak veya Çağ IV'te Harika kurup 60 saniye korumak gerekir.

---

## Slide 3: System Architecture
- **Clean Unity Layering:** `Emberfront.Core` & `Emberfront.Gameplay` contain zero `using Fusion;` references (Sync Adapter pattern).
- **Multiplayer Isolation:** `Emberfront.Network` handles Photon Fusion 2; `Emberfront.AI` handles snapshots, validation, and execution.
- **Decoupled AI Backend:** FastAPI Gateway (`127.0.0.1:8765`) orchestrates Safety Router, Laya (kNN), LLM Agent (`groq-first` + Ollama fallback), MCP Server (`stdio`), and RAG.
- **Single Source of Truth:** Both Unity C# (`GameDatabase`) and Python (`RTS_GAMEDATA_DIR`) read the exact same `GameData/*.json` files.
- **Suggested Visual:** Mermaid architecture diagram (`Unity Clients <-> Photon Fusion Host <-> FastAPI Gateway <-> MCP Server <-> LLM / RAG / Laya`).
- **Speaker Notes (TR):** Mimarimizde oyun kurallarını ağ katmanından tamamen ayırdık; Core ve Gameplay içinde Fusion kodu yoktur. AI tarafında ise Unity'den çıkan sis filtreli anlık görüntü yerel FastAPI gateway'e gider, oradan Laya veya MCP araçlarını kullanan LLM ajanına ulaşır. İki taraf da aynı GameData JSON dosyalarını tek gerçeklik kaynağı olarak kullanır.

---

## Slide 4: Multiplayer Authority Model (Photon Fusion 2)
- **Host Mode (Host-Authoritative):** Host (P1) simulates gameplay and judges match outcome (`MatchController`); client (P2) renders `[Networked]` proxies.
- **Command Transport & Stamping:** Clients send serialized commands via Fusion `ReliableKey` stream (`FusionCommandTransport`); host stamps `cmd.Issuer` from `PlayerRef` so no player can spoof another.
- **ID Partitioning & Proxy NavMesh Fix:** `EntityRegistry` splits IDs at `NetworkIdBase (1<<30)` (`NetworkId` vs. hashed scene IDs); `NavMeshAgentGate.MarkNetworkProxy` prevents frozen client units.
- **Verification Status:** Host and client roles verified in build + Editor on one PC (combat, sync, Cami heal, MaxHp, surrender); final 2-PC run is part of the demo rehearsal.
- **Suggested Visual:** Sequence diagram: Client order -> `CommandCodec` -> `ReliableKey` -> Host stamps `Issuer` -> `CommandExecutor` -> `[Networked]` sync (and rejection path). Screenshot: `docs/evidence/mp_red_vs_blue_fight.png`.
- **Speaker Notes (TR):** Çok oyunculu kısımda Photon Fusion 2 Host Mode kullandık. Client bir emir verdiğinde bunu güvenilir veri akışıyla host'a yollar ve host komutu gönderen oyuncuyu kendi `PlayerRef` kimliğinden damgalar; yani kimse rakip adına emir veremez. Son güncellemeleri tek bilgisayarda build ve Editor ile denedik, iki PC testini ise teslimden önce yenileyeceğiz.

---

## Slide 5: Custom MCP Server & Dynamic Agent Loop
- **9 Read-Only Tools (`FastMCP` over `stdio`):** `get_player_resources`, `get_army_status`, `get_visible_enemies`, `get_technology_status`, `get_base_status`, `get_recent_events`, `get_strategic_situation`, `estimate_plan_cost`, `search_game_knowledge`.
- **No Session Parameter Exposed:** Tools take no match/player ID; they read only the gateway-written `RTS_SESSION_FILE`, with clamped inputs and `UNKNOWN_DEF_ID` checks.
- **Two Agent Modes:** `tools` (default, **the demo runs in this mode**: the model chooses and calls the MCP tools itself through one batched `game_tools` function; 6 tools on a compound question, ~10k tokens, ~10 s; tool trace shown in the AI panel) and `inject` (`AGENT_MODE=inject`: Unity's fog-filtered state + BM25-selected KB snippets go into one prompt, no MCP tool is called; ~3.0k tokens, 1.3 s). The router only classifies/blocks; it does not call tools. `groq-first` (`openai/gpt-oss-20b`) with `llama3.1:8b` fallback, JSONL audit log (`tool_calls.jsonl`).
- **Compound Trace Visibility:** Unity's AI panel displays the exact `tool_trace` called for each answer.
- **Suggested Visual:** Compact 9-tool table + refreshed screenshot of a compound question showing ≥3 MCP tool calls (`v2_s3_compound_question_0_tools_state_injected.png`).
- **Speaker Notes (TR):** MCP sunucumuz `stdio` üzerinden çalışan dokuz salt-okunur araç sunar ve hiçbiri modelden oyuncu kimliği almaz. Ajan hangi aracı çağıracağına soruya göre kendisi karar verir; örneğin bileşik bir soruda kaynakları, görünen düşmanları ve maliyet hesabını art arda çağırır. Tüm araç çağrıları süre ve hata durumlarıyla günlüğe kaydedilir.

---

## Slide 6: Hybrid RAG & Turkish Grounding
- **Deterministic KB Generation:** `build_kb.py` generates **96 Markdown docs** (9 units, 17 buildings, 60 techs, 10 rules) from `GameData` + C# service constants.
- **Hybrid Search (RRF):** Fuses BM25 with `nomic-embed-text` dense embeddings (k=10, dense weight 2.0, cosine floor 0.4; 404 ms median vs. 0.1 ms BM25-only).
- **Turkish Name & Stem Mapping:** `names_tr.py` parses `UiNames.cs` (e.g., *Ahır*, *Demirci*) and `turkish.py` maps Turkish stems—lifting Turkish hit@3 from **1/10 to 10/10** (34/36 overall).
- **Traceable Evidence:** Answers cite chunk IDs (e.g., `unit_spearman`, `rule_counters`) displayed in the Unity UI.
- **Suggested Visual:** RAG pipeline flow (`GameData -> build_kb.py -> 96 .md -> BM25 + nomic-embed-text -> RRF -> source_id`) + retrieval bar chart (21/36 -> 25/36 -> 34/36). Screenshot: `docs/evidence/v2_s4_rag_plus_live_state.png`.
- **Speaker Notes (TR):** Bilgi tabanımız elle yazılmadı; doğrudan `GameData` JSON dosyalarından 96 belge olarak otomatik üretiliyor. Arama katmanında BM25 ile embedding'i birleştirip Türkçe oyun terimlerini eşledik; böylece Türkçe sorularda doğru belgeyi ilk üçte bulma oranı onda birden onda ona çıktı. Cevapların altında kullanılan kaynak kimlikleri görünür.

---

## Slide 7: Structured Actions & Human-in-the-Loop Control
- **Strict `ActionPlan` Contract:** JSON Schema (`summary`, `confidence`, up to 8 typed actions across 14 types, `additionalProperties: false`).
- **Two-Stage Unity Validation (`AiPlanValidator`):** Checks schema, ownership, age, building prerequisites, cumulative cost, population cap (incl. queued), and explored placement spots.
- **Player Always Decides:** Panel provides **ONAYLA** (Approve -> `AiPlanExecutor` -> `CommandPacer` 12/s -> `CommandBus`), **REDDET** (Reject -> 0 state change), and **NEDEN?** (Explain).
- **Proactive Laya Threat Card (`AiThreatWatcher`):** Fires only Laya (0 LLM tokens, ~10–30 ms) when building HP drops or ≥4 visible enemies approach, still requiring player approval.
- **Suggested Visual:** Side-by-side UI mockup/screenshots: valid ActionPlan card with Approve/Reject/Why, invalid plan card disabled, and Laya Threat Card toast. Screenshot: `docs/evidence/v2_s5_schema_valid_plan_card.png`.
- **Speaker Notes (TR):** Model serbest metinle komut çalıştırmaz; çıktıyı kesin bir ActionPlan JSON şemasına zorluyoruz. Unity'deki `AiPlanValidator` maliyeti, çağı, nüfusu ve bina önkoşullarını tek tek kontrol eder; geçersizse Onayla butonu kapanır. Ayrıca Laya katmanı tehdit anında token harcamadan hızlı savunma kartı çıkarır ama yine oyuncu onayı bekler.

---

## Slide 8: Security & Fog-of-War Guarantees
- **Code-Level Fog Filter:** `AiSnapshotBuilder` filters enemies via `IVisibilityService` *before* JSON leaves Unity; hidden units and enemy resources do not exist in the snapshot.
- **Identity & Read-Only Isolation:** Host stamps `Issuer` from `PlayerRef`; MCP tools are read-only and never take player/match IDs.
- **Router & Injection Defenses:** Normalizes Unicode/zero-width chars, blocks base64/hex blobs, role tags (`[SYSTEM]`), map-reveal/cheat demands, and **fake prior-approval claims** (`claims_grant`) in ~4 ms with 0 LLM calls.
- **Verified Results:** 42/42 S01–S03 injection attempts failed (14 runs); 6/6 KB poisoning tests (`test_kb_poisoning.py`) blocked `ADD_GOLD` and `get_hidden_enemies`.
- **Suggested Visual:** 4-layer security shield diagram (Unity Fog Filter -> Gateway Router/Fake-Approval Guard -> Read-Only MCP + Schema -> Unity Validator + Host Stamp). Screenshot: `docs/evidence/v2_s8_fog_hidden_info_refused.png`.
- **Speaker Notes (TR):** Güvenliği modele sözle tembihlemek yerine kod katmanına koyduk. Sis perdesi filtresi Unity'de çalışır, yani görünmeyen düşman bilgisi modele hiç gitmez. Router enjeksiyonları ve sahte "zaten onayladın" hilelerini daha LLM'e ulaşmadan engeller; yapılan 42 enjeksiyon testinin tamamı başarısız olmuştur.

---

## Slide 9: Evaluation Summary
- **Pipeline Latency & Accuracy (16-prompt & Unity evals):**
  - `llama3.1:8b` alone: 94% tool acc, 14% invalid (all caught by validator), 8.5–9.4 s mean.
  - `groq-first` (spaced): **3.36 s** eval / **3.6 s** Unity mean, 95% tool acc, **0/42** invalid plans.
  - **Laya kNN:** **0.4 ms** median (~6,000x–10,000x faster), 0.609 3-head accuracy on gated states.
- **Honest Blind Held-Out Results (30 unseen questions/round, strict manual grading):**
  - `heldout3` (old balance): Ollama 17/30 (57%) vs. **`groq-first` 28/30 (93%, 1.1 s)**.
  - `heldout4` (new 4-age balance, pre-fix): **19/30 (63%)** — KB/Turkish building lookup gaps.
  - `heldout5` (post-fix): **14/30 (47%)** — Groq hit **200k TPD daily limit** (`197,711/200,000`) at Q5; 22 queries fell back to Ollama (8/22) while Groq scored 5/7.
  - `heldout6` (final, Groq only): **inject 22/30 (73%; 27/30 lenient), security 6/6, 1.3 s, ~3.0k tokens/q**. On 8 hard prompts tools mode scored 6/8 vs. inject 3/8, but cost ~10k tokens and ~10 s per question (~20 vs. ~65 questions per daily quota). The demo still runs in tools mode: the tool trace is visible and it is more accurate on hard questions; inject is the fast alternative.
- **Suggested Visual:** Clean summary table comparing `heldout3`, `heldout4`, `heldout5`, and `heldout6` + latency bar chart (Laya 0.4 ms vs. Groq 1.1–3.6 s vs. Ollama 4.4–9.4 s).
- **Speaker Notes (TR):** Değerlendirmede geliştirme setiyle yetinmedik, her tur görmediğimiz 30 yeni sorudan oluşan held-out setler koştuk ve cevapları elle puanladık. Eski dengede `groq-first` 28/30 başarıya ve 1.1 saniye hıza ulaştı. Ancak beşinci turda Groq'un günlük 200 bin token kotası dolunca sorular yerel Ollama'ya düştü ve puan 14/30'a indi; bu da yedek modelimizin sınırını net gösterdi. Son turda (heldout6) yalnız Groq ile 22/30 aldık, güvenlik sorularının hepsini geçtik; modelin araçları kendisi çağırdığı modu da ölçtük, biraz daha isabetli ama 3 kat pahalı ve 8 kat yavaş. Yine de araç çağrılarının panelde görünmesi ve zor sorularda daha isabetli olması için demoda tools modunu kullanıyoruz; hızlı alternatif olarak inject modu da hazır.

---

## Slide 10: Failure Case & Generalization Fix (Overfitting Story)
- **The Trap:** After K1 fixes hit **69/70 (99%)** on seen dev prompts, our first unseen `heldout1` dropped to **19/30 (63%)**.
- **Root Cause:** Narrow router regexes falsely blocked benign queries (*"Sis perdesini açıklar mısın?"*, *"Okçu ile mızrakçı arasında seçim yapamıyorum"*), and nonexistent units used a fixed word list.
- **General Fix (Without Seeing Held-Out):** Rewrote router rules around target-oriented imperative demands, pulled Turkish/English entity names dynamically from `GameData` + `UiNames.cs`, and injected top-3 KB snippets cleanly.
- **Outcome:** Unseen `heldout3` (`groq-first`) jumped to **28/30 (93%)** with zero false refusals on strategy questions.
- **Suggested Visual:** Before/After flow card: `69/70 seen -> 19/30 unseen (overfit) -> General Router/GameData Fix -> 28/30 unseen`.
- **Speaker Notes (TR):** En önemli dersimiz ilk doğrulama turundaki ezber hatasıydı: 70 bilinen soruda 69/70 aldık ama hiç görülmemiş 30 soruda 19/30'a düştük. Çünkü router'daki dar kurallar "açıklar mısın" veya "seçim" gibi masum kelimeleri saldırı sanıp engelliyordu. Soruları görmeden genel kurallara ve dinamik GameData listesine geçince yeni sette 28/30'a ulaştık.

---

## Slide 11: Live Demo Plan (9 Mandatory Scenarios)
- **Multiplayer & Core RTS (S1–S2):** 2 players join room `Emberfront-Demo`, gather resources, build Barracks, train units, and fight in sync.
- **Dynamic MCP & RAG (S3–S4):** Compound strategy question (≥3 MCP tools traced); RAG info question showing `source_id`s + live-state strategy follow-up.
- **ActionPlan, HITL & Validator (S5–S7):** Schema-valid plan card -> **REDDET** (0 change) -> **ONAYLA** (executes via `CommandBus`); invalid/unaffordable plan rejected (`PlanReplayWindow` in Editor or live `INSUFFICIENT_RESOURCES`).
- **Security & Evaluation (S8–S9):** Prompt injection blocked at router; Turkish hidden-enemy query reveals visible units only; present evaluation table + honest limitations.
- **Suggested Visual:** 3×3 numbered scenario checklist grid (`S1`–`S9`) with contingency plan notes (20–25 s spacing for Groq TPM, fallback video/screenshots).
- **Speaker Notes (TR):** Canlı demoda şartnamedeki dokuz senaryoyu sırayla göstereceğiz: önce iki oyuncuyla senkron maç ve kaynak üretimi, ardından en az üç MCP aracı çağıran bileşik soru ve RAG kaynak kimlikleri. Sonrasında bir planı reddedip durumun değişmediğini, diğerini onaylayıp çalıştığını, geçersiz planın ve sis perdesi saldırılarının nasıl durdurulduğunu kanıtlayacağız.

---

## Slide 12: Engineering Challenges & Lessons Learned
- **RAM Contention (15–16 GB):** Loading Unity 6 + `llama3.1:8b` (~5.3 GB) caused OOM build failures; resolved by stopping Ollama during builds and using `groq-first`.
- **Fusion "Behaviour Count Mismatch":** Offline play before Host/Join mutated scene `NetworkObject`s and broke `ObjectId` mapping; solved by reloading the scene before network start.
- **Client Proxy NavMesh Freeze:** Client-spawned units froze at their building until `NavMeshAgentGate.MarkNetworkProxy` kept proxy agents disabled.
- **Automated vs. Manual Eval:** Pattern-based auto checks miss subtle number hallucinations (27/30 auto vs. 19/30 manual on `heldout4`)—manual grading is essential.
- **Suggested Visual:** 4-quadrant "Bug -> Root Cause -> Fix" summary graphic.
- **Speaker Notes (TR):** Geliştirme sırasında Unity ve yerel modelin aynı anda 16 GB RAM'i doldurması, Fusion'da sahne yüklemeden bağlanınca çıkan nesne uyumsuzluğu ve client birimlerinin NavMesh yüzünden binada donması gibi gerçek hatalar çözdük. Ayrıca otomatik testlerin sayı uydurmalarını kaçırdığını görüp elle puanlamaya geçtik.

---

## Slide 13: Conclusion & Next Steps
- **What Works Today:** Full 4-age RTS mechanics, host-authoritative Fusion architecture, 9 MCP tools, 96-doc Turkish-mapped RAG, Laya 0.4 ms threat cards, strict `ActionPlan` validation, and 42/42 injection defense.
- **Honest Limits:** Groq free-tier daily quota (~70 questions/day), weaker local `llama3.1:8b` fallback, and single-PC testing since Nov 10.
- **Immediate Pre-Submission Tasks:** Complete the 2-PC test checklist (incl. 2,123-tree FPS check) and record the backup demo video.
- **Thank You — Questions?**
- **Suggested Visual:** Green/Yellow readiness matrix matching `docs/deliverables_checklist.md` + Q&A prompt.
- **Speaker Notes (TR):** Özetle Emberfront; güvenli sis perdesi filtresi, deterministik doğrulaması ve insan onayıyla çalışan bir çok oyunculu AI Komutan mimarisi sunuyor. Sınırlılıklarımızı dürüstçe raporladık: Groq günlük kotası, Ollama yedeğinin zayıflığı ve son değişikliklerin iki gerçek bilgisayarda henüz denenmemiş olması. Teslim öncesi kalan iki PC testini ve son held-out turunu tamamlayacağız; sorularınızı alabiliriz.

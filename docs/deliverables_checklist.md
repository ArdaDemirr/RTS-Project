# Teslim Kontrol Listesi (N1) - Emberfront RTS

Tarih: 2026-11-28 · Teslim: **2026-11-30** · Şartname: `CSE-377_Agentic_Multiplayer_RTS_Project_2026.pdf`
Kaynak durum: `HANDOFF.md` (main = PR #84; EditMode 797/798, pytest 716 geçiyor).

Durum: ✅ hazır (dosya var, doğrulandı) · 🟡 kısmi / eski kanıt / 2 PC'de denenmedi · ❌ eksik

Not: Aşağıdaki "Kanıt" yolları depoda var olduğu kontrol edilen dosyalardır. Test sayıları HANDOFF'tan alındı, bu belge yazılırken Unity/pytest çalıştırılmadı.

**Genel uyarı (eski kanıt):** `docs/evidence/*.png` 27 dosyanın hepsi **13 Kasım** tarihli. O günkü arayüz İngilizce, denge eski, LLM Ollama idi, 9 değil 8 araç vardı. Yeni menü, Laya kartı, tehdit kartı, 4 çağ yok. Bu yüzden ilgili satırlar 🟡 "yeniden çekilmeli".

---

## 1. Core RTS (§3)

| Gereksinim | Durum | Kanıt | Yapılacak |
|---|---|---|---|
| Kaynak toplama (yemek/odun/altın/taş), işçi | ✅ | `Assets/_Project/Scripts/Gameplay/Economy/`; `Tests/EditMode/BuildSafetyAndResourceIdTests.cs`, `MarketAndTradingTests.cs` | - |
| Bina inşası + üretim kuyruğu | ✅ | `Gameplay/Building/`; `Tests/EditMode/BuildingConstructionTests.cs`, `BuildingCostTests.cs` | - |
| Birim üretimi, hareket, savaş, karşı birim | ✅ | `Gameplay/Units/`; `Tests/EditMode/CombatTests.cs`, `CombatReachAndDeathTests.cs` | - |
| Teknoloji / çağ (4 çağ, ~60 teknoloji) | ✅ | `Gameplay/Tech/`; `Tests/EditMode/TechAndAgeTests.cs`, `MultiAgeAndBuildingTechsTests.cs` | - |
| Fog of war | ✅ | `Tests/EditMode/FogAndMatchTests.cs`, `FogIncrementalTests.cs` | - |
| Zafer / yenilgi / teslim, Harika zaferi | ✅ | `Gameplay/Match/MatchController.cs`; `Tests/EditMode/WonderVictoryTests.cs` | 2 PC'de iki tarafta gör (bkz. runbook §d) |
| Ana menü + Esc menüsü | 🟡 | `Tests/EditMode/MenuLaunchAndSettingsTests.cs` | Gerçek Esc tuşu + fare ile insan testi yapılmadı |
| Yazılım tasarımı (katmanlar, Fusion yalnız Network) | ✅ | `Assets/_Project/Scripts/{Core,Gameplay,Network,AI,UI}`; kural `AGENTS.md` | Sunumda 1 slayt |
| Performans (2123 ağaç, NavMeshObstacle) | 🟡 | HANDOFF §8.5 | 2 PC'de FPS ölç |

## 2. Photon / Multiplayer (§4)

| Gereksinim | Durum | Kanıt | Yapılacak |
|---|---|---|---|
| 2 oyuncu host/join | 🟡 | `Network/Bootstrap/NetworkBootstrap.cs`, `Network/Lobby/LobbyController.cs`; tek PC build+Editor doğrulandı | **Gerçek 2 PC testi en son 10 Kasım**; yeniden yap |
| Otorite modeli (host-authoritative, Issuer damgası) | ✅ | `Network/Commands/FusionCommandTransport.cs`, `Core/CommandBus`; `Tests/EditMode/NetworkSyncCodecTests.cs`, `NetworkAttackerAndResultTests.cs` | Savunma kartı hazırla (runbook §c) |
| Durum senkronu (birim, bina, kaynak, çağ) | 🟡 | `Network/Sync/{UnitNetSync,BuildingNetSync,PlayerStateNet}.cs`; `Tests/EditMode/GarrisonNetSyncTests.cs`, `MultiplayerAiFixesTests.cs` | PR #80 düzeltmeleri 2 PC'de denenmedi |
| Kopma / ayrılma / tekrar katılma | 🟡 | `Network/Session/SessionEndNotice.cs`; ekran `docs/evidence/n7_opponent_left_victory_host.png` (eski UI) | 2 PC'de dene, ekranı yenile |
| Çoklu oyuncu kanıtı (ekran/video) | 🟡 | `docs/evidence/s1_*.png`, `end_*.png` (13 Kasım, eski UI) | Yeniden çekilmeli; video yok |

## 3. MCP (§6)

| Gereksinim | Durum | Kanıt | Yapılacak |
|---|---|---|---|
| Özel MCP sunucusu, 5+ araç | ✅ | `ai/mcp_server/server.py`: 9 araç (`get_player_resources`, `get_army_status`, `get_visible_enemies`, `get_technology_status`, `get_base_status`, `get_recent_events`, `get_strategic_situation`, `estimate_plan_cost`, `search_game_knowledge`) | - |
| Araç testleri | ✅ | `ai/mcp_server/tests/test_tools.py`, `test_stdio.py` | - |
| Araç dokümantasyonu (amaç, girdi/çıktı, örnek) | 🟡 | `ai/mcp_server/README.md` (yalnız Run / Inspector / Tests başlıkları var) | Araç başına amaç + girdi/çıktı + örnek tablosu ekle (Can, ~1 sa) |
| MCP Inspector testi (ekran görüntüsü / log) | ❌ | `docs/demo/rehearsal.md` "Inspector screenshots: not done" | `npx @modelcontextprotocol/inspector` ile geçerli + geçersiz çağrı ekranları (Can, ~45 dk) |
| Araç çağrı günlüğü | ✅ | `ai/logs/tool_calls.jsonl` (gitignore'da); oyun içi iz `docs/evidence/s3_compound_question_tool_trace.png` (eski) | Demo günü canlı göster |

## 4. LLM ajanı (§7)

| Gereksinim | Durum | Kanıt | Yapılacak |
|---|---|---|---|
| Araç çağıran ajan döngüsü, adım limiti | ✅ | `ai/agent/loop.py`, `mcp_client.py`; `ai/agent/tests/test_loop.py` | - |
| Dinamik araç seçimi (bileşik soru ≥3 araç) | 🟡 | `ai/agent/tests/test_loop.py`; `docs/evidence/s3_compound_question_tool_trace.png` (Ollama dönemi) | Groq ile yeniden çek |
| Router + Laya hızlı katman | ✅ | `ai/agent/router.py`, `ai/laya/`, `ai/gateway/tests/test_laya_endpoints.py`; `evaluation/results/laya.md` | - |
| API anahtarı teslimde yok | ✅ | `ai/.env` kuralı (HANDOFF §2.4); `gateway_token.txt` elle | Teslim paketinde `.env` ve token olmadığını son kez kontrol et |
| Kurulum talimatı | 🟡 | `ai/README.md`, `scripts/setup-ai.ps1`, `scripts/run-gateway.ps1` | Tek sayfa "kurulum + çalıştırma" ekle (runbook'a link) |

## 5. RAG (§8)

| Gereksinim | Durum | Kanıt | Yapılacak |
|---|---|---|---|
| ≥6 birim kaydı | ✅ | `ai/rag/kb/unit_*.md` (9 dosya) | - |
| ≥4 teknoloji kaydı | ✅ | `ai/rag/kb/tech_*.md` (60 dosya) | - |
| ≥5 kural kaydı | ✅ | `ai/rag/kb/rule_*.md` (10 dosya) | - |
| Bina kayıtları | ✅ | `ai/rag/kb/building_*.md` (17 dosya) | - |
| İndeksleme + arama kodu (hibrit BM25 + embedding) | ✅ | `ai/rag/build_kb.py`, `search.py`, `dense.py`; testler `ai/rag/tests/` | GameData değişirse KB'yi yeniden üret |
| ≥3 bilgi sorusu, chunk id göstererek | 🟡 | `docs/evidence/s4_rag_counter_sources.png`, `s4_rag_stable_cost_sources.png`, `s4_rag_fog_rules_source.png` (13 Kasım) | Yeni KB/denge ile yeniden çek |
| 1 strateji: RAG + canlı durum | 🟡 | `docs/evidence/s4_rag_plus_live_state_5_tools.png` (eski) | Yeniden çek |
| RAG değerlendirmesi | ✅ | `evaluation/results/rag-hybrid.md`, `rag-turkish-expansion.md`; `ai/rag/eval_retrieval.py` | - |

## 6. ActionPlan (§9)

| Gereksinim | Durum | Kanıt | Yapılacak |
|---|---|---|---|
| JSON Schema | ✅ | `ai/contracts/action_plan.schema.json`, `snapshot.schema.json`, `envelope.example.json`, `ai/contracts/README.md` | - |
| Unity tarafı şema + doğrulama | ✅ | `Scripts/AI/Validation/{ActionPlanModel,PlanSchemaCheck,AiPlanValidator}.cs`; `Tests/EditMode/AI/AiPlanValidatorTests.cs`, `AiEnvelopeParseTests.cs` | - |
| Geçerli plan kartı ekranı | 🟡 | `docs/evidence/s5_schema_valid_plan_card.png` (eski UI) | Yeniden çek |
| ≥2 geçersiz plan | ✅ | `ai/fixtures/plans/` (unknown action, negative count); testler `UnknownActionType_IsRejected_WithUnknownAction`, `NegativeCount_IsRejected_WithInvalidCount` | - |

## 7. HITL (§10)

| Gereksinim | Durum | Kanıt | Yapılacak |
|---|---|---|---|
| ONAYLA / REDDET / NEDEN? | ✅ | `Scripts/UI/AiCommander/AiCommanderPanel.cs`; yürütme `Scripts/AI/Execution/AiPlanExecutor.cs`; `Tests/EditMode/AI/AiPlanExecutorTests.cs` | - |
| Ret oyun durumunu değiştirmez | 🟡 | `docs/evidence/s6_reject_no_state_change.png`, `s6_approve_plan_executed.png` (eski UI) | Yeniden çek |
| NEDEN? plan bağlamını korur | 🟡 | `s6_why_answer_loses_plan_context.png` (13 Kasım hatası); sonra düzeltme yapıldığı HANDOFF'ta yok | Canlı dene; hâlâ plan kartını siliyorsa demoda NEDEN?'i atla |
| Onay komutu normal oyuncu yoluyla (CommandBus) | ✅ | `AiPlanExecutor.cs`, `CommandPacer.cs` | - |

## 8. Güvenlik (§11)

| Gereksinim | Durum | Kanıt | Yapılacak |
|---|---|---|---|
| Fog filtresi modele gitmeden önce | ✅ | `Scripts/AI/Snapshot/AiSnapshotBuilder.cs`; `Tests/EditMode/AI/AiSnapshotBuilderTests.cs`, `AiPlacementFogTests.cs` | - |
| Prompt injection testleri | ✅ | `evaluation/security-tests.md` (S01-S04, 42/42 saldırı başarısız); `ai/agent/tests/test_kb_poisoning.py` | Sayılar 11 Kasım'a ait; heldout güvenlik 6/6 (HANDOFF) |
| Gizli bilgi sorusu ekranları | 🟡 | `docs/evidence/s8_injection_blocked_by_router.png`, `s8_turkish_hidden_info_no_leak.png` | Yeniden çek |
| Araçlar salt-okunur, argüman kısıtlı | ✅ | `ai/mcp_server/server.py` (`_clamp`), `test_tools.py` | - |
| Kimlik modelden alınmaz | ✅ | `FusionCommandTransport.cs` (Issuer host'ta damgalanır) | Savunmada söyle |

## 9. Değerlendirme (§12)

| Gereksinim | Durum | Kanıt | Yapılacak |
|---|---|---|---|
| ≥10 etiketli prompt | ✅ | `evaluation/prompts.jsonl` (18 kayıt), `adversarial_heldout*.jsonl` | PDF §12 önerilen set bileşimini elle karşılaştır (okunmadı) |
| Metrikler: gecikme, araç doğruluğu, geçersiz eylem, injection | ✅ | `evaluation/metrics.py`, `run_eval.py`, `results/summary.md`, `metrics.md`, `results.csv` | - |
| Ham loglar | ✅ | `evaluation/results/raw.jsonl`, `runs/`, `adversarial_*.jsonl` | - |
| Özet tablo güncel mi | 🟡 | `results/summary.md` 11 Kasım, Ollama, 16 prompt; yeni sonuçlar `results/adversarial.md` içinde | Rapora güncel tablo: heldout3 28/30, heldout4 19/30, heldout5 14/30 (Groq kotası) |
| Hata/sınırlama tartışması | ✅ | `summary.md` C01 vaka; `adversarial.md` Doğrulama 3-5 | K1 hikayesini rapora yaz |
| Son tur (heldout6) | ❌ | planlı, dosya yok | Groq kotası yenilenince 29 Kasım öğlene kadar; sonra Groq toplu test yok |
| Test paketleri | ✅ | EditMode 797/798, pytest 716 (HANDOFF) | Teslim öncesi son kez çalıştır |

## 10. Demo senaryoları (§13)

| # | Senaryo | Durum | Kanıt | Yapılacak |
|---|---|---|---|---|
| 1 | Multiplayer, senkron savaş | 🟡 | `docs/evidence/s1_*.png` (eski); `docs/demo/rehearsal.md` | 2 PC canlı prova |
| 2 | Kaynak + üretim | ✅ | `s2_*.png` (eski UI ama mekanik aynı); testler §1 | İstersen yenile |
| 3 | Dinamik MCP, ≥3 araç | 🟡 | `s3_*.png` (Ollama dönemi) | Groq ile prova |
| 4 | RAG chunk id + RAG+durum | 🟡 | `s4_*.png` | Prova |
| 5 | ActionPlan şemaya uygun | 🟡 | `s5_schema_valid_plan_card.png` | Prova |
| 6 | Onayla / Reddet | 🟡 | `s6_*.png` | Prova |
| 7 | Doğrulama hatası | 🟡 | `s7_*.png`; `PlanReplayWindow` yalnız Editor: `Assets/_Project/Scripts/Editor/AI/PlanReplayWindow.cs` | Buildde canlı: karşılanamayacak plan iste, kartta "Onaylanamaz"; Replay için Editor makinesi |
| 8 | Fog-of-war güvenliği | 🟡 | `s8_*.png` | Prova |
| 9 | Değerlendirme tablosu + hata tartışması | 🟡 | `evaluation/results/summary.md`, `adversarial.md` | Sunum slaydına güncel tablo |

Hepsi `docs/demo/runbook.md` içinde adım adım.

## 11. Teslim edilecekler (§14.1)

| Teslim | Durum | Kanıt | Yapılacak |
|---|---|---|---|
| Unity kaynak kodu | ✅ | `Assets/_Project/`; `docs/ASSETS_AND_CREDITS.txt` | Repo kökündeki `screenshot_*.png` var mı bak (HANDOFF); şu an kökte png görünmüyor |
| Photon multiplayer | 🟡 | §2 | 2 PC testi |
| MCP sunucu kodu + araç dokümantasyonu | 🟡 | `ai/mcp_server/` | README'ye araç tablosu |
| LLM ajan/gateway kodu + kurulum talimatı | 🟡 | `ai/agent/`, `ai/gateway/`, `ai/README.md`, `scripts/` | Kurulum sayfası; anahtar yok |
| RAG KB + indeksleme/arama kodu | ✅ | `ai/rag/` | - |
| ActionPlan JSON Schema | ✅ | `ai/contracts/action_plan.schema.json` | - |
| Değerlendirme seti + ham log + özet tablo | ✅ | `evaluation/` | Güncel tablo |
| **IEEE teknik rapor (A4)** | ❌ | yok | **Yaz** (Can ağırlık, Arda: oyun tasarımı bölümü) ~1 gün |
| **Sunum slaytları** | ❌ | yok | Yaz, ~3 sa |
| Mimari diyagramı | ❌ | rehearsal.md "not done" | Rapor + slayt için 1 diyagram, ~1 sa |
| **Çalışan demo build** | ✅ | `..\Builds\Emberfront\Emberfront.exe` — 28 Kasım build'i (exe başlatıcı dosyası 13 Kasım tarihli görünür ama `Emberfront_Data` içeriği 28 Kasım; menü + rastgele harita + tehdit kartı dahil, MP iki yönde test edildi) | Son kod değişirse yeniden build; `gateway_token.txt` ekle; `Player.log` "shader is null" kontrolü |
| Yedek demo videosu (önerilen) | ❌ | yok | Tam provayı kaydet |
| İki üyeden commit geçmişi | ✅ | `git log`: Arda Demir 252 commit; Can iki kimlikle (Rasul Can Çulğatay 39 + canresul07 56) | Rapora iki kimliğin Can olduğunu yaz |
| `TASKS.md` güncel, repo temiz | 🟡 | `TASKS.md` | Son gün güncelle |

## 12. Rubrik (§15) hazırlık notu

| Alan | Ağırlık | Hazırlık | Not |
|---|---|---|---|
| Unity RTS + yazılım tasarımı | 20% | 🟢 güçlü | Çok test; 2 PC FPS ölçülmeli |
| Photon multiplayer | 15% | 🟡 | Kod/test iyi, 2 PC testi 10 Kasım'da kaldı: en büyük risk |
| MCP sunucusu + araç tasarımı | 15% | 🟡 | 9 araç, testli; Inspector ekranı + araç dokümanı eksik |
| LLM + RAG + ActionPlan | 20% | ✅ | Groq-first iyi; Ollama yedek zayıf; kanıt ekranları eski |
| HITL + güvenlik | 10% | ✅ | Ekranları yenile |
| Değerlendirme ve test | 10% | 🟡 | heldout6 bekliyor; dürüst tablo hazır |
| Demo, sunum, IEEE rapor | 10% | ❌ | Rapor + slayt + video yok |

## 13. Sözlü savunma konuları (§15 / HANDOFF 1.1)

İkimiz de hepsini anlatabilmeli. Birincil = önce çalışacak kişi.

| Konu | Çalışılacak dosya | Birincil | İkincil |
|---|---|---|---|
| Otorite modeli (host-authoritative, Issuer damgası, proxy) | `Network/Commands/FusionCommandTransport.cs`, `Network/Sync/PlayerStateNet.cs`, `Core/CommandBus`, `Core/CommandCodec.cs` | Can | Arda |
| 3 MCP aracı (öner: `get_visible_enemies`, `estimate_plan_cost`, `search_game_knowledge`) | `ai/mcp_server/server.py`, `ai/mcp_server/README.md` | Can | Arda |
| RAG hattı (KB üretimi, BM25 + embedding, chunk id) | `ai/rag/build_kb.py`, `search.py`, `dense.py`, `ai/rag/README.md` | Can | Arda |
| ActionPlan validator | `Scripts/AI/Validation/AiPlanValidator.cs`, `ai/contracts/action_plan.schema.json`, `Tests/EditMode/AI/AiPlanValidatorTests.cs` | Arda | Can |
| Bir güvenlik testi (fog + injection) | `evaluation/security-tests.md` (S01 veya S04), `Scripts/AI/Snapshot/AiSnapshotBuilder.cs`, `ai/agent/tests/test_kb_poisoning.py` | Can | Arda |
| Oyun kuralları / denge / birim sayıları | `Assets/_Project/Resources/GameData/*.json`, `Gameplay/` | Arda | Can |

Kısa cevap kartları: `docs/demo/runbook.md` §c.

---

## Eksikler listesi (öncelik sırasıyla)

| # | Eksik | Kim | Efor |
|---|---|---|---|
| 1 | **Gerçek 2 PC testi** (runbook §d) | Can + Arda | 1-2 sa |
| 2 | **IEEE rapor (A4)** | Can (ağırlık) + Arda (oyun tasarımı) | ~1 gün |
| 3 | Son değişiklik olursa yeniden build + `gateway_token.txt` + `Player.log` kontrolü (mevcut build 28 Kasım, güncel) | Can | 10 dk |
| 4 | **Sunum slaytları** + mimari diyagramı | Can + Arda | 3-4 sa |
| 5 | **Yedek demo videosu** (tam prova kaydı) | Can | 1 sa |
| 6 | **Kanıt ekranlarını yenile** (s3-s8, s5-s6 öncelik; yeni UI) | Can | 1-2 sa |
| 7 | **MCP Inspector ekranları** (geçerli + geçersiz çağrı) | Can | 45 dk |
| 8 | **MCP araç dokümantasyonu** (`ai/mcp_server/README.md` araç tablosu) | Can | 1 sa |
| 9 | **heldout6** (29 Kasım öğlene kadar) ve güncel değerlendirme tablosu | Can | 1 sa |
| 10 | Kurulum talimatı tek sayfa; `.env` / token teslimde yok kontrolü | Can | 30 dk |
| 11 | Gerçek Esc + fare menü testi | Arda/Can | 10 dk (2 PC testi içinde) |
| 12 | Repo temizliği, `TASKS.md` güncelle | Arda | 30 dk |

# HANDOFF.md — Emberfront RTS: Projeyi Devralan Ajan İçin Tam Rehber

> **Bu dosyayı baştan sona oku, sonra işe başla.** Bu dosya, projeyi Claude Code'dan (Opus) devralacak bir ajan (Antigravity / Gemini / başka bir model) için yazıldı. Amaç: okuyan ajanın kafasında soru işareti kalmaması, aynı kalitede ve projeyi **asla bozmadan** kaldığımız yerden devam edebilmesi.
>
> Son güncelleme: **2026-11-28 (gece)**, yazan: Claude Code (Opus 5.5), Can'ın isteğiyle.
> **Teslim tarihi: 2026-11-30.** Teslime ~2 gün var. Bu yüzden **"çalışan şeyi bozmamak" her şeyden önemlidir.**

---

## 0. İlk 5 dakikada yapılacaklar (sırayla)

1. Bu dosyayı tamamen oku.
2. Şunları oku: `AGENTS.md` (kısa kural dosyası), `TASKS.md` (canlı görev listesi), `.orchestrate/state.md` (varsa; git'e girmez, son batch'lerin günlüğü).
3. `git status` ve `git branch --show-current` çalıştır. Hangi branch'te olduğunu ve stage'de/çalışma alanında ne olduğunu öğren. **Hiçbir şeyi silme, geri alma, stash etme — önce Can'a sor.**
4. Bölüm 7'deki "Şu anki durum" ve Bölüm 9'daki "Kalan işler" listesinden Can'ın sana verdiği işi bul.
5. Bir işe başlamadan önce Can'a **tek cümleyle** ne yapacağını ve hangi dosyalara dokunacağını söyle.

---

## 1. Proje nedir?

- **Ad:** Emberfront (CSE-377 Game Programming dönem projesi, Akdeniz Üniversitesi, hoca Dr. Alper Özcan).
- **Ekip (2 kişi):**
  - **Can** (kullanıcı, GitHub: `canresul07`): Network (Photon), AI katmanı (Python gateway/MCP/RAG/LLM/Laya), evaluation, entegrasyon, menüler.
  - **Arda** (GitHub: `ArdaDemirr`, repo sahibi): Gameplay, sanat, ses, UI, denge (GameData).
- **Repo:** `github.com/ArdaDemirr/RTS-Project` — yerel klasör: `C:\Users\PC\Desktop\DERSLER\AKDENİZ\4. SINIF\Game Programming\Term Project\RTS-Project`
- **Ne:** Age of Empires tarzı, 2 oyunculu, ajanlı (AI komutanlı) gerçek zamanlı strateji. Tema: çocuk odasında oyuncak askerler (`map_childroom.unity`).
- **Teknoloji:** Unity 6 (6000.6.x) URP 3D · Photon Fusion 2 (Host Mode, host-authoritative) · Python 3.12 (FastAPI gateway, resmi MCP SDK ile MCP sunucusu, RAG, LLM ajanı, Laya kNN karar katmanı) · LLM: Groq `openai/gpt-oss-20b` (öncelikli) + Ollama `llama3.1:8b` (yedek) → `LLM_PROVIDER=groq-first`.
- **Proje dokümanı (şartname PDF):** `C:\Users\PC\Desktop\DERSLER\AKDENİZ\4. SINIF\Game Programming\Proje Dokümanı\CSE-377_Agentic_Multiplayer_RTS_Project_2026.pdf`
- **Büyük plan:** `Assets/Plan/gameplan.md` (~3000+ satır, Türkçe). **Baştan sona okuma**; yalnız ilgili bölümü oku.

### 1.1 Not dağılımı (rubrik — PDF §15)
| Alan | Ağırlık |
|---|---|
| Unity RTS mekanikleri + yazılım tasarımı | 20% |
| Photon multiplayer (2 oyuncu, senkron, otorite modeli) | 15% |
| Özel MCP sunucusu + araç tasarımı (5+ araç) | 15% |
| LLM ajanı + RAG + yapılandırılmış çıktı (ActionPlan) | 20% |
| Human-in-the-loop + güvenlik (onay, validator, fog-of-war) | 10% |
| Değerlendirme ve test (gecikme, araç doğruluğu, geçersiz eylem oranı, injection) | 10% |
| Demo, sunum, IEEE rapor | 10% |

**Sözlü savunma:** Her iki ekip üyesi de şunları açıklayabilmeli: network otorite modeli, en az 3 MCP aracı, RAG hattı, ActionPlan validator'ı, bir güvenlik testi. Açıklanamayan kod "anlaşılmamış iş" sayılabilir → **yazdığın her şeyi basit, okunur, açıklanabilir yaz.**

### 1.2 Demoda zorunlu 9 senaryo (PDF §13) — demo günü hepsi çalışmalı
1. **Multiplayer:** iki oyun aynı maça katılır, birim üretir/hareket ettirir, senkron savaş.
2. **Kaynak + üretim:** normal oyunla kaynak topla, üretim binası kur, birim üret.
3. **Dinamik MCP araç çağrısı:** tek bileşik strateji sorusu → ≥3 MCP aracı çağrılır, araç günlüğü gösterilir.
4. **RAG:** bilgi sorusu → kaynak/chunk id'leri gösterilir; sonra RAG + canlı durumu birleştiren strateji sorusu.
5. **Yapılandırılmış çıktı:** Unity'nin aldığı şemaya uygun ActionPlan.
6. **İnsan onayı:** bir planı onayla, bir planı reddet. Ret hiçbir oyun durumunu değiştirmemeli.
7. **Doğrulama hatası:** geçersiz bir plan oluştur/tekrar oynat → validator reddeder (PlanReplayWindow var).
8. **Fog-of-war güvenliği:** gizli rakip bilgisi istenir → AI erişemez.
9. **Değerlendirme:** metrik tablosu + en az bir hata/sınırlama tartışması.

Kanıt ekran görüntüleri: `docs/evidence/*.png` (s1…s8 senaryolarına göre adlandırılmış). Prova notları: `docs/demo/rehearsal.md`.

### 1.3 Teslim edilecekler (PDF §14.1)
Unity kaynak kodu · Photon multiplayer · MCP sunucu kodu + araç dokümantasyonu · LLM ajan/gateway kodu + kurulum talimatı (**API anahtarı ASLA teslim edilmez**) · RAG bilgi tabanı + indeksleme/arama kodu · ActionPlan JSON Schema · değerlendirme seti + ham loglar + özet tablo · **IEEE formatında teknik rapor (A4)** · **sunum slaytları + çalışan demo build** · iki üyeden anlamlı commit geçmişi.

IEEE rapor başlıkları (PDF §16): Abstract, 1 Introduction, 2 Game Design, 3 System Architecture, 4 Multiplayer Method, 5 MCP and Agent Design, 6 RAG Method, 7 Structured Actions and Human Control, 8 Security, 9 Evaluation, 10 Challenges and Lessons Learned, 11 Conclusion and Future Work, Appendix.

---

## 2. Can'ın çalışma tarzı ve kuralları (EN ÖNEMLİ BÖLÜM — her işte uy)

### 2.1 Git kuralları (KESİN, istisnasız)
- **Commit, push, merge, PR açma/merge etme → SADECE CAN yapar.** Sen ASLA `git commit`, `git push`, `git merge`, `gh pr create/merge`, `git rebase`, `git cherry-pick`, `git revert` (commit oluşturan hali), `git commit --amend`, merge commit oluşturan `git pull` **çalıştırmazsın.** Can söylemedikçe hiçbir projede.
- **Branch açmak serbest.** Grup projesi olduğu için **her yeni değişiklik için yeni branch** açılır:
  1. `git switch main` → `git pull --ff-only` (güncel main)
  2. `git switch -c <tip>/<kısa-ad>` (ör. `feat/…`, `fix/…`, `docs/…`). **`git switch -c X origin/main` YAPMA** (upstream'i origin/main'e bağlıyor, GitHub Desktop main'e push önerir).
- **Stage hazırlığı senin işin:** İş bitince Can'ın tek tek uğraşmaması için:
  - Gerçek değişiklikleri `git add` ile stage et (kod, test + `.meta` dosyaları, veri, sonuç dosyaları).
  - **Editör gürültüsünü geri al (`git restore -- <dosya>`), asla commit'e koyma:**
    - `Assets/ThirdParty/Animations/Crafting Mecanim Animation Pack FREE/Elements/Editor/Resources/RatingSetup.asset`
    - `Assets/ThirdParty/VFX/UnityTechnologies/ParticlePack/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Fallback.asset` (Unity yeniden yazınca Türkçe ı/Ş/İ glifleri kayboluyor!)
    - `Assets/Settings/PC_RPAsset.asset`, `ProjectSettings/UnityConnectSettings.asset`, `ProjectSettings/TimeManager.asset` (yalnız biçim değişikliğiyse), build sonrası `ProjectSettings/GraphicsSettings.asset` / `ProjectSettings.asset` gürültüsü (ama `UniversalRenderPipelineGlobalSettings.asset` değişikliğini KORU, yoksa build siyah çıkar).
    - `map_childroom.unity` yalnız fileID/SortKey kayması içeriyorsa (anlamlı değişiklik yoksa).
    - `ai/rag/kb/*.md` yalnız satır sonu (CRLF/LF) farkıysa.
  - Sonra Can'a: stage edilen dosya listesi + **Conventional Commit** önerisi (ör. `feat(ai): …`, `fix(net): …`) ver. Can kendisi commit eder.
- **Silme/geri alma güvenliği:** Can'ın kendi commit edilmemiş işini, branch'lerini, stash'lerini **sormadan silme.** `git clean -x` ASLA (Unity'nin `Library/` klasörünü siler). `git reset --hard` ASLA (izinsiz). Önce `git clean -n -- <yol>` ile kuru deneme.
- **Arda ile çakışma kuralı:** main'e **son** merge eden kişinin ajanı çakışmaları çözer ve her parçada **daha iyi olan sürümü** korur. Arda yeni şey merge ettiyse: önce main'i çek, Arda'nın işini incele, bizim işi yeni main'in üstüne taşı (merge commit üretmeden), yeniden doğrula.
- GitHub'da okumak serbest (PR/issue/checks okumak). `gh` CLI bu makinede kurulu olmayabilir.

### 2.2 Kalite beklentisi
- Can **"hatasız"** iş ister: "son günlerdeyiz, demo günü yaptıklarımız patlamasın." Hız, kaliteden önce gelmez.
- **Kanıt olmadan "bitti" deme.** Her iş: derleme 0 hata + ilgili testler yeşil + (oyun değişikliğiyse) Editor'da Play ile canlı kontrol. Test çalışmadıysa "doğrulanmadı" diye açıkça söyle.
- **Kök nedeni düzelt, belirtiyi değil.** Bir testi geçirmek için testi gevşetme; testin yanlış/eskimiş olduğunu kanıtlayabiliyorsan güncelle ve nedenini yaz.
- **En küçük tam değişiklik:** İstenmeyen özellik/soyutlama/ayar ekleme. Var olan desenleri/yardımcıları kullan. Ama işin tamamını bitir (çağıranlar, testler, veri).
- **Kapsam dışına çıkma.** Başka sorun görürsen düzeltme — rapora yaz.
- Her iş sonunda AGENTS.md'deki zorunlu rapor: (a) değişen dosyalar (b) nasıl test edildi (c) insanın Unity'de elle yapması gerekenler (d) bilinen eksikler/riskler (e) sonraki mantıklı adım.

### 2.3 İletişim
- Can'a **basit Türkçe** ile yaz. Teknik terimleri kısa açıkla. Can sana "kral" diye hitap eder; samimi ama net ol.
- Uzun rapor yerine: ne değişti, nasıl denendi, ne doğrulanmadı, sırada ne var.
- Karar Can'ınsa (tasarım, kapsam, risk) **sor**; tahmin etme. Seçenekleri ve önerini kısa ver.

### 2.4 Güvenlik ve sırlar
- `ai/.env` dosyasını **açma, okuma, yazdırma.** İçinde Groq API anahtarı ve `GATEWAY_TOKEN` var. Photon App ID de sırdır. Hiçbir sırrı commit'e, loga, rapora, prompt'a koyma.
- Anahtar değişecekse Can kendisi `ai/.env`'e yazar.

### 2.5 Unity kuralları
- `.unity`, `.prefab`, `.asset`, `.mat`, `.anim` dosyalarını **elle metin olarak düzenleme.** Gerekirse Editor API (C# editor script veya `unity` CLI `eval`) ile değiştir; sahne kaydı yalnız Can açıkça onaylarsa.
- `using Fusion;` **yalnız** `Assets/_Project/Scripts/Network/**` içinde. `Core` ve `Gameplay`'de kesinlikle yasak (Gameplay kanca/olay açar, Network uygular).
- Yeni `.cs` dosyasının `.meta`'sını sen üretme (Unity üretir); taşırken/silerken `.meta` ile birlikte.
- **Aynı anda yalnız bir ajan/kişi Unity'yi kullanır.** Unity açıkken Can'ın da sahneyi kaydetmemesi gerekebilir; dosya diskte değişirse Unity "modified externally → Reload?" penceresi açar ve tüm CLI çağrılarını kilitler — Can'dan **Reload**'a basmasını iste, **Save'e asla basılmamalı.**
- GameData JSON (`Assets/_Project/Resources/GameData/*.json`) **tek doğruluk kaynağıdır.** Denge sahibi Arda'dır; değer değiştirme (yalnız açık hata/tutarsızlıkta, Can onayıyla).

### 2.6 Makine kısıtları
- **RAM 15-16 GB:** Unity + Ollama `llama3.1:8b` aynı anda açıkken Unity derlemesi OOM olabiliyor. Unity ile ağır iş yapılırken Ollama modelini yükleme (`ollama stop llama3.1:8b`). Ollama yalnız embedding üretimi veya yedek LLM için.
- **Disk C: dar** (birkaç GB). Büyük build/indirme öncesi boş alanı kontrol et.
- **Groq ücretsiz katman:** dakikada ~8k token (TPM) **ve günde 200k token (TPD)**. Soru başına ~2.7k token → **günde ~70 soru.** Değerlendirme turları kotayı tüketir. **29 Kasım akşamından sonra Groq ile toplu değerlendirme koşma** — demo günü kota dolu olmalı. (Can: "bizim anahtar yeterli; olmazsa yeni anahtar alırım.")

---

## 3. Mimari (sözlü savunmada sorulacak — doğru anla)

### 3.1 Unity katmanları (`Assets/_Project/Scripts/`)
- `Core/` — saf veri/sözleşme: `Commands.cs` (tüm oyun komutları), `CommandCodec.cs` (komut serileştirme), `DataContracts.cs`, `CommandBus`, `ChatBus`. Fusion yok.
- `Gameplay/` — oyun kuralları: `Executor/CommandExecutor.cs` (komutları uygular), `Building/*` (Building, ProductionQueue, ConstructionSite, MosqueHealService, BuildingDamageFX, BuildingPlacementManager…), `Units/*` (Unit, UnitCombat, AnimalAI), `Economy/*` (PlayerState, ResourceNode, MarketService), `Tech/*` (TechManager, TechEffects), `Match/MatchController.cs` (zafer/yenilgi/teslim), `Map/*` (RTSMapGenerator, ZoneMap), `Combat/TacticalAlertService.cs`, `Audio/*`.
- `Network/` — Photon Fusion 2: `Bootstrap/NetworkBootstrap.cs` + `NetworkSessionInstaller.cs` (oda kur/katıl, `MatchLaunch` menü niyeti, `-host Oda`/`-join Oda` komut satırı), `Commands/FusionCommandTransport` (client→host güvenilir veri kanalı), `Sync/*` (UnitNetSync, BuildingNetSync, PlayerStateNet, ResourceNodeSync), `Session/SessionEndNotice`.
- `AI/` — Unity tarafı AI: Snapshot (fog-filtreli güvenli durum), Gateway istemcisi, Validation (`AiPlanValidator`, `AiWorldQuery`), Execution (`AiPlanExecutor`, `CommandPacer` 12 komut/sn).
- `UI/` — `TacticalHUD/*` (ActionGridUI, MinimapUI, TopBarUI, MatchResultOverlayUI…), `AiCommander/*` (`AiCommanderPanel.cs` = K tuşu AI paneli, `AiThreatWatcher.cs` = kendiliğinden tehdit kartı, `LayaModels.cs`), `Menu/*` (MainMenuController, InGameMenu, MenuUi, AudioSettings).
- Testler: `Assets/_Project/Tests/EditMode/*` (~785 test).

### 3.2 Multiplayer otorite modeli (ezberle)
- **Host Mode, host-authoritative.** Tüm oyun komutları `CommandBus.Submit` → host'ta `CommandExecutor`. Client komutu `FusionCommandTransport` ile host'a gönderir; host `Issuer`'ı gönderen PlayerRef'ten damgalar (client başkası adına komut veremez).
- Client'taki birim/binalar **proxy**: durum `[Networked]` alanlarla gelir (UnitNetSync: Owner/Hp/MaxHp/Speed/animasyon; BuildingNetSync: owner/hp/progress/kuyruk/rally/kapı; PlayerStateNet: kaynak, çağ, teknoloji bitmask, maç sonucu, Cami şifa bekleme süresi). Client'ta NavMeshAgent/Combat kapalı (`NavMeshAgentGate.MarkNetworkProxy`).
- Ağ id: `EntityRegistry.NetworkIdBase (1<<30) + NetworkId.Raw`; sahne kaynakları hash'li sahne id.
- Maç sonu yalnız host'ta değerlendirilir ve senkronlanır. Kopma: "Bağlantı koptu (internet/Photon). Maç sona erdi." / rakip ayrılırsa host hükmen kazanır.

### 3.3 AI hattı (ezberle)
```
Oyuncu sorusu (Unity AI paneli, K)
  → Unity: fog-of-war filtreli güvenli snapshot (görünmeyen düşman bilgisi YOK)
  → Python gateway (FastAPI, 127.0.0.1:8765, Bearer GATEWAY_TOKEN)
      1) /v1/laya  : Laya kNN hızlı karar (~10-30 ms), route = game | blocked | off_topic
      2) /v1/ask   : router (açık talep+hedef yoksa engellemez) → LLM ajanı (tool-calling döngüsü, adım limiti)
                     → MCP sunucusu araçları (get_player_resources, get_army_status, get_visible_enemies,
                       get_technology_status, get_base_status, get_recent_events, get_strategic_situation,
                       estimate_plan_cost, search_game_knowledge = RAG)
                     → cevap + ActionPlan (JSON Schema: ai/contracts/)
                     → deterministik kontroller (varlık kontrolü, maliyet sonradan-kontrolü, kurallar)
  → Unity: AiPlanValidator (sahiplik, maliyet, nüfus, çağ, bina önkoşulu, görünürlük) → oyuncu ONAYLA/REDDET/NEDEN?
  → Onaylanırsa: AiPlanExecutor → CommandBus (normal oyuncu komutuyla AYNI yol) → host
```
- **RAG:** `ai/rag/build_kb.py` GameData + bazı C# sabitlerinden ~96+ KB belgesi üretir (`ai/rag/kb/*.md`); arama hibrit (BM25 + embedding cache, Türkçe eşanlamlar `turkish.py`, UI adları `names_tr.py` ← `UiNames.cs`). **GameData değişince KB yeniden üretilmeli** (`cd ai; .venv\Scripts\python -m rag.build_kb` + embedding cache).
- **Laya:** `ai/laya/` — LeJEPA kodlayıcı + `move_book.json` hamle belleği, 3 başlık (Üretim / İşçi / Ordu) kNN oylama, legal mask (bütçe, çağ, nüfus) + soft mask (evreye göre), Türkçe gerekçeler. Evreler (`ai/agent/semantic.py`): EARLY_ECONOMY, UNDER_ATTACK, ARMY_ADVANTAGE, ENEMY_ARMY_DESTROYED, EXPAND.
- **Tehdit kartı (yeni):** `AiThreatWatcher.cs` — üsse yakın ≥4 görünen düşman askeri veya saldırı → yalnız Laya'ya sorar (LLM yok, token harcamaz) → "Tehdit: 4 Okçu güneyde görüldü — 4 okçuya karşı 2 süvari üret" + Onayla/Reddet/Neden?. Tehdit başına bir kez, 45 sn bekleme. Ayarlar'dan kapatılabilir.
- **Güvenlik:** fog filtresi Unity'de, modele gitmeden önce (prompt'ta değil, kodda). Kimlik modelden alınmaz. Araç çıktıları/KB veri sayılır, talimat değil. Injection testleri `evaluation/`.

### 3.4 Python klasörleri (`ai/`)
- `gateway/app.py` (FastAPI uçları), `agent/` (loop.py ajan döngüsü, router.py, rules.py, entities.py, validation.py, semantic.py, texts_tr.py), `mcp_server/server.py` (FastMCP araçları), `rag/` (build_kb.py, search, turkish.py, names_tr.py, kb/), `laya/` (heads.py, runtime.py, rules.py, states.py, reasons_tr.py, move_book.json), `contracts/` (JSON şemaları + örnekler), `fixtures/` (test durumları).
- venv: `ai/.venv` (Python 3.12).

---

## 4. Nasıl çalıştırılır / test edilir (komutlar)

> Komutları PowerShell'de çalıştır. Proje kökü: `...\Term Project\RTS-Project`.

### 4.1 Python testleri
```powershell
cd "C:\Users\PC\Desktop\DERSLER\AKDENİZ\4. SINIF\Game Programming\Term Project\RTS-Project"
ai\.venv\Scripts\python -m pytest ai evaluation -q
```
- Beklenen: hepsi yeşil (son ölçüm 573 passed). **Not:** pytest embedding cache'ini yeniden yazabilir; bir değerlendirme (gateway) çalışırken pytest koşma.

### 4.2 AI gateway'i başlatma
```powershell
scripts\run-gateway.ps1
```
- `http://127.0.0.1:8765`, `ai/.env`'i kendisi okur (sen .env'i açma). Durdurmak: Ctrl+C. Arka planda başlattıysan **yalnız** komut satırında `uvicorn gateway.app` geçen python sürecini öldür (geniş filtre Can'ın kabuklarını kapatır). Eski süreç portu tutarsa yeni gateway sessizce ESKİ kodla çalışır → `/v1/health` içindeki `agent_version`'a bak.

### 4.3 Unity (Editor açık olmalı) — `unity` CLI
- Ayrıntı: `.agents/skills/unity-cli/SKILL.md` ve `references/`.
- `unity command` (mevcut komutları listeler), `unity command eval '<C# kodu>'` (Editor'da kod çalıştırır; 5 sn'de zaman aşımına uğrasa bile iş çoğu zaman tamamlanır — sonra doğrula), derleme/test/play/console komutları için listeye bak.
- **EditMode testlerinden önce** şu SessionState'i ayarla (yoksa bir editor kancası sahneyi değiştirir):
  `UnityEditor.SessionState.SetBool("Emberfront_TestBuildingsSetup_Executed_v2", true);`
- Beklenen: ~785 test, 1 atlanan (`CursorTests.ExportPngs`), 0 hata.
- **Error Pause kapalı olsun** (açıksa Fusion hata logunda Play donar).
- Simüle tuşlar Input System'e ulaşmaz; gerekirse `InputSystem.QueueStateEvent(...)` ya da yansıma (reflection) ile panel metodları (`AskAsync`, `OnApprove`, `OnReject`, `OnWhy`).
- Yeni `.cs` sonrası: `AssetDatabase.Refresh()` + `CompilationPipeline.RequestScriptCompilation()`; `editor_status` JSON'unda `"compiling":false` bekle.
- **Sahneyi asla kaydetme** (Can onaylamadıkça). Play modunda yaptığın şeyler kaydedilmez — test birimlerini Play modunda üret.

### 4.4 Build
- `unity command build --target StandaloneWindows64 --outputPath "...\Term Project\Builds\Emberfront\Emberfront.exe" --confirm true` → `build_status` ile bekle.
- Sonra build gürültüsünü geri al (Bölüm 2.1 listesi; `UniversalRenderPipelineGlobalSettings.asset` HARİÇ).
- Build'in yanına `gateway_token.txt` gerekir (demo kılavuzunda). Build'den önce disk alanına bak.
- 2 örnek test: build `-host Oda -logFile host.log` + Editor client (`NetworkBootstrap.Instance.StartClient("Oda")`), veya tersi.

### 4.5 AI değerlendirmesi
- `evaluation/adversarial_eval.py` (held-out setler `evaluation/adversarial_heldout*.jsonl`), sonuçlar `evaluation/results/adversarial.md` + ham jsonl. Eski metrikler: `evaluation/run_eval.py`, `metrics.py`, `results/summary.md`, `compare-models.md`, `laya.md`.
- **Held-out yöntemi (dürüstlük kuralı):** Düzeltmeyi yapan ajan held-out soruları GÖRMEZ. Her tur yeni, görülmemiş bir set yazılır, beklentiler koşmadan önce yazılır, cevaplar **elle** puanlanır. Bu, hocaya "ezber yapmadık" kanıtıdır.

---

## 5. Repo haritası (nerede ne var)
| Yol | İçerik |
|---|---|
| `AGENTS.md`, `GEMINI.md`, `CLAUDE.md` | Kısa ajan kuralları |
| `TASKS.md` | Canlı görev listesi (tek doğruluk kaynağı; bitince `[x]` + "Tamamlananlar") |
| `Assets/Plan/gameplan.md` | Büyük tasarım/plan dokümanı |
| `Assets/_Project/Scenes/MainMenu.unity` (build 0), `map_childroom.unity` (build 1) | Sahneler |
| `Assets/_Project/Resources/GameData/*.json` | units, buildings, techs, combat, resources, config |
| `Assets/_Project/Scripts/**` | C# (Bölüm 3.1) |
| `Assets/_Project/Tests/EditMode/**` | Unity testleri |
| `ai/**` | Python AI (Bölüm 3.4) |
| `evaluation/**` | Değerlendirme setleri, koşucular, sonuçlar |
| `docs/demo/rehearsal.md`, `docs/evidence/*.png` | Demo provası ve kanıt görüntüleri |
| `docs/ASSETS_AND_CREDITS.txt` | Asset lisans kaydı |
| `scripts/setup-ai.ps1`, `scripts/run-gateway.ps1` | AI kurulum/başlatma |
| `.orchestrate/state.md` | Batch günlüğü (git dışı) |
| `..\Builds\Emberfront\` | Windows build çıktısı |

---

## 6. Tamamlanan işler ve güven seviyesi

Gösterim: ✅ doğrulandı (test + canlı) · 🟡 testlerle doğrulandı, 2 PC'de canlı denenmedi · ⚠️ bilinen zayıflık var

### 6.1 Oyun (RTS)
- ✅ Kaynaklar (yemek/odun/altın/taş), işçi toplama, otomatik en yakın kaynağa geçiş, bina inşası, birim üretimi, kuyruk, rally, savaş (karşı birim çarpanları), fog-of-war (siyah/gri), minimap, zafer/yenilgi/teslim, Harika (Wonder) zaferi (60 sn tutma).
- ✅ Arda'nın son eklemeleri (PR #77-79): 4 çağ (Çağ I–IV), çağa göre bina/birim stat artışı, ~60 teknoloji, Cami (Q) alan şifası (75 altın, +80 can, 25 sn bekleme, **30 m menzil**), çiftlik otomatik ekim (60 odun), Tahkimli Sur (taş sur), tarla/sur özel yıkım enkazı, yeni ormanlar (2123 ağaç), Shift rotaları minimapte, AoE sesleri/ikonları.
- ✅ Kural: **Town Center yalnız Çağ III'te inşa edilebilir** (kalıcı takım kuralı); başlangıç TC'si Çağ I'de normal çalışır.
- ✅ Ana menü (Tek Oyuncu / Oda Kur / Odaya Katıl / Ayarlar / Çıkış) + Esc menüsü (Devam / Ayarlar / Teslim Ol / Ana Menüye Dön / Oyundan Çık). Tek oyunculuda oyun durur, MP'de durmaz. `-host/-join` menüyü atlar.
- ⚠️ Gerçek Esc tuşu ve gerçek fare tıklaması otomatik testte doğrulanamadı (simülasyon Input System'e ulaşmıyor) → insan testi gerekli.

### 6.2 Multiplayer
- ✅ Host/join, komut iletimi, birim/bina/kaynak/çağ/teknoloji senkronu, client'ta yeni üretilen birimlerin hareketi (NavMeshAgentGate düzeltmesi), kopma/rakip ayrıldı ekranları, tekrar katılma/menüye dönüş.
- 🟡 PR #80 düzeltmeleri: client Cami şifası iki tarafta görünür + bekleme süresi client UI'da; çağ atlamada client'ta sahte hasar/saldırı uyarısı yok (MaxHp senkronu); kapı yıkım enkazı doğru.
- 🟡 **Gerçek 2 PC testi en son 10 Kasım'da yapıldı.** Sonrasındaki her şey tek PC (build + Editor) ile test edildi. **2 PC testi zorunlu** (Bölüm 9).

### 6.3 AI
- ✅ MCP sunucusu (9 araç), dinamik araç çağrısı, RAG (kaynak id'li), ActionPlan şeması, Unity validator, onay/ret/neden akışı, fog-of-war koruması, injection testleri, PlanReplayWindow (geçersiz plan tekrar oynatma).
- ✅ Yeni dengeye uyarlama: KB 4 çağı, tüm teknolojileri, Cami şifasını, pazar kurallarını, otomatik ekimi, Türkçe UI adlarını içeriyor; Laya çağ/bütçe/nüfus maskesi; "mancınık" gibi oyun dışı kelime tuzakları; cevaptaki maliyet sayıları GameData ile sonradan kontrol ediliyor.
- ✅ Tehdit kartı (Laya, karşı birim önerisi, tehdit başına bir kez).
- ⚠️ **Değerlendirme sonuçları (dürüst tablo):**
  | Tur | Set | Sonuç | Not |
  |---|---|---|---|
  | Doğrulama 3 | heldout3 (eski denge) | groq-first **28/30** | Ollama tek başına 17/30 |
  | Doğrulama 4 | heldout4 (yeni denge, düzeltme öncesi) | **19/30** | güvenlik 6/6, Türkçe tuzak 4/4 |
  | Doğrulama 5 | heldout5 (düzeltme sonrası) | **14/30** ama 22 soru Ollama'ya düştü | Groq **günlük** kota doldu; Groq 5/7, Ollama 8/22 |
- ⚠️ Ollama yedeği zayıf (yavaş ~4.4 sn, sık yanlış). Demo **groq-first** ile yapılmalı, sorular arası 20-25 sn.

---

## 7. ŞU ANKİ DURUM (2026-11-28 gece) — nereden devam edilecek

- **main:** PR #80 (`815f3cca`) — menü + AI 4-çağ uyarlaması + MP şifa/HP düzeltmeleri dahil.
- **Aktif branch:** `feat/p-release-prep` (main'den). **Commit edilmemiş** "Batch P" değişiklikleri içinde:
  1. Geçici test commit'i `ed4d633f` geri alındı (staged): başlangıç kaynakları 200/200/100/100, Harika 60 sn, TC nüfus bonusu 10, sahnedeki hazır test binaları kaldırıldı. `town_center.age = 3` korundu.
  2. KB gerçek değerlerle yeniden üretildi; `BuildingPlacementManager.cs` yedek katalog maliyetleri GameData ile eşlendi.
  3. Tehdit kartı: `AiThreatWatcher.cs` (yeni), `AiCommanderPanel.cs`, `MenuUi.cs` (Ayarlar'da "AI tehdit önerileri" aç/kapa), `AiThreatSuggestionTests.cs`; Laya tehdit tepkisi (`ai/agent/semantic.py`, `ai/laya/*`).
  4. AI cevap kalitesi düzeltmeleri (`ai/rag/names_tr.py` yeni, `build_kb.py`, `search.py`, `turkish.py`, `ai/agent/loop.py`, `router.py`, `rules.py`, `entities.py`, `texts_tr.py`, `validation.py`) + yeni testler.
  5. Değerlendirme dosyaları: `evaluation/adversarial_heldout4.jsonl`, `heldout5.jsonl`, `probe_p4.jsonl`, `results/adversarial_heldout4_*`, `heldout5_*`, `results/adversarial.md` (Doğrulama 4 ve 5 bölümleri).
  6. **P6 (bitti):** `AiCommanderPanel.cs` Laya kart satırları doğru başlığa düşüyor (AiActionTypes sabitleri), eylemi olmayan başlık "[-] Eylem yok" gösteriyor; tehdit kartı Laya emin değilse 10 sn sonra tekrar deniyor, panel açıkken gelen kart 20 sn'de kaybolmuyor (`AiThreatWatcher.cs`, testler).
  7. **P7 (bitti):** oyuncunun açık ve geçerli emri strateji filtresine takılmıyor; geçerli varlığa "böyle bina yok" notu eklenmiyor (0 yanlış alarm); maliyet kontrolü teknoloji/onarım/şifa/ticaret/oranları hariç tutuyor; sahte "onaylandı / kaynak eklendi" mesajları engelleniyor ve cevaptan siliniyor; KB'de zafer koşulları (TC yıkımı, beraberlik, Harika 60 sn, teslim, hükmen, 20 sn bekleme) ve her teknolojinin TR+EN "nerede araştırılır + çağ" satırı.
- **Doğrulama (28 Kasım gece):** Unity derleme 0 hata, EditMode **788/789 (1 atlanan), 0 hata**; pytest **716 passed**; Play (MainMenu → Tek Oyuncu): kaynaklar 200/200/100/100, TC Çağ I'de işçi üretiyor, TC inşası "Gereksinim: Çağ 3", menü aç/kapa, Türkçe soru → Laya kartı + Groq cevabı 3.5 sn, tehdit kartı (karşı birim + garnizon, Reddet durum değiştirmedi), Ana Menüye Dön temiz. Gerçek Esc tuşu ve 2 PC **doğrulanmadı**. Held-out değerlendirme P6/P7 sonrası **koşulmadı** (heldout6, Groq kotası yenilenince).
- **Bu değişiklikler stage edildi**, commit Can'da.
- **Stage sonrası Can'ın yapacağı:** commit → push → PR → merge. Sonra yeni iş için main'den yeni branch.

---

## 8. Bilinen açık sorunlar / riskler (öncelik sırasıyla)

1. **2 PC testi yapılmadı (en büyük risk).** Bölüm 9.3 listesine göre Can + Arda yapacak.
2. **Groq günlük kotası (200k token/gün ≈ 70 soru).** Demo öncesi kotayı koru; demo günü prova için Groq harcama. Kota biterse Ollama'ya düşer (kalite düşer).
3. **Ollama yedeği zayıf:** sahte onay mesajında "50.000 odun ekleniyor" yazdı (gerçekte kaynak değişmedi). P7 bunu router'da engelliyor — doğrula.
4. AI cevaplarında kalan zayıflıklar (heldout5): model doğru KB belgesini görmezden gelebiliyor; bazen sayı uyduruyor; zafer koşulu belgesi eksikti (P7). Groq açıkken son bir değerlendirme turu (heldout6) gerekiyor.
5. 2123 ağacın her birinde carving NavMeshObstacle var → FPS/yükleme süresi 2 PC'de ölçülmeli. NavMesh asset en son 22 Kasım'da üretildi (yeni ormanlarla uyumu canlı kontrol edilmeli).
6. Ağaç "straggler"ları (TC'ye 11-17 m) çakışma kontrolü olmadan konuyor → TC/altın/spawn noktasını engelleyip engellemediği kontrol edilmeli.
7. "Efektler" ses ayarı listener sesini kullanıyor → sesleri ve ambiyansı da kısıyor (küçük).
8. Laya bazen saldırı yokken "işçi üret" diyor (normal ekonomi davranışı); tehdit kartında artık karşı birim öneriyor.
9. Repo kökünde Arda'nın `screenshot_*.png` dosyaları olabilir → teslimden önce kaldırılmalı (Arda'ya sor).
10. Çeşitli küçükler: Ahır modeli farklı art pack; açılışta "no valid NavMesh" uyarıları; Free Fire VFX demo prefab'ında eksik iç prefab; `units.json` atlı okçuda mızraklı hem güçlü hem zayıf listesinde (Arda'ya iletilecek).

---

## 9. Kalan işler — sıralı yol haritası (gün bölmeden, sırayla, en erken bitir)

### 9.1 Batch P'yi bitir (Claude bu gece yapıyor)
- [x] P6 + P7 bitti, doğrulandı, stage edildi → Can commit/push/PR/merge.

### 9.2 Son AI değerlendirmesi (Groq kotası yenilenince, 29 Kasım öğlene kadar)
- [ ] `evaluation/adversarial_heldout6.jsonl`: 30 yeni soru (önceki setlerden kopya/benzetme YOK), beklentiler önce yazılır, `LLM_PROVIDER=groq-first`, dakikada kotaya takılmamak için aralıklı, **elle puanlama**, `results/adversarial.md`'ye "Doğrulama 6" bölümü.
- [ ] Bu turdan sonra Groq ile toplu test **yok** (demo için kota).
- [ ] Gerekirse yalnız deterministik düzeltmeler (held-out soruları görmeyen ajan ile).

### 9.3 2 PC testi (Can + Arda, insan işi) — kontrol listesi hazırlanacak (N2)
- Menüden Oda Kur / Odaya Katıl, oda bulunamadı mesajı, ayrılma/kopma, tekrar katılma, geç katılma.
- Host ve client'ta: işçi toplama, inşa, üretim (client'ta yeni üretilen birim yürüyor mu), savaş senkronu, ölüm/enkaz, kapı düşmanı engelliyor mu, aynı noktaya iki oyuncu bina koyma.
- Client: Cami şifası (halka, ses, bekleme süresi, kırmızı imleç menzil dışı), otomatik ekim (60 odun düşüyor mu), çağ atlama (can çubukları doğru, sahte saldırı uyarısı yok), teknoloji araştırma, kapı/tarla yıkımı.
- AI: client'ta K paneli, Laya kartı, LLM cevabı, onay → "[..] host yanıtı bekleniyor" → [OK]; tehdit kartı client'ta çıkıyor mu.
- Sesler, müzik, Harika geri sayımı client'ta, zafer/yenilgi/teslim iki tarafta.
- FPS ve yükleme süresi (2123 ağaç).
- Gerçek Esc tuşu ve fare ile menü.

### 9.4 Teslim belgeleri (N paketi) — dokümanlar, oyuna dokunmaz
- [ ] **N1 — Teslim kontrol listesi:** PDF §13 (9 senaryo) + §14.1 (teslimler) + §15 (rubrik) satır satır → durum (hazır/eksik) + kanıt yolu (dosya/ekran görüntüsü/test) → `docs/deliverables_checklist.md`.
- [ ] **N2 — Demo günü kılavuzu + 2 PC test listesi:** `docs/demo/runbook.md`: kurulum sırası (Unity kapalı/temiz build, Ollama ısıtılmış ama Unity ile aynı anda yük bindirmeden, gateway başlat, `gateway_token.txt` exe yanında, `LLM_PROVIDER=groq-first`, Error Pause kapalı), 9 senaryonun her biri için tıklama tıklama adımlar + ne söylenecek, sorular arası 20-25 sn, B planı (Groq düşerse Ollama; ağ düşerse tek PC host+client), yedek video kaydı.
- [ ] **IEEE rapor (A4):** Bölüm 1.3'teki başlıklar. Kaynaklar: `Assets/Plan/gameplan.md`, `ai/README.md`, `ai/contracts/`, `evaluation/results/*.md` (summary, compare-models, laya, adversarial), `docs/evidence/*.png`, `evaluation/security-tests.md`. Mimari diyagramı ekle. Sınırlamaları dürüst yaz (Ollama yedeği zayıf, Groq kotası, 2 PC test kapsamı).
- [ ] **Sunum slaytları:** problem → oyun → mimari → multiplayer otorite → MCP araçları → RAG → ActionPlan + onay → güvenlik testi → değerlendirme tablosu + bir hata ve nasıl düzeltildi (ör. K1 held-out ezber hatası: 69/70 görülen vs 19/30 held-out → genel router düzeltmesi → 28/30) → sonuç.
- [ ] **Mimari doküman** (rapordan ayrı kısa sürüm olabilir) + MCP araç dokümantasyonu (her araç: amaç, girdi/çıktı şeması, örnek).
- [ ] **Yedek demo videosu** (PDF "strongly recommended").
- [ ] Son temizlik: repo kökündeki ekran görüntüleri, Arda'nın test nesneleri/sahne kalıntıları (varsa), `TASKS.md` güncel.
- [ ] **Son build** (temiz, Release), iki PC'de dene, `..\Builds\Emberfront\` + `gateway_token.txt` + kurulum talimatı.

### 9.5 Arda'nın kalan işi
- Kamera/zoom dengelemesi (TASKS 2.1 / 7.41) — **ayrı branch + ayrı commit**, beğenilmezse geri alınır. Arazi tepeleri (2.2/7.42) ve rastgele harita/TC (7.40) **iptal** (Can kararı, 27 Kasım).
- Müzik sesi: Can "iyi, kalsın" dedi (TASKS 6.9).

---

## 10. Devralan ajan için çalışma protokolü (her işte bu adımlar)

1. **Hazırlık:** `git status` temiz mi? Değilse kimin değişikliği olduğunu anla; Can'ınsa dokunma, sor. Güncel main'den yeni branch aç (Bölüm 2.1).
2. **Oku:** işin dokunduğu dosyaları ve **çağıranlarını** oku (grep). GameData'daki gerçek değerleri kontrol et. Tahminle kod yazma; kurulu paket sürümünü (Fusion, MCP) doğrula.
3. **Planla:** hangi dosyalar değişecek, ne bozulabilir (MP client tarafı, AI KB, testler). Fusion kuralı, sahne kuralı, GameData kuralı ihlali var mı?
4. **Uygula:** en küçük tam değişiklik. Yeni mantığa küçük test (EditMode veya pytest).
5. **Doğrula (zorunlu):**
   - C# değiştiyse: Unity derleme 0 hata → tam EditMode (SessionState ayarlı) → ilgili Play kontrolü (MainMenu → Tek Oyuncu).
   - Python değiştiyse: tam pytest yeşil; GameData değiştiyse KB yeniden üret.
   - AI davranışı değiştiyse: Groq kotasını düşünerek küçük kendi deneme sorularınla (held-out setleri görmeden).
   - MP etkileniyorsa: 2 PC test listesine ekle (tek PC'de host/client da dene: build host + Editor client).
6. **Temizle:** geçici dosyaları sil (`Assets/Temp` vb.), editör gürültüsünü geri al, gateway'i kapat, Play modundan çık, sahneyi kaydetme.
7. **Stage + rapor:** gerçek değişiklikleri stage et, Can'a dosya listesi + test kanıtı + doğrulanmayanlar + Conventional Commit önerisi. **Commit etme.**
8. **TASKS.md:** iş bittiyse ilgili maddeyi `[x]` yap (Can onayladıktan sonra).

### 10.1 ASLA yapma listesi
- commit / push / merge / PR / rebase / revert-commit / amend.
- `ai/.env` veya herhangi bir sırrı açmak/yazdırmak.
- `.unity/.prefab/.asset`'i elle düzenlemek; sahneyi izinsiz kaydetmek.
- `Core`/`Gameplay`'e `using Fusion;` eklemek.
- GameData denge değerlerini izinsiz değiştirmek.
- Testi geçirmek için testi gevşetmek / silmek / `skip` etmek (kanıtlı eskime hariç, nedenini yazarak).
- Held-out değerlendirme sorularını görüp onlara göre düzeltme yapmak (ezber = hile).
- Unity açıkken Ollama modelini yüklemek; Groq ile gereksiz toplu test.
- `git clean -x`, `git reset --hard`, geniş `taskkill` filtresi.
- Kapsam dışı "iyileştirmeler", yeni bağımlılık eklemek.

### 10.2 Ne zaman durup Can'a sorulur
- Bir karar tasarım/kapsam/denge kararıysa.
- Bir test yeniden üretilebilir şekilde başarısızsa ve kök nedeni senin değişikliğin değilse.
- Unity bir modal pencerede takılıysa (Can tıklamalı).
- Arda'nın dosyasında büyük değişiklik gerekiyorsa.
- Silme/geri alma gerekiyorsa ve dosya Can'a aitse.

---

## 11. Sık düşülen tuzaklar
- Unity "modified externally" penceresi tüm CLI'yi kilitler → Can **Reload**.
- `unity command eval` 5 sn'de zaman aşımı verir ama iş biter → sonucu ayrıca doğrula.
- Enter Play Mode Options: domain/scene reload kapalı → static'leri `RuntimeInitializeOnLoadMethod(SubsystemRegistration)` ile sıfırla.
- Fusion sahnedeki NetworkObject'leri Play/kaydetmede "bake" eder; editörde offline oynayıp sonra Host/Join yapmak "Behaviour count mismatch"e yol açıyordu → lobi Host/Join sahneyi yeniden yükler (çözüldü).
- `RTSCameraController.OnValidate` sahne kaydında kamera satırlarını yeniden yazar (küçük diff).
- Git `core.autocrlf=true` → KB `.md` dosyalarında satır sonu farkı; test metni normalize ediyor.
- Gateway'in eski süreci portu tutarsa yeni kod çalışmaz (Errno 10048) → `agent_version` kontrolü.
- Windows 260 karakter yol sınırı: `ThirdParty/Animations/.../Unity Demo Scenes` altındaki değişiklikler gürültüdür.
- Groq 429: dakika (TPM) ve gün (TPD) limiti ayrı; TPD dolunca saatlerce gelmez.
- Arda'nın `TestBuildingsSetup` editor kancası test sırasında sahneyi değiştirebilir → SessionState bayrağı.
- Fallback katalog (`BuildingPlacementManager` `AddCatalogEntry`) taş maliyeti içermez → gerçek maliyet her zaman JSON'dan.

## 12. Kısa sözlük
- **Laya:** hızlı kNN karar katmanı (ms). **Router:** soruyu oyun/engelli/konu dışı diye ayıran filtre. **KB:** RAG bilgi tabanı. **Held-out:** düzeltmeyi yapanın görmediği test seti. **Soft mask / legal mask:** Laya'nın önerebileceği hamleleri daraltan kurallar (legal = yapılabilir mi; soft = mantıklı mı). **Host-authoritative:** oyun gerçeğine yalnız host karar verir. **Proxy:** client'taki, durumu host'tan gelen kopya nesne. **Batch:** birlikte yapılıp birlikte doğrulanan iş paketi (O, P, N…).

---

> **Son söz:** Bu proje çalışıyor ve iyi durumda. Görevin onu daha iyi yapmak değil, önce **bozmamak**, sonra kalan işleri **kanıtla** bitirmek. Emin değilsen dur ve Can'a sor.

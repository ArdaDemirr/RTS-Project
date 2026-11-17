# AGENTS.md — Emberfront (CSE-377 RTS)

## Ne inşa ediyoruz
Unity 6 + Photon Fusion 2 (Host Mode) multiplayer RTS + Python MCP/LLM/RAG "AI Commander".
Kaynak plan: `Assets/Plan/gameplan.md`. Görev verilince ilgili Task ID'nin bulunduğu bölümü oku (ör. "Task N3", "Task P0.7").

## 📌 Canlı Görev Listesi & Yol Haritası (Single Source of Truth)
Projede herhangi bir geliştirme yapmadan önce veya kullanıcı **"sırada ne var?"**, **"yapılacak ne var?"** dediğinde **MUTLAKA repo kökündeki `TASKS.md` dosyasını kontrol edin**.
- Tüm aktif backlog, öncelikler ve AoE3 referans tasarımları `TASKS.md` içerisindedir.
- Bir görevi tamamladığınızda `TASKS.md` içindeki ilgili maddeyi işaretleyin ve "Tamamlananlar" bölümüne taşıyın.
- Hem Arda'nın hem Can'ın agentları bu listeyi tek ortak gerçeklik kaynağı olarak kullanır.

## Değiştirilemez kararlar
- Unity 6.0.x (URP 3D)
- Photon Fusion 2 Host Mode (NGO/PUN yok)
- Python 3.10+ / 3.12 + resmi MCP SDK
- GameData JSON tek doğruluk kaynağı (`Assets/_Project/Resources/GameData/*.json`)
- Namespace kuralı: `Emberfront.<Modül>`
- Saf kural katmanı: `Core` ve `Gameplay` içinde `using Fusion;` **kesinlikle yasaktır**. Fusion yalnızca `Emberfront.Network` asmdef'inde yaşar (Sync Adapter deseni).

## Sahiplik (dokunma sınırı)
- `Scripts/Core/**`, `GameData` şeması → Ortak onay ([AB]).
- `Scripts/Gameplay/**`, `Art/**`, `Scenes/Sandbox_Arda_*.unity` → Arda ([A]).
- `Scripts/Network/**`, `Scripts/AI/Gateway/**`, `Scripts/AI/UI/**`, `ai/**`, `evaluation/**`, `tools/**`, `Scenes/Sandbox_Can_*.unity` → Can ([B]).
- `Scenes/Game.unity` → Yalnızca entegrasyon günlerinde ortak düzenlenir.

## Kesin kurallar
1. Fusion/MCP API'lerini hafızandan yazma; kurulu paket sürümünü doğrula.
2. `.unity`, `.prefab`, `.asset`, `.mat`, `.anim` dosyalarını elle metin olarak düzenleme; Editor script yaz veya kullanıcıya numaralı adımlarla bildir.
3. Yeni `.cs` için `.meta` üretme (Unity otomatik üretir); bir dosyayı taşırken/silerken `.meta`'sını birlikte taşı/sil.
4. Sır (API key, token, Photon AppId) commit etme.
5. Her görev sonunda zorunlu rapor:
   - (a) Eklenen/değişen dosyalar listesi
   - (b) Nasıl test edildi (komut / sahne / sonuç)
   - (c) İnsanın Unity'de elle yapması gerekenler
   - (d) Bilinen eksikler / riskler
   - (e) Sonraki mantıklı Task

## Test
- Python: `pytest ai/`
- Unity: EditMode testleri (`Assets/_Project/Tests/EditMode/`)
- CI-lite: `tools/pre-push.ps1`

## Git
- Branch: `feat/<TaskID>-kısa-ad` veya geliştirici dalı (`Can`). Commit: Conventional Commits.

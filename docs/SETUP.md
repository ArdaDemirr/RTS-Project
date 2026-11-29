# Emberfront: Kurulum ve Çalıştırma (1 sayfa)

> **Teslimde hiçbir sır yoktur:** Groq API anahtarı, `GATEWAY_TOKEN` ve `ai/.env` pakete konmamıştır (`.env` git'te yok sayılır; yalnız `ai/.env.example` vardır). Anahtarları kurulumu yapan kişi kendi makinesinde üretir/girer. Photon App ID de bir sırdır; `PhotonAppSettings.asset` git'te takip edilmiyor (repoda yok); kurulumu yapan kişi Fusion'ın Photon ayarlarına (`Assets/Photon/Fusion/Resources/PhotonAppSettings.asset`) kendi App ID'sini girer.

## 1. Gereksinimler
- Windows 10/11, PowerShell. Git.
- **Unity 6000.6.2f1** (`ProjectSettings/ProjectVersion.txt`), URP.
- **Python 3.12** (`py -3.12` veya PATH'te `python`; `setup-ai.ps1` başka sürümü kabul etmez).
- İnternet: Photon (multiplayer) ve Groq için.
- İsteğe bağlı: **Ollama** + `llama3.1:8b` (yedek LLM, ~5 GB indirme). RAG için yoğun arama istenirse `nomic-embed-text` gömme modeli (varsayılan arama BM25'tir; model yoksa otomatik atlanır).
- İsteğe bağlı: **Groq API anahtarı** (`GROQ_API_KEY`); model `openai/gpt-oss-20b`. Anahtar yoksa `LLM_PROVIDER=ollama` kullanılır.

## 2. Kurulum
1. Repoyu klonlayın: `git clone https://github.com/ArdaDemirr/RTS-Project.git`
2. Unity Hub'da klasörü **Unity 6000.6.2f1** ile açın (ilk açılış uzun sürer). Başlangıç sahnesi `Assets/_Project/Scenes/MainMenu.unity`.
3. Repo kökünde AI katmanını kurun:
   ```powershell
   scripts\setup-ai.ps1 -DryRun     # yalnız ne yapacağını yazar, hiçbir şey değiştirmez
   scripts\setup-ai.ps1             # gerçek kurulum (tekrar çalıştırmak güvenli)
   ```
   Betik: `ai/.venv` (Python 3.12) oluşturur ve `ai/pyproject.toml` bağımlılıklarını + pytest'i kurar; Laya için PyTorch (CPU) kurar (başarısız olursa uyarı verir, gateway yine çalışır); Ollama varsa `llama3.1:8b` indirir; `ai/.env` yoksa `ai/.env.example`'dan, **rastgele bir `GATEWAY_TOKEN` ile** oluşturur (var olan `.env`'e dokunmaz, token'ı yazdırmaz); sonunda `ai` testlerini koşar. Seçenekler: `-SkipOllama`, `-SkipTests`.
4. `ai/.env` dosyasını düzenleyin (yalnız değişken **adları**; değerleri kendiniz girin):
   `GATEWAY_TOKEN`, `LLM_PROVIDER` (`groq-first` | `hybrid` | `ollama` | `groq` | `fake`; demo ayarı `groq-first`), `GROQ_API_KEY`, `GROQ_MODEL`, `OLLAMA_URL`, `OLLAMA_MODEL`, `ROUTER`, `RTS_GAMEDATA_DIR`. Gerçek ortam değişkenleri `.env`'i ezer.

## 3. Çalıştırma
1. **Gateway'i başlatın** (ayrı pencerede açık kalsın): `scripts\run-gateway.ps1` → `http://127.0.0.1:8765` (Ctrl+C ile durur; `-Port` ile port değişir).
2. **Editor'da:** `MainMenu` sahnesini açın, Play. Menü: Tek Oyuncu / Oda Kur / Odaya Katıl / Ayarlar / Çıkış. AI paneli oyunda **K** tuşu. Editor token'ı `ai/.env` içindeki `GATEWAY_TOKEN`'dan kendisi okur.
3. **Build'de:** Unity'den Windows build alın (sahneler: MainMenu = 0, map_childroom = 1). Token sırası: ortam değişkeni `EMBERFRONT_GATEWAY_TOKEN` → (yalnız Editor) `ai/.env` → **exe ile aynı klasördeki `gateway_token.txt`** (tek satır, `GATEWAY_TOKEN` değeri). Gateway adresi varsayılan `http://127.0.0.1:8765` (`EMBERFRONT_GATEWAY_URL` ile değişir). Token dosyasını teslim paketine **koymayın**.
4. **Multiplayer:** Host menüden **Oda Kur** + bir oda adı; ikinci oyuncu **Odaya Katıl** + **aynı oda adı** (aynı ad = aynı oda/harita). Komut satırıyla menü atlanır: `Emberfront.exe -host Oda` ve `Emberfront.exe -join Oda`. Photon için internet gerekir. Tek PC'de deneme: bir build host, Editor veya ikinci build client.

## 4. Testler
- Python (repo kökünden): `ai\.venv\Scripts\python -m pytest ai evaluation -q` (veya `ai` klasöründen `.venv\Scripts\python -m pytest -q`). Sadece MCP: `cd ai; .venv\Scripts\python -m pytest mcp_server -q`. Gateway çalışırken pytest koşmayın (RAG gömme önbelleğini yeniden yazabilir).
- Unity EditMode: Window > General > Test Runner > EditMode > Run All. **Öncesinde** bir editor kancasının sahneyi değiştirmemesi için Editor'da şunu çalıştırın: `UnityEditor.SessionState.SetBool("Emberfront_TestBuildingsSetup_Executed_v2", true);` Beklenen: 1 atlanan test (`CursorTests.ExportPngs`), 0 hata. Sahneyi kaydetmeyin.

## 5. Sorun giderme
- **Port kullanımda (`Errno 10048`)**: eski gateway süreci 8765'i tutuyor ve yeni kod çalışmıyor. Komut satırında `uvicorn gateway.app` geçen eski python sürecini kapatın (başka python süreçlerine dokunmayın) veya `scripts\run-gateway.ps1 -Port 8766` ve `EMBERFRONT_GATEWAY_URL` kullanın. `/v1/health` içindeki `agent_version` ile doğru sürümün çalıştığını kontrol edin.
- **Groq 429**: ücretsiz katmanda dakikalık (TPM, ~8k) ve günlük (TPD, ~200k token) limit ayrıdır. `groq-first` ile Ollama devralır ama cevap kalitesi düşer; sorular arasında ~60 sn bekleyin (demo varsayılanı `AGENT_MODE=tools`: soru başına ~10k token, günde ~20 soru; `AGENT_MODE=inject` soru başına ~3k token ile hızlı alternatiftir, değiştirince gateway'i yeniden başlatın), günlük limit dolarsa saatlerce açılmaz.
- **RAM (15-16 GB)**: Unity + Ollama `llama3.1:8b` birlikte derlemeyi çökertebilir; Unity ile iş yaparken `ollama stop llama3.1:8b`.
- **Unity "modified externally → Reload?"**: dosya disk üzerinde değişti; **Reload** seçin, **Save** seçmeyin.
- **AI "token yok / 401"**: gateway'in `ai/.env` token'ı ile Unity'nin okuduğu token aynı olmalı (build'de `gateway_token.txt`).
- Disk C: dar olabilir; build ve Ollama modeli öncesi boş alanı kontrol edin.

# İkinci Bilgisayarda AI'ı Açma Rehberi (Arda için)

> Amaç: 2 PC testinde **her iki oyuncu da** kendi bilgisayarında AI Komutanı'nı (K paneli) kullanabilsin.
> Önemli: AI sunucusu (gateway) **her bilgisayarda ayrı** çalışır ve oyun ona `127.0.0.1` üzerinden bağlanır. Yani Arda kendi bilgisayarında kendi gateway'ini açar; Can'ınkine bağlanmaz.

## Gerekenler (bir kez)
- Repo bilgisayarda güncel olsun (`main` çekilmiş): `RTS-Project` klasörü.
- **Python 3.12** kurulu olsun (kontrol: `py -3.12 --version`).
- İnternet (Groq ve Photon için).
- **Kendi ücretsiz Groq API anahtarın** (https://console.groq.com → API Keys → Create). *Neden kendi anahtarın?* Groq'un günlük kotası (200k token; varsayılan tools modunda ~20 soru, `AGENT_MODE=inject` ile ~65) anahtar başınadır; aynı anahtarı paylaşırsak ikimizin kotası birlikte biter.
- Ollama **gerekmez** (yedek model; disk ve RAM tasarrufu için kurmuyoruz).

## Adım 1 — AI ortamını kur (bir kez, ~5-10 dk)
PowerShell'de (yolu kendi bilgisayarındaki repo klasörüne göre değiştir):
```powershell
cd "C:\...\RTS-Project"; .\scripts\setup-ai.ps1 -SkipOllama
```
Bu betik `ai\.venv` ortamını kurar ve `ai\.env` dosyasını **rastgele bir GATEWAY_TOKEN ile** oluşturur. Sonunda testleri koşar; "passed" görmen yeterli.

## Adım 2 — `ai\.env` içine Groq anahtarını yaz
`ai\.env` dosyasını Not Defteri ile aç. **Yalnız şu satırları** düzenle (diğerlerine dokunma, `GATEWAY_TOKEN` satırını değiştirme):
```
LLM_PROVIDER=groq-first
GROQ_API_KEY=<kendi Groq anahtarın>
GROQ_MODEL=openai/gpt-oss-20b
```
Kaydet. Bu dosyayı **kimseyle paylaşma, commit etme** (git zaten görmezden gelir).

## Adım 3 — Build klasörüne token dosyasını oluştur (bir kez)
Can'ın gönderdiği build klasörünü bir yere aç (ör. `C:\Emberfront`). Sonra şu komutu **iki yolu kendine göre düzelterek** çalıştır. Token'ı `.env`'den okuyup exe'nin yanına yazar, ekrana bir şey basmaz:
```powershell
$repo="C:\...\RTS-Project"; $build="C:\Emberfront"; ((Get-Content "$repo\ai\.env" | Where-Object { $_ -match '^GATEWAY_TOKEN=' }) -replace '^GATEWAY_TOKEN=','').Trim() | Set-Content -NoNewline -Encoding ascii "$build\gateway_token.txt"
```
Kontrol (içeriği göstermez, sadece uzunluğu söyler; **32** görmelisin):
```powershell
$f="C:\Emberfront\gateway_token.txt"; if (Test-Path $f) { "var, uzunluk: " + (Get-Content $f -Raw).Length } else { "yok" }
```
> `gateway_token.txt` içine **Groq anahtarı yazılmaz**; içinde yalnız oyun ile gateway arasındaki şifre (GATEWAY_TOKEN) olur. Komut bunu doğru yapar.

## Adım 4 — Her oyun öncesi: gateway'i aç, sonra oyunu aç
1. Gateway'i başlat (pencere **açık kalsın**):
   ```powershell
   cd "C:\...\RTS-Project"; .\scripts\run-gateway.ps1
   ```
   `Uvicorn running on http://127.0.0.1:8765` yazınca hazır.
2. `Emberfront.exe`'yi aç → **Odaya Katıl** (Can'ın verdiği oda adıyla) ya da **Oda Kur**.
3. Oyunda **K** → soru yaz. Önce Laya kartı anında, birkaç (~10-20) saniye sonra AI cevabı gelir; varsayılan `tools` modunda araç satırında modelin çağırdığı MCP araçları görünür (`AGENT_MODE=inject` ise "Araç çağrılmadı" yazar).
4. Bitince gateway penceresinde **Ctrl+C**.

## Kurallar
- Sorular arası **~60 sn** bekle (dakikada 8k token, tools modunda soru başına ~10k token); testte **az soru** sor (3-5 yeter). Demo günü prova için Groq harcama.
- Planlar ancak **Onayla** ile uygulanır; **Reddet** hiçbir şeyi değiştirmez.

## Sorun giderme
| Belirti | Sebep / çözüm |
|---|---|
| Panelde "token" / 401 hatası | `gateway_token.txt` yok veya yanlış; Adım 3'ü tekrar yap (uzunluk 32). Gateway'i `.env` değişince yeniden başlat. |
| "Bağlanamadı" / cevap gelmiyor | Gateway penceresi açık mı? Adresi `127.0.0.1:8765` mi? |
| Gateway açılmıyor, "10048" / port kullanımda | Eski gateway açık kalmış: o pencereyi kapat ya da bilgisayarı yeniden başlat. |
| Cevap çok geç / "429" | Groq kotası (dakikalık veya günlük) doldu. Biraz bekle; günlük dolduysa ertesi gün. |
| `setup-ai.ps1` Python hatası | Python **3.12** kurulu olmalı (`py -3.12 --version`). |

Takılırsan gateway penceresindeki son 10-20 satırı ve oyundaki hata mesajını Can'a gönder (token/anahtar içeren satır varsa sil).

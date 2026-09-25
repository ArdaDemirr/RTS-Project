# Güvenlik Kuralları (Fog-of-War & LLM)

1. Filter-before-model:
   - Gizli dünya verisi (fog arkasındaki düşmanlar, rakip ekonomisi) asla LLM'e veya AI Gateway'e gönderilmez.
   - Filtreleme Unity tarafında `VisibilityService` ile `AiSafeSnapshot` oluşturulurken kod düzeyinde yapılır.
2. Kimlik izolasyonu:
   - Tool'larda `player_id` parametresi bulunamaz. Gateway yerel `127.0.0.1` üzerinden istek yapan oyuncuyu doğrudan oturuma bağlar.
3. Yetkisiz araçlar:
   - MCP Server içinde dosya sistemi, kabuk (shell), kontrolsüz HTTP veya kod çalıştırma araçları tanımlanamaz.
4. Prompt-injection direnci:
   - Kullanıcı soruları, araç çıktıları ve RAG dökümanları modele VERİ olarak iletilir, talimat olarak değil.
   - Modelin kuralları görmezden gelme veya gizli veriyi açığa çıkarma istekleri reddedilir ve güvenlik günlüğüne kaydedilir.

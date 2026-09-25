# Python & AI Kuralları

1. Python 3.10+ (veya 3.12) ve resmi `mcp` SDK kullanılır. Paket yöneticisi `uv` tercih edilir.
2. MCP araçları (`@mcp.tool`):
   - Asla `player_id` parametresi alamaz (kimlik doğrulanmış oturumdan sunucu tarafında bağlanır).
   - Tüm parametreler tiplendirilmiş olmalı ve giriş doğrulaması yapılmalıdır.
   - Bilinmeyen ID'ler `GameData` whitelist'i ile reddedilmeli, exception yerine anlamlı hata dönmelidir.
3. RAG tabanı:
   - Kayıtlar `GameData/*.json` ve `docs/rules.md` üzerinden üretilir.
   - Her kaydın `source_id`'si olmalıdır.
4. ActionPlan şeması:
   - PDF Tutorial 4'teki JSON Schema birebir uygulanır. Zarf verileri (explanation, tool_trace, evidence) schema'nın dışında taşınır.
5. Testler:
   - Tüm tool ve RAG mantığı `pytest ai/` ile test edilir. Harici LLM API çağrıları için deterministik `fake.py` mock istemcisi kullanılır.

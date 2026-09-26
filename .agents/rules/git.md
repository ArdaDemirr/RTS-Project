# Git ve İş Akışı Kuralları

1. Branch Modeli:
   - `main`: Her zaman demoya hazır, korumalı dal.
   - `develop`: Entegrasyon dalı.
   - `Can` ve `Arda`: Geliştirici dalları veya `feat/<TaskID>-kisa-ad` feature dalları.
2. Commit Formatı (Conventional Commits):
   - `feat(P0.7): implement Core command contracts`
   - `fix(N3): validate RPC payload length`
   - `test(P0.8): add GameData loading unit tests`
   - `docs: update setup guide`
3. Push Öncesi Kontrol:
   - Değişiklikleri pushlamadan önce `tools/pre-push.ps1` çalıştırılmalı ve testlerin yeşil olduğu doğrulanmalıdır.

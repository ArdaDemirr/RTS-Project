# CLAUDE.md — Emberfront RTS

## 📌 Canlı Görev Listesi & Yol Haritası (Single Source of Truth)
Projede herhangi bir geliştirme yapmadan önce veya kullanıcı **"sırada ne var?"**, **"yapılacak ne var?"**, **"listeyi ver"** dediğinde **MUTLAKA repo kökündeki `TASKS.md` dosyasını kontrol edin**.
- Tüm aktif backlog, AoE3 tasarım referansları ve öncelikler `TASKS.md` dosyasında listelenmiştir.
- Bir görevi tamamlayıp commit ettiğinizde `TASKS.md` içerisindeki ilgili kutucuğu `[x]` yapın ve "Tamamlananlar" bölümüne taşıyın.

## Temel Proje Kuralları & Sahiplik
Detaylı agent kuralları, namespace standartları ve sahiplik sınırları için lütfen repo kökündeki [AGENTS.md](file:///c:/Users/PC/Desktop/RTS-Project/AGENTS.md) dosyasını okuyun.
- Unity 6 + URP 3D
- `Core` ve `Gameplay` katmanlarında `using Fusion;` kesinlikle yasaktır (Fusion sadece `Emberfront.Network` içinde yaşar).

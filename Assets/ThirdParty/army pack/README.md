# Plastic Toy Soldiers Army Pack (Classic Green Edition)
*CSE-377 RTS Project Asset Extension*

---

## 1. Overview
Bu paket, Unity 6 ve Blender kullanılarak hazırlanmış, klasik retro yeşil plastik oyuncak asker (Green Army Men) temalı tam kapsamlı bir 3D birim ve ekipman kütüphanesidir. 

Tüm modeller **Imphenzia Low-Poly Palette** (`ImphenziaPixPal`) standardını takip eder; tek materyal ve tek doku ile maksimum performans (sıfır draw-call fazlalığı) sağlar.

---

## 2. Klasör Yapısı
```
army pack/
├── Core/
│   ├── Materials/         # Unity URP materyalleri için ayrılmış alan
│   └── Textures/          # Ortak renk paleti dokuları
│       ├── ImphenziaPixPal_BaseColor.png
│       ├── ImphenziaPixPal_Attributes.png
│       └── ImphenziaPixPal_Emission.png
├── Models/
│   ├── Characters/        # Hazır kuşanılmış ve iskeletli karakter modelleri
│   │   ├── GreenSoldier_Base.fbx         (Temiz gövde, iskeletli)
│   │   ├── GreenSoldier_Swordsman.fbx    (Kılıçlı Asker)
│   │   ├── GreenSoldier_Spearman.fbx     (Mızraklı Asker)
│   │   ├── GreenSoldier_Archer.fbx       (Oklu Asker + Sadak + Yay)
│   │   ├── GreenSoldier_Rifleman.fbx     (M1 Garand Tüfekli Asker)
│   │   ├── GreenSoldier_Cavalry.fbx      (Atlı Kılıçlı Süvari)
│   │   └── GreenSoldier_HorseArcher.fbx  (Atlı Okçu)
│   ├── Mounts/            # Binek modelleri
│   │   └── ToyHorse.fbx                  (Plastik Oyuncak At)
│   └── Weapons/           # Modüler silah ve aksesuar parçaları
│       ├── Sword.fbx                     (Piyade/Süvari Kılıcı)
│       ├── Spear.fbx                     (Mızrak)
│       ├── Bow.fbx                       (Yay)
│       ├── Arrow.fbx                     (Ok)
│       ├── Quiver.fbx                    (Sadak - Ok Çantası)
│       ├── M1Garand.fbx                  (Tüfek)
│       ├── Axe.fbx                       (Balta)
│       ├── Colt1911.fbx                  (Tabanca)
│       ├── Shovel.fbx                    (Kürek)
│       ├── AmmoBelt.fbx                  (Mühimmat Kemeri)
│       └── GreenHelmet1.fbx              (Asker Miğferi)
├── lineup_preview.png     # Genel birim dizilimi görseli
├── preview_archer.png     # Okçu stüdyo render'ı
├── preview_cavalry.png    # Süvari stüdyo render'ı
└── README.md              # Bu dokümantasyon
```

---

## 3. Unity Entegrasyonu ve Kurulum

### A. Karakter İskeleti (Humanoid Rig)
- Unity Projenizde `Models/Characters/*.fbx` dosyalarını seçin.
- Inspector'da **Rig** sekmesine gidin.
- **Animation Type** ayarını `Humanoid` olarak seçin ve **Apply** deyin.
- İskelet 62 kemikli tam standart Humanoid yapısına sahip olduğundan, Mixamo veya Unity Asset Store'daki tüm yürüme, koşma, kılıç sallama, ok atma ve nişan alma animasyonları anında çalışır.

### B. Materyal Kurulumu
- `Core/Materials` altında bir URP Lit materyali oluşturun.
- **Base Map** slotuna `Core/Textures/ImphenziaPixPal_BaseColor.png` dokusunu atayın.
- **Smoothness** değerini `0.65 - 0.75` arasına ayarlayarak o parlak, pürüzsüz klasik döküm yeşil plastik oyuncak hissini elde edin.
- Karakter ve silah FBX'lerinin materyal slotuna bu tek materyali bağlayın.

### C. Modüler Kullanım (Opsiyonel)
İsterseniz oyun motoru içinde dinamik silah değiştirmek için `GreenSoldier_Base.fbx`'i sahneye koyup, `Hand_R` veya `Hand_L` kemiğinin altına `Weapons/` klasöründeki istediğiniz silahı prefab/child olarak takabilirsiniz.

---

## 4. Birim Özellikleri & Silah Eşleşmeleri
| Birim | Silah(lar) | Başlık | Binek | Açıklama |
| :--- | :--- | :--- | :--- | :--- |
| **Swordsman** | Sword | GreenHelmet1 | - | Yakın dövüş piyadesi |
| **Spearman** | Spear | GreenHelmet1 | - | Anti-süvari / menzilli yakın dövüş |
| **Archer** | Bow, Arrow, Quiver | GreenHelmet1 | - | Uzak menzil okçu birliği |
| **Rifleman** | M1 Garand, AmmoBelt | GreenHelmet1 | - | Ateşli silahlı piyade |
| **Cavalry** | Sword | GreenHelmet1 | ToyHorse | Hızlı akıncı süvari |
| **Horse Archer** | Bow, Arrow, Quiver | GreenHelmet1 | ToyHorse | Hareketli menzil süvarisi |

---
*Created via Blender MCP & Antigravity for Emberfront RTS.*

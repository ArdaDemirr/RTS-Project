# 📋 Emberfront RTS — Canlı Görev Listesi & Yol Haritası (Master Task List)

> **⚠️ AGENTLAR İÇİN ZORUNLU KURAL (MANDATORY RULE FOR ALL AGENTS):**
> 1. Projede herhangi bir geliştirme yapmadan önce veya kullanıcı **"sırada ne var?"**, **"yapılacak ne var?"**, **"listeyi ver"** dediğinde **MUTLAKA bu dosyayı (`TASKS.md`) okuyun**.
> 2. Bir göreve başlarken bu listedeki maddeyi referans alın. Görevi tamamlayıp commit attığınızda buradaki kutucuğu `- [x]` olarak işaretleyin ve "Tamamlananlar" bölümüne işleyin.
> 3. Kullanıcı yeni bir özellik veya mekanik eklediğinde ya da detaylandırdığında, bu dosyayı güncelleyin.
> 4. Hem Arda'nın hem de Can'ın (veya diğer geliştiricilerin) agentları bu listeyi tek ortak gerçeklik kaynağı (**Single Source of Truth**) olarak kabul eder.

---

## ⏳ Sırada Bekleyen Özellikler (Active Backlog)

> **🧪 GEÇİCİ TEST COMMIT'İ NOTU (TEST SONRASI KALDIRILACAK):**
> - Commit `ed4d633f` (`temp(test): 20k start resources, 200 pop cap, and all-buildings showcase [TEMP-TEST - REVERT AFTER TESTING]`) **yalnızca geçici Play Mode testi içindir** (`config.json` 20.000 başlangıç kaynağı + 36000sn Harika sayacı, `buildings.json` `town_center.pop_bonus: 200`, `map_childroom.unity` içindeki tüm binalar test demosu).
> - **Testler bittikten sonra bu commit mutlaka geri alınacaktır (`git revert ed4d633f`);** geri alma sonrasında `buildings.json` içindeki `town_center.age: 3` (Çağ 3 inşa kilidi) kalıcı olarak korunmalıdır.

### 🖥️ 1. Kullanıcı Arayüzü & HUD (UI)
- [x] **1.11. Ana Menü & Oyun İçi Menü Ekranları (Can):**
  - Yapıldı (Can): Ana menü ve oyun içi menü (Esc) tamamlandı, PR #84 ile main'e alındı.
  - Ana menü, oyun içi menü vb. ekranlar Can tarafından yapılacak (sorun yok, takip amaçlı eklendi).
- [x] **1.6. UI Okunabilirlik İyileştirmesi:** (Can)
  - Tüm arayüz panellerindeki (HUD, bilgi kartları, kuyruk, butonlar, bildirimler) yazı boyutu, kontrast ve yerleşimlerin rahat okunabilir hale getirilmesi.
  - Yapıldı: kuyruk, sayaç, sekme ve ipucu yazıları büyütüldü, stil korundu.
- [x] **1.8. İnfo Paneli Detay Butonunun (`[+]`) Kaldırılması:** (Can)
  - Birim/Bina bilgi kartının (`UnitInfoUI`) sağ üst köşesinde yer alan `[+]` detay açma/kapama butonunun tamamen kaldırılması; panelin diğer tüm özelliklerine ve düzenine dokunulmaması.
  - Yapıldı: bilgi kartındaki iki [+] butonu kaldırıldı.
- [x] **1.9. Aksiyon Paneli Kategori Butonlarının Okunabilirliği (`Ekonomi [Tab]` / `Askeri [Tab]`):** (Can)
  - Aksiyon paneli üstündeki kategori geçiş butonlarının ("Ekonomi [Tab]" ve "Askeri [Tab]") yazı fontu, kontrastı ve arka plan vurgusunun daha belirgin ve okunabilir hale getirilmesi.
  - Yapıldı: Ekonomi/Askeri sekmeleri 15pt, aktif sekme altın yazı + parlak çerçeve.
- [x] **1.10. İnfo Paneli Sınıf ve Oyuncu Metinlerinin Okunabilirliği:** (Can)
  - Seçili birim kartındaki "İşçi" (sınıf) ve "Oyuncu 1" metinlerinin yazı boyutunun büyütülmesi, kontrastının artırılması ve sol alt / sağ alt kısımlara dengeli biçimde yerleştirilerek okunabilirliğinin maksimize edilmesi.
  - Yapıldı: sınıf (sol alt) ve oyuncu (sağ alt) yazıları 18pt kalın.

---

### 🎥 2. Kamera Sistemi Revizyonu (AoE3 Dinamik Eğim & Zoom)
- [x] **2.1. Kamera & Zoom Sistemi Dengelemesi (Arda — Ayrı Branch + Commit ZORUNLU):**
  - Yapıldı (Can): Kamera Arda'nın PR #82'si ile yapıldı ve main'e alındı.
  - Daha önce listeye eklenen şekilde kamera ve zoom sistemi değiştirilerek dengeleme sağlanacak.
  - Eski kameraya doğrudan geri dönebilmek için **kesinlikle ayrı bir git branch'inde ve ayrı commit** ile uygulanacak.
  - Tamamlandığında **Can'a eskisi mi yenisi mi daha iyi olduğu sorulacak**.

- [x] **2.2. Doğal AoE Harita & Arazi Engebeleri (Arda — Ayrı Branch + Commit ZORUNLU):**
  - İPTAL (takım kararı 27 Kasım): Arazi tepeleri yapılmayacak.
  - Haritada doğal engebeler/yükseltiler eklenerek harita doğal Age of Empires haritasına dönüştürülmeye çalışılacak.
  - Beğenilmezse eski haritaya doğrudan geri dönebilmek için **kesinlikle ayrı bir git branch'inde ve ayrı commit** ile uygulanacak.
  - Tamamlandığında **Can'a sorulacak**; olmazsa eskiye geri dönülecek.

---

### ⚔️ 3. Oynanış & RTS Kontrolleri (Gameplay)
- [ ] **3.5. Kayıt / Yükleme (Save / Load) Sistemi:** — İPTAL (takım kararı, yapılmayacak)
  - Oyun durumunun (binalar, birimler, kaynaklar, çağ, harita durumu) kaydedilip tekrar yüklenebilmesi için Save sistemi eklenmesi.
- [x] **3.6. Birimlerin Binalara Sığınması / Garnizon Sistemi (Garrisoning):**
  - İşçilerin ve piyadelerin savunma binalarına (Şehir Merkezi, Gözlem Kulesi, Kale vb.) sağ tıklayarak veya komutla içeri sığınabilmesi.
  - Sığınan birimlerin saldırılardan korunması ve garnizondaki birim sayısına bağlı olarak binanın ek ok/savunma ateşi açabilmesi.
  - Binadan tahliye etme (Ungarrison) ve işçileri otomatik olarak önceki işlerine döndürme ("İşe Geri Dön / Back to Work") buton ve aksiyonlarının eklenmesi.
  - Ek (Can): garnizon client'a senkron (BuildingNetSync), "İşe Geri Dön" eski işi kaybetme hatası düzeltildi, AI komutanına GARRISON/UNGARRISON eklendi.
- [x] **3.7. Çatışma & Saldırı Mekaniği İnce Ayarı (Combat Bugfix / Saldıramama Sorunu):**
  - Çatışma sırasında bazı askerlerin hedefe saldıramayıp kilitlenmesi / bug'a girmesi sorununun giderilmesi (hedef takip algoritması, menzil kontrolleri, duruş ve animasyon kilitlerinin çözülmesi).
  - Yapıldı: menzil her yerde hedef kenarına göre ölçülüyor; yakın dövüşçüler hedef etrafına yayılıyor, tıkanınca yandan dolanıyor, ~3 sn takılırsa otomatik hedefi bırakıyor; ölü birimler engel olmuyor.
  - Ek (Can, batch E): yakın dövüş boşluğu ~0.7 m (binaya ~0.95 m); her saldıran hedef etrafında boş halka slotu alıyor, ulaşamazsa boş slotu olan başka düşmana geçiyor (8v4 herkes ≤3.3 sn vuruyor).

---

### 🚩 4. Toplanma Noktası (Rally Point) Görsel Sancağı

---

### 🧱 5. Duvar & Kapı Sistemi (Wall & Gate)
*(Bölüm 5 tamamlandı - bkz. Tamamlananlar: 5.1, 5.2, 5.3, 5.4)*

---

### 🔊 6. Ses, Müzik & Seslendirme (Arda'ya Özel)
- [ ] **6.1. MCP AI Komutanına Ses & Anlatıcı (Narrator/Voiceover) (Arda — Zaman olursa yapılacak):**
  - Sağ alttaki AI komutan taktik tavsiye verdiğinde veya kritik olaylarda (saldırı, çağ atlama vb.) yapay zeka ses motoru / seslendirme ile oyuncuya konuşması.
- [x] **6.4. Binalara Özel Seçim Sesleri (Tamamlandı):**
  - Her bina tipine (17 bina) özel AoE2:DE seçim sesi eklendi (`Assets/_Project/Audio/SFX/AoE2/Buildings/`).
- [x] **6.5. Saldırı / Uyarı (Alert) Sesinin Değiştirilmesi (Tamamlandı):**
  - `TacticalAlertService` üzerinden saldırı altında kalındığında AoE3 "Under Attack" uyarı sesinin (`under_attack_alert.ogg`) çalınması.
- [x] **6.6. Teknoloji Araştırma Tamamlanma Sesinin Değiştirilmesi (Tamamlandı):**
  - Bir teknoloji araştırması bittiğinde `TechManager.OnTechResearched` üzerinden AoE3 araştırma tamamlanma sesi (`research_complete.ogg`) çalınması; Çağ atlamalarında ayrı `age_advance.ogg` fanfarının çalınması.
- [x] **6.7. Bina Seçim Sesi (AoE Tarzı Basit Seçim Sesi) (Tamamlandı):**
  - Herhangi bir bina seçildiğinde `SoundEffectCatalog.GetBuildingSelectClip()` ile ilgili binanın AoE2:DE seçim sesinin çalınması.
- [x] **6.8. Birim Doğma (Eğitim Tamamlanma) Sesleri — İşçi ve Asker Ayrı (Tamamlandı):**
  - Üretim kuyruğundan yeni birim doğduğunda işçiler için `unit_created_worker.ogg`, askeri birimler için `unit_created_military.ogg` seslerinin `SfxService` üzerinden çalınması.
- [x] **6.9. Müzik Ses Seviyesi Kontrolü (Can'a sorulacak):**
  - Yapıldı (Can): Müzik sesi Can tarafından dinlendi, "iyi, kalsın" dedi; değişiklik yok.
  - Oyun içi müzik sesinin çok yüksek olup olmadığı Can'a sorulacak; gerekirse ses seviyesi Can'ın geri bildirimine göre dengelenecek.
- [x] **6.2. Birim Seslendirmeleri (Voice Lines) & SFX Genişletmesi:**
  - `UnitVoiceService`: Tüm insansı birimlere (`Worker`, `Spearman`, `Archer`, `Swordsman`, `Cavalry`, `Knight`, `Rifleman`, `Horse Archer`, `Horse Rifleman`) gerçek insan erkek sesleri (`Voices - Essentials`):
    - Seçim (Selection) ve İntikal (Move Order): Onaylama ve intikal nod sesleri (`Voice_Male_V1_Nod`, `V2_Nod`).
    - Saldırı Emri (Attack Order): Agresif savaş naraları (`Voice_Male_Attack`).
    - Hasar Alma (Hit): Fiziksel darbe ve acı inlemeleri (`Voice_Male_Hit`).
    - Ölüm (Death): Ağır can çekişme ve ölüm çığlıkları (`Voice_Male_Pain`).
    - İşçi Toplama / İnşa: Efor ve çalışma sesleri (`Voice_Male_Effort`).
  - `CavalryAudioService`: Atlı birimler için akıllı dinamik hareket ve tepki sistemi:
    - Tek bir atlı birim hareket ederken `Horse gallop (loop)`, birden fazla atlı birim birlikte hareket ederken `Horses gallop (loop)` devreye girer.
    - Atlılar yavaşladığında veya yürüdüğünde `Horse trotting (loop)` / `Horses Trotting (loop)` sesi çalar.
    - Atlı birimler hasar aldığında veya seçildiğinde `Horse neighing 1-3` kişneme sesleri çıkarır.
  - **Silah & Çatışma Akustiği (`UnitCombat` & `Projectile`):**
    - Okçular için yay gerilip fırlatılma (`Bow.wav`) ve hedefe saplanma/çarpma (`Arrow 1-8.wav`) sesleri.
    - Tüfekçiler ve Atlı Tüfekçiler için gerçek namlu patlama (`Pistol_01_Fire 1-5`) ve mermi sekme/isabet (`Ricochet 1-2`) sesleri.
    - Yakın dövüş birimleri için kılıç savurma (`Sword Swish 1-2`) ve metal/zırh darbe (`Sword 1-7`) sesleri.
  - **Savaş Alanı & Doğa Ambiyansı (`AmbienceService`):**
    - Çatışma anında arka planda yükselen dinamik savaş uğultusu ve kalabalık (`Battle (loop)` ve `Battle crowd (loop)`).
    - Ağaçlık ve ormanlık alanlara girildiğinde eski ambiyansa harmanlanan derin orman ve gece sesleri (`Forest ambient (loop)` ve `Forest at night (loop)`).
- [x] **6.3. Ses ve Müzik Sistemi (Arda):**
  - [x] **6.3.1. Dinamik Doğa & Ortam Ambiyans Sistemi (Age of Empires Standartlarında):**
    - **Sürekli Hava Tabanı (Continuous Air Bed):** Ses asla yapay bir 0.0 sessizliğe düşmez; açık hava atmosferik rüzgar tabanı (`baseWindFloor = 0.18f`) her zaman aktiftir ve yavaş sinüs dalgasıyla (~22sn periyotlu `breezeSwell`) organik şekilde nefes alıp verir.
    - **Doğal Biyom Geçişleri (Soft-Knee Tree Density):** Tek bir ağaç orman sesi tetiklemez (üstel soft-knee eğrisi ile 1 ağaç = ~0.02 etki). Gerçek ağaç kümelerine (4-8 ağaç) yaklaşıldığında orman yaprak hışırtısı ve ötücü orman kuşları devreye girer.
    - **Dengeli Arka Plan Çekirgeleri:** Boş arazilerde çekirge sesleri yapay sert zamanlayıcılarla açılıp kapanmak yerine, düşük desibelli (maksimum 0.14) sıcak bir yaz çayırı dokusu olarak yumuşak harmanlanır.
    - **Kamera Yükseklik/Zoom Ölçekleme:** Yere inildikçe kuş ve zemin sesleri netleşir; taktikal yüksekliğe çıkıldıkça atmosferik irtifa rüzgarı belirginleşir.
    - **3D Yangın & Enkaz Akustiği:** Hasarlı/yanan binalarda ve yıkım molozlarında RTS kamera açısına uygun kalibre edilmiş güçlü 3D lineer yangın sesleri (`BuildingDamageFX` içinde 12m-55m lineer rolloff).
    - **İşçi Titreme & İleri-Geri Sallanma Düzeltmesi (PhysX vs NavMesh Çatışması):** Kaynak toplarken maden kolisyonuna penetrasyonu önlemek için `ResourceNode.GetHarvestSlotPosition` mesafesi `+ 0.55m`'ye çekildi, `UnitMovement.Stop()` içinde sıfır hızlama eklendi.
  - [x] **6.3.2. Dinamik Savaş & Barış Müzik Sistemi (Age of Empires IV Standartlarında):**
    - **14 Parçalı Adaptif Müzik Direktörü:** Barış (At the Gates, Primal, Northmen), Gerilim (Forward!, Loop 1 Tension, Blood & Steel), Savaş (The Battle Begins, Boss Battle, Primal Combat, First Blood, Arcane Duel), Kriz (Evil Alchemy) ve Zafer (Tribal Victory, To Victory).
    - **Kulak Yorgunluğu Önleme (Breathing Pauses):** Barış modunda parçalar arası 14-28sn doğal sessizlik aralığı; sadece doğa ambiyansı konuşur, intikal veya savaş çıktığında anında müzik devreye girer.
    - **Eşit Güçlü Sinüzoidal Çapraz Geçiş (Equal-Power Crossfade):** İkili AudioSource ile ses düşmesi veya patlaması olmadan pürüzsüz geçiş.
    - **Özel Bağlantı Zinciri:** Forward! (Theme 3) -> The Battle Begins (Theme 2) -> Boss Battle (Theme 4) dinamik kenetlenmesi.
    - **Savaş Histerezisi & Kriz Algılama:** Çatışma bitiminde 6 saniye savaş temposu korunur, Şehir Merkezi ağır hasar aldığında veya çoklu yangında Evil Alchemy devreye girer.
    - **Subtle Desibel Kalibrasyonu:** Barışta %18, gerilimde %25, savaşta %36, krizde %40 hedef ses seviyesi.

---

### 🎨 7. Görsel Cila & Oyuncak Savaşları Teması
- [ ] **7.6. Masa & Oyuncak Materyalleri (Toy Shader / Material):** — İPTAL (takım kararı, yapılmayacak)
  - Binalara ve çevreye askerlerdeki parlak plastik / boyalı ahşap maket oyuncak dokusunun uyarlanması.
- [x] **7.8. Dinamik Müzik ve Ambiyans İnce Ayarı (Fine-tune):**
  - Dinamik müzik geçişleri ve ortam ambiyans sesleri oyun içi testlerle finetune edilecek. *(Can onayladı (2026-11-26): mevcut ses/müzik ayarı iyi, ek ince ayar gerekmiyor.)*
- [x] **7.9. Birim ve Hayvan Ölüm Sonrası Kayma/Takip Düzeltmesi & Yerde Kalma Süresi:** (Can)
  - Birimler (askerler ve hayvanlar dahil) ölüp ölüm animasyonuna/durumuna geçtiklerinde kısa bir süre yatay olarak hareket etmeye veya hedefi takip etmeye devam ediyor; öldükleri anda hareket ve rotasyon takibi tamamen durdurulacak.
  - Savaş atmosferini güçlendirmek için ölen birimlerin yok olmadan (despawn) önce yerde kalma süresi uzatılacak.
  - Yapıldı: ölümde hareket ve dönüş anında duruyor (client dahil), ceset 7 sn yerde kalıyor.
- [x] **7.10. Karma Ordu Formasyon Yürüyüşü & Hız Senkronizasyonu (AoE Tarzı) (Arda):**
  - AoE2/AoE3 standartlarında varsayılan taktik saf düzeni (`MilitaryFormation.Default`) eklendi: önden arkaya **Atlı Kılıçlı/Mızraklı (Tier 0) → Atlı Okçu/Tüfekçi (Tier 1) → Yaya Kılıçlı/Mızraklı (Tier 2) → Yaya Okçu/Tüfekçi (Tier 3) → İşçiler (Tier 4)**.
  - Aksiyon menüsünden seçilen aktif bir formasyona tekrar basıldığında formasyon kapatılıp Varsayılan AoE düzenine dönülür (`SelectionManager.ToggleFormation`).
  - Grup yürüyüşünde hız senkronizasyonu (`MarchGroup`) tüm birimleri en yavaş birime kilitler; saldırı/çatışma anında serbest kalır. Menzilli birimler (`archer`, `rifleman`, `horse_archer`, `horse_rifleman`) düşmanın dibine girmeden kendi atış menzilinin kenarında (`RangedStandoffPoint`) durup ateş açar.
- [x] **7.11. Seçimdeki Güneş Işığı / Işık Sütunu Efektinin Değiştirilmesi:** (Can)
  - Birimler seçildiğinde üzerlerinde beliren sarı güneş ışığı / ışık sütunu efektinin değiştirilmesi veya kaldırılıp sadeleştirilmesi.
  - Yapıldı: ışık sütunu kapatıldı (showBeam=false), yer halkası kaldı.
- [x] **7.12. İkonlar Düzgünleriyle Değiştirilecek, Curate Edilecek (Arda):** *(7.18 ile birleştirildi — bina feature/teknolojileri eklenirken tüm ikonlar birlikte curate edilecek.)*
- [x] **7.13. Ses & Müzik Seviyesi Dengelemesi (Audio Balance):** (Can)
  - Müzik sesinin diğer oyun içi seslerle dengelenmesi (bazen müzik az kalıyor bazen çok).
  - Binalardaki ateş sesinin az kalması sorununun çözülmesi, ateş ses seviyesinin dengelenmesi.
  - Yapıldı: müzik parçaları ses yüksekliğine göre eşitleniyor, barış/savaş farkı daraltıldı; bina ateş sesi yükseltildi ve uzaktan duyuluyor.
- [x] **7.14. Yangın, Enkaz ve Duman Efektleri Revizyonu (VFX & Destruction Polish) (Arda):**
  - Binalardaki ateş efekti ve duman rengi URP uyumlu `vfx_Flames_01`, `vfx_Smoke_01` ve `vfx_Explosion_01` ile yenilendi; ateş sesi menzil kontrollü hale getirildi.
  - Bina yıkımında katmanlı çökme sesi ve model değişimini gizleyen yoğun duman perdesi + 3 aşamalı kademeli sönme döngüsü eklendi.
- [x] **7.15. Global ve Bina Üretim Kuyruğu UI Tasarım Revizyonu (Arda):**
  - `ProductionQueueUI` animasyon ve çalışma düzeni korunarak arkasına koyu siyah panel (`Image`) garanti altına alındı; tüm dolu slot ikonlarının aktif ve tam parlaklıkta (`Color.white`) görünmesi sağlandı.
  - `GlobalQueueUI` her karede (`Update`) pürüzsüz dönen radial pie animasyonu ve tam parlak slot ikonlarıyla bina kuyruğuyla birebir uyumlu hale getirildi; yalnızca aktif üretim/araştırma varken görünür (`_entries.Count > 0`), boşken tamamen gizlenir.
- [x] **7.16. Özel Fare İmleçleri (Custom Mouse Cursors) (Arda):**
  - `Assets/_Project/Art/UI/Cursors/Cursors 64` paketinden özel 64×64 imleçler `Resources/Cursors` altına `TextureImporterType.Cursor` olarak aktarıldı ve `CursorArt` + `CursorService` üzerinden entegre edildi:
    - Varsayılan: `Cursor_Basic`, Geçersiz yerleşim: `Cursor_Basic2_R`
    - Yakın dövüş saldırı: `Cursor_Attack`, Menzilli seçiliyken saldırı/av: `Cursor_shoot` (`CursorKind.Shoot`)
    - Seçilebilir birim/bina üstü: `Cursor_Hand` (`CursorKind.Select`)
    - İnşa/onarım bekleyen bina (işçi seçiliyken): `Cursor_Production` (`CursorKind.Build`)
    - Kaynak toplama: `Cursor_loot`
    - Sağ tık hareket animasyonu: `Cursor_Move1` ↔ `Cursor_Move2` (`CursorKind.Move` / `MoveAlt`) 2 karelik darbe animasyonu.
- [x] **7.17. İnfo Paneli Üstü Garnizon Kuyruğu & Tekil Tahliye & 5'li Slot Gruplaması (Arda):**
  - İnfo panelinin hemen üstünde binadaki garnizonlu birimlerin şık bir slot dizilimiyle listelenmesi (`BuildingGarrisonUI`).
  - Her slotta en fazla 5 birim kümelenmesi (6. birim sonraki slota geçer), slota tıklandığında ilgili birimin binadan tek tek tahliye edilmesi.
  - Bina üretim kuyruğundan "Üretim Sırası (0/5)" yazısının kaldırılması, slota basıldığında üretimi iptal etme ve dönen tamamlanan kare (radial fill) ile simgelerin netleştirilmesi.
- [x] **7.18. Binaların Kalan Feature / Teknoloji Yükseltmeleri & İkon Curate (Arda):** *(7.12 ile birleştirildi — tüm 17 bina, 10 birim ve 50 teknoloji/özellik ikonu + bina mekanikleri tamamlandı)*
  - **Tamamlanan Bina, Birim İkonları & Özellikler (`balancing-&-building-stats-and-techs`):**
    - 17 binanın tamamı (Kilise → **Cami** isimlendirmesi ve AoE3DE Cami ikonu dahil) ve 10 birimin tamamı (`worker`, `spearman` → Kılıçlı `swordsman`, `archer`, `cavalry`, `knight`, `rifleman`, `horse_archer`, `horse_rifleman`, `animal`) için resmi AoE3/AoE2 Wiki ikonları ve **Çağ I–IV** rozetleri curate edildi.
    - `Assets/_Project/Art/UI/tech icons/<bina_adi>/` altında 13 bina klasörüne **50 otantik AoE3/AoE2 teknoloji ve özellik ikonu** (`area_heal`, `auto_reseed` dahil) indirildi ve `UiIconCatalog` + `UiSpriteCatalog` ile bağlandı.
    - **Cami `[Q]` Slotu — Şifa Duası (`MosqueHealService` & `CastAreaHealCommand`):** Cami teknolojileri 1 slot sağa (`W, E, R, A`) kaydırılarak `[Q]` slotuna imleci 9m yarıçaplı çembere dönüştüren ve tıklanan alandaki dost birimleri **2 saniye** boyunca mor şifa haçı (`vfx_Heal_02` + `vfx_Heal_01` purple tint) efektiyle iyileştiren (+80 Can, 75 Altın, 25sn bekleme süresi) yetenek eklendi.
    - **Sur Taş Görseli Kilidi (`Tahkimli Sur` / `fortified_wall`):** Ahşap surların ve kapıların Çağ II'ye geçildiğinde kendiliğinden taş sur olmaması sağlandı; Çağ II'de açılan `Tahkimli Sur` (`150 Odun, 100 Taş`, `30sn`) herhangi bir sur veya kapıdan araştırıldığında oyuncunun mevcut ve gelecek tüm surlarını/kapılarını taş sur modeline ve güçlendirilmiş statlarına (+1000/+1250 Can, +2 Zırh) yükseltir.
    - **AoE2 Tarzı Çiftlik Otomatik Ekim (`Otomatik Ekim` / `SetAutoReseedCommand`):** Değirmen (`[W]`) ve Çiftlik (`[Q]`) üzerine aç/kapat butonu eklendi; açık olduğunda tükenen çiftlikler yıkılmak yerine 60 Odun karşılığında (Değirmen tarım bonusları dahil edilerek) yerinde anında yeniden ekilir ve işçiler duraksamadan hasada devam eder.
    - Seçenek A görev paylaşımı uygulandı: Oduncu Kampı (`gang_saw`, `log_flume`, `two_man_saw`), Madenci Kampı (`placer_mines`, `amalgamation`, `stone_chisels`, `blast_mining`), Değirmen (`horse_collar`, `heavy_plow`, `crop_rotation` — tarla gıdası `250→350→475→650`), Pazar (`hunting_dogs`, `steel_traps`, `great_coat`, `blunderbuss`, `guilds` — %50 komisyon indirimi).
    - Şehir Merkezi (`age_2`, `age_3`, `age_4`, `loom`, `wheelbarrow`, `hand_cart`, `town_watch`, `town_patrol`), Demirci (5 hat × 3 kademe = 15 silah/zırh araştırması, AoE kademeli zincir görünümüyle), Kışla (`supplies`, `arson`, `squires`, `infantry_breastplate`), Okçu Ocağı (`thumb_ring`, `counter_rifling`, `parthian_tactics`), Ahır (`bloodlines`, `husbandry`, `cavalry_cuirass`), Cami (`herbal_medicine`, `treadmill_crane`, `masonry`, `standing_army`, `architecture`), Gözetleme Kulesi (`guard_tower`, `fortified_outpost`), Sur/Kapı (`fortified_wall`) ve Kale (`star_fort`, `conscription`, `sappers`) eklendi; `MultiAgeAndBuildingTechsTests` & `UnitsHealAndAutoReseedTests` ile doğrulandı.
  - [x] **7.18.1. Pazar Binası (Market), AoE3 Dinamik Ticaret Sistemi ve Toplama Teknolojileri (Arda):**
    - AoE3 standartlarında Pazar binası: 100 Odun, 15sn inşa süresi, 2000 Can, Çağ 1 (Keşif Çağı), oyuncu başına azami 1 adet (`build_limit = 1` ve `BuildingPlacementManager` sınırı).
    - Dinamik Kaynak Takas Sistemi (`MarketService`): Altın karşılığında 100'lük paketlerle Besin, Odun ve Taş alım-satımı (`MarketTradeCommand`). Her alımda fiyat +5 Altın pahalılaşır, her satımda -5 Altın ucuzlar (AoE3 borsa mekaniği).
    - Pazar Teknolojileri (10 Adet `techs.json` & `TechEffects.cs`):
      - Besin: *Av Köpekleri (Hunting Dogs)* (+%10) & *Çelik Kapanlar (Steel Traps)* (+%20)
      - Odun: *Hızar Makinesi (Gang Saw)* (+%10) & *Kütük Oluğu (Log Flume)* (+%20)
      - Altın: *Plaser Madenciliği (Placer Mines)* (+%10) & *Malgamalama (Amalgamation)* (+%20)
      - Taş: *Taş Keskisi (Stone Chisels)* (+%15) & *Dinamitle Patlatma (Blast Mining)* (+%20)
      - İşçi Savunması: *Kalın Palto (Great Coat)* (+50 İşçi Canı) & *Trombon Tüfeği (Blunderbuss)* (+3 İşçi Saldırısı)
    - ActionGridUI Entegrasyonu: Pazar seçildiğinde `Teknoloji [Tab]` ve `Ticaret [Tab]` sekmeleri, klavyeden `[Tab]` tuşuyla çift yönlü geçiş, anlık güncellenen alım/satım kurları.
    - AoE3 Wiki'sinden birebir orijinal teknoloji sembolleri/ikonları (Hunting Dogs, Steel Traps, Gang Saw, Log Flume, Placer Mines, Amalgamation, Great Coat, Blunderbuss, Stone Chisels, Blast Mining) içe aktarıldı ve Sprite kataloguna entegre edildi.
    - Kapsamlı EditMode testleri (`MarketAndTradingTests.cs`) ve GameData doğrulaması (`validate_gamedata.py`).
- [x] **7.19. TopBar Görsel Yenilemesi & Tek Renk Koyu Panel (Arda):**
  - TopBar'daki çift renkli şerit kaldırılıp Aksiyon Paneli'ndeki yekpare koyu siyah panel rengi (`TopBarUI.ActionPanelDarkColor`) ve ince alt çerçeveyle boydan boya en üst kenara sıfır boşlukla sabitlendi (`TopBarUI.EnsureUnifiedDarkTopBar`, `HUDBuilder.cs`).
- [x] **7.20. Eski İşçi Sayısı Kutularının (`WorkerCountersUI`) Kaldırılması (Arda):**
  - `WorkerCountersBootstrap` devre dışı bırakılarak alttaki eski renkli işçi sayacı kutuları (`0 0 0 0 Boşta 8/8`) kaldırıldı; TopBar içi canlı işçi sayımı (`TopBarUI.TallyLiveWorkers`) ve `WorkerCounts` yardımcıları korundu.
- [x] **7.21. Kaynak Hover Tooltip Boyut ve Yazı İyileştirmesi (Arda):**
  - `MiniTooltipUI` kart boyutları (`DefaultCardWidth = 300`, `MinCardHeight = 52`, `maxW = 340`, `minW = 240`, padding `14/10`), başlık (`19pt`) ve açıklama (`15.5pt`) yazı boyutları büyütüldü; açıklama genişliği de hesaplamaya dahil edilerek sıkışma giderildi.
- [x] **7.22. 3D Viewport Askeri & Açılır Panelin Birleştirilmesi (Arda):**
  - Canlı 3D asker portresi (`4× MSAA`, mipmap + trilinear filtreli `RenderTexture`), sol kenar ok açma/kapama sekmesi (`<`/`>`), satır içi birleştirilmiş Laya onay/red düzeni ve ortaçağ `Gui_parts` (`mid_background`, `button2`, `name_bar2`) temasıyla `AiCommanderPanel` altında tek çatıya alındı; alttaki eski `[MCP] Taktiksel Danışman` çekmecesi gizlenip 3D stüdyo motoru yeni panele bağlandı.
- [x] **7.23. Çalışan Oyun Menüsü, Teslim Ol & Multiplayer Lobby Taşınması:**
  - Yapıldı (Can): Çalışan oyun menüsü, Teslim Ol ve Lobby'nin menüye taşınması tamamlandı (PR #84).
  - Çalışan bir oyun menüsü oluşturulması; Teslim Ol vb. seçeneklerin buraya konulması ve Multiplayer Lobby kısmının da bu oyun menüsüne taşınması.
- [x] **7.24. Çoklu Çağ (Multi-Age) Sistemi, AoE Wiki Stat Güncellemesi & Oyun Dengelemesi (Arda):** *(7.38 ile birleştirildi — 4 Çağ sistemi, 17 bina, 9 birim ve dünya kaynakları/yaban hayatı Wiki dengelemesi tamamlandı)*
  - **Bina & Çoklu Çağ Kısmı:** 4 Çağ (`Çağ I–IV`) ilerleyişi, bina çağ kilitleri (`Okçu/Ahır/Demirci/Cami → Çağ II`, `Kale → Çağ III`, `Harika → Çağ IV`) ve çağ atlandıkça binaların Can/Zırh/Saldırı değerlerinin `hp_by_age` / `armor_by_age` / `attack_by_age` tablolarından dinamik yükselmesi (`Building.ApplyAgeAndTechStats`) eklendi.
  - **Birim, Savaş & Dünya Kaynakları Kısmı:** İşçi dahil tüm 9 birim (`units.json` & `Unit.ApplyAgeAndTechStats`) AoE2/AoE3 Wiki oranlarına göre Can, Saldırı, Zırh, Hız, Menzil, Eğitim Süresi, Maliyet ve 4 Çağ kademeli stat artışlarıyla (`hp_by_age`, `damage_by_age`, `armor_by_age`) dengelendi; `combat.json` anti-birim çarpanları (Ejderha Süvarisi `1.5x` anti-süvari dahil) güncellendi. Ağaç (`250 Odun @ 0.60/s`), çalı (`250 Gıda @ 0.58/s`), av karkası (`350–500 Gıda @ 0.78/s`), altın madeni (`1600 @ 0.60/s`), taş ocağı (`1200 @ 0.55/s`), tarla (`250 @ 0.64/s`) ve yaban hayvanı can/et değerleri uzun soluklu AoE ekonomisine göre dengelendi.
- [x] **7.25. İşçi (Worker) ve Asker Formasyonlarının Düzeltilmesi (Arda):**
  - Hem işçilerin hem de askerlerin hareket ve grup formasyonları `FormationMath.DefaultTierSlots` ile düzeltildi; işçiler tek başına yürürken de temiz ve çakışmasız blok dizilimiyle hareket eder (`7.10` & `8.6` ile tamamlandı).
- [x] **7.27. Oyun İçi Metinlerin Netleştirilmesi & Font/Bulanıklık Çözümü (Arda):**
  - Tam Türkçe karakter setini (`ÇçĞğİıÖöŞşÜü`) ve okunaklı koyu alt gölgeyi (`UNDERLAY_ON`) içeren `2048×2048` statik `EmberfrontUI_Roboto SDF` (`SDFAA`, 90pt) font varlığı oluşturuldu; `HudTypography` yardımcısıyla tüm `TacticalHUD_Canvas` metinlerine otomatik uygulanıp `canvas.pixelPerfect = true` ve `extraPadding = true` etkinleştirildi.
- [x] **7.28. Tarla (Farm) Özel İnşaat Animasyon Aşamaları (Arda):**
  - `RuntimeAssetCatalog.farmStagePrefabs` (5 aşama: `farm_dirt_stage_1..3` → `farm_wheat_stage_1..2`) eklendi ve `ConstructionSite.IsFarm` üzerinden jenerik bina inşaat aşamaları yerine tarlaya özel 5 aşamalı toprak sürme/ekin büyüme geçişi (`SwitchFarmStage`) uygulandı; her aşama `farm_red` footprint'ine dinamik ölçeklenir.
- [x] **7.29. Orman & Ağaç Yoğunluğunun Artırılması (Arda):**
  - `RTSMapGenerator` Perlin-carved jittered hex-lattice çok loblu woodline sistemine geçirildi (iç delikler kapatıldı, kubbe boy profili, hafif doğal eğim, biyom tür uyumu, TC etrafı 5 straggler tree, üs başı 3 başlangıç woodline'ı, harita kenar orman kuşağı; `map_childroom.unity` 2.123 ağaçla yeniden üretildi).
- [ ] **7.30. Harita (Map) Tasarımı:**
  - Oyun haritasının (`map_childroom` vb.) stratejik kaynak dağılımı, ormanlar, yükseltiler ve görsel düzen açısından baştan sona tasarlanması.
- [x] **7.31. Sohbet Penceresindeki Tüm Sistem Bildirimlerinin Kaldırılması (Arda):**
  - `NotificationFeedUI.ToChat` kapatıldı, `HUDBuilder` ve `ChatUI.Awake` başlangıç sistem mesajları temizlendi; sohbet kutusu yalnızca oyuncu/takım mesajlarına ayrıldı.
- [x] **7.32. TopBar Bayraklarının (Banners) Boyutu & Yazı Okunabilirliği (Arda):**
  - `TopBarBannersUI` bayrak ölçüleri `44×106` → `62×128` (`BannerStride = 68`) olarak büyütüldü; başlık (`13pt`), sayaç (`26pt`) ve `Boşta [0]` / grup sayısı (`12.5pt`/`14pt` Bold, açık sıcak beyaz/altın, taşmasız `NoWrap`) metinleri mevcut sahne bayraklarına da uygulanacak şekilde (`ApplyBannerDimensionsAndTypography`) güncellendi.
- [x] **7.33. Tarlaların (Farm) Sonlu Gıda Miktarı & Tükenince Yok Olması (AoE2 Sistemi) (Arda):**
  - `resources.json` (`farm_field`: `amount = 250`, `infinite = false`) ve `farm_red.prefab` sonlu AoE2 tarla sistemine geçirildi.
  - `ResourceNode.Deplete()` içinde tükenen tarlanın tüm `Building` nesnesi (`EntitySpawner.Destroy`) toz efektiyle yok edilir; `ActionGridUI`/`UiNames` açıklamaları ve `StableFarmTests` (56/56) güncellendi.
- [x] **7.34. Fare İmleci (Cursor) Boyutuna Karar Verilmesi (Can'a Sorulacak):**
  - Özel fare imleçlerinin nihai boyutuna (ör. `48×48` vs `64×64` `ForceSoftware`) birlikte karar verilecek. *(Not: Can listeyi istediğinde Arda'nın bu soruyu sorduğu özellikle hatırlatılacak.)*
  - Karar (Can): 48×48 kalsın (1080p'de net, tıklanan noktayı kapatmıyor).
- [x] **7.35. Sağ Tık Hareket Noktası (Move Marker) Efektinin Değiştirilmesi (Arda):**
  - Sağ tık hareket emri için sıkı çift katmanlı altın halka + birimler varana kadar haritada kalan dikey altın ışın eklendi; bina/düşman/kaynak hedef halkaları boyut ve parlaklık olarak dengelendi.
- [x] **7.36. Duvar (Wall) Uç Noktasına Snap & Kesintisiz Köşe / Yön Değiştirme:** (Can)
  - Mevcut duvar sisteminde tek doğrultuda duvar çekilebiliyor ancak bitiş/uç noktasından yeni bir duvar başlatmak istendiğinde o uç noktaya snap yapılamıyor; mevcut duvarın uç noktasına otomatik snap edilip oradan kesintisiz biçimde farklı yönlere (köşe / L / çevre duvarı) devam edilebilmesi sağlanacak.
  - Yapıldı: 2.5 m içinde kendi duvar ucuna/kapı direğine/kuleye snap (sarı halka + "(bağlandı)"), ortak köşe direği, Shift ile çok köşeli zincir ve döngü kapatma; çok oyunculu BuildLine üzerinden.
- [x] **7.37. Tarla (Farm) ve Duvar (Wall) Yıkım / Enkaz Görsellerinin Özelleştirilmesi (Arda):**
  - `BuildingDamageFX` & `BuildingNetSync` içine `CanonicalBuildingId` bazlı özel yıkım yolu eklendi: Tarla yıkıldığında düz yanmış toprak yaması (`ScorchedSoil`) + 2 alçak yanan ekin ateşi/dumanı + 3D ateş çıtırtı sesi + toprak/saman tozu; Duvar/Sur Kapısı yıkıldığında dar taş moloz yığını (`P_ResBit_Stone_Chunks_Large` + `P_ResBit_Stone_Bricks_Stack_Small`) + 2 yangın/duman yayıcısı + 3D ateş çıtırtı sesi + taş kırılma sesi (`Rock Wall 1`) çıkıyor. `BuildingAgeVisuals` bağımlılık silme sırası düzeltildi.
- [x] **7.38. Oyun Dengelemesi (Birim, Bina, Ekonomi & Kaynak Dengelemesi) (Arda):** *(7.24 Çoklu Çağ Sistemi ile birleştirildi — birlikte yapılacak.)*
- [x] **7.39. Shift+Sağ Tık Çoklu Waypoint Rotasının Minimap Üzerinde Gösterilmesi & Uzun Rota Kesikli Çizgi Düzeltmesi (Arda):**
  - `MinimapUI.UpdatePathLines()` içinde `SelectionManager.Routes` okunarak `Shift + Sağ Tık` çoklu rotalarının tüm bacakları ve her ara/son waypoint elmas noktası Minimap'te anlık çiziliyor.
  - `WaypointPathView` dinamik havuz genişletme (`1200` dash / `64` marker) + uzun rotalarda uyarlanabilir adım aralığı (`effectiveSpacing`) ile tüm rotayı tıklandığı anda eksiksiz çiziyor.
- [x] **7.40. Her Maç Başlangıcında Rastgele Seed & Rastgele TC Konumu (Arda — EN SON YAPILACAK):**
  - Yapıldı (Can): Arda yaptı (PR #83), entegre edildi ve test edildi.
  - Oyun her başladığında `RTSMapGenerator` üzerinden rastgele seed ile harita ve P1/P2 Şehir Merkezi konumlarının dinamik üretilmesi (çok oyunculu maçlarda host seed'inin istemciye senkronize edilmesi dahil). *(Planlanan sıra: en son)*
- [x] **7.41. Kamera Zoom Ayarlarının İyileştirilmesi (Arda):**
  - Yapıldı (Can): Kamera Arda'nın PR #82'si ile yapıldı ve main'e alındı.
  - Mevcut `384×384 m` harita / `4×4 m` TC oranında (`96 TC` genişliği) oynanış temposu (`~67 sn` TC-TC yürüyüşü) AoE 1v1 ile uyumlu olduğundan bina/birim ölçeğini bozmadan görsel ölçek hissini dengelemek için kamera zoom aralığının yeniden kalibre edilmesi.
  - `minZoom`, `maxZoom`, varsayılan başlangıç yüksekliği, FOV ve AoE3 tarzı dinamik eğim (pitch) eğrisi ayarlanarak ekranda her an ~`7–11 TC` genişliği (AoE2/AoE3 standart kadrajı) görünecek şekilde tavan zoom'un sınırlandırılması ve aşırı kuşbakışı boşluk hissinin giderilmesi.
- [x] **7.42. Haritaya Engebe / Yükselti (Terrain Elevation & Hills) Eklenmesi (Arda):**
  - İPTAL (takım kararı 27 Kasım): Arazi tepeleri yapılmayacak.
  - Düz zemin kaynaklı boşluk hissini kırmak ve taktiksel derinlik katmak için haritaya yumuşak tepeler, sırtlar, vadiler ve doğal boğazlar (chokepoints) eklenmesi.
  - Yükselti eğimlerinin NavMesh yürünebilirliği (`maxSlope`), bina yerleşimi (düz plato alanları, TC/üs çevresi düzleştirme) ve kaynak/orman yüksekliğe oturtma (`SampleHeight`) kurallarıyla tam uyumlu olması.

---

### 🐛 8. Hata Düzeltmeleri & Mekanik İnce Ayarları (Bugfix & Polish)
- [x] **8.1. Tüfekçi (Rifleman) ve Süvari Prefab Yükleme Hatası (No prefab for unit) (Arda):**
  - `ProductionQueue.cs` içinde prefab aramasında önce `UnitPrefabCatalog.Find(unitDefId)` sorgulanacak şekilde refactor edildi. `GetUnitPrefabPath` içerisine `rifleman`, `horse_archer`, `horse_rifleman` yolları eklendi; katalog aramasının boş yol sebebiyle bypass edilmesi ve görünmez placeholder oluşma hatası tamamen giderildi.
- [x] **8.2. Çoklu Nüfus Tüketen Birimler & Tooltip Açıklığı (Nüfus 49/50 Uyarısı) (Arda):**
  - `HoverTooltipUI` maliyet satırına 5. çip olarak dinamik nüfus maliyeti ikonu (`UiIconCatalog.GetPopulation()`) eklendi.
  - Şövalye, Süvari vb. birimlerin butonlarında `ActionSlotData.PopCost` tanımlandı; `ActionGridUI` gereksinim satırında `• Nüfus Yetersiz (49/50) — Gereken: 3 Nüfus` ve `• Gereksinim: Çağ X | Gereken Nüfus: Y` şeklinde birimin talep ettiği nüfus maliyeti açıkça belirtildi.
- [x] **8.3. Ev İnşası & Maksimum Nüfus Sınırı / PopCap Tavanı (House PopCap) (Arda):**
  - Takım/oyuncu başına maksimum nüfus sınırı `max_population` 50'den 200'e yükseltildi (`config.json`, `DataContracts.cs`, `PlayerState.cs`).
  - Her evin sağladığı nüfus bonusu (`pop_bonus`) 5'ten 10'a çıkarıldı (`buildings.json`, `PlayerState.cs`); başlangıç nüfus tavanı 10 (Şehir Merkezi) olarak korundu. Her yeni ev nüfus kapasitesini +10 artırır ve 200 tavanına kadar yükselir.
- [x] **8.4. İşçilerin Tarlaya Sağ Tıklayarak Gıda Toplayamaması (Farm Gathering) (Arda):**
  - Tarlaya (`farm`) sağ tıklandığında `SelectionManager` içinde dost binanın çocuk nesnesindeki `ResourceNode` (`FarmField`) bileşeni algılanarak işçilere otomatik `GatherCommand` verilmesi sağlandı.
  - Rally point belirleme ve imleç sistemine (`CursorService`) çocuk düğüm desteği eklendi; tarla üzerine gelindiğinde doğru orak/hasat imleci gösterilir.
- [x] **8.5. Toplanma Noktası (Rally Point) İntikal Arızası (Arda):**
  - `UnitMovement.cs` içinde NavMeshAgent doğuş anında kapalıyken (`NavMeshAgentGate`) verilen intikal emirlerinin ilk karede düşmesi önlendi; ajan aktifleşip NavMesh'e oturduğu anda hedef otomatik olarak ajana atanır (`SetDestination`).
  - `SelectionManager` içinde toplanma noktası belirlerken dost bina kontrolü, zemin katmanı dışındaki tıklamalar için `Physics.Raycast` ve `NavMesh.SamplePosition` yedek hattı ile çift katmanlı hedef güvencesi sağlandı. Binalardan doğan birimler sancağın/hedefin bulunduğu noktaya artık eksiksiz yürür.
- [x] **8.6. Karma Ordu Formasyon Düzeni & Seçim Çemberi Çakışması (Formation Polish) (Arda):**
  - Yaya (`1.65m`) ve atlı (`2.65m`) birimler için uyarlanabilir formasyon aralığı + kademe boşluğu (`TierGap = 0.65m`) eklendi; `SelectionIndicator` halka boyutları yaya (`0.72m` dış yarıçap) ve atlı (`1.18m` dış yarıçap) olarak dengelenerek seçim çemberlerinin üst üste binmesi tamamen giderildi. `MixedArmyMarchTests` (11/11), `BuildPrereqAndWaypointTests` (17/17) ve `CombatReachAndDeathTests` (12/12) ile doğrulandı.
- [x] **8.7. İşçilerin Yürürken veya Kaynak Toplarken Sıkışması (Worker Stuck Bugfix) (Arda):**
  - `UnitMovement.cs`: Birim başına benzersiz `avoidancePriority` dağılımı (hareket halindeyken `35+jitter`, durduğunda `65+jitter`), son noktaya varışta `ResetPath + isStopped = true` ile itişmenin bitirilmesi ve kalabalık hedefe sıkışma durumunda `1.1sn` sonra temiz durma eklendi.
  - `ResourceNode.cs` & `Gatherer.cs`: Tarla (`IsFarmField`) için buğday alanı içine yayılan 8 ayrı hasat noktası, ağaç/maden için `0.65m` temiz çevre slotları ve birden fazla işçi aynı kaynağa giderken tek kenara yığılmayı önleyen slot-odaklı varış kontrolü eklendi.
- [x] **8.8. Tükenen Kaynak Sonrası Sisin İçindeki / Başka Kaynağa Otomatik Gitme Hatası (Auto-Reassign Bugfix) (Arda):**
  - `Gatherer.cs` içindeki `DepositResources`, `HandleNodeLost` ve `RetargetOrGiveUp` akışlarından `ResourceNode.FindClosest` / `TryResumeNearLastNode` otomatik başka kaynağa yönlendirme kaldırıldı.
  - Kaynak tükendiğinde işçiler ellerindeki son yükü teslim ettikten sonra (veya elleri boşsa hemen) savaş sisindeki ya da keşfedilmiş herhangi başka bir kaynağa yürümeden, tükenen yere dönmeden temizce `Idle` (boşta) durumuna geçer. `ResourceGatheringTests` (28/28) ile doğrulandı.
  - Güncelleme (Can, batch H, kullanıcı kararı): kaynak bitince işçi, ~8 m içindeki keşfedilmiş ve ulaşılabilir aynı tür kaynağa kendisi geçer (AoE gibi); yoksa eskisi gibi boşta kalır. Tarlayı kuran işçi tarlada çalışmaya başlar. Client boşta işçi sayısı artık host durumundan.

- [x] **8.9. Harika (Wonder) Zaferi (Can):**
  - Harika tamamlanınca 60 sn sayaç (config `wonder_victory_seconds`), iki oyuncuya da ekranda gösterilir; Harika yıkılırsa iptal, süre dolarsa zafer.
- [x] **8.10. Kalabalıkta Yakın Dövüş Regresyonu (Can):**
  - Yeni formasyon hareketinin 0.8 m erken durması yakın dövüşçüleri menzil dışında bırakıyordu; saldırı hareketleri artık tam slota yürüyor (8v4 herkes ≤4 sn vuruyor).
- [x] **8.11. Demo & Build Hazırlığı (Can):**
  - Şirket adı ArCa Team, sürüm 1.0.0, 1920×1080; SampleScene build listesinden çıktı; sahnedeki 3 fazla PlayerState_P1 silindi; lobi paneli kapalı başlar; kurulum script'i PyTorch'u kurar; kök README eklendi.

- [x] **8.12. Atlı Birimlerin Bozuk Görüntüsü (Can):**
  - Mounted animasyon klipleri 1.33 kat ölçekliydi ve sadece IK kontrollerini oynatıyordu (bacaklar uzuyor, toynaklar kopuyordu); 20 klip 0.75 ile ölçeklendi, `MountLegIK.cs` (iki kemik bacak IK) eklendi.
- [x] **8.13. Duvar/Kapı İnşaatında Havada Kalma (Can):**
  - Çağ II modeli inşaat sırasında batırılmış görselin altına eklendiği için duvar bitince ~2.5 m havada kalıyordu; `BuildingAgeVisuals` artık modeli bitmiş konuma göre yerleştiriyor.
- [x] **8.14. 90 sn Oyun Fragmanı (Can):**
  - Unity Recorder ile sinematik çekimler (`Assets/_Project/Scripts/Trailer`), Remotion ile kurgu (`tools/trailer/remotion`), müzik vuruşlarına göre kesim; video repoda değil (Masaüstü/EmberfrontTrailer).

- [x] **8.15. Minimap Yeniden Tasarımı (Can):**
  - Altın kenarlı koyu madalyon çerçeve + N rozeti, oyun alanının kuşbakışı görüntüsü, sis katmanları, takım renkli ikonlar, kamera yamuğu, nabız atan uyarı halkaları.

---

### 🤖 9. Yapay Zeka (AI), MCP & Laya Karar Mimarisi (Can'a Özel İletim)

> **📌 Can İçin Koordinasyon Notu:** Laya ve MCP karar mimarisi üzerinde geliştirme yapmaya başlamadan önce tasarım ve önceden tanımlı durumlar (predefined states) konusunda **Arda'ya danışılması tavsiye edilir**. Aşağıdaki yapı, MCP/AI tarafında nihai (ultimate) olarak kurulması gereken mimariyi özetler.

- [x] **9.1. Laya Kullanımı İçin Önceden Tanımlı Durumlar (Predefined States) (Can — ✅ ARDA ONAYLADI):**
  - Yapıldı (Can): Önceden tanımlı durumlar 9.2 / batch G içinde uygulandı (`ai/laya/states.py`); Arda onayladı.
  - Laya kullanılmak istenirse, Laya'nın seçebileceği önceden tanımlı durumların (predefined states) belirlenip sisteme eklenmesi.
  - Taslak (Can): evreler `EARLY_ECONOMY`, `UNDER_ATTACK`, `ARMY_ADVANTAGE`, `ENEMY_ARMY_DESTROYED`, `EXPAND`; başlıklar `Üretim/İşçi/Ordu` — **Arda onayladı (2026-11-27), Can uygulamaya geçebilir.**
- [x] **9.2. Ultimate MCP & Laya Hibrit Karar Mimarisi — MCP Kısmında Ne Yapılmalı? (Can İçin Nihai Mimari):**
  - Yapıldı (Can, batch G): yorumlanmış durum (phase, ordu gücü/oranı, görünen düşman köylüsü, düşman TC canı, kaynak fazlası, son olaylar), kural tabanlı 5 evre, stratejik hamleler (RAID_ENEMY_VILLAGERS, ATTACK_TOWN_CENTER, EXPAND_TERRITORY, SHIFT_TO_ECONOMY), legal + soft mask, strateji ilkeleri + few-shot, temperature 0.
  - Laya: LeJEPA kodlayıcı (ai/laya/laya_train.py → laya.pt, CPU ~30 sn), move_book.json (1000 llama3.1:8b öğretimi), 3 başlık kNN oylama (~0.4 ms), güven ≥0.6 / yenilik <0.25 eşiği, düşük güvende LLM'e en yakın örneklerle eskalasyon, oyunda T ile öğretme, panelde Laya anında + LLM arka planda.
  - Ölçüm: evaluation/results/laya.md (5-fold: 3 başlık birlikte %53, başlık başına %86/%68/%87; ENEMY_ARMY_DESTROYED'de askeri üretim 0).
  - **1. Laya'nın Doğası: Eğitim (Training) vs. Öğretim (Teaching):**
    - *Laya Kodlayıcısı (`laya_train.py` → `laya.pt`, Eğitilen Bileşen):* LeJEPA yöntemiyle öz-denetimli (self-supervised, etiketsiz) eğitilen küçük bir MLP'dir. Hangi durumda hangi hamlenin yapılacağını değil, yalnızca hangi oyun durumlarının birbirine benzediğini öğrenir (CPU'da ~30 sn sürer, tek seferliktir; yalnızca state yapısı köklü değişirse yinelenir).
    - *Hamle Belleği (`move_book.json` + Oyun İçi `T` Tuşu, Öğretilen Bileşen):* Model ağırlıklarına dokunulmadan ~1.000 örnek + oyun içi `T` tuşuyla öğretilen örnekler hafızaya eklenir. Kararlar en yakın komşular (kNN) arasında benzerlik ağırlıklı oylamayla alınır; yeni eklenen örnek yeniden eğitime gerek kalmadan anında etkili olur.
  - **2. Laya + Yerel LLM Hibrit Eskalasyon & Gerçek RAG Mimarisi:**
    - *Yüksek Güven (`confidence ≥ 0.6` ve `novelty < 0.25`):* Laya'nın kararı birkaç milisaniye (~0.1 sn) gecikmeyle doğrudan kullanılır.
    - *Düşük Güven veya Yüksek Yenilik:* İstek Ollama üzerinden yerel çalışan büyük dil modeline (Qwen, DeepSeek, Llama vb.) aktarılır. Modele *mevcut yorumlanmış state + legal actions listesi + Laya'nın bulduğu en yakın örneklerin notları* bağlam olarak verilir (**Gerçek RAG:** erişimi Laya yapar, erişilen kanıtlar üzerinde akıl yürütmeyi LLM yapar).
  - **3. Üç Katmanlı Hızlı ve Doğru Karar Mimarisi (*Hız Laya'dan, Kalite LLM'den, Doğruluk Kurallardan*):**
    - *Katman 1 — Legal Action Mask (Kurallar, Anlık):* Her karardan önce oyun kurallarına göre yalnızca yapılabilir hamle kümesi hesaplanır (ör. nüfus sınırdayken `TRAIN_VILLAGER`, `TRAIN_ARCHER`, `TRAIN_SOLDIER` listeden çıkarılır, `BUILD_HOUSE` seçilebilir kalır). İmkânsız hamle önerilmesi olanaksızlaşır.
    - *Katman 2 — Factorized Action Space (Ayrıştırılmış Hamle Uzayı, Laya ~0.1 sn):* ~1.000 düz hamle kombinasyonu (hamle başına 1 örnek düşüp kNN'i bozduğu için) 3 bağımsız başlığa (head) bölünür; hedef/konum parametreleri (en yakın orman, görünen en zayıf düşman grubu vb.) oyun tarafından deterministik doldurulur:
      - `Production`: `TRAIN_VILLAGER`, `TRAIN_ARCHER`, `TRAIN_SOLDIER`, `BUILD_HOUSE`, `BUILD_TOWER`, `NONE` (+ `reason`)
      - `Workers`: `GATHER_FOOD`, `GATHER_WOOD`, `GATHER_GOLD`, `BUILD`, `FLEE_TO_BASE` (+ `reason`)
      - `Army`: `ATTACK`, `DEFEND_BASE`, `RETREAT`, `SCOUT`, `HOLD` (+ `reason`)
    - *Katman 3 — LLM Teaching (Knowledge Distillation) & Eşzamansız Runtime:*
      - **Offline (Öğretmen → Öğrenci):** Karar başına 15–20 sn süren büyük LLM (örn. Qwen), çevrimdışı bir script ile üretilen binlerce temsili oyun durumu üzerinde legal action listesiyle sorgulanır; doğrulanan yanıtlar Laya'nın belleğine kaydedilir.
      - **Runtime (Kesintisiz Oyun):** LLM hiçbir zaman kritik yol (critical path) üzerinde yer almaz ve oyunu bekletmez. Oyuncu *"What should I do?"* dediğinde Laya'nın önerisi gerekçesiyle anında ekranda gösterilir; LLM aynı soruyu arka planda işleyip birkaç saniye sonra daha ayrıntılı strateji önerisini ekler.
  - **4. Bağlama Uygunsuz LLM Önerilerinin Çözümü (Neden Düşman Ordusu Yokken Hâlâ Okçu Öneriyor?):**
    - *Kök Nedenler:* Ham sayısal state'in (`food: 800, soldiers: 12`) durumun anlamını taşımaması, modelin geçmiş hafızasının olmaması (20 sn önce düşman ordusunun yok edildiğini bilmemesi), 8B modellerin `enemyUnits: 0` gibi ham sayılardan stratejik çıkarım yapamaması, legal mask'ın mantıksız hamleleri elememesi ve sorunun stratejik ilkelerden yoksun olması.
    - *(a) Türetilmiş Anlamsal (Semantic) State Alanları:* Ham sayılar yerine yorumlanmış state gönderilmeli: `phase` (`"ENEMY_ARMY_DESTROYED"`), `myArmyStrength`, `enemyArmyStrength`, `armyRatio` (`"16:0"`), `enemyVillagersVisible`, `enemyTownCenterHealth`, `resourceSurplus` (`"FOOD"`), `freeTerritory` (`true`) ve `recentEvents` (`["Enemy army destroyed 20 s ago", "Enemy villagers gathering near their base"]`).
    - *(b) Kural Tabanlı Oyun Evreleri (`Game Phase`):* Basit kurallarla mevcut aşama hesaplanmalı: `EARLY_ECONOMY`, `UNDER_ATTACK`, `ARMY_ADVANTAGE`, `ENEMY_ARMY_DESTROYED`, `EXPAND`.
    - *(c) Amaç Odaklı Stratejik Hamleler:* Düşük seviye hamlelerin yanına üst seviye stratejik hamleler eklenmeli: `RAID_ENEMY_VILLAGERS`, `ATTACK_TOWN_CENTER`, `EXPAND_TERRITORY`, `SHIFT_TO_ECONOMY`.
    - *(d) System Prompt Strateji İlkeleri & Few-Shot Örnekler:* System prompt'a açık stratejik kurallar (*"Düşman ordusu yok edildiyse askeri birim basma; düşman ekonomisine veya TC'ye saldır. Kaynak fazlası ve boş alan varsa genişle. Üs saldırı altındaysa önce savun. Yalnızca legal hamlelerden seç ve state alanlarıyla gerekçelendir."*) ve birkaç doğru örnek durum (few-shot) eklenmeli.
    - *(e) Soft Mask & LLM Teaching Geçerlilik Kontrolleri:* Mevcut aşamada legal ama anlamsız hamleleri daraltan ikinci filtre katmanı (`phase == ENEMY_ARMY_DESTROYED` ve bariz güç üstünlüğü varken `TRAIN_ARCHER` elenir). Laya'nın hatalı önerileri milisaniyeler içinde kopyalamaması için LLM yanıtları belleğe yazılmadan önce geçerlilik kontrolünden geçirilmeli (`enemyArmyStrength == 0` iken askeri üretim önerisi kaydedilmez) ve tutarlılık için `temperature: 0` kullanılmalı.

---

## ✅ Tamamlanan Özellikler (Completed)

- [x] **Suru Kapıya Dönüştürme & Sur Üzerine Kapı İnşası (5.2) (Arda):**
  - Seçili sur parçasına tıklandığında sol alt aksiyon panelinde `[Q]` kısayoluyla "Kapıya Çevir (30 Taş)" seçeneği (`ActionGridUI`).
  - İnşa menüsünden "Kapı" seçildiğinde mevcut sur hattının üzerine getirilince konuma ve açıya otomatik kilitlenme (snapping), dost surları çakışma saymayıp yeşil onay verme ve inşa emriyle sur parçalarını kapıya dönüştürme.
  - Birleştirme (Can+Arda): kapıya çevirme ve sura oturtma host komutu ConvertToGateCommand (client'ta da çalışır, sadece tek sur parçası değişir); Arda'nın çift kanat animasyonu, kapı sesi ve bariyeri korundu; kapı durumu client'a GateOpen ile senkron.
- [x] **Akıllı Kapı Geçişi, Çift Kanatlı Animasyon & Düşman Geçiş Engeli (5.3) (Arda):**
  - Kemer kapı için procedurally oluşturulan çift kanatlı ahşap menteşe kapılar (`WallGate` - `LeftHinge`, `RightHinge`).
  - Dost birimler yaklaşınca içeri doğru yumuşakça (-95° / +95°) açılma, uzaklaşınca kapanma; açılma/kapanma ses efektleri (`GetRandomGateOpen`, `GetRandomGateClose`).
  - Düşmanlar için kapının asla açılmaması; kapı dost için açıkken bile düşmanların kapı açıklığından sızmasını engelleyen `_barrierCollider` ve host-authoritative geri itme barikatı (Breach-Proof).
  - Birleştirme (Can+Arda): kapı açılma/kapanma durumu client'a GateOpen ile senkron; Arda'nın çift kanat animasyonu, kapı sesi ve bariyeri korundu.
- [x] **Sur İnşaat Aşamaları Görsel Revizyonu (5.4) (Arda):**
  - Sur ve kapıların yapımında çıkan devasa ev iskele ve ahşap iskelet modelleri (`building_stage_1..4`) surlar için devre dışı bırakıldı.
  - Surlar hendekten yükselme mekanizmasıyla entegre edildi: İnşaat başladığında görsel %85 zemine gömülü başlar, işçiler ördükçe yüzeye yükselir; %25, %50, %75 eşiklerinde toz efektleri kalkar. World-Space inşaat barı yüksekliği surlara uygun olarak 1.8m seviyesine çekildi.
- [x] **İnşaat Bildirimlerinin Sohbetten (Chat) Kaldırılması (1.11) (Arda):**
  - Binalar ve surlar tamamlandığında çıkan bildirimlerin hem alt bildirim beslemesinde (`NotificationFeedUI`) hem de sol sohbet günlüğünde (`ChatUI`) mükerrer çıkması engellendi. Tamamlanma bildirimleri yalnızca alt bildirim şeridinde sayaçla (`x4` vb.) gösterilecek şekilde ayarlandı.
- [x] **Bina İnşaat İlerleme Paneli (`ConstructionUI`) Okunabilirlik Revizyonu (1.12) (Arda):**
  - Binalar inşa edilirken üstlerinde çıkan World-Space inşaat durum panelinin yazı boyutu, ölçeği (`canvasScale = 0.024f`), altın/bronz çift katmanlı çerçevesi (`Panel_Border`) ve koyu yüksek kontrastlı arka planı oluşturuldu.
  - Panel metinleri Türkçe yapıldı ("İşçi bekleniyor...", "🔨 X İşçi | Can") ve açık zeminlerde net okunabilmesi için Text Outline eklendi.

- [x] **Zengin Hover Tooltip (Bilgi Kartı Pop-up) Sistemi (1.3):**
  - `HoverTooltipUI` ve `ActionSlotHoverRelay`: İnşa, asker eğitimi, teknoloji, formasyon ve duruş butonlarının üzerine gelindiğinde açılan altın çerçeveli koyu bilgi kartı.
  - Başlık + kısayol (`TOWN CENTER (Q)`), kaynak ikonlu maliyet satırı (yetiyorsa beyaz, yetersiz olan kaynaklar kırmızı `#FF3830`), çağ/nüfus önkoşul uyarısı ve Türkçe açıklama/anti-birim satırları.
- [x] **İnfo ve Aksiyon Panellerinin Komple Revizyonu & İkon Entegrasyonu (1.5 & 1.7):**
  - `UiIconCatalog`: `building icons/` (17 bina), `resource icons/` (Gıda, Odun, Altın, Taş, Nüfus, Çağ I-IV), `unit icons/` (silah/ekipman bazlı 10 birim ikonu) ve `features icons/` (teknoloji, duruş, formasyon, istatistik ikonları) klasörlerinden gerçek 32-bit RGBA Sprite yükleyici.
  - `TopBarUI`: `(aktif işçi sayısı) [Kaynak İkonu]: Miktar` dizilimi, ortada Çağ metni yerine `age_1 / age_2` Çağ ikonu (alttaki `WorkerCountersUI` kutularına dokunulmadan).
  - `ActionGridUI` & `ProductionQueueUI`: İnşa menüsünde bina ikonları, bina seçildiğinde silah bazlı asker üretim ikonları ve teknoloji ikonları, askeri birim seçildiğinde formasyon/duruş/emir ikonları.
  - `UnitInfoUI`: Sol tarafta 108x108 altın çerçeveli portre (alt kenarında AoE3 turkuaz can barı), altında oyuncu bayrağı (`flag_p1`/`flag_p2`), üstte kalp (Can), kanatlı çizme (Hız), kalkan (Zırh) ve silah tipi ikonlu özet şerit, sağ üstte `[+]` detay açma/kapama butonu.
- [x] **İnfo Kartı Stat Satırları (1.5) (Can):**
  - Birim kartı: saldırı/menzil/aralık, zırh, hız, görüş, duruş, güçlü/zayıf satırları; savunma binalarında (Gözetleme Kulesi, Kale, Şehir Merkezi) saldırı ikon satırında savunma hasarı/menzili/atış aralığı.
  - Not (birleştirme): Can'ın portre (`UnitPortraitCache`), bayrak, `[+]` kutusu (`InfoCardExtras`) ve ahşap çerçeve/bronz kenarlık (`HudFrameArt`, `HudFrameBootstrap`) çalışması Arda'nın AoE3 portre/ikon düzeniyle çakıştığı için devre dışı (kod duruyor, çalışma anında kurulmuyor).

- [x] **Shift ile Çoklu Bina Yerleştirme (3.2) (Can):**
  - Shift basılıyken yerleştirme modu açık kalır; her temel ayrı ayrı doğrulanır ve ücretlendirilir (kaynak bitince olağan "yetersiz kaynak" reddi, mod kapanır). Shift bırakılınca veya sağ tıkla mod biter. Seçili işçiler temelleri yerleştirme sırasıyla inşa eder (`WorkerBuilder` inşa kuyruğu, `BuildCommand.Queue`), sonra boşta/çiftlik/yakın şantiye.
- [x] **Sürükleyerek Duvar Örme & Otomatik Kapı (5.1) (Can):**
  - Sur seçiliyken sol tıkla basılı tutup sürükle: parçalar hat boyunca sur uzunluğuna oturur, her parça yeşil/kırmızı önizlenir, imleç yanında parça sayısı ve toplam maliyet. Bırakınca uygun ve karşılanabilir tüm parçalar tek `BuildLineCommand` ile gönderilir (host her parçayı ayrı ayrı ön koşul/çağ/yer/maliyet kontrolüyle yerleştirir); işçiler sırayla örer. 5+ parçalı hatta ortaya kapı (kapı fiyatıyla; kapının ön koşulu olan bitmiş sur yoksa düz sur). Bitmiş kapı yakınında kendi birimi varken NavMesh engelini açar (`WallGate`).

- [x] **Özel Bağlamsal İmleçler (7.1) (Can):**
  - Kodla çizilmiş 32x32 imleçler (`CursorArt`, görsel dosya yok) ve `CursorService` (çalışma anında kurulur, ~20 Hz): düşman/hayvan üstünde kılıç (askerî birim seçiliyken), kaynak düğümünde kazma (işçi seçiliyken; `ResourceNode` genel, yeni kaynak türleri de çalışır), kendi yarım/hasarlı binasında çekiç (işçi), boş zeminde hedef halkası (intikal/rally), geçersiz bina yerleşiminde kırmızı yasak imi. UI üzerinde varsayılan ok.

- [x] **Genel Üretim Kuyruğu (1.2) (Can):**
  - Üst orta, üst barın hemen altında (`GlobalQueueUI`, çalışma anında kurulur, saniyede 5 yenilenir): yerel oyuncunun tüm binalarındaki üretim/araştırma öğeleri tek yatay şeritte (en fazla 10 kutu, fazlası başlıkta `+N`). Her binanın en öndeki öğesinde dairesel pasta dolumu; yığın `xN`. Sağ tık: `CancelQueueCommand` ile iptal + iade (CommandBus, istemcide de çalışır). Sol tık: binayı seçer ve kamerayı odaklar. Not: kutular simge yerine Türkçe isim metni gösterir (birim ikon sprite'ı yok).
- [x] **Kaynak Başına Çalışan İşçi Sayacı & Boşta İşçi HUD (1.1) (Can):**
  - Üst bardaki Gıda/Odun/Altın yazılarının soluna o kaynağı toplayan işçi sayısı rozetleri, Nüfus yazısının soluna `[boşta] İşçi [toplam]` rozeti (`WorkerCountersUI`, çalışma anında kurulur, saniyede 4 yenilenir). Rozete tıklayınca o işçiler sırayla seçilir ve kamera odaklanır.
  - Host/offline'da sayım `Gatherer` durumundan; istemcide Gatherer kapalı olduğundan replike animasyon etkinliğinden (yalnızca o an toplayanlar, tahmini sayı). Not: rozetler metin tabanlıdır (kaynak ikon sprite'ı yok).
- [x] **Keşfedilen Düşman Binalarının Minimap Kalıcılığı (3.3) (Can):**
  - Görülen düşman binası sis altında (Explored) minimapte gri tonlu "son bilinen" simge olarak kalır; yalnızca yeri tekrar görülüp yıkılmış olduğu anlaşılınca silinir (`MinimapUI`, oyuncuya özel yerel hafıza).
- [x] **Süvari Görüş Alanı Düzenlemesi (3.4) (Can):**
  - Tüm süvari birimlerinin görüşü 2m (bir kademe) azaltıldı: Süvari 28→26m, Şövalye 26→24m, Atlı Okçu 28→26m, Atlı Tüfekçi 30→28m (`units.json`).

- [x] **Plastik Figür Devrilme Ölüm Hareketi (7.4) (Can):**
  - Ölen birim görsel çocuğuyla kaidesinin kenarından 90° kaskatı yana devrilir (`ToyToppleDriver`); host ve client'ta aynı yöne, host despawn'ından (3.5 sn) önce oynar.
- [x] **Plastik Kıvılcım & Parçacık Vuruş Efektleri (7.5) (Can):**
  - Vuruş ve ölümde takım renginde plastik kıymık patlaması (`RTSVfxUtility.SpawnPlasticShards`), kan yok.

- [x] **Bina & Birim Görüş Alanı Kademeleri (Vision Hierarchy):**
  - Binalar yukarı kaydırıldı: Ev (16m), Pazar/Kışla (28m), Gözlem Kulesi (34m), Şehir Merkezi (40m), Kale (48m).
  - Birim görüş açıları Ev–Pazar–Gözlem aralığına dengelendi (İşçi 16m, Piyadeler 18-20m, Okçular 22-25m, Süvariler 26-30m).
- [x] **Birim Duruşları & Otomatik Saldırı (Unit Stances / Auto-Acquire):**
  - 4 taktiksel mod: *Saldırgan (Agresif), Savunmacı (Leash/Bölgeyi Koru), Yerinde Dur (Stand Ground), Pasif*.
  - `[Z]`, `[X]`, `[C]`, `[V]` kısayolları ve ActionGridUI 3. satır butonları (aktif duruş görsel vurgusu).
  - Saldırı menzilinin görüş açısına (`VisibilityService.VisionOf`) dinamik bağlanması.
- [x] **Bina Arkası Silüet (X-Ray Occlusion) Shader & SRP Batcher Uyumluluğu:**
  - Unity 6 GPU Resident Drawer / SRP Batcher uyumluluğu (`_CustomSilhouetteColor` properties tanımları).
  - Takım renginde (Mavi, Kırmızı, Kahverengi) bina/ağaç arkası parlayan silüetler.
- [x] **Toplanma Noktası (Rally Point) Mekaniği:**
  - Üretim binalarına sağ tıklandığında hedefe veya kaynağa otomatik intikal mantığı.
- [x] **Saldırı Uyarı Sistemi Kamera Filtresi (AoE Standardı):**
  - Savaş ekrandayken boru alarmı susturulur; yalnızca ekran dışı baskınlarda boru sesi ve minimap pingi çalar.
- [x] **Arayüz (HUD) & Seçim Temelleri:**
  - AoE3 tarzı kenarlara yaslı HUD, çoklu seçim alt grup karuseli (Sliding Window), can barları, kontrol grupları ve boşta işçi (0 tuşu) döngüsü.
- [x] **Savaş Sisi (FOW Snapshot):**
  - Yumuşak kenarlı dairesel sis, keşfedilen bina, ağaç, maden ve hayvanların sis altında son haliyle görünür kalması.
- [x] **AoE3 Dinamik Zoom-Pitch Açısı (2.1):**
  - Kamera yüksekliğine bağlı eğim (`RTSCameraController`): zoom-in ~45°, zoom-out ~60° (smoothstep), odak noktası rig merkezinde kalır; 1/3 ile dönüş ve 2 ile yumuşak sıfırlama korunur. Alanlar: `coupleZoomPitch`, `zoomedInPitch`, `zoomedOutPitch`. (Can)
- [x] **Oyuncak Taktik Sancağı & Yön Çizgisi (4.1):**
  - Rally noktasında direk + takım renginde (P1 mavi, P2 kırmızı) bez sancak ve kalkan amblemi; binadan sancağa kesikli çizgi (yalnızca yerel görsel). Kaynak rally'sinde sancak kaynağın dibinde belirir. (Can)
- [x] **Sağ Tık İntikal Cilası (7.2):**
  - Hareket halkası genişleyip solan çift halkalı (dalgalanma) ping efektine kavuştu (`GroundMarker`). (Can)
- [x] **Shift ile Çoklu Sıralı Rota (3.1) (Can):**
  - Shift + sağ tık (harita veya minimap) sıralı hareket noktası ekler (A -> B -> C); birimler sırayla yürür (`UnitMovement` waypoint kuyruğu, `MoveCommand.Queue` host'ta uygulanır, ağda çalışır). Shift'siz emir/Dur rotayı siler; işteki işçi/asker Shift'le görevini bırakıp yeni rota başlatır. Seçili birimlerin rotası kesikli yeşil çizgi + nokta diskleriyle gösterilir (yalnızca yerel görsel).
- [x] **Yerel Ön Kontrol & Önkoşullar (1.3 ek) (Can):**
  - Butona/kısayola basınca YEREL ön kontrol: kaynak/önkoşul (çağ, gerekli bina) yoksa komut gönderilmez, bildirim + "yetersiz kaynak" sesi çalar (client'ta da; `SfxService.PlayNotEnoughResources`, host'ta çift ses engellendi). Eksik bina önkoşulu Arda'nın `HoverTooltipUI` gereksinim satırında kırmızı gösterilir. Can'ın eski `TooltipUI` kartı Arda'nın `HoverTooltipUI`'ı ile değiştirildi (yalnızca `TooltipText` yardımcıları kullanılıyor).
- [x] **Sistem Bildirimleri & Chat Entegrasyonu (1.4) (Can):**
  - Sol ekranda (sohbet kutusunun altında) kendi kendini kuran bildirim akışı (`NotificationFeedUI`): `[Bina] inşası tamamlandı.`, `[Birim] eğitildi.` (tekrarlar `(x3)` ile birleşir), nüfus tıkanınca `Daha fazla birim için Ev inşa edin!` (30 sn'de bir), `N. Çağ'a ulaşıldı!` ve `[Birim/Bina] üretmek/inşa etmek için ek [Miktar] [Kaynak] gerekiyor.`; bina, çağ ve nüfus mesajları sohbet geçmişine de "Sistem" olarak yazılır.
  - Client'ta bina/birim/nüfus/çağ bildirimleri çoğaltılmış durumdan algılanır; "kaynak yetersiz" mesajı yalnızca host/offline'da (`CommandBus.OnResult`) çalışır, client için `NotifyShortage` hazır ama butonlara bağlanmadı.
- [x] **MCP 3D Viewport ile AI Komutan Panelini Birleştirme (7.7) (Can):**
  - AI taktik tavsiye verdiğinde portre konuşur (`PostAdvice` → ağız fonemleri + baş hareketi); konuşma süresi metin uzunluğuna bağlandı, AI düşünürken portre şeridinde "Düşünüyor..." görünür, hata/iptalde temizlenir.
- [x] **Oyun İçi SFX (6.3.3) (Can):**
  - Ses dosyası yok: `SfxSynth` sesleri kodla üretir (yumuşak, plastik/oyuncak tınılı kısa sesler, önbellekli `AudioClip`), `SfxService` çalışma anında kurulur (12 AudioSource havuzu, ses seviyesi, ses başına bekleme süresi). Seçim tıkı, hareket/saldırı onayı (`CommandBus.OnResult`), bina yerleştirme, bina tamamlanma, birim eğitimi, vuruş/ölüm tıkırtısı, yetersiz kaynak/nüfus vızıltısı ve çağ atlama fanfarı; yalnızca yerel oyuncuyu ilgilendiren olaylar çalınır.
- [x] **Oyun Ekonomisi ve Kaynak Dengelemesi (7.3) (Can):**
  - `tools/balance/analyze.py` ile gelir/maliyet/birim verimi/yapı sırası simülasyonu/harita kaynak analizi; Dragoon'dan zayıf Horse Archer ucuzlatıldı, ev maliyeti 60 odun, altın 0.8 / taş 0.75 hız ve taş 500 miktar. Ayrıntı: `tools/balance/REPORT.md`.
- [x] **3D Ses Yarıçapı & Zemin Odaklı Dinleyici (Spatial Proximity Culling) (6.3 ek):**
  - Kamera haritanın diğer ucundayken işçi çalışma ve savaş seslerinin duyulması engellendi (`RTSAudioUtility`). Zemin odaklı dinleyici (`GroundFocalPoint`) ve ekran/görüş alanı mesafesi hesaplanarak tüm SFX'ler kameranın baktığı alana göre 3D uzamda dinamik olarak kısıldı/susturuldu.
- [x] **Ambiyanstan Çekirge Seslerinin Kaldırılması (6.3.1 revizyon):**
  - Kullanıcı geri bildirimi doğrultusunda çayır ambiyansındaki çekirge sesleri tamamen temizlendi; derin orman, rüzgar ve gece ambiyansı korundu.
- [x] **Genişletilmiş SFX Paketi & Çatışma/İşçi Sesleri (6.2 ek):**
  - `Free Fantasy SFX Pack` entegre edildi: mekana/zemine göre ayak sesleri, madencilik/inşaat çekiç sesleri, kılıç savurma/çarpışma ve ok atış/saplanma sesleri zenginleştirildi.
  - Sağ tık hareket onay sesi (kullanıcı tarafından seslendirme yapılacağı için) kaldırıldı.
- [x] **Mevcut Suru Kapıya Dönüştürme (Upgrade) & Sur Üzerine Kapı İnşası (5.2):**
  - Seçili bir sur parçasına tıklandığında alt aksiyon panelinde "Kapıya Çevir" [Q] seçeneği belirir; tıklandığında veya Q'ya basıldığında sur temizce kapı inşasına dönüştürülür.
  - İnşa menüsünden "Kapı" seçildiğinde mevcut dost sur hattının üzerine getirilince otomatik olarak sura ve rotasyonuna kenetlenir (snap), çakışma hatası kalkar (yeşil onay) ve inşa edildiğinde altındaki sur parçalarını otomatik olarak kapı ile değiştirir.

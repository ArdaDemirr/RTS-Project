# 📋 Emberfront RTS — Canlı Görev Listesi & Yol Haritası (Master Task List)

> **⚠️ AGENTLAR İÇİN ZORUNLU KURAL (MANDATORY RULE FOR ALL AGENTS):**
> 1. Projede herhangi bir geliştirme yapmadan önce veya kullanıcı **"sırada ne var?"**, **"yapılacak ne var?"**, **"listeyi ver"** dediğinde **MUTLAKA bu dosyayı (`TASKS.md`) okuyun**.
> 2. Bir göreve başlarken bu listedeki maddeyi referans alın. Görevi tamamlayıp commit attığınızda buradaki kutucuğu `- [x]` olarak işaretleyin ve "Tamamlananlar" bölümüne işleyin.
> 3. Kullanıcı yeni bir özellik veya mekanik eklediğinde ya da detaylandırdığında, bu dosyayı güncelleyin.
> 4. Hem Arda'nın hem de Can'ın (veya diğer geliştiricilerin) agentları bu listeyi tek ortak gerçeklik kaynağı (**Single Source of Truth**) olarak kabul eder.

---

## ⏳ Sırada Bekleyen Özellikler (Active Backlog)

### 🖥️ 1. Kullanıcı Arayüzü & HUD (UI)
- [ ] **1.1. Kaynak Başına Çalışan İşçi Sayacı & Boşta İşçi HUD:**
  - Üst bardaki kaynak ikonlarının soluna o kaynağı toplayan aktif işçi sayısı kutucukları:
    - `[X] [Yiyecek İkonu] Miktar` (Örn: `[12] [Et] 297`)
    - `[X] [Odun İkonu] Miktar` (Örn: `[8] [Odun] 84`)
    - `[X] [Altın İkonu] Miktar` (Örn: `[4] [Altın] 105`)
    - `[X] [İşçi İkonu] Toplam İşçi` (Sol kutucukta boşta işçi sayısı, sağda toplam işçi: `[0] [İşçi] 21`)
    - `[Ev İkonu] Nüfus / Kapasite` (Örn: `30 / 40`).
  - Sayı rozetlerine tıklandığında o kaynaktaki işçileri sırayla seçebilme / odaklanabilme.
- [ ] **1.2. Genel Üretim Kuyruğu (Global Production Queue):**
  - Ekranın üst/orta kısmında tüm binalarda (Kışla, TC, Ahır vb.) o anda eğitilen birimleri ve teknolojileri tek yatay hatta gösteren karusel barı.
  - Aktif üretilen en öndeki öğede **dairesel pasta dolumu (clock/pie-wipe progress)** efekti.
  - Kuyruktaki simgeye sağ tıklayarak üretimi sıradan iptal edebilme ve kaynağı geri alma.
- [ ] **1.3. Zengin Hover Tooltip (Bilgi Kartı Pop-up) Sistemi:**
  - Butonların (inşa, eğitim, teknoloji) üzerine gelindiğinde açılan altın çerçeveli koyu bilgi kartı:
    - Başlık ve Kısayol Tuşu: Örn. `TOWN CENTER [Q]`
    - Dinamik Kaynak Bedeli: Kaynak yetiyorsa beyaz, **yetersizse kırmızı yanan kaynak ikonlu maliyet** (`500 [Odun]`, `200 [Yiyecek], 200 [Altın]`).
    - İnşa Limiti / Önkoşul: `İnşa Limiti: 1 / 1` (kırmızı/yeşil uyarı).
    - Etki / Açıklama / Bonuslar: Örn. `Madencilerin altın toplama hızını %20 artırır.`
- [ ] **1.4. Sistem Bildirimleri & Chat Entegrasyonu:**
  - Oyunda birim basılamadığında veya inşaat tamamlandığında sol ekrana gelen bildirimler:
    - `[Bina Adı] inşası tamamlandı.`
    - `[Birim Adı] üretmek için ek [Miktar] [Kaynak İkonu] gerekiyor.`
    - Nüfus tıkandığında: `Daha fazla birim için Ev inşa edin!`
- [ ] **1.5. İnfo ve Aksiyon Panellerinin Komple Revizyonu:**
  - **Birim Bilgi Kartı:** Can barı, hız (çizme), zırh (kalkan), saldırı güçleri (kılıç/yay/kuşatma), birim portresi, oyuncu bayrağı ve `[+]` detay açma butonu.
  - **Bina Bilgi Kartı:** Bina canı, savunma saldırı menzili, garrison (içeri alma) kapasitesi ve bayrak.
  - **Aksiyon Izgarası (ActionGrid):** Formasyonlar, duruşlar, inşa butonları ve yeteneklerin AoE3 ahşap/metal çerçeve estetiğine uyarlanması.

---

### 🎥 2. Kamera Sistemi Revizyonu (AoE3 Dinamik Eğim & Zoom)
- [ ] **2.1. AoE3 Dinamik Zoom-Pitch Açısı (Zoom Bağlantılı Eğim Eğrisi):**
  - **Zoom-Out (Uzak Çekim):** Kamera uzaklaştıkça yere daha dik açıya geçer (**~60°**). Geniş arazi hakimiyeti ve binaların görüşü kapatmasını önleyen taktiksel kuşbakışı sağlar.
  - **Zoom-In (Yakın Çekim):** Kamera yere yaklaştıkça açı yumuşakça yataylaşır (**~45°**). Asker ve binaların cephesini gösteren sinematik yakın temas açısı.
  - 1 ve 3 ile kademeli kamera dönüşü ve 2 ile varsayılan AoE3 açısına yumuşak sıfırlanma.

---

### ⚔️ 3. Oynanış & RTS Kontrolleri (Gameplay)
- [ ] **3.1. Shift ile Çoklu Sıralı Rota (Waypoint Queuing):**
  - Shift tuşuna basılı tutarak haritada veya minimap üzerinde sağ tıklandığında sıralı hareket noktaları (A -> B -> C rotası) oluşturma ve birimin sırayla intikal etmesi.
- [ ] **3.2. Shift ile Çoklu Bina Yerleştirme (Multi-Building Placement):**
  - Shift'e basılı tutarak peş peşe birden fazla ev, tarla veya kule temeli atabilme; işçinin sırayla hepsini inşa etmesi.
- [ ] **3.3. Keşfedilen Düşman Binalarının Minimap Kalıcılığı (FOW Minimap Snapshot):**
  - Sis altındaki keşfedilmiş düşman binalarının haritada göründüğü gibi, minimapte de kırmızı simge/nokta olarak kalıcı kalması.
- [ ] **3.4. Süvari Görüş Alanı Düzenlemesi:**
  - Süvarinin görüş alanı bir tık azaltılacak.

---

### 🚩 4. Toplanma Noktası (Rally Point) Görsel Sancağı
- [ ] **4.1. Oyuncak Taktik Sancağı & Yön Çizgisi:**
  - Kışla veya Şehir Merkezi seçildiğinde belirlenen rally noktasına zeminde **dikey oyuncak taktik sancağı** (üzerinde oyuncu rengi kılıç/kalkan amblemi) dikilmesi.
  - Bina kapısından sancağa doğru uzanan kesikli yön oku/çizgisi.
  - Kaynak (ağaç/maden) üzerine rally point verildiğinde sancağın ilgili kaynağın dibinde belirmesi.

---

### 🧱 5. Duvar & Kapı Sistemi (Wall & Gate)
- [ ] **5.1. Sürükleyerek Duvar Örme (AoE Tarzı Duvar & Otomatik Kapı):**
  - Sol tıkla basılı tutup sürükleyerek hat boyunca duvar çekme mekaniği.
  - Sur hattının merkezine veya yol güzergahına otomatik sur kapısı (Gate) yerleştirme.

---

### 🔊 6. Ses, Müzik & Seslendirme
- [ ] **6.1. MCP AI Komutanına Ses & Anlatıcı (Narrator/Voiceover):**
  - Sağ alttaki AI komutan taktik tavsiye verdiğinde veya kritik olaylarda (saldırı, çağ atlama vb.) yapay zeka ses motoru / seslendirme ile oyuncuya konuşması.
- [ ] **6.2. Birim Seslendirmeleri (Voice Lines):**
  - İşçiler ve askerler seçildiğinde, emir verildiğinde veya saldırıya uğradığında konuşacakları tematik oyuncak replikleri (*"Emredersiniz!", "Hazırım!", "Hücum!"*).
- [ ] **6.3. Ses ve Müzik Sistemi:**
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
  - [ ] **6.3.3. Oyun İçi SFX (İnşa, Vuruş, Seçim):**
    - İnşa tamamlanma, kılıç/ok vuruş ve arayüz etkileşim sesleri.

---

### 🎨 7. Görsel Cila & Oyuncak Savaşları Teması
- [ ] **7.1. Özel İmleçler (Custom Contextual Mouse Cursors):**
  - Aksiyona göre değişen özel imleçler (Düşmana tutunca Kılıç, madene/ağaca Kazma/Balta, boş zemine İntikal Oku, binaya İnşa Çekici).
- [ ] **7.2. Efektlerin Elden Geçirilmesi ve Sağ Tık İntikal Cilası:**
  - Zemine sağ tıklandığında beliren hareket halkasının (move ping) animasyonlu şık bir halka efekti alması.
- [ ] **7.3. Oyun Ekonomisi ve Kaynak Dengelemesi (Resource Balance):**
  - Bina maliyetleri, birim üretim süreleri, toplama hızları ve kaynak dağılımının dengeli ve akıcı bir oyun döngüsü için kalibre edilmesi.
- [ ] **7.4. Plastik Figür Devrilme Ölüm Hareketi:**
  - Asker öldüğünde gerçek plastik masa figürü gibi dairesel kaidesiyle birlikte kaskatı yana devrilmesi.
- [ ] **7.5. Plastik Kıvılcım & Parçacık Vuruş Efektleri:**
  - Kan yerine renkli plastik kıymık ve mikro parçacıkların saçılması.
- [ ] **7.6. Masa & Oyuncak Materyalleri (Toy Shader / Material):**
  - Binalara ve çevreye askerlerdeki parlak plastik / boyalı ahşap maket oyuncak dokusunun uyarlanması.
- [ ] **7.7. MCP 3D Viewport ile AI Komutan Panelini Birleştirme:**
  - AI taktik tavsiye ürettiğinde sağ alttaki 3D modelin ağzını oynatarak konuşması.
- [ ] **7.8. Dinamik Müzik ve Ambiyans İnce Ayarı (Fine-tune):**
  - Dinamik müzik geçişleri ve ortam ambiyans sesleri oyun içi testlerle finetune edilecek.

---

## ✅ Tamamlanan Özellikler (Completed)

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

# 📋 Emberfront RTS — Canlı Görev Listesi & Yol Haritası (Master Task List)

> **⚠️ AGENTLAR İÇİN ZORUNLU KURAL (MANDATORY RULE FOR ALL AGENTS):**
> 1. Projede herhangi bir geliştirme yapmadan önce veya kullanıcı **"sırada ne var?"**, **"yapılacak ne var?"**, **"listeyi ver"** dediğinde **MUTLAKA bu dosyayı (`TASKS.md`) okuyun**.
> 2. Bir göreve başlarken bu listedeki maddeyi referans alın. Görevi tamamlayıp commit attığınızda buradaki kutucuğu `- [x]` olarak işaretleyin ve "Tamamlananlar" bölümüne işleyin.
> 3. Kullanıcı yeni bir özellik veya mekanik eklediğinde ya da detaylandırdığında, bu dosyayı güncelleyin.
> 4. Hem Arda'nın hem de Can'ın (veya diğer geliştiricilerin) agentları bu listeyi tek ortak gerçeklik kaynağı (**Single Source of Truth**) olarak kabul eder.

---

## ⏳ Sırada Bekleyen Özellikler (Active Backlog)

### 🖥️ 1. Kullanıcı Arayüzü & HUD (UI)
- [ ] **1.3. Zengin Hover Tooltip (Bilgi Kartı Pop-up) Sistemi:**
  - Butonların (inşa, eğitim, teknoloji) üzerine gelindiğinde açılan altın çerçeveli koyu bilgi kartı:
    - Başlık ve Kısayol Tuşu: Örn. `TOWN CENTER [Q]`
    - Dinamik Kaynak Bedeli: Kaynak yetiyorsa beyaz, **yetersizse kırmızı yanan kaynak ikonlu maliyet** (`500 [Odun]`, `200 [Yiyecek], 200 [Altın]`).
    - İnşa Limiti / Önkoşul: `İnşa Limiti: 1 / 1` (kırmızı/yeşil uyarı).
    - Etki / Açıklama / Bonuslar: Örn. `Madencilerin altın toplama hızını %20 artırır.`
- [ ] **1.5. İnfo ve Aksiyon Panellerinin Komple Revizyonu:** (Can: lite stat rows done — saldırı/menzil/aralık, zırh, hız, görüş, duruş, güçlü/zayıf, bina zırh/görüş/üretim satırları; kalan: portre, bayrak, [+] detay butonu, bina savunma menzili/garrison, ActionGrid AoE3 çerçeve estetiği — sahne/prefab gerektirir)
  - **Birim Bilgi Kartı:** Can barı, hız (çizme), zırh (kalkan), saldırı güçleri (kılıç/yay/kuşatma), birim portresi, oyuncu bayrağı ve `[+]` detay açma butonu.
  - **Bina Bilgi Kartı:** Bina canı, savunma saldırı menzili, garrison (içeri alma) kapasitesi ve bayrak.
  - **Aksiyon Izgarası (ActionGrid):** Formasyonlar, duruşlar, inşa butonları ve yeteneklerin AoE3 ahşap/metal çerçeve estetiğine uyarlanması.

---

### 🎥 2. Kamera Sistemi Revizyonu (AoE3 Dinamik Eğim & Zoom)

---

### ⚔️ 3. Oynanış & RTS Kontrolleri (Gameplay)
- [ ] **3.1. Shift ile Çoklu Sıralı Rota (Waypoint Queuing):**
  - Shift tuşuna basılı tutarak haritada veya minimap üzerinde sağ tıklandığında sıralı hareket noktaları (A -> B -> C rotası) oluşturma ve birimin sırayla intikal etmesi.
- [ ] **3.2. Shift ile Çoklu Bina Yerleştirme (Multi-Building Placement):**
  - Shift'e basılı tutarak peş peşe birden fazla ev, tarla veya kule temeli atabilme; işçinin sırayla hepsini inşa etmesi.

---

### 🚩 4. Toplanma Noktası (Rally Point) Görsel Sancağı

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

---

### 🎨 7. Görsel Cila & Oyuncak Savaşları Teması
- [ ] **7.3. Oyun Ekonomisi ve Kaynak Dengelemesi (Resource Balance):**
  - Bina maliyetleri, birim üretim süreleri, toplama hızları ve kaynak dağılımının dengeli ve akıcı bir oyun döngüsü için kalibre edilmesi.
- [ ] **7.6. Masa & Oyuncak Materyalleri (Toy Shader / Material):**
  - Binalara ve çevreye askerlerdeki parlak plastik / boyalı ahşap maket oyuncak dokusunun uyarlanması.
- [ ] **7.8. Dinamik Müzik ve Ambiyans İnce Ayarı (Fine-tune):**
  - Dinamik müzik geçişleri ve ortam ambiyans sesleri oyun içi testlerle finetune edilecek.

---

## ✅ Tamamlanan Özellikler (Completed)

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
- [x] **Sistem Bildirimleri & Chat Entegrasyonu (1.4) (Can):**
  - Sol ekranda (sohbet kutusunun altında) kendi kendini kuran bildirim akışı (`NotificationFeedUI`): `[Bina] inşası tamamlandı.`, `[Birim] eğitildi.` (tekrarlar `(x3)` ile birleşir), nüfus tıkanınca `Daha fazla birim için Ev inşa edin!` (30 sn'de bir), `N. Çağ'a ulaşıldı!` ve `[Birim/Bina] üretmek/inşa etmek için ek [Miktar] [Kaynak] gerekiyor.`; bina, çağ ve nüfus mesajları sohbet geçmişine de "Sistem" olarak yazılır.
  - Client'ta bina/birim/nüfus/çağ bildirimleri çoğaltılmış durumdan algılanır; "kaynak yetersiz" mesajı yalnızca host/offline'da (`CommandBus.OnResult`) çalışır, client için `NotifyShortage` hazır ama butonlara bağlanmadı.
- [x] **MCP 3D Viewport ile AI Komutan Panelini Birleştirme (7.7) (Can):**
  - AI taktik tavsiye verdiğinde portre konuşur (`PostAdvice` → ağız fonemleri + baş hareketi); konuşma süresi metin uzunluğuna bağlandı, AI düşünürken portre şeridinde "Düşünüyor..." görünür, hata/iptalde temizlenir.
- [x] **Oyun İçi SFX (6.3.3) (Can):**
  - Ses dosyası yok: `SfxSynth` sesleri kodla üretir (yumuşak, plastik/oyuncak tınılı kısa sesler, önbellekli `AudioClip`), `SfxService` çalışma anında kurulur (12 AudioSource havuzu, ses seviyesi, ses başına bekleme süresi). Seçim tıkı, hareket/saldırı onayı (`CommandBus.OnResult`), bina yerleştirme, bina tamamlanma, birim eğitimi, vuruş/ölüm tıkırtısı, yetersiz kaynak/nüfus vızıltısı ve çağ atlama fanfarı; yalnızca yerel oyuncuyu ilgilendiren olaylar çalınır.

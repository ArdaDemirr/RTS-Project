# Ağ & Photon Fusion Kuralları

1. Ağ mimarisi: **Photon Fusion 2 — Host Mode**.
2. Otorite modeli:
   - Host (Player 1) `StateAuthority`'dir; NavMesh, savaş, ekonomi, üretim, kazanma mantığı yalnız host'ta yürütülür.
   - Client (Player 2) yalnız `CommandBus` üzerinden RPC komutu gönderir ve replike durumu izler.
3. Sync Adapter Deseni:
   - `Gameplay` sınıfları Fusion'dan habersizdir.
   - `Network` katmanında her nesne için bir adaptör bulunur (`UnitNetSync : NetworkBehaviour`).
   - Host `FixedUpdateNetwork` ile durumu `[Networked]` alanlara yazar; client `Render` ile bunu `UnitVisuals` bileşenine aktarır.
4. Kimlik Güvenliği:
   - İstemciden gelen `cmd.Issuer` alanına güvenilmez. Host, RPC'nin geldiği `PlayerRef` bilgisinden issuer slotunu bizzat yazar.
5. Sırlar:
   - `PhotonAppSettings.asset` kesinlikle commit edilmez (`.gitignore`'dadır).

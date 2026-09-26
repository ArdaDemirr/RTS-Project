# Unity Kuralları

1. Unity 6.0.x (URP) kullanılmaktadır.
2. `UnityEngine.InputSystem` kullanılmalıdır. Eski `Input.GetKey*` kullanımı yasaktır.
3. Yeni `.cs` dosyaları için `.meta` dosyası elle OLUŞTURULMAZ. Unity otomatik üretir.
4. Dosya silinirken veya taşınırken `.meta` dosyası da birlikte silinmeli/taşınmalıdır.
5. `.unity`, `.prefab`, `.asset`, `.mat` dosyaları elle metin olarak düzenlenmez. Gerekiyorsa `Scripts/Editor/` altında menü komutu içeren Editor script yazılır.
6. Tüm C# sınıfları `namespace Emberfront.<Modül>` içinde olmalıdır.
7. Kodda sihirli sayılar yasaktır; tüm birim/bina değerleri `GameDatabase` üzerinden JSON'dan okunmalıdır.
8. Asmdef sınırlarına titizlikle uyulmalıdır. `Core` ve `Gameplay` katmanlarında `using Fusion;` kesinlikle yasaktır.

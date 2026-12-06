# DeepDimmer Dokümantasyon Fihristi

Bu fihrist, `DeepDimmer` projesinde doğrulanmış donanım, görüntüleme ve Win32 etkileşim bilgisinin giriş noktasıdır. Katman, parlaklık ölçeği, kısayol veya OSD üzerinde değişiklik yapmadan önce ilgili belgeyi oku.

## Temel Rehberler

- [Dokümantasyon-Neden-Önemli.md](Dokümantasyon-Neden-Önemli.md): Proje bilgisinin neden korunduğunu ve devir sürecindeki rolünü açıklar.
- [Dokümantasyon-Nasıl-Yapılır.md](Dokümantasyon-Nasıl-Yapılır.md): Belge eklerken, doğrularken ve güncellerken uygulanacak kuralları tanımlar.

## Doğrulanmış Teknik Konular

- [Katman-Ve-Mavi-Gürültü-Mimarisi.md](Katman-Ve-Mavi-Gürültü-Mimarisi.md): `SetLayeredWindowAttributes` yerine `CreateDIBSection` + `UpdateLayeredWindow` üzerinde `0..4080` Mavi Gürültü kullanılmasının nedenini, 6-bit+FRC panellerde `1x1` dama çakışmasını ve boş adım üretmeyen DICOM Barten JND eşleme tablosunu değiştirmeden veya incelemeden önce okunur.
- [Parlaklık-Ve-Kısayol-Etkileşimi.md](Parlaklık-Ve-Kısayol-Etkileşimi.md): `\\.\LCD` çekirdek parlaklık kontrolü, Windows 11 güç planı senkronizasyonu, `Fn` parlaklık tuşlarının ACPI davranışı, `AltGr` kısayol çözümlemesi, sistem tepsisi tekerlek algılaması ve Windows 11 Acrylic OSD katman sırası üzerinde çalışırken okunur.

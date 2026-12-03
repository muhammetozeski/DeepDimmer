# Dokümantasyon Neden Önemli?

Bu dizin, `DeepDimmer` geliştirilirken donanım testleri, Win32 katman denemeleri ve görsel algı ölçümleriyle doğrulanmış kalıcı teknik bilginin kaynağıdır.

- **Deneme-yanılma tekrarını önler:** Örneğin 6-bit+FRC eDP panellerde `1x1` dama deseninin neden donanım polarite/FRC ızgarasıyla çakıştığı veya `Fn` parlaklık tuşlarının neden kullanıcı modunda geri çevrildiğinde parlaklık sıçraması ürettiği yeniden araştırılmaz.
- **Doğrulanmış sınırı korur:** Kaynak kod incelemesi, çekirdek IOCTL sorgusu ve kullanıcı gözlemiyle doğrulanan davranışlar kanıt türüyle birlikte saklanır.
- **Ortak kavram dili sağlar:** Birleşik ölçek (`-NegativeScaleLimit .. +100`), Mavi Gürültü alt adımı (`0 .. 4080`) ve Windows donanım parlaklığı (`0 .. 100`) kavramlarının birbirine karıştırılmasını engeller.

Yapılan işlerin kronolojik özeti veya geçici görev durumu burada tutulmaz; devir tecrübeleri `Walkthrough/` altında yer alır.

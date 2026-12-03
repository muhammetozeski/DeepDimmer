# Dokümantasyon Nasıl Yapılır?

## 1. Hangi bilgi Docs'a girer?
- Yalnızca bu projede deney, donanım sorgusu veya gerçek çalışma testiyle doğrulanmış yöntemler, kısıtlar ve mimari gerekçeler yazılır.
- Standart WinForms veya C# kütüphanelerinin genel internet açıklamaları, oturum günlükleri ve yapılacak iş planları buraya eklenmez.

## 2. Kanıt ve kapsam belirtme
- Bir bilginin dayanağını (örneğin `\\.\LCD` IOCTL testi, `DisplayConfigGetDeviceInfo` çıktısı veya görsel eşik testi) ve hangi koşullarda geçerli olduğunu açıkça yaz.
- Doğrulanmamış varsayımları kesin kural gibi belgeleme.

## 3. Fihrist ve bakım disiplini
- Yeni konu belgesi eklendiğinde veya kapsamı değiştiğinde [İçindekiler.md](İçindekiler.md) dosyasını aynı işin parçası olarak güncelle.
- Kod veya tasarım kararı değiştiğinde eski bilgiyi silmeden çelişen ikinci bir dosya açma; doğrudan ilgili konu belgesini güncelle.
- Türkçe karakterleri eksiksiz kullan; kod, API ve dosya adlarını gerçek yazımıyla koru.

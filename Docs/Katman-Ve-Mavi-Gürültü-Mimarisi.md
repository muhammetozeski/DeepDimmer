# Katman ve Mavi Gürültü Mimarisi

Bu belge, `DeepDimmer` katman motorunun neden klasik `SetLayeredWindowAttributes` çağrısını kullanmadığını, `6-bit + FRC` IPS eDP panellerde ara alfa kademelerinin nasıl bozulmadan üretildiğini ve kullanıcı ölçeğinin (`0 .. NegativeScaleLimit`) nasıl sıfır ölü adımla fiziksel piksel tamponuna eşlendiğini açıklar.

## 1. Neden `SetLayeredWindowAttributes` Kullanılmaz?

`user32.dll!SetLayeredWindowAttributes` fonksiyonu tüm pencere için tek bir `byte bAlpha` (`0..255`) alır. Bu sınır altında:

- İki komşu kademe arasındaki opaklık farkı sabit `%0,392` (`1 / 255`) olur.
- `256`'dan daha yüksek bir ölçek (örneğin `500` veya `1020`) doğrudan `byte`'a yuvarlandığında ardışık tuş basışlarının önemli bir kısmı aynı `byte` değerini üretir ve ekranda hiçbir piksel değişmez.
- HDR olmayan standart masaüstü kompozisyonunda (`8-bit` DWM arka tamponu) tekdüze `float` katman opaklığı da son tarama aşamasında yine `8-bit` tam sayıya indirgenir.

Bu nedenle projede `SetLayeredWindowAttributes` tamamen kaldırılmış; katman yüzeyi `Overlay/DimOverlayManager.cs` içinde doğrudan piksel başına alfa (`ULW_ALPHA`) kabul eden `gdi32.dll!CreateDIBSection` + `user32.dll!UpdateLayeredWindow` çifti üzerine kurulmuştur.

## 2. `0 .. 1020` Fiziksel Kademe ve Mavi Gürültü (`BlueNoiseTile4`)

Tek bir 32-bit ön-çarpımlı (`premultiplied BGRA`) pikselin alfa kanalı `0..255` tam sayı alsa da yüksek piksel yoğunluklu (`~141 PPI` ve üzeri) ekranlarda komşu piksellerin ışık akısı göz merceğinde birleşir. `DimOverlayManager`:

1. Her hedef ekran için yeniden kullanılan, yukarıdan aşağıya (`BiHeight = -height`) 32-bit bir `DIBSection` belleği ayırır; her tuş basışında yeni GDI nesnesi veya yığın dizisi tahsis etmez.
2. `fineUnits1020` (`0 .. 1020`, `255 × 4`) değerini taban `byte` ve `1/4` çeyrek alt kademeye ayırır:
   - `baseByte = fineUnits1020 >> 2` (`0..255`)
   - `sub4 = fineUnits1020 & 3` (`0..3`)
3. `sub4 == 0` olduğunda tüm yüzeyi `Span<uint>.Fill` ile tek pikselle doldurur; ara kademelerde ise `256 × 256` boyutlu **Interleaved Gradient Noise** (`BlueNoiseTile4`) eşik tablosuna göre piksellerin tam `sub4 / 4` (`%25`, `%50`, `%75`) oranını `baseByte + 1`, kalanını `baseByte` ön-çarpımlı piksel değeriyle yazar. `16` piksellik (`4080`) havuz yerine `4` piksellik (`1020`) çeyrek-adım seçilmesinin nedeni, `800:1` IPS arka ışık sızıntısı altında `1/16` byte farkının (`< 0,25 JND`) insan gözü tarafından fiziksel olarak seçilememesi ve `1/4` yoğunluğun seyrek `1/16` nokta dokusu oluşturmamasıdır.
4. Filtre seviyesi `0` olduğunda katman pencerelerini şeffaf bırakmak yerine `ShowWindow(..., SW_HIDE)` ile tamamen gizler; böylece pozitif parlaklık bölgesinde DWM birleştirme yükü ve işlemci kullanımı `%0` kalır.

### 6-bit + FRC Panellerde Neden `1×1` Dama Deseni Değil Mavi Gürültü Kullanılır?

Birçok dizüstü FHD IPS eDP panel (örneğin doğrulama donanımı olan `AUO B156HAN02.1`, `BitsPerChannel = 6`) donanımda kanal başına `6-bit` (`64` seviye) çalışır; GPU ve TCON katmanı `8-bit` (`256` seviye) ara tonları üretmek için kendi uzamsal polarite inversiyonu ve kare hızı kontrolü (`FRC`) ızgarasını uygular.

Düzenli `1×1` dama (`(x + y) & 1`) veya küçük periyotlu düzenli matrisler kullanıldığında uygulama deseni GPU/panel ızgarasıyla faz girişimi (`aliasing`) yapar ve yarım-byte ara ton farkı kaybolur. `52.9829189 * Frac(0.06711056 * x + 0.00583715 * y)` tabanlı `256 × 256` Mavi Gürültü (`IGN`) deseni ise enerjiyi yüksek uzamsal frekanslara düzensiz dağıttığı için hem `6-bit + FRC` ızgarasıyla çakışmaz hem de gözle seçilebilir doku/kumlanma oluşturmadan yarım-byte ve çeyrek-byte ara kademeleri net üretir.

## 3. Boş Adım Üretmeyen DICOM PS3.14 Barten JND Eşleme Tablosu

`Core/ColorFilterPresets.cs` içindeki `BuildFineUnitsLut(scaleLimit, maxOpacityPercent, usePerceptualCurve)` metodu, kullanıcının ayarladığı negatif ölçek sınırını (`NegativeScaleLimit`, varsayılan `500`, aralık `10 .. 1020`) `0 .. 1020` fiziksel Mavi Gürültü birimine dönüştürür:

- **Algısal eğri (`usePerceptualCurve = true`):** Düşük arka ışıkta (`~21,6 cd/m²`, `800:1` IPS kontrast tabanı) insan gözünün kontrast duyarlılığını modelleyen **NEMA DICOM PS3.14 Barten JND** 8. derece logaritmik polinomu (`ComputeDicomJnd`) ve 48 adımlı ikili arama tersi (`InvertDicomJnd`) kullanılır. Böylece ölçeğin hem başındaki hem de koyu ucundaki adımlar doğrusal opaklık yerine göz algısına göre dengelenir.
- **Kesin monotonluk geçişi (Sıfır ölü basış garantisi):** `targetMaxUnits >= scaleLimit` olduğu tüm ölçeklerde (varsayılan `%98` maksimum opaklık için `targetMaxUnits = 1000 >= 500`) iki yönlü izotonik düzeltme (`lut[s] = max(lut[s], lut[s - 1] + 1)` ve geri geçişte `lut[s] = min(lut[s], lut[s + 1] - 1)`) uygulanır. Bu sayede `lut[0] < lut[1] < ... < lut[scaleLimit]` koşulu matematiksel olarak garanti edilir; kullanıcı ölçek sayısını ayarlardan değiştirdiğinde tek bir `1` puanlık kısayol basışı bile aynı piksel durumunu tekrar etmez.

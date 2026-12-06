# Parlaklık ve Kısayol Etkileşimi

Bu belge, Windows 11 donanım parlaklığı ile negatif filtre bölgesi arasındaki geçiş kurallarını, neden donanım `Fn` parlaklık tuşlarının engellenmediğini, `\\.\LCD` çekirdek kontrolünü ve Acrylic OSD katman sırasını açıklar.

## 1. Neden ACPI `Fn` Parlaklık Tuşları Engellenmez?

Dizüstü bilgisayarların önemli bir bölümünde (doğrulanan Compal/Acer eDP ACPI mimarisi dahil) `Fn` parlaklık tuşları klavye denetleyicisinden (`i8042` / HID klavye) geçmez; `WH_KEYBOARD_LL` ve `RawInput` katmanlarına hiçbir sanal tuş (`VK`) olayı düşmez. Gömülü denetleyici (`EC`) doğrudan ACPI bildirimi (`0x86` / `0x87`) üreterek `monitor.sys` üzerinden kullanıcı modundaki `DisplayEnhancementService` hizmetini tetikler.

Kullanıcı modundan `DisplayEnhancementOverride` veya olay sonrası geri yazma ile bu tuşu bastırmak istendiğinde, servis önce donanım parlaklığını yükseltip ardından uygulama geri çektiği için `%0` sınırında gözü rahatsız eden anlık parlama (`art-azal` sıçraması) oluşur. Bu nedenle `DeepDimmer`, sistemin yerleşik `Fn` tuşlarına müdahale etmez ve sürücü/servis yaması kurmaz; bunun yerine kendi küresel kısayolları üzerinden birleşik ölçeği kesintisiz yönetir.

## 2. Birleşik Ölçek (`-NegativeScaleLimit .. +100`), Varsayılan `1` Adım Hassasiyeti ve Basılı Tutuş İvmesi

`Core/DimmerController.cs` tek bir birleşik parlaklık ekseni uygular (`WindowsStep = 1`, `FilterStep = 1` varsayılan):

- **Azaltma kısayolu (varsayılan `AltGr + ç`):**
  1. Filtre kapalıyken (`FilterLevel == 0`) ve donanım parlaklığı `0`'ın üzerindeyken önce Windows donanım parlaklığını `WindowsStep` kadar `0`'a doğru indirir.
  2. Donanım parlaklığı `0`'a ulaştığında sonraki her basışta `FilterLevel` değerini `FilterStep` kadar `NegativeScaleLimit` (varsayılan `500`, yani `-500`) yönünde artırır.
- **Artırma kısayolu (varsayılan `AltGr + .`):**
  1. Filtre aktifken (`FilterLevel > 0`) Windows donanım parlaklığına **dokunmaz** (`0`'da tutar); yalnızca katman filtresini `FilterStep` kadar `0`'a doğru soldurur.
  2. Filtre tamamen kapandığında (`FilterLevel == 0`) sonraki basışlar Windows donanım parlaklığını `+100`'e doğru yükseltir.
- **Basılı tutuş ivmesi (`EnableHoldAcceleration`, kayan toggle ile açılıp kapatılabilir):**
  - Tek basışta her zaman tam taban adım (`1` birim) uygulanır.
  - Kısayol basılı tutulduğunda işletim sistemi tekrarlarıyla birlikte ek adım ivmesi (`ComputeHoldAccelerationBonus`) basılı tutulan süre boyunca kesintisiz artar: ilk `3` saniyede `+1`, sonraki `4` saniyede (`3..7 sn`) `+1`, sonraki `5` saniyede (`7..12 sn`) `+2` (ve daha uzun basılı tutuşta her `5` saniyede `+2`). Küsuratlı ivme `_stepRemainder` akümülatöründe kayıpsız biriktirilir; `0` sınırı geçilirken akümülatör temizlenerek sınırda sıçrama önlenir.
  - Tuş bırakma anı `15 ms` aralıklı `GetAsyncKeyState` izleyicisiyle yakalanır; böylece hızlı art arda tek basışlar yanlışlıkla basılı tutuş sayılmaz. Ön planda yükseltilmiş (`UIPI` / Yönetici) bir pencere varken `GetAsyncKeyState` `0` dönerse tekrar aralığı zaman aşımı yedeği devreye girer.

Her donanım adımı öncesinde `SyncHardwareBrightnessBeforeStep()` gerçek sürücü parlaklığını okur; ayrıca `DimmerApplicationContext` üzerindeki gizli mesaj penceresi `GUID_CONSOLE_DISPLAY_STATE` / `GuidVideoBrightness` güç bildirimlerini (`WM_POWERBROADCAST` / `PBT_POWERSETTINGCHANGE`) dinleyerek kullanıcının Windows Hızlı Ayarlar çubuğundan yaptığı dış değişiklikleri senkronize tutar.

## 3. `\\.\LCD` Çekirdek IOCTL ve Güç Planı Senkronizasyonu

`Core/BrightnessService.cs`, WMI (`WmiMonitorBrightnessMethods`) sorgularının yarattığı gecikme ve COM yükünden kaçınmak için doğrudan `\\.\LCD` aygıt tanıtıcısını açık tutar:

- Okuma: `IOCTL_VIDEO_QUERY_DISPLAY_BRIGHTNESS` (`0x00230498`)
- Yazma: `IOCTL_VIDEO_SET_DISPLAY_BRIGHTNESS` (`0x0023049C`, `DisplayPolicyBoth = 0x03`) — tek çağrı yaklaşık `0,2 ms` sürer.
- Güç planı eşitlemesi: Yalnızca `\\.\LCD` yazıldığında arka ışık anında değişir ancak Windows 11 Hızlı Ayarlar kaydırıcısı eski değerde kalabilir. Bu yüzden her başarılı IOCTL yazımından sonra `powrprof.dll` üzerinden `PowerGetActiveScheme`, `PowerWriteACValueIndex`, `PowerWriteDCValueIndex` ve `PowerApplySettingChanges` çağrılarak işletim sistemi göstergesiyle tam uyum korunur.
- Kurtarma: Uyku veya ekran yeniden bağlanması sonrasında `\\.\LCD` tanıtıcısı geçersizleşirse servis önce tanıtıcıyı yeniden açar, donanım bunu da reddederse (örneğin masaüstü harici monitörlerde) `root\wmi` yedeğine düşer; masaüstü sistemlerde donanım parlaklığı desteklenmiyorsa (`-1`) uygulama çökmeden doğrudan negatif filtre bölgesinde çalışır.

## 4. Klavye Düzenine Duyarlı `AltGr` Kısayol Çözümlemesi

Windows'ta `AltGr`, `RegisterHotKey` API'sinde `MOD_CONTROL | MOD_ALT` (`0x0002 | 0x0001`) bayrak çifti olarak temsil edilir. `ç` ve `.` karakterlerinin sanal tuş (`VK`) kodları klavye düzenine (Türkçe Q, Türkçe F, ABD Uluslararası vb.) göre değişebildiği için `Core/HotkeyBinding.cs`:

- Etkin klavye düzenini `GetKeyboardLayout(0)` ile alır ve `VkKeyScanEx` çağrısıyla karakterin gerçek `VK` kodunu çalışma anında çözer (bulunamazsa Türkçe Q karşılıkları olan `0xDC` ve `0xBE` yedeklerine döner).
- Arayüz gösteriminde `MOD_CONTROL | MOD_ALT` kombinasyonunu `AltGr` olarak yazar, tuş adını ise `MapVirtualKeyEx` + `GetKeyNameText` üzerinden yerel klavye etiketiyle üretir.

## 5. Dahili eDP Panel Tespiti ve Windows 11 Acrylic OSD Katman Sırası

- **Dahili panel tespiti (`Overlay/InternalPanelLocator.cs`):** `QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS)` çağrısıyla her hedefin `outputTechnology` alanı okunur; `DISPLAYCONFIG_OUTPUT_TECHNOLOGY_INTERNAL`, `DISPLAYCONFIG_OUTPUT_TECHNOLOGY_DISPLAYPORT_EMBEDDED` veya `DISPLAYCONFIG_OUTPUT_TECHNOLOGY_LVDS` olan ekran dahili dizüstü paneli olarak seçilir.
- **OSD tasarımı ve Z-sırası (`Overlay/BrightnessOsdForm.cs`):** Gösterge, Windows 11 yerel parlaklık açılır kartının ölçülerine (`96 DPI`'da `182 × 44 DIP`, görev çubuğunun `12 DIP` üstü, `DWMWCP_ROUND` yuvarlatılmış köşe, `SetWindowCompositionAttribute` `WCA_ACCENT_POLICY = 19` / `ACCENT_ENABLE_ACRYLICBLURBEHIND = 4`, `0xCC2C2C2C` koyu akrilik zemin ve `Segoe Fluent Icons \uE706` güneş simgesi) uyacak biçimde çizilir. Pozitif bölgede soldan sağa `#67BCE8` mavi çubuk, negatif bölgede sağdan sola büyüyen `#FF5263` yumuşak neon kırmızı çubuk kullanılır.
- Hem karartma katmanı hem OSD `HWND_TOPMOST` olduğundan, `DimOverlayManager.EnsureOsdAboveCallback` her katman güncellemesinden sonra `BrightnessOsdForm.RaiseAboveOverlay()` çağrısını tetikler; böylece ekran `%98` karartıldığında bile OSD göstergesi karartma katmanının üstünde okunaklı kalır.

## 6. Sistem Tepsisi İkonu Üzerinde Fare Tekerleği (`TrayWheelMonitor`)

.NET 10 `System.Windows.Forms.NotifyIcon` denetiminin iç `WndProc` yönlendirmesi yalnızca `0x0200 .. 0x0209` (`WM_MOUSEMOVE` .. `WM_MBUTTONDBLCLK`) aralığını işler ve Windows `Shell_NotifyIcon` bildirim alanı `WM_MOUSEWHEEL` (`0x020A`) iletilerini uygulama penceresine iletmez. Bu nedenle sistem tepsisi tekerlek desteği `UI/TrayWheelMonitor.cs` üzerinden istek anında açılan bir `WH_MOUSE_LL` kancasıyla uygulanır:

- **Yanlış `^` Taşma Düğmesi Tetiklemesini Önleme:** Windows 11 Build `26300` üzerinde `Shell_NotifyIconGetRect`, simge taşma menüsüne gizliyken ve menü kapalıyken simge yerine taşma `^` düğmesinin dikdörtgenini (`S_OK`) döndürür. Ancak `NotifyIcon.MouseMove` olayı `^` düğmesinin üzerine gelindiğinde hiç tetiklenmez; yalnızca simgenin kendi üzerine gelindiğinde (görev çubuğunda veya açık taşma penceresinde) tetiklenir. Bu yüzden kanca yalnızca `NotifyIcon.MouseMove` sırasında imleç `Shell_NotifyIconGetRect` dikdörtgeni içindeyse kurulur.
- **Yüksek DPI ve Pencere Doğrulaması:** `DeepDimmer` süreci varsayılan `SystemAware` DPI modunda çalıştığından ve `MSLLHOOKSTRUCT.pt` daima fiziksel ekran koordinatı taşıdığından, `GetCursorPos`, `Shell_NotifyIconGetRect` ve `WindowFromPoint` çağrıları `SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2)` geçici bloğu içinde çalıştırılır. `WM_MOUSEWHEEL` anında hem imlecin ikon dikdörtgeni içinde kaldığı hem de `GetAncestor(WindowFromPoint, GA_ROOT)` sonucunun başlangıçtaki görünür pencereyle (`Shell_TrayWnd` veya açık taşma penceresi) eşleştiği doğrulanır; böylece `Esc` ile taşma penceresi kapansa bile arkadaki pencerenin kaydırılması engellenmez.
- **Sıfır Boşta Yük ve Adım Bağlantısı:** İmleç ikondan çıktığında, bağlam menüsü açıldığında veya `250 ms` güvenlik denetimi pencere/konum değişimi gördüğünde `UnhookWindowsHookEx` ile kanca hemen kaldırılır. Her `120` tekerlek birimi (yön değişiminde kalan sıfırlanarak) `DimmerApplicationContext.HandleTrayWheelStep` üzerinden doğrudan `DimmerController.StepIncrease()` (`AltGr + .`) veya `DimmerController.StepDecrease()` (`AltGr + ç`) metodunu çağırır.

namespace DeepDimmer.Localization;

/// <summary>
/// User-facing UI strings, Turkish by default. <see cref="LocManager"/> reflection-writes these
/// fields to <c>lang.tr.xml</c> when missing, and loads matching XML entries when a language is selected.
/// </summary>
internal static class Strings
{
    private const bool IsLogEnabled = true;

    // Application & Tray.
    public static string AppTitle = "DeepDimmer";
    public static string AppDescription = "Donanım sınırının altında Mavi Gürültü hassasiyetli ekran karartma ve renk filtresi";
    public static string TrayStatusFormat = "Ölçek: {0} | Filtre: {1}/{2} (Mavi Gürültü {3}/4080)";
    public static string TrayOpenSettings = "Ayarlar ve Kontrol Ekranı...";
    public static string TrayResetFilter = "Filtreyi Sıfırla (0)";
    public static string TrayExit = "Programı Sonlandır";

    // Language.
    public static string SettingLanguage = "Dil";
    public static string LanguageSystem = "Sistem Dili";

    // Sections.
    public static string GroupLiveControl = "Anlık Parlaklık ve Katman Kontrolü";
    public static string GroupHotkeys = "Kısayol Tuşları (Kutuya tıklayıp tuş kombinasyonuna basın)";
    public static string GroupPrecision = "Negatif Ölçek ve Adım Ayarları (Boş Adım Önleyici JND Motoru)";
    public static string GroupColorAndEye = "Renk Filtresi ve Ek Seçenekler";

    // Live controls.
    public static string LabelWindowsBrightness = "Windows 11 Parlaklığı (0 .. +100):";
    public static string LabelFilterIntensityFormat = "Negatif Filtre (0 .. -{0}):";
    public static string LabelAlphaReadout = "Mavi Gürültü Çıkışı: {0} / 4080  (Taban {1}/255 + {2}/16 piksel karışımı)";
    public static string LabelUnifiedReadout = "Birleşik Ölçek (-{0} .. +100): {1}";
    public static string ButtonResetFilterZero = "Filtreyi Kapat (0)";
    public static string HwBrightnessUnsupported = "Donanım parlaklığı bu ekranda desteklenmiyor";

    // Hotkey labels.
    public static string LabelDecreaseHotkey = "Parlaklık Azalt:";
    public static string LabelIncreaseHotkey = "Parlaklık Arttır:";
    public static string LabelResetHotkey = "Filtreyi Sıfırla (Acil):";
    public static string HotkeyUnassigned = "Atanmamış";
    public static string HotkeyPressPrompt = "Tuşlara basın... (İptal: Esc)";
    public static string ButtonDefaultHotkeys = "Varsayılan (AltGr+ç / AltGr+.)";
    public static string ButtonClearHotkey = "Temizle";
    public static string HotkeyConflictWarning = "Uyarı: '{0}' kısayolu başka bir program tarafından kullanılıyor olabilir.";

    // Scale & stepping.
    public static string LabelNegativeScaleLimit = "Negatif Ölçek Sınırı (x):";
    public static string LabelFilterStep = "Filtre Değişim Adımı:";
    public static string LabelWindowsStep = "Windows Parlaklık Adımı:";
    public static string LabelMaxOpacity = "Maksimum Karartma (%):";
    public static string CheckHoldAcceleration = "Basılı tutarken ivmeli hızlanma (3 sn +1, sonraki 4 sn +1, sonraki 5 sn +2)";
    public static string CheckPerceptualCurve = "Göz algısına göre dengeli JND eğrisi kullan (DICOM Barten — her basış eşit hissedilir)";

    // Color & eye options.
    public static string LabelColorPreset = "Renk Profili:";
    public static string LabelHexColor = "Hex / RGB (#RRGGBB):";
    public static string ButtonPickColor = "Renk Seç...";
    public static string CheckInternalOnly = "Yalnız dahili laptop ekranına uygula";
    public static string CheckShowOsd = "Windows 11 tarzı parlaklık göstergesini (OSD) göster";
    public static string CheckRememberStartup = "Açılışta son filtre seviyesini hatırla";
    public static string CheckEyeRest202020 = "20-20-20 göz dinlendirme hatırlatıcısı (20 dk'da bir 20 sn uzağa bak)";
    public static string EyeRestToastMessage = "Göz Dinlendirme (20-20-20): 6 metre uzağa bakın — {0} sn";

    // Color preset titles & descriptions.
    public static string PresetPureBlackTitle = "Saf Siyah — #000000 (Nötr Karartma)";
    public static string PresetPureBlackDesc = "Renkleri ve siyah kontrastını bozmadan yalnızca ekran parlaklığını düşürür (Önerilen).";
    public static string PresetScotopicRedTitle = "Skotopik Derin Kırmızı — #D90000 (>620 nm)";
    public static string PresetScotopicRedDesc = "Çubuk (rod) hücreleri ve melanopsin >620 nm kırmızıya neredeyse duyarsızdır; karanlık adaptasyonu içindir.";
    public static string PresetCandle1900KTitle = "1900K Mum Işığı — #FF8912";
    public static string PresetCandle1900KDesc = "CIE 1900K kara cisim tonu; gece uyumadan önce mavi spektrumu azaltmak isteyenler için sıcak kehribar.";
    public static string PresetAmber2300KTitle = "2300K Akşam Kehribarı — #FF9E3D";
    public static string PresetAmber2300KDesc = "CIE 2300K sıcak ton; düşük yoğunlukta akşam kullanımı için yumuşak filtre.";
    public static string PresetWarm2700KTitle = "2700K Sıcak Beyaz — #FFB16E";
    public static string PresetWarm2700KDesc = "CIE 2700K akkor lamba tonu; düşük opaklıkta hafif sıcak katman.";
    public static string PresetCustomTitle = "Özel Renk (Hex / RGB)";
    public static string PresetCustomDesc = "Yandaki kutudan istediğiniz #RRGGBB veya R,G,B değerini girin ya da renk seçiciden belirleyin.";

    // Bottom actions & status.
    public static string ButtonSaveApply = "Ayarları Kaydet";
    public static string ButtonHideToBackground = "Pencereyi Kapat (Arka Plana Dön)";
    public static string ButtonTerminateApp = "Programı Sonlandır";
    public static string StatusSaved = "Ayarlar kaydedildi ve uygulandı.";
    public static string StatusInvalidNumber = "Lütfen geçerli bir tam sayı girin ({1}..{2}): {0}";
    public static string StatusInvalidHex = "Geçersiz renk kodu. Örnek: #000000, #D90000 veya 255,40,0";
}

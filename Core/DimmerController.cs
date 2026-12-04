using System.Drawing;
using DeepDimmer.Overlay;

namespace DeepDimmer.Core;

/// <summary>
/// Owns the unified brightness state across <c>[-NegativeScaleLimit .. +100]</c>
/// (<c>WindowsBrightness 0..100</c> and <c>FilterLevel 0..NegativeScaleLimit</c>, default <c>500</c>),
/// mapping every discrete filter step through a strictly monotonic DICOM Barten JND lookup table onto the
/// <c>0..4080</c> Blue-Noise per-pixel surface with zero wasted keypresses.
/// </summary>
internal sealed class DimmerController : IDisposable
{
    const bool IsLogEnabled = true;

    readonly BrightnessService _brightnessService;
    readonly DimOverlayManager _overlayManager;
    readonly BrightnessOsdForm _osdForm;
    readonly EyeRestToastForm _eyeRestForm;
    readonly System.Windows.Forms.Timer _eyeRestTimer;
    readonly System.Windows.Forms.Timer _persistTimer;

    int _windowsBrightness;
    int _filterLevel;
    int _lastAppliedWinBrightness = -1;
    bool _hardwareBrightnessSupported = true;
    double _stepRemainder;
    bool _persistPending;

    int _cachedScaleLimit = -1;
    int _cachedMaxOpacity = -1;
    bool _cachedPerceptual;
    int[] _fineUnitsLut = [0];
    bool _disposed;

    /// <summary>Raised on the UI thread whenever Windows brightness, filter level, scale limit, or color settings change.</summary>
    public event Action? StateChanged;

    public int WindowsBrightness => _windowsBrightness;
    public int FilterLevel => _filterLevel;
    public int NegativeScaleLimit => _cachedScaleLimit > 0 ? _cachedScaleLimit : ClampScaleLimit(Settings.NegativeScaleLimit.Value);
    public bool HardwareBrightnessSupported => _hardwareBrightnessSupported;
    public int CurrentFineUnits4080 { get; private set; }
    public int CurrentBaseByte => CurrentFineUnits4080 >> 4;
    public int CurrentSubStep16 => CurrentFineUnits4080 & 15;
    public Color CurrentFilterColor { get; private set; } = Color.Black;

    /// <summary>
    /// Returns the unified brightness coordinate in <c>[-NegativeScaleLimit .. +100]</c>:
    /// <c>-FilterLevel</c> when the dimming filter is active, otherwise <c>+WindowsBrightness</c>.
    /// </summary>
    public int UnifiedScaleValue => _filterLevel > 0 ? -_filterLevel : _windowsBrightness;

    public DimmerController(
        BrightnessService brightnessService,
        DimOverlayManager overlayManager,
        BrightnessOsdForm osdForm,
        EyeRestToastForm eyeRestForm)
    {
        _brightnessService = brightnessService;
        _overlayManager = overlayManager;
        _osdForm = osdForm;
        _eyeRestForm = eyeRestForm;

        RebuildLutIfNeeded();

        int initial = _brightnessService.GetBrightness();
        if (initial < 0)
        {
            _hardwareBrightnessSupported = false;
            _windowsBrightness = 0;
        }
        else
        {
            _windowsBrightness = Math.Clamp(initial, 0, 100);
            _lastAppliedWinBrightness = _windowsBrightness;
        }

        if (Settings.RememberFilterOnStartup.Value && Settings.SavedFilterLevel.Value > 0)
            _filterLevel = Math.Clamp(Settings.SavedFilterLevel.Value, 0, NegativeScaleLimit);

        _eyeRestTimer = new System.Windows.Forms.Timer();
        _eyeRestTimer.Tick += (_, _) => _eyeRestForm.ShowReminder();

        _persistTimer = new System.Windows.Forms.Timer { Interval = 400 };
        _persistTimer.Tick += (_, _) => FlushPendingPersistence();

        RefreshVisuals(showOsd: false);
        SyncEyeRestTimer();
        Log($"DimmerController initialized; winBrightness={_windowsBrightness}; hwSupported={_hardwareBrightnessSupported}; filterLevel={_filterLevel}/{NegativeScaleLimit}", isRun: IsLogEnabled);
    }

    public static int ClampScaleLimit(int value) => Math.Clamp(value, 10, ColorFilterPresets.MaxFineUnits);

    /// <summary>
    /// Computes the hold-acceleration step bonus after <paramref name="heldSeconds"/>:
    /// +1 across the first 3 s (0 -> 3 s), +1 across the next 4 s (3 -> 7 s),
    /// and +2 across the next 5 s (7 -> 12 s), continuing at +2 per 5 s for as long as the key remains held.
    /// </summary>
    public static double ComputeHoldAccelerationBonus(double heldSeconds)
    {
        if (heldSeconds <= 0.0)
            return 0.0;
        if (heldSeconds <= 3.0)
            return heldSeconds / 3.0;
        if (heldSeconds <= 7.0)
            return 1.0 + (heldSeconds - 3.0) / 4.0;
        return 2.0 + 2.0 * (heldSeconds - 7.0) / 5.0;
    }

    /// <summary>Clears any accumulated fractional step remainder when a held hotkey is released.</summary>
    public void ResetHoldAccumulator() => _stepRemainder = 0.0;

    /// <summary>
    /// Handles the decrease shortcut (<c>AltGr + ç</c> by default):
    /// when <c>FilterLevel == 0</c> and Windows brightness is above <c>0</c>, lowers Windows brightness down to <c>0</c>;
    /// once Windows brightness is <c>0</c>, increases <c>FilterLevel</c> toward <c>NegativeScaleLimit</c> (<c>-500</c> default).
    /// </summary>
    public void StepDecrease(double accelerationBonus = 0.0, bool resetAccumulator = true)
    {
        if (resetAccumulator)
            _stepRemainder = 0.0;

        SyncHardwareBrightnessBeforeStep();

        if (_filterLevel == 0 && _hardwareBrightnessSupported && _windowsBrightness > 0)
        {
            int winBase = Math.Clamp(Settings.WindowsStep.Value, 1, 100);
            int winDelta = ConsumeAcceleratedStep(winBase, accelerationBonus);
            if (winDelta < 1)
                return;

            int nextWin = Math.Max(0, _windowsBrightness - winDelta);
            if (nextWin == 0)
                _stepRemainder = 0.0;

            ApplyWindowsBrightness(nextWin);
            Log($"StepDecrease -> WindowsBrightness={_windowsBrightness}; delta={winDelta}", isRun: IsLogEnabled);
            RefreshVisuals(showOsd: Settings.ShowOsdIndicator.Value, forceNegativeOsd: false);
            return;
        }

        int limit = NegativeScaleLimit;
        int filterBase = Math.Clamp(Settings.FilterStep.Value, 1, limit);
        int filterDelta = ConsumeAcceleratedStep(filterBase, accelerationBonus);
        if (filterDelta < 1)
            return;

        _filterLevel = Math.Clamp(_filterLevel + filterDelta, 0, limit);
        PersistFilterIfConfigured();
        RefreshVisuals(showOsd: Settings.ShowOsdIndicator.Value, forceNegativeOsd: true);
        Log($"StepDecrease -> FilterLevel=-{_filterLevel}/{limit}; delta={filterDelta}; fineUnits={CurrentFineUnits4080}/4080", isRun: IsLogEnabled);
    }

    /// <summary>
    /// Handles the increase shortcut (<c>AltGr + .</c> by default):
    /// while <c>FilterLevel &gt; 0</c>, fades out the filter down to <c>0</c> without raising Windows brightness;
    /// once <c>FilterLevel == 0</c>, raises Windows brightness toward <c>+100</c>.
    /// </summary>
    public void StepIncrease(double accelerationBonus = 0.0, bool resetAccumulator = true)
    {
        if (resetAccumulator)
            _stepRemainder = 0.0;

        if (_filterLevel > 0)
        {
            int limit = NegativeScaleLimit;
            int filterBase = Math.Clamp(Settings.FilterStep.Value, 1, limit);
            int filterDelta = ConsumeAcceleratedStep(filterBase, accelerationBonus);
            if (filterDelta < 1)
                return;

            _filterLevel = Math.Max(0, _filterLevel - filterDelta);
            if (_filterLevel == 0)
                _stepRemainder = 0.0;

            PersistFilterIfConfigured();
            RefreshVisuals(showOsd: Settings.ShowOsdIndicator.Value, forceNegativeOsd: _filterLevel > 0);
            Log($"StepIncrease -> FilterLevel=-{_filterLevel}/{limit}; delta={filterDelta}; fineUnits={CurrentFineUnits4080}/4080", isRun: IsLogEnabled);
            return;
        }

        if (_hardwareBrightnessSupported)
        {
            SyncHardwareBrightnessBeforeStep();
            int winBase = Math.Clamp(Settings.WindowsStep.Value, 1, 100);
            int winDelta = ConsumeAcceleratedStep(winBase, accelerationBonus);
            if (winDelta < 1)
                return;

            int nextWin = Math.Min(100, _windowsBrightness + winDelta);
            ApplyWindowsBrightness(nextWin);
            Log($"StepIncrease -> WindowsBrightness={_windowsBrightness}; delta={winDelta}", isRun: IsLogEnabled);
            RefreshVisuals(showOsd: Settings.ShowOsdIndicator.Value, forceNegativeOsd: false);
        }
    }

    int ConsumeAcceleratedStep(int baseStep, double accelerationBonus)
    {
        _stepRemainder += baseStep + Math.Max(0.0, accelerationBonus);
        int whole = (int)_stepRemainder;
        if (whole >= 1)
            _stepRemainder -= whole;
        return whole;
    }

    /// <summary>Immediately clears the active screen filter to <c>0</c>.</summary>
    public void ResetFilter(bool showOsd = true)
    {
        _filterLevel = 0;
        PersistFilterIfConfigured();
        Log("Filter reset to 0", isRun: IsLogEnabled);
        RefreshVisuals(showOsd: showOsd && Settings.ShowOsdIndicator.Value);
    }

    /// <summary>Sets Windows hardware brightness (<c>0..100</c>) from the Settings UI.</summary>
    public void SetWindowsBrightnessFromUi(int percent)
    {
        if (!_hardwareBrightnessSupported)
            return;

        int clamped = Math.Clamp(percent, 0, 100);
        if (_windowsBrightness == clamped)
            return;

        ApplyWindowsBrightness(clamped);
        StateChanged?.Invoke();
    }

    /// <summary>Sets the discrete sub-zero filter level (<c>0..NegativeScaleLimit</c>) from the Settings UI.</summary>
    public void SetFilterLevelFromUi(int level)
    {
        int clamped = Math.Clamp(level, 0, NegativeScaleLimit);
        if (_filterLevel == clamped)
            return;

        _filterLevel = clamped;
        PersistFilterIfConfigured();
        RefreshVisuals(showOsd: false);
    }

    /// <summary>Updates cached Windows brightness when an external Windows slider or hardware key alters brightness.</summary>
    public void OnExternalWindowsBrightnessChanged(int reportedBrightness)
    {
        int clamped = Math.Clamp(reportedBrightness, 0, 100);
        if (clamped == _lastAppliedWinBrightness && _windowsBrightness == clamped)
            return;

        _windowsBrightness = clamped;
        _lastAppliedWinBrightness = clamped;
        Log($"External Windows brightness change observed; brightness={clamped}", isRun: IsLogEnabled);
        StateChanged?.Invoke();
    }

    /// <summary>Rebuilds the JND lookup table if scale/curve settings changed and refreshes overlay, monitor target, and timers.</summary>
    public void ApplySettingsChanged()
    {
        int previousLimit = _cachedScaleLimit;
        bool lutChanged = RebuildLutIfNeeded();
        if (lutChanged && previousLimit > 0 && _filterLevel > 0 && previousLimit != _cachedScaleLimit)
        {
            // Preserve relative dimming depth smoothly when the user edits NegativeScaleLimit in Settings.
            _filterLevel = Math.Clamp((int)Math.Round((double)_filterLevel * _cachedScaleLimit / previousLimit, MidpointRounding.AwayFromZero), 1, _cachedScaleLimit);
        }
        else
        {
            _filterLevel = Math.Clamp(_filterLevel, 0, NegativeScaleLimit);
        }

        _overlayManager.SetInternalPanelOnly(Settings.InternalPanelOnly.Value);
        SyncEyeRestTimer();
        RefreshVisuals(showOsd: false);
    }

    bool RebuildLutIfNeeded()
    {
        int limit = ClampScaleLimit(Settings.NegativeScaleLimit.Value);
        int maxOp = Math.Clamp(Settings.MaxFilterOpacityPercent.Value, 10, 100);
        bool perceptual = Settings.UsePerceptualCurve.Value;

        if (limit == _cachedScaleLimit && maxOp == _cachedMaxOpacity && perceptual == _cachedPerceptual)
            return false;

        _cachedScaleLimit = limit;
        _cachedMaxOpacity = maxOp;
        _cachedPerceptual = perceptual;
        _fineUnitsLut = ColorFilterPresets.BuildFineUnitsLut(limit, maxOp, perceptual);
        Log($"Rebuilt DICOM JND Blue-Noise LUT; scaleLimit={limit}; maxOpacity={maxOp}%; perceptual={perceptual}; maxUnits={_fineUnitsLut[^1]}/4080", isRun: IsLogEnabled);
        return true;
    }

    void SyncHardwareBrightnessBeforeStep()
    {
        if (!_hardwareBrightnessSupported)
            return;

        int actual = _brightnessService.GetBrightness();
        if (actual >= 0 && actual != _windowsBrightness)
        {
            _windowsBrightness = actual;
            _lastAppliedWinBrightness = actual;
        }
    }

    void ApplyWindowsBrightness(int target)
    {
        _windowsBrightness = Math.Clamp(target, 0, 100);
        if (_windowsBrightness != _lastAppliedWinBrightness)
        {
            _lastAppliedWinBrightness = _windowsBrightness;
            _brightnessService.SetBrightness(_windowsBrightness);
        }
    }

    void RefreshVisuals(bool showOsd, bool forceNegativeOsd = false)
    {
        RebuildLutIfNeeded();

        CurrentFilterColor = ColorFilterPresets.ResolveActiveColor(
            Settings.FilterPresetId.Value,
            Settings.CustomFilterHex.Value);

        int safeIdx = Math.Clamp(_filterLevel, 0, _fineUnitsLut.Length - 1);
        CurrentFineUnits4080 = _fineUnitsLut[safeIdx];
        _overlayManager.ApplyFilter(CurrentFilterColor, CurrentFineUnits4080);

        if (showOsd)
        {
            bool isNegativeZone = _filterLevel > 0 || forceNegativeOsd;
            double barFraction = isNegativeZone
                ? Math.Clamp((double)_filterLevel / NegativeScaleLimit, 0.0, 1.0)
                : Math.Clamp(_windowsBrightness / 100.0, 0.0, 1.0);
            _osdForm.ShowOsd(barFraction, isNegativeZone, CurrentFilterColor);
        }

        StateChanged?.Invoke();
    }

    void SyncEyeRestTimer()
    {
        if (Settings.EnableEyeRest202020.Value)
        {
            int minutes = Math.Clamp(Settings.EyeRestIntervalMinutes.Value, 5, 120);
            _eyeRestTimer.Interval = minutes * 60 * 1000;
            if (!_eyeRestTimer.Enabled)
                _eyeRestTimer.Start();
        }
        else
        {
            _eyeRestTimer.Stop();
        }
    }

    void PersistFilterIfConfigured()
    {
        if (!Settings.RememberFilterOnStartup.Value)
            return;

        Settings.SavedFilterLevel.Value = _filterLevel;
        _persistPending = true;
        _persistTimer.Stop();
        _persistTimer.Start();
    }

    void FlushPendingPersistence()
    {
        _persistTimer.Stop();
        if (!_persistPending)
            return;

        _persistPending = false;
        ApplicationServices.SaveSettings();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        FlushPendingPersistence();
        _persistTimer.Dispose();
        _eyeRestTimer.Stop();
        _eyeRestTimer.Dispose();
    }
}

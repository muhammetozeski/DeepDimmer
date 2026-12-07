using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DeepDimmer.Core;
using DeepDimmer.Interop;
using DeepDimmer.Localization;
using DeepDimmer.Overlay;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace DeepDimmer.UI;

/// <summary>
/// Coordinates background execution: global hotkey registration (<c>WM_HOTKEY</c>), hardware brightness
/// notifications (<c>WM_POWERBROADCAST</c>), system tray icon/menu, single-instance wake IPC, and the Settings window.
/// </summary>
internal sealed class DimmerApplicationContext : ApplicationContext
{
    const bool IsLogEnabled = true;

    const int HotkeyIdDecrease = 1;
    const int HotkeyIdIncrease = 2;
    const int HotkeyIdReset = 3;

    readonly BrightnessService _brightnessService;
    readonly BrightnessOsdForm _osdForm;
    readonly EyeRestToastForm _eyeRestForm;
    readonly DimOverlayManager _overlayManager;
    readonly DimmerController _controller;
    readonly MessageSinkWindow _sinkWindow;

    readonly Icon _appIcon;
    readonly NotifyIcon _notifyIcon;
    readonly TrayWheelMonitor _trayWheelMonitor;
    readonly ContextMenuStrip _trayMenu;
    readonly ToolStripMenuItem _trayStatusItem;
    readonly ToolStripMenuItem _trayOpenSettingsItem;
    readonly ToolStripMenuItem _trayResetFilterItem;
    readonly ToolStripMenuItem _trayExitItem;

    readonly EventWaitHandle _showSettingsEvent;
    readonly RegisteredWaitHandle _ipcWaitRegistration;
    readonly Stopwatch _holdStopwatch = new();
    readonly System.Windows.Forms.Timer _holdReleaseTimer;

    readonly List<string> _hotkeyConflicts = [];
    IntPtr _powerNotifyHandle;
    MainSettingsForm? _settingsForm;
    int _activeHoldHotkeyId;
    int _activeHoldVk;
    bool _canPollAsyncKey;
    bool _repeatStarted;
    long _lastHotkeyTickMs;
    bool _hotkeysSuspended;
    bool _isTerminating;

    public DimmerController Controller => _controller;
    public Icon SharedAppIcon => _appIcon;
    public bool IsTerminating => _isTerminating;
    public IReadOnlyList<string> ActiveHotkeyConflicts => _hotkeyConflicts;

    public DimmerApplicationContext(bool openSettingsOnStartup)
    {
        _brightnessService = new BrightnessService();
        _osdForm = new BrightnessOsdForm();
        _eyeRestForm = new EyeRestToastForm();
        _overlayManager = new DimOverlayManager(Settings.InternalPanelOnly.Value)
        {
            EnsureOsdAboveCallback = _osdForm.RaiseAboveOverlay
        };
        _controller = new DimmerController(_brightnessService, _overlayManager, _osdForm, _eyeRestForm);

        _sinkWindow = new MessageSinkWindow(this);
        _ = _sinkWindow.Handle; // Force HWND creation without showing any window.

        _holdReleaseTimer = new System.Windows.Forms.Timer { Interval = 15 };
        _holdReleaseTimer.Tick += (_, _) => CheckHeldKeyRelease();

        RegisterPowerNotification();
        ApplyAndRegisterHotkeys();

        _appIcon = AppIconFactory.CreateIcon(32);

        _trayStatusItem = new ToolStripMenuItem { Enabled = false };
        _trayOpenSettingsItem = new ToolStripMenuItem { Font = new System.Drawing.Font("Segoe UI", 9f, System.Drawing.FontStyle.Bold) };
        _trayOpenSettingsItem.Click += (_, _) => ShowSettingsWindow();

        _trayResetFilterItem = new ToolStripMenuItem();
        _trayResetFilterItem.Click += (_, _) => _controller.ResetFilter();

        _trayExitItem = new ToolStripMenuItem();
        _trayExitItem.Click += (_, _) => TerminateApplication();

        _trayMenu = new ContextMenuStrip();
        _trayMenu.Items.AddRange(
        [
            _trayStatusItem,
            new ToolStripSeparator(),
            _trayOpenSettingsItem,
            _trayResetFilterItem,
            new ToolStripSeparator(),
            _trayExitItem
        ]);

        _notifyIcon = new NotifyIcon
        {
            Icon = _appIcon,
            ContextMenuStrip = _trayMenu,
            Visible = true
        };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ShowSettingsWindow();
        };
        _trayWheelMonitor = new TrayWheelMonitor(_notifyIcon, _trayMenu, _sinkWindow, HandleTrayWheelStep);

        _controller.StateChanged += UpdateTrayTexts;
        LocManager.LanguageChanged += OnLanguageChanged;
        ApplyLocalizedTrayLabels();
        UpdateTrayTexts();

        _showSettingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsEventName);
        _ipcWaitRegistration = ThreadPool.RegisterWaitForSingleObject(
            _showSettingsEvent,
            (_, _) =>
            {
                if (!_isTerminating && _sinkWindow.IsHandleCreated)
                    _sinkWindow.BeginInvoke(ShowSettingsWindow);
            },
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);

        Log($"DimmerApplicationContext started; openSettingsOnStartup={openSettingsOnStartup}; conflicts={_hotkeyConflicts.Count}", isRun: IsLogEnabled);

        if (openSettingsOnStartup)
            ShowSettingsWindow();
    }

    public HotkeyBinding GetEffectiveDecreaseHotkey() =>
        HotkeyBinding.FromSettingsOrDefault(
            Settings.DecreaseModifiers.Value,
            Settings.DecreaseVirtualKey.Value,
            HotkeyBinding.GetDefaultDecrease());

    public HotkeyBinding GetEffectiveIncreaseHotkey() =>
        HotkeyBinding.FromSettingsOrDefault(
            Settings.IncreaseModifiers.Value,
            Settings.IncreaseVirtualKey.Value,
            HotkeyBinding.GetDefaultIncrease());

    public HotkeyBinding GetEffectiveResetHotkey() =>
        new(Settings.ResetModifiers.Value, Settings.ResetVirtualKey.Value);

    /// <summary>Temporarily unregisters global hotkeys while a hotkey recorder TextBox is capturing keystrokes.</summary>
    public void SuspendHotkeys()
    {
        if (_hotkeysSuspended || !_sinkWindow.IsHandleCreated)
            return;

        _hotkeysSuspended = true;
        UnregisterAllHotkeys();
    }

    /// <summary>Registers all configured global hotkeys and returns display names of any bindings that failed to register.</summary>
    public IReadOnlyList<string> ApplyAndRegisterHotkeys()
    {
        _hotkeysSuspended = false;
        _hotkeyConflicts.Clear();

        if (!_sinkWindow.IsHandleCreated)
            return _hotkeyConflicts;

        UnregisterAllHotkeys();

        TryRegisterSingleHotkey(HotkeyIdDecrease, GetEffectiveDecreaseHotkey());
        TryRegisterSingleHotkey(HotkeyIdIncrease, GetEffectiveIncreaseHotkey());
        TryRegisterSingleHotkey(HotkeyIdReset, GetEffectiveResetHotkey());

        return _hotkeyConflicts;
    }

    /// <summary>Shows and focuses the Settings and Live Control window.</summary>
    public void ShowSettingsWindow()
    {
        if (_isTerminating)
            return;

        if (_settingsForm == null || _settingsForm.IsDisposed)
            _settingsForm = new MainSettingsForm(this);

        if (!_settingsForm.Visible)
            _settingsForm.Show();

        if (_settingsForm.WindowState == FormWindowState.Minimized)
            _settingsForm.WindowState = FormWindowState.Normal;

        _settingsForm.BringToFront();
        _settingsForm.Activate();
    }

    /// <summary>Cleanly removes any active screen filter, unregisters OS hooks, and terminates the application.</summary>
    public void TerminateApplication()
    {
        if (_isTerminating)
            return;
        _isTerminating = true;

        Log("TerminateApplication requested; cleaning up overlays and hooks", isRun: IsLogEnabled);

        try
        {
            _overlayManager.ApplyFilter(System.Drawing.Color.Black, 0);
            _osdForm.HideOsd();
            UnregisterAllHotkeys();
            UnregisterPowerNotification();
            _holdReleaseTimer.Dispose();
            _trayWheelMonitor.Dispose();
            _notifyIcon.Visible = false;

            if (_settingsForm is { IsDisposed: false })
            {
                _settingsForm.Close();
                _settingsForm.Dispose();
            }
        }
        catch (Exception ex)
        {
            LogSafely($"Cleanup warning during TerminateApplication; error={ex}", isRun: IsLogEnabled);
        }

        ExitThread();
    }

    void TryRegisterSingleHotkey(int id, HotkeyBinding binding)
    {
        if (!binding.IsAssigned)
            return;

        HWND hwnd = new(_sinkWindow.Handle);
        BOOL ok = PInvoke.RegisterHotKey(hwnd, id, (HOT_KEY_MODIFIERS)binding.Modifiers, binding.VirtualKey);
        if (!ok)
        {
            int err = Marshal.GetLastWin32Error();
            string label = binding.ToDisplayString(Strings.HotkeyUnassigned);
            _hotkeyConflicts.Add(label);
            Log($"RegisterHotKey failed; id={id}; binding={label}; mods=0x{binding.Modifiers:X}; vk=0x{binding.VirtualKey:X}; win32Error={err}", isRun: IsLogEnabled);
        }
        else
        {
            Log($"RegisterHotKey succeeded; id={id}; mods=0x{binding.Modifiers:X}; vk=0x{binding.VirtualKey:X}", isRun: IsLogEnabled);
        }
    }

    void UnregisterAllHotkeys()
    {
        ResetHoldState();
        if (!_sinkWindow.IsHandleCreated)
            return;

        HWND hwnd = new(_sinkWindow.Handle);
        PInvoke.UnregisterHotKey(hwnd, HotkeyIdDecrease);
        PInvoke.UnregisterHotKey(hwnd, HotkeyIdIncrease);
        PInvoke.UnregisterHotKey(hwnd, HotkeyIdReset);
    }

    void RegisterPowerNotification()
    {
        Guid brightnessGuid = NativeExtra.GuidVideoBrightness;
        _powerNotifyHandle = NativeExtra.RegisterPowerSettingNotification(_sinkWindow.Handle, ref brightnessGuid, 0u);
        if (_powerNotifyHandle == IntPtr.Zero)
            Log($"RegisterPowerSettingNotification failed; win32Error={Marshal.GetLastWin32Error()}", isRun: IsLogEnabled);
    }

    void UnregisterPowerNotification()
    {
        if (_powerNotifyHandle != IntPtr.Zero)
        {
            NativeExtra.UnregisterPowerSettingNotification(_powerNotifyHandle);
            _powerNotifyHandle = IntPtr.Zero;
        }
    }

    void OnLanguageChanged()
    {
        ApplyLocalizedTrayLabels();
        UpdateTrayTexts();
    }

    void ApplyLocalizedTrayLabels()
    {
        _trayOpenSettingsItem.Text = Strings.TrayOpenSettings;
        _trayResetFilterItem.Text = Strings.TrayResetFilter;
        _trayExitItem.Text = Strings.TrayExit;
    }

    void UpdateTrayTexts()
    {
        int unified = _controller.UnifiedScaleValue;
        string unifiedText = unified > 0 ? $"+{unified}" : unified.ToString(CultureInfo.InvariantCulture);
        string status = string.Format(
            Strings.TrayStatusFormat,
            unifiedText,
            _controller.FilterLevel,
            _controller.NegativeScaleLimit,
            _controller.CurrentFineUnits1020);
        _trayStatusItem.Text = status;

        string tooltip = $"{Strings.AppTitle} ({unifiedText})";
        _notifyIcon.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;
    }

    void HandleHotkeyMessage(int hotkeyId)
    {
        if (hotkeyId == HotkeyIdReset)
        {
            ResetHoldState();
            _controller.ResetFilter();
            return;
        }

        if (hotkeyId is not (HotkeyIdDecrease or HotkeyIdIncrease))
            return;

        long nowMs = Environment.TickCount64;
        long maxGapMs = _repeatStarted ? 600L : 1150L;
        if (_activeHoldHotkeyId == hotkeyId && nowMs - _lastHotkeyTickMs > maxGapMs)
            ResetHoldState();

        bool isNewPress = _activeHoldHotkeyId != hotkeyId;
        if (isNewPress)
        {
            uint vk = hotkeyId == HotkeyIdDecrease
                ? GetEffectiveDecreaseHotkey().VirtualKey
                : GetEffectiveIncreaseHotkey().VirtualKey;

            _activeHoldHotkeyId = hotkeyId;
            _activeHoldVk = (int)vk;
            _repeatStarted = false;
            _lastHotkeyTickMs = nowMs;
            _canPollAsyncKey = _activeHoldVk != 0 && (NativeExtra.GetAsyncKeyState(_activeHoldVk) & 0x8000) != 0;
            _holdStopwatch.Restart();
            _holdReleaseTimer.Start();

            if (hotkeyId == HotkeyIdDecrease)
                _controller.StepDecrease(accelerationBonus: 0.0, resetAccumulator: true);
            else
                _controller.StepIncrease(accelerationBonus: 0.0, resetAccumulator: true);
            return;
        }

        _repeatStarted = true;
        _lastHotkeyTickMs = nowMs;
        double bonus = Settings.EnableHoldAcceleration.Value
            ? DimmerController.ComputeHoldAccelerationBonus(_holdStopwatch.Elapsed.TotalSeconds)
            : 0.0;

        if (hotkeyId == HotkeyIdDecrease)
            _controller.StepDecrease(accelerationBonus: bonus, resetAccumulator: false);
        else
            _controller.StepIncrease(accelerationBonus: bonus, resetAccumulator: false);
    }

    void HandleTrayWheelStep(int direction)
    {
        if (_isTerminating)
            return;

        ResetHoldState();
        if (direction > 0)
            _controller.StepIncrease();
        else if (direction < 0)
            _controller.StepDecrease();
    }

    void CheckHeldKeyRelease()
    {
        if (_activeHoldHotkeyId == 0)
        {
            _holdReleaseTimer.Stop();
            return;
        }

        if (_canPollAsyncKey && _activeHoldVk != 0 && (NativeExtra.GetAsyncKeyState(_activeHoldVk) & 0x8000) == 0)
        {
            ResetHoldState();
            return;
        }

        long maxGapMs = _repeatStarted ? 600L : 1150L;
        if (Environment.TickCount64 - _lastHotkeyTickMs > maxGapMs)
            ResetHoldState();
    }

    void ResetHoldState()
    {
        _activeHoldHotkeyId = 0;
        _activeHoldVk = 0;
        _canPollAsyncKey = false;
        _repeatStarted = false;
        _holdStopwatch.Reset();
        _holdReleaseTimer?.Stop();
        _controller?.ResetHoldAccumulator();
    }

    void HandlePowerBroadcast(IntPtr wParam, IntPtr lParam)
    {
        if ((int)wParam != NativeExtra.PbtPowerSettingChange || lParam == IntPtr.Zero)
            return;

        Guid settingGuid = Marshal.PtrToStructure<Guid>(lParam);
        if (settingGuid != NativeExtra.GuidVideoBrightness)
            return;

        int dataLength = Marshal.ReadInt32(lParam, 16);
        if (dataLength >= 1)
        {
            int level = dataLength >= 4 ? Marshal.ReadInt32(lParam, 20) : Marshal.ReadByte(lParam, 20);
            _controller.OnExternalWindowsBrightnessChanged(level);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _isTerminating = true;
            _controller.StateChanged -= UpdateTrayTexts;
            LocManager.LanguageChanged -= OnLanguageChanged;

            _ipcWaitRegistration.Unregister(null);
            _showSettingsEvent.Dispose();

            UnregisterAllHotkeys();
            UnregisterPowerNotification();
            _holdReleaseTimer.Dispose();

            _trayWheelMonitor.Dispose();
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _trayMenu.Dispose();
            _appIcon.Dispose();

            _controller.Dispose();
            _overlayManager.Dispose();
            _osdForm.Dispose();
            _eyeRestForm.Dispose();
            _brightnessService.Dispose();
            _sinkWindow.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Unshown top-level <see cref="Form"/> that receives both <c>WM_HOTKEY</c> and broadcast
    /// <c>WM_POWERBROADCAST</c> notifications with zero desktop or taskbar presence.
    /// </summary>
    sealed class MessageSinkWindow : Form
    {
        readonly DimmerApplicationContext _owner;

        public MessageSinkWindow(DimmerApplicationContext owner)
        {
            _owner = owner;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            Size = System.Drawing.Size.Empty;
        }

        protected override void SetVisibleCore(bool value)
        {
            // Never allow the message sink window to become visible.
            base.SetVisibleCore(false);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeExtra.WmHotkey)
            {
                _owner.HandleHotkeyMessage((int)m.WParam);
                return;
            }

            if (m.Msg == NativeExtra.WmPowerBroadcast)
            {
                _owner.HandlePowerBroadcast(m.WParam, m.LParam);
            }

            base.WndProc(ref m);
        }
    }
}

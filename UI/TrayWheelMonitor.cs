using System.ComponentModel;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DeepDimmer.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace DeepDimmer.UI;

/// <summary>
/// Detects mouse-wheel scrolling over a WinForms <see cref="NotifyIcon"/> using an on-demand
/// <c>WH_MOUSE_LL</c> hook that is installed only while the cursor hovers the tray icon.
/// </summary>
internal sealed class TrayWheelMonitor : IDisposable
{
    const bool IsLogEnabled = true;
    const int WheelDelta = 120;
    const int MaxStepsPerEvent = 12;
    const int HoverVerifyIntervalMs = 250;

    static readonly FieldInfo? NotifyIconWindowField = typeof(NotifyIcon).GetField("_window", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly FieldInfo? NotifyIconIdField = typeof(NotifyIcon).GetField("_id", BindingFlags.Instance | BindingFlags.NonPublic);

    readonly NotifyIcon _notifyIcon;
    readonly ContextMenuStrip _trayMenu;
    readonly Control _uiDispatcher;
    readonly Action<int> _onWheelStep;
    readonly HOOKPROC _hookProc;
    readonly System.Windows.Forms.Timer _hoverVerifyTimer;

    HHOOK _hookHandle;
    bool _hoverActive;
    bool _stopScheduled;
    Rectangle _hoverIconRect;
    HWND _hoverRootWindow;
    int _wheelDeltaRemainder;
    bool _hookInstallErrorLogged;
    bool _disposed;

    /// <summary>
    /// Initializes tray-icon hover and mouse-wheel tracking for <paramref name="notifyIcon"/>.
    /// </summary>
    /// <param name="notifyIcon">The system tray icon whose bounding rectangle is tracked.</param>
    /// <param name="trayMenu">Context menu associated with the tray icon; suspends scroll tracking while open.</param>
    /// <param name="uiDispatcher">Handle-bearing UI control used to marshal hook actions onto the UI thread.</param>
    /// <param name="onWheelStep">Callback invoked on the UI thread with <c>+1</c> (up) or <c>-1</c> (down) per wheel detent.</param>
    public TrayWheelMonitor(
        NotifyIcon notifyIcon,
        ContextMenuStrip trayMenu,
        Control uiDispatcher,
        Action<int> onWheelStep)
    {
        _notifyIcon = notifyIcon;
        _trayMenu = trayMenu;
        _uiDispatcher = uiDispatcher;
        _onWheelStep = onWheelStep;
        _hookProc = LowLevelMouseProc;

        _hoverVerifyTimer = new System.Windows.Forms.Timer { Interval = HoverVerifyIntervalMs };
        _hoverVerifyTimer.Tick += (_, _) => VerifyHoverStillActive();

        _notifyIcon.MouseMove += OnNotifyIconMouseMove;
        _trayMenu.Opening += OnTrayMenuOpening;
    }

    void OnNotifyIconMouseMove(object? sender, MouseEventArgs e)
    {
        if (_disposed || !_notifyIcon.Visible || _trayMenu.Visible)
            return;

        if (!TryCaptureHoverTarget(out Rectangle iconRect, out HWND rootWindow, out _))
        {
            StopHoverMonitoring();
            return;
        }

        _hoverIconRect = iconRect;
        _hoverRootWindow = rootWindow;
        _hoverActive = true;

        EnsureHookInstalled();
        if (!_hoverVerifyTimer.Enabled && _hoverActive)
            _hoverVerifyTimer.Start();
    }

    void OnTrayMenuOpening(object? sender, CancelEventArgs e) => StopHoverMonitoring();

    void VerifyHoverStillActive()
    {
        if (_disposed || !_hoverActive || !_notifyIcon.Visible || _trayMenu.Visible)
        {
            StopHoverMonitoring();
            return;
        }

        if (!TryCaptureHoverTarget(out Rectangle iconRect, out HWND rootWindow, out _) || rootWindow != _hoverRootWindow)
        {
            StopHoverMonitoring();
            return;
        }

        _hoverIconRect = iconRect;
    }

    unsafe void EnsureHookInstalled()
    {
        if (_hookHandle.Value != null)
            return;

        _hookHandle = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_MOUSE_LL, _hookProc, HINSTANCE.Null, 0);
        if (_hookHandle.Value == null)
        {
            _hoverActive = false;
            if (!_hookInstallErrorLogged)
            {
                _hookInstallErrorLogged = true;
                Log($"SetWindowsHookEx(WH_MOUSE_LL) failed; win32Error={Marshal.GetLastWin32Error()}", isRun: IsLogEnabled);
            }
        }
    }

    unsafe LRESULT LowLevelMouseProc(int nCode, WPARAM wParam, LPARAM lParam)
    {
        if (nCode >= 0 && _hoverActive && !_disposed)
        {
            try
            {
                MSLLHOOKSTRUCT* info = (MSLLHOOKSTRUCT*)(nint)lParam.Value;
                if (info != null)
                {
                    uint msg = (uint)wParam.Value;
                    Point pt = info->pt;

                    if (msg is PInvoke.WM_MOUSEMOVE or PInvoke.WM_LBUTTONDOWN or PInvoke.WM_RBUTTONDOWN or PInvoke.WM_MBUTTONDOWN)
                    {
                        if (!_hoverIconRect.Contains(pt))
                        {
                            _hoverActive = false;
                            ScheduleStopHoverMonitoring();
                        }
                    }
                    else if (msg == PInvoke.WM_MOUSEWHEEL)
                    {
                        if (_trayMenu.Visible || !_hoverIconRect.Contains(pt) || !IsPointOnHoveredRootWindow(pt))
                        {
                            _hoverActive = false;
                            ScheduleStopHoverMonitoring();
                        }
                        else
                        {
                            int wheelDelta = unchecked((short)(info->mouseData >> 16));
                            if (wheelDelta != 0)
                                QueueWheelDelta(wheelDelta);

                            return new LRESULT(1);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogSafely($"TrayWheelMonitor hook warning; error={ex.Message}", isRun: IsLogEnabled);
                _hoverActive = false;
                ScheduleStopHoverMonitoring();
            }
        }

        return PInvoke.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    void ScheduleStopHoverMonitoring()
    {
        if (_stopScheduled || _disposed || !_uiDispatcher.IsHandleCreated)
            return;

        _stopScheduled = true;
        _uiDispatcher.BeginInvoke(StopHoverMonitoringIfInactive);
    }

    void StopHoverMonitoringIfInactive()
    {
        _stopScheduled = false;
        if (!_hoverActive)
            StopHoverMonitoring();
    }

    unsafe void StopHoverMonitoring()
    {
        _hoverActive = false;
        _stopScheduled = false;
        _hoverIconRect = Rectangle.Empty;
        _hoverRootWindow = default;
        _wheelDeltaRemainder = 0;
        _hoverVerifyTimer.Stop();

        if (_hookHandle.Value != null)
        {
            if (!PInvoke.UnhookWindowsHookEx(_hookHandle))
                Log($"UnhookWindowsHookEx failed; win32Error={Marshal.GetLastWin32Error()}", isRun: IsLogEnabled);
            _hookHandle = default;
        }
    }

    void QueueWheelDelta(int wheelDelta)
    {
        if (_disposed || !_uiDispatcher.IsHandleCreated)
            return;

        _uiDispatcher.BeginInvoke(() => ProcessWheelDelta(wheelDelta));
    }

    void ProcessWheelDelta(int wheelDelta)
    {
        if (_disposed || wheelDelta == 0)
            return;

        if (_wheelDeltaRemainder != 0 && Math.Sign(wheelDelta) != Math.Sign(_wheelDeltaRemainder))
            _wheelDeltaRemainder = 0;

        _wheelDeltaRemainder += wheelDelta;

        int stepCount = 0;
        while (_wheelDeltaRemainder >= WheelDelta && stepCount < MaxStepsPerEvent)
        {
            _wheelDeltaRemainder -= WheelDelta;
            stepCount++;
            _onWheelStep(1);
        }

        while (_wheelDeltaRemainder <= -WheelDelta && stepCount < MaxStepsPerEvent)
        {
            _wheelDeltaRemainder += WheelDelta;
            stepCount++;
            _onWheelStep(-1);
        }

        if (stepCount >= MaxStepsPerEvent)
            _wheelDeltaRemainder = 0;
    }

    bool TryCaptureHoverTarget(out Rectangle iconRect, out HWND rootWindow, out Point cursorPoint)
    {
        (bool ok, Rectangle rect, HWND root, Point cursor) = RunPerMonitorDpiAware(this, static self =>
        {
            if (!PInvoke.GetCursorPos(out Point pt))
                return (false, Rectangle.Empty, default(HWND), Point.Empty);

            HWND hitWindow = PInvoke.WindowFromPoint(pt);
            if (hitWindow.IsNull)
                return (false, Rectangle.Empty, default(HWND), pt);

            HWND rootWnd = PInvoke.GetAncestor(hitWindow, GET_ANCESTOR_FLAGS.GA_ROOT);
            if (rootWnd.IsNull)
                return (false, Rectangle.Empty, default(HWND), pt);

            if (self.TryGetNotifyIconIdentifier(out NativeExtra.NotifyIconIdentifier identifier)
                && NativeExtra.Shell_NotifyIconGetRect(in identifier, out NativeExtra.NativeRect rawRect) == 0)
            {
                Rectangle resolved = Rectangle.FromLTRB(rawRect.Left, rawRect.Top, rawRect.Right, rawRect.Bottom);
                bool inside = resolved.Width > 0 && resolved.Height > 0 && resolved.Contains(pt);
                return (inside, resolved, rootWnd, pt);
            }

            // Fallback when Shell_NotifyIconGetRect is unavailable (e.g. non-Explorer tray shell).
            const int fallbackHalfSize = 16;
            Rectangle fallbackRect = new(
                pt.X - fallbackHalfSize,
                pt.Y - fallbackHalfSize,
                fallbackHalfSize * 2,
                fallbackHalfSize * 2);
            return (true, fallbackRect, rootWnd, pt);
        });

        iconRect = rect;
        rootWindow = root;
        cursorPoint = cursor;
        return ok;
    }

    bool IsPointOnHoveredRootWindow(Point pt)
    {
        if (_hoverRootWindow.IsNull || !PInvoke.IsWindowVisible(_hoverRootWindow))
            return false;

        HWND expectedRoot = _hoverRootWindow;
        return RunPerMonitorDpiAware((pt, expectedRoot), static state =>
        {
            HWND hitWindow = PInvoke.WindowFromPoint(state.pt);
            if (hitWindow.IsNull)
                return false;

            return PInvoke.GetAncestor(hitWindow, GET_ANCESTOR_FLAGS.GA_ROOT) == state.expectedRoot;
        });
    }

    static unsafe TResult RunPerMonitorDpiAware<TState, TResult>(TState state, Func<TState, TResult> action)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393))
            return action(state);

        DPI_AWARENESS_CONTEXT previousContext = PInvoke.SetThreadDpiAwarenessContext(
            DPI_AWARENESS_CONTEXT.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        try
        {
            return action(state);
        }
        finally
        {
            if (previousContext.Value != null)
                PInvoke.SetThreadDpiAwarenessContext(previousContext);
        }
    }

    bool TryGetNotifyIconIdentifier(out NativeExtra.NotifyIconIdentifier identifier)
    {
        identifier = default;
        if (NotifyIconWindowField?.GetValue(_notifyIcon) is not NativeWindow window || window.Handle == IntPtr.Zero)
            return false;

        if (NotifyIconIdField?.GetValue(_notifyIcon) is not uint iconId)
            return false;

        identifier = new NativeExtra.NotifyIconIdentifier
        {
            Size = (uint)Marshal.SizeOf<NativeExtra.NotifyIconIdentifier>(),
            WindowHandle = window.Handle,
            IconId = iconId,
            GuidItem = Guid.Empty
        };
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _notifyIcon.MouseMove -= OnNotifyIconMouseMove;
        _trayMenu.Opening -= OnTrayMenuOpening;
        StopHoverMonitoring();
        _hoverVerifyTimer.Dispose();
    }
}

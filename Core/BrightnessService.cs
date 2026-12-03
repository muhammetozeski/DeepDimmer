using System.Management;
using System.Runtime.InteropServices;
using DeepDimmer.Interop;

namespace DeepDimmer.Core;

/// <summary>
/// Reads and writes Windows display brightness via a persistent <c>\\.\LCD</c> kernel handle (~0.2 ms IOCTL)
/// synchronized with the active Windows power scheme, falling back to <c>root\wmi</c> if <c>\\.\LCD</c> is unavailable.
/// </summary>
internal sealed class BrightnessService : IDisposable
{
    const bool IsLogEnabled = true;

    readonly object _sync = new();
    IntPtr _lcdHandle = new(-1);
    bool _disposed;

    public BrightnessService()
    {
        EnsureLcdHandle();
    }

    /// <summary>Queries the current Windows hardware brightness percentage (<c>0..100</c>), or <c>-1</c> if unsupported.</summary>
    public int GetBrightness()
    {
        lock (_sync)
        {
            if (_disposed)
                return -1;

            if (TryQueryViaIoctl(out int level))
                return level;

            // Recovery 1: reopen \\.\LCD handle in case display power state invalidated it.
            ReopenLcdHandle();
            if (TryQueryViaIoctl(out level))
            {
                Log($"Brightness query recovered after reopening \\\\.\\LCD; level={level}", isRun: IsLogEnabled);
                return level;
            }

            // Recovery 2: WMI fallback.
            int wmiLevel = QueryViaWmiFallback();
            Log($"Brightness query via WMI fallback; level={wmiLevel}", isRun: IsLogEnabled);
            return wmiLevel;
        }
    }

    /// <summary>Sets the Windows hardware brightness (<c>0..100</c>) and updates the Windows 11 power-scheme slider.</summary>
    public bool SetBrightness(int targetPercent)
    {
        int clamped = Math.Clamp(targetPercent, 0, 100);
        Stopwatch sw = Stopwatch.StartNew();

        lock (_sync)
        {
            if (_disposed)
                return false;

            bool applied = TrySetViaIoctl((byte)clamped);
            if (!applied)
            {
                ReopenLcdHandle();
                applied = TrySetViaIoctl((byte)clamped);
            }

            if (applied)
            {
                SyncPowerSchemeSlider((uint)clamped);
                sw.Stop();
                Log($"Brightness set via IOCTL; target={clamped}; elapsedMs={sw.Elapsed.TotalMilliseconds:F3}", isRun: IsLogEnabled);
                return true;
            }

            bool wmiOk = SetViaWmiFallback((byte)clamped);
            sw.Stop();
            Log($"Brightness set via WMI fallback; target={clamped}; ok={wmiOk}; elapsedMs={sw.Elapsed.TotalMilliseconds:F3}", isRun: IsLogEnabled);
            return wmiOk;
        }
    }

    void EnsureLcdHandle()
    {
        if (_lcdHandle != new IntPtr(-1))
            return;

        _lcdHandle = NativeExtra.CreateFile(
            @"\\.\LCD",
            NativeExtra.GenericReadWrite,
            NativeExtra.FileShareReadWrite,
            IntPtr.Zero,
            NativeExtra.OpenExisting,
            0u,
            IntPtr.Zero);

        if (_lcdHandle == new IntPtr(-1))
            Log($"Opening \\\\.\\LCD failed; win32Error={Marshal.GetLastWin32Error()}", isRun: IsLogEnabled);
        else
            Log("Opened \\\\.\\LCD handle", isRun: IsLogEnabled);
    }

    void ReopenLcdHandle()
    {
        if (_lcdHandle != new IntPtr(-1))
        {
            NativeExtra.CloseHandle(_lcdHandle);
            _lcdHandle = new IntPtr(-1);
        }
        EnsureLcdHandle();
    }

    bool TryQueryViaIoctl(out int brightness)
    {
        brightness = -1;
        if (_lcdHandle == new IntPtr(-1))
            return false;

        if (!NativeExtra.DeviceIoControl(
            _lcdHandle,
            NativeExtra.IoctlVideoQueryDisplayBrightness,
            IntPtr.Zero,
            0,
            out NativeExtra.DisplayBrightnessPayload payload,
            3,
            out _,
            IntPtr.Zero))
        {
            return false;
        }

        brightness = payload.DisplayPolicy == NativeExtra.DisplayPolicyAc
            ? payload.AcBrightness
            : payload.DcBrightness;
        return true;
    }

    bool TrySetViaIoctl(byte percent)
    {
        if (_lcdHandle == new IntPtr(-1))
            return false;

        var payload = new NativeExtra.DisplayBrightnessPayload
        {
            DisplayPolicy = NativeExtra.DisplayPolicyBoth,
            AcBrightness = percent,
            DcBrightness = percent
        };

        return NativeExtra.DeviceIoControl(
            _lcdHandle,
            NativeExtra.IoctlVideoSetDisplayBrightness,
            ref payload,
            3,
            IntPtr.Zero,
            0,
            out _,
            IntPtr.Zero);
    }

    static void SyncPowerSchemeSlider(uint percent)
    {
        if (NativeExtra.PowerGetActiveScheme(IntPtr.Zero, out IntPtr schemePtr) != 0 || schemePtr == IntPtr.Zero)
            return;

        try
        {
            NativeExtra.PowerWriteACValueIndex(IntPtr.Zero, schemePtr, ref NativeExtra.GuidSubVideo, ref NativeExtra.GuidVideoBrightness, percent);
            NativeExtra.PowerWriteDCValueIndex(IntPtr.Zero, schemePtr, ref NativeExtra.GuidSubVideo, ref NativeExtra.GuidVideoBrightness, percent);
            NativeExtra.PowerApplySettingChanges(ref NativeExtra.GuidSubVideo, ref NativeExtra.GuidVideoBrightness);
        }
        finally
        {
            NativeExtra.LocalFree(schemePtr);
        }
    }

    static int QueryViaWmiFallback()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            using ManagementObjectCollection results = searcher.Get();
            foreach (ManagementBaseObject item in results)
                return Convert.ToInt32(item["CurrentBrightness"]);
        }
        catch (Exception ex)
        {
            Log($"WMI brightness query failed; error={ex.Message}", isRun: IsLogEnabled);
        }
        return -1;
    }

    static bool SetViaWmiFallback(byte percent)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods");
            using ManagementObjectCollection results = searcher.Get();
            foreach (ManagementObject item in results)
            {
                item.InvokeMethod("WmiSetBrightness", [0u, percent]);
                return true;
            }
        }
        catch (Exception ex)
        {
            Log($"WMI brightness set failed; error={ex.Message}", isRun: IsLogEnabled);
        }
        return false;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;
            _disposed = true;
            if (_lcdHandle != new IntPtr(-1))
            {
                NativeExtra.CloseHandle(_lcdHandle);
                _lcdHandle = new IntPtr(-1);
            }
        }
    }
}

using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Windows.Win32;
using Windows.Win32.Devices.Display;
using Windows.Win32.Foundation;

namespace DeepDimmer.Overlay;

/// <summary>
/// Finds the screen bounds of the internal laptop panel using the CCD API (QueryDisplayConfig).
/// Falls back to the primary screen when no internal panel is active or the query fails.
/// </summary>
internal static class InternalPanelLocator
{
    const bool IsLogEnabled = true;

    /// <summary>Result of a lookup: the screen bounds and whether it really is the internal panel.</summary>
    internal readonly record struct PanelInfo(Rectangle Bounds, string DeviceName, bool IsInternal);

    public static PanelInfo Locate()
    {
        try
        {
            List<string> internalDeviceNames = QueryInternalGdiDeviceNames();
            Log(internalDeviceNames, isRun: IsLogEnabled);

            foreach (Screen screen in Screen.AllScreens)
            {
                if (internalDeviceNames.Contains(screen.DeviceName, StringComparer.OrdinalIgnoreCase))
                {
                    Log($"Internal panel found; device={screen.DeviceName}; bounds={screen.Bounds}; primary={screen.Primary}", isRun: IsLogEnabled);
                    return new PanelInfo(screen.Bounds, screen.DeviceName, IsInternal: true);
                }
            }

            Log($"No active internal panel matched any Screen; internalCount={internalDeviceNames.Count}; screenCount={Screen.AllScreens.Length}; falling back to primary screen", isRun: IsLogEnabled);
        }
        catch (Exception ex)
        {
            Log($"Internal panel lookup failed; falling back to primary screen; error={ex}", isRun: IsLogEnabled);
        }

        Screen primary = Screen.PrimaryScreen ?? Screen.AllScreens[0];
        Log($"Using primary screen; device={primary.DeviceName}; bounds={primary.Bounds}", isRun: IsLogEnabled);
        return new PanelInfo(primary.Bounds, primary.DeviceName, IsInternal: false);
    }

    /// <summary>
    /// Returns the GDI device names (e.g. \\.\DISPLAY1) of active paths whose target output technology is an embedded panel.
    /// </summary>
    static unsafe List<string> QueryInternalGdiDeviceNames()
    {
        List<string> result = [];
        const QUERY_DISPLAY_CONFIG_FLAGS flags = QUERY_DISPLAY_CONFIG_FLAGS.QDC_ONLY_ACTIVE_PATHS;

        DISPLAYCONFIG_PATH_INFO[] paths;
        uint pathCount;

        // The configuration can change between the size query and the data query; retry on ERROR_INSUFFICIENT_BUFFER.
        for (int attempt = 1; ; attempt++)
        {
            WIN32_ERROR sizeError = PInvoke.GetDisplayConfigBufferSizes(flags, out pathCount, out uint modeCount);
            if (sizeError != WIN32_ERROR.ERROR_SUCCESS)
                throw new InvalidOperationException($"GetDisplayConfigBufferSizes failed; error={sizeError}");

            paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
            DISPLAYCONFIG_MODE_INFO[] modes = new DISPLAYCONFIG_MODE_INFO[modeCount];

            WIN32_ERROR queryError = PInvoke.QueryDisplayConfig(
                flags,
                ref pathCount,
                paths.AsSpan(),
                ref modeCount,
                modes.AsSpan(),
                ref Unsafe.NullRef<DISPLAYCONFIG_TOPOLOGY_ID>());

            Log($"QueryDisplayConfig; attempt={attempt}; result={queryError}; pathCount={pathCount}; modeCount={modeCount}", isRun: IsLogEnabled);

            if (queryError == WIN32_ERROR.ERROR_SUCCESS)
                break;
            if (queryError != WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER || attempt >= 3)
                throw new InvalidOperationException($"QueryDisplayConfig failed; error={queryError}; attempt={attempt}");
        }

        for (int i = 0; i < pathCount; i++)
        {
            DISPLAYCONFIG_PATH_INFO path = paths[i];
            DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY technology = path.targetInfo.outputTechnology;
            bool isEmbedded = technology is DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_INTERNAL
                or DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_DISPLAYPORT_EMBEDDED
                or DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_UDI_EMBEDDED;

            string gdiName = GetSourceGdiDeviceName(path);
            Log($"Display path; index={i}; gdiName={gdiName}; outputTechnology={technology}; isEmbedded={isEmbedded}", isRun: IsLogEnabled);

            if (isEmbedded && gdiName.Length > 0)
                result.Add(gdiName);
        }

        return result;
    }

    static unsafe string GetSourceGdiDeviceName(DISPLAYCONFIG_PATH_INFO path)
    {
        DISPLAYCONFIG_SOURCE_DEVICE_NAME sourceName = default;
        sourceName.header.type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME;
        sourceName.header.size = (uint)sizeof(DISPLAYCONFIG_SOURCE_DEVICE_NAME);
        sourceName.header.adapterId = path.sourceInfo.adapterId;
        sourceName.header.id = path.sourceInfo.id;

        int error = PInvoke.DisplayConfigGetDeviceInfo(&sourceName.header);
        if (error != 0)
        {
            Log($"DisplayConfigGetDeviceInfo(GET_SOURCE_NAME) failed; error={error}; sourceId={path.sourceInfo.id}", isRun: IsLogEnabled);
            return string.Empty;
        }

        // viewGdiDeviceName is a null-terminated fixed WCHAR[32] buffer.
        char* namePtr = (char*)&sourceName.viewGdiDeviceName;
        string raw = new(namePtr, 0, 32);
        int nullIndex = raw.IndexOf('\0');
        return nullIndex >= 0 ? raw[..nullIndex] : raw;
    }
}

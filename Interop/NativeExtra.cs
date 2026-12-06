using System.Runtime.InteropServices;

namespace DeepDimmer.Interop;

/// <summary>
/// Provides typed P/Invoke definitions for undocumented DWM Acrylic composition, <c>\\.\LCD</c> brightness IOCTLs,
/// and active power-scheme brightness persistence not covered by CsWin32.
/// </summary>
internal static partial class NativeExtra
{
    public const uint GenericReadWrite = 0xC0000000u;
    public const uint FileShareReadWrite = 0x00000003u;
    public const uint OpenExisting = 3u;

    public const uint IoctlVideoQueryDisplayBrightness = 0x00230498u;
    public const uint IoctlVideoSetDisplayBrightness = 0x0023049Cu;
    public const byte DisplayPolicyAc = 0x01;
    public const byte DisplayPolicyDc = 0x02;
    public const byte DisplayPolicyBoth = 0x03;

    public const int WmHotkey = 0x0312;
    public const int WmPowerBroadcast = 0x0218;
    public const int PbtPowerSettingChange = 0x8013;

    public static Guid GuidSubVideo = new("7516b95f-f776-4464-8c53-06167f40cc99");
    public static Guid GuidVideoBrightness = new("aded5e82-b909-4619-9949-f5d71dac0bcb");

    [StructLayout(LayoutKind.Sequential)]
    public struct DisplayBrightnessPayload
    {
        public byte DisplayPolicy;
        public byte AcBrightness;
        public byte DcBrightness;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    public const int WcaAccentPolicy = 19;
    public const int AccentEnableAcrylicBlurBehind = 4;

    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapInfoHeader
    {
        public uint BiSize;
        public int BiWidth;
        public int BiHeight;
        public ushort BiPlanes;
        public ushort BiBitCount;
        public uint BiCompression;
        public uint BiSizeImage;
        public int BiXPelsPerMeter;
        public int BiYPelsPerMeter;
        public uint BiClrUsed;
        public uint BiClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapInfo
    {
        public BitmapInfoHeader Header;
        public uint Colors;
    }

    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern IntPtr CreateDIBSection(
        IntPtr hdc,
        ref BitmapInfo pbmi,
        uint usage,
        out IntPtr ppvBits,
        IntPtr hSection,
        uint offset);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr CreateFile(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern bool DeviceIoControl(
        IntPtr device,
        uint ioControlCode,
        IntPtr inBuffer,
        uint inBufferSize,
        out DisplayBrightnessPayload outBuffer,
        uint outBufferSize,
        out uint bytesReturned,
        IntPtr overlapped);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern bool DeviceIoControl(
        IntPtr device,
        uint ioControlCode,
        ref DisplayBrightnessPayload inBuffer,
        uint inBufferSize,
        IntPtr outBuffer,
        uint outBufferSize,
        out uint bytesReturned,
        IntPtr overlapped);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    public static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    public static extern IntPtr LocalFree(IntPtr mem);

    [DllImport("user32.dll", ExactSpelling = true)]
    public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("user32.dll", ExactSpelling = true)]
    public static extern bool DestroyIcon(IntPtr hIcon);

    [StructLayout(LayoutKind.Sequential)]
    public struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NotifyIconIdentifier
    {
        public uint Size;
        public IntPtr WindowHandle;
        public uint IconId;
        public Guid GuidItem;
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    public static extern int Shell_NotifyIconGetRect(in NotifyIconIdentifier identifier, out NativeRect iconLocation);

    [DllImport("user32.dll", ExactSpelling = true)]
    public static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid powerSettingGuid, uint flags);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern bool UnregisterPowerSettingNotification(IntPtr handle);

    [DllImport("powrprof.dll", ExactSpelling = true)]
    public static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [DllImport("powrprof.dll", ExactSpelling = true)]
    public static extern uint PowerWriteACValueIndex(IntPtr rootPowerKey, IntPtr schemeGuid, ref Guid subGroupGuid, ref Guid settingGuid, uint acValueIndex);

    [DllImport("powrprof.dll", ExactSpelling = true)]
    public static extern uint PowerWriteDCValueIndex(IntPtr rootPowerKey, IntPtr schemeGuid, ref Guid subGroupGuid, ref Guid settingGuid, uint dcValueIndex);

    [DllImport("powrprof.dll", ExactSpelling = true)]
    public static extern uint PowerApplySettingChanges(ref Guid subGroupGuid, ref Guid settingGuid);
}

using System.Windows.Forms;
using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace DeepDimmer.Core;

/// <summary>
/// Represents a global hotkey combination (<c>RegisterHotKey</c> modifier flags + Win32 virtual-key code),
/// resolving layout-aware defaults such as <c>AltGr + ç</c> and <c>AltGr + .</c> and formatting localized key names.
/// </summary>
internal readonly record struct HotkeyBinding(uint Modifiers, uint VirtualKey)
{
    public const uint ModAlt = 0x0001u;
    public const uint ModControl = 0x0002u;
    public const uint ModShift = 0x0004u;
    public const uint ModWin = 0x0008u;
    public const uint ModAltGr = ModControl | ModAlt;

    public bool IsAssigned => VirtualKey != 0;

    /// <summary>Resolves the default <c>AltGr + ç</c> binding on the active keyboard layout (falling back to VK 0xDC).</summary>
    public static HotkeyBinding GetDefaultDecrease() => new(ModAltGr, ResolveCharVirtualKey('ç', fallbackVk: 0xDCu));

    /// <summary>Resolves the default <c>AltGr + .</c> binding on the active keyboard layout (falling back to VK 0xBE).</summary>
    public static HotkeyBinding GetDefaultIncrease() => new(ModAltGr, ResolveCharVirtualKey('.', fallbackVk: 0xBEu));

    /// <summary>Reads a stored binding from settings, substituting <paramref name="defaultBinding"/> when VK is 0 and modifiers match default.</summary>
    public static HotkeyBinding FromSettingsOrDefault(uint modifiers, uint virtualKey, HotkeyBinding defaultBinding)
    {
        if (virtualKey != 0)
            return new HotkeyBinding(modifiers, virtualKey);
        if (modifiers == defaultBinding.Modifiers)
            return defaultBinding;
        return new HotkeyBinding(0, 0);
    }

    /// <summary>Converts WinForms <see cref="KeyEventArgs"/> into a valid global hotkey binding, ignoring lone modifier presses.</summary>
    public static bool TryFromKeyEvent(KeyEventArgs e, out HotkeyBinding binding)
    {
        binding = default;
        Keys keyCode = e.KeyCode;
        if (keyCode is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey
            or Keys.Menu or Keys.LMenu or Keys.RMenu
            or Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey
            or Keys.LWin or Keys.RWin or Keys.None)
        {
            return false;
        }

        uint mods = 0;
        if (e.Alt) mods |= ModAlt;
        if (e.Control) mods |= ModControl;
        if (e.Shift) mods |= ModShift;
        if (mods == 0 && (keyCode < Keys.F1 || keyCode > Keys.F24))
            return false;

        binding = new HotkeyBinding(mods, (uint)keyCode);
        return true;
    }

    /// <summary>Formats the hotkey for user display, rendering <c>Ctrl + Alt</c> as <c>AltGr</c> and querying the layout's real key label.</summary>
    public string ToDisplayString(string unassignedText)
    {
        if (!IsAssigned)
            return unassignedText;

        List<string> parts = [];
        if ((Modifiers & ModWin) != 0)
            parts.Add("Win");

        if ((Modifiers & ModAltGr) == ModAltGr)
        {
            parts.Add("AltGr");
        }
        else
        {
            if ((Modifiers & ModControl) != 0) parts.Add("Ctrl");
            if ((Modifiers & ModAlt) != 0) parts.Add("Alt");
        }

        if ((Modifiers & ModShift) != 0)
            parts.Add("Shift");

        parts.Add(GetLocalizedKeyLabel(VirtualKey));
        return string.Join(" + ", parts);
    }

    static unsafe uint ResolveCharVirtualKey(char ch, uint fallbackVk)
    {
        HKL hkl = PInvoke.GetKeyboardLayout(0);
        short scan = PInvoke.VkKeyScanEx(ch, hkl);
        if (scan != -1)
        {
            uint vk = (uint)(scan & 0xFF);
            if (vk != 0)
                return vk;
        }
        return fallbackVk;
    }

    static unsafe string GetLocalizedKeyLabel(uint vk)
    {
        HKL hkl = PInvoke.GetKeyboardLayout(0);
        uint scanCode = PInvoke.MapVirtualKeyEx(vk, MAP_VIRTUAL_KEY_TYPE.MAPVK_VK_TO_VSC, hkl);
        if (scanCode != 0)
        {
            int lParam = (int)(scanCode << 16);
            if (vk is >= 0x21 and <= 0x2E or 0x6F)
                lParam |= 1 << 24; // Extended key bit for navigation cluster

            char* buffer = stackalloc char[64];
            int len = PInvoke.GetKeyNameText(lParam, buffer, 64);
            if (len > 0)
            {
                string text = new(buffer, 0, len);
                if (!string.IsNullOrWhiteSpace(text))
                    return text;
            }
        }

        return ((Keys)vk).ToString();
    }
}

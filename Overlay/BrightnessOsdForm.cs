using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DeepDimmer.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace DeepDimmer.Overlay;

/// <summary>
/// Renders a Windows 11 native-matching Acrylic brightness indicator flyout above the taskbar:
/// standard cyan-blue left-to-right progress in the <c>0..100</c> range, and a soft neon-red
/// right-to-left progress bar in the sub-zero filter range.
/// </summary>
internal sealed class BrightnessOsdForm : Form
{
    const bool IsLogEnabled = true;

    // Exact DIP geometry measured from the Windows 11 brightness flyout screenshot (227x55 at 120 DPI = 182x44 DIPs).
    const double CardWidthDip = 182.0;
    const double CardHeightDip = 44.0;
    const double BottomMarginDip = 12.0;
    const double IconCenterXDip = 29.0;
    const double TrackLeftDip = 52.0;
    const double TrackWidthDip = 110.0;
    const double TrackHeightDip = 4.2;

    readonly System.Windows.Forms.Timer _hideTimer;
    bool _acrylicInitialized;
    bool _isVisible;

    public BrightnessOsdForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;

        _hideTimer = new System.Windows.Forms.Timer { Interval = 1650 };
        _hideTimer.Tick += (_, _) => HideOsd();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            // WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST
            cp.ExStyle |= 0x00080000 | 0x00000020 | 0x00000080 | 0x08000000 | 0x00000008;
            return cp;
        }
    }

    /// <summary>Displays or updates the OSD indicator at bottom-center of the primary/internal display.</summary>
    public void ShowOsd(double fraction, bool isNegativeZone, Color activeFilterColor)
    {
        if (IsDisposed)
            return;

        HWND hwnd = new(Handle);
        Screen targetScreen = ResolveOsdScreen();
        double scale = GetDpiScale(hwnd);

        int width = Math.Max(140, (int)Math.Round(CardWidthDip * scale, MidpointRounding.AwayFromZero));
        int height = Math.Max(38, (int)Math.Round(CardHeightDip * scale, MidpointRounding.AwayFromZero));
        Rectangle workArea = targetScreen.WorkingArea;
        int x = workArea.Left + (workArea.Width - width) / 2;
        int y = workArea.Bottom - height - (int)Math.Round(BottomMarginDip * scale, MidpointRounding.AwayFromZero);

        EnsureWin11AcrylicAndCorners(hwnd);
        RenderLayeredSurface(hwnd, new Point(x, y), new Size(width, height), scale, Math.Clamp(fraction, 0.0, 1.0), isNegativeZone, activeFilterColor);

        SET_WINDOW_POS_FLAGS posFlags = SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER;
        if (!_isVisible)
        {
            posFlags |= SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW;
            _isVisible = true;
        }

        PInvoke.SetWindowPos(hwnd, HWND.HWND_TOPMOST, x, y, width, height, posFlags);

        _hideTimer.Stop();
        _hideTimer.Start();
    }

    /// <summary>Keeps the OSD above the dimming overlay when both are visible.</summary>
    public void RaiseAboveOverlay()
    {
        if (!_isVisible || !IsHandleCreated)
            return;

        PInvoke.SetWindowPos(
            new HWND(Handle),
            HWND.HWND_TOPMOST,
            0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER);
    }

    public void HideOsd()
    {
        _hideTimer.Stop();
        if (!_isVisible || !IsHandleCreated)
            return;

        PInvoke.ShowWindow(new HWND(Handle), SHOW_WINDOW_CMD.SW_HIDE);
        _isVisible = false;
    }

    unsafe void EnsureWin11AcrylicAndCorners(HWND hwnd)
    {
        if (_acrylicInitialized)
            return;
        _acrylicInitialized = true;

        try
        {
            int cornerPref = (int)DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;
            PInvoke.DwmSetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &cornerPref, sizeof(int));

            // GradientColor AABBGGRR: 0xCC2C2C2C closely matches Windows 11 dark flyout Acrylic tint (#2C2C2C @ 80% + background blur).
            var accent = new NativeExtra.AccentPolicy
            {
                AccentState = NativeExtra.AccentEnableAcrylicBlurBehind,
                AccentFlags = 2,
                GradientColor = 0xCC2C2C2Cu,
                AnimationId = 0
            };

            IntPtr pAccent = Marshal.AllocHGlobal(Marshal.SizeOf<NativeExtra.AccentPolicy>());
            try
            {
                Marshal.StructureToPtr(accent, pAccent, false);
                var data = new NativeExtra.WindowCompositionAttributeData
                {
                    Attribute = NativeExtra.WcaAccentPolicy,
                    Data = pAccent,
                    SizeOfData = Marshal.SizeOf<NativeExtra.AccentPolicy>()
                };
                NativeExtra.SetWindowCompositionAttribute((IntPtr)hwnd.Value, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(pAccent);
            }
        }
        catch (Exception ex)
        {
            Log($"Acrylic setup warning; error={ex.Message}", isRun: IsLogEnabled);
        }
    }

    static unsafe void RenderLayeredSurface(
        HWND hwnd,
        Point screenPos,
        Size size,
        double scale,
        double fraction,
        bool isNegativeZone,
        Color activeFilterColor)
    {
        using var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            // Alpha=28 subtle dark wash ensures DWM Acrylic fills the entire surface cleanly while adding crisp 1px inner border.
            using (var subtleWash = new SolidBrush(Color.FromArgb(28, 36, 36, 36)))
                g.FillRectangle(subtleWash, 0, 0, size.Width, size.Height);

            using (var borderPen = new Pen(Color.FromArgb(42, 255, 255, 255), 1f))
                g.DrawRoundedRectangle(borderPen, 0.5, 0.5, size.Width - 1.0, size.Height - 1.0, 8.0 * scale);

            // 1. Brightness sun icon (Segoe Fluent Icons \uE706 matches native Windows 11 flyout glyph).
            double iconCenterX = IconCenterXDip * scale;
            double centerY = size.Height / 2.0;
            DrawSunIcon(g, iconCenterX, centerY, scale);

            // 2. Pill track background (#ADADAD translucent).
            double trackX = TrackLeftDip * scale;
            double trackW = TrackWidthDip * scale;
            double trackH = Math.Max(4.0, TrackHeightDip * scale);
            double trackY = centerY - trackH / 2.0;

            using (var trackBrush = new SolidBrush(Color.FromArgb(145, 173, 173, 173)))
                g.FillPill(trackBrush, trackX, trackY, trackW, trackH);

            // 3. Active progress bar (all geometry calculated in double; cast only inside GDI+ API boundary).
            if (fraction > 0.002)
            {
                double fillW = Math.Max(trackH, trackW * fraction);
                if (isNegativeZone)
                {
                    // Right-to-left growing soft neon-red bar (or tinted neon if user picked warm/red filter).
                    double fillX = trackX + trackW - fillW;
                    Color coreColor = (activeFilterColor.R > 0 || activeFilterColor.G > 0 || activeFilterColor.B > 0)
                        ? BrightenForNeon(activeFilterColor)
                        : Color.FromArgb(255, 255, 82, 99); // Soft neon crimson-pink (#FF5263)
                    Color glowColor = Color.FromArgb(72, coreColor.R, Math.Min((byte)255, coreColor.G), Math.Min((byte)255, coreColor.B));
                    Color outerGlow = Color.FromArgb(30, coreColor.R, coreColor.G / 2, coreColor.B / 2);

                    // Soft two-pass neon halo around the bar.
                    double glowPad1 = 2.2 * scale;
                    double glowPad2 = 4.5 * scale;
                    using (var outerBrush = new SolidBrush(outerGlow))
                        g.FillPill(outerBrush, fillX - glowPad2, trackY - glowPad2, fillW + glowPad2 * 2.0, trackH + glowPad2 * 2.0);
                    using (var innerGlowBrush = new SolidBrush(glowColor))
                        g.FillPill(innerGlowBrush, fillX - glowPad1, trackY - glowPad1, fillW + glowPad1 * 2.0, trackH + glowPad1 * 2.0);
                    using (var coreBrush = new SolidBrush(coreColor))
                        g.FillPill(coreBrush, fillX, trackY, fillW, trackH);
                }
                else
                {
                    // Native Windows 11 cyan-blue left-to-right bar (#67BCE8).
                    using var blueBrush = new SolidBrush(Color.FromArgb(255, 103, 188, 232));
                    g.FillPill(blueBrush, trackX, trackY, fillW, trackH);
                }
            }
        }

        HDC screenDc = PInvoke.GetDC(HWND.Null);
        HDC memDc = PInvoke.CreateCompatibleDC(screenDc);
        IntPtr hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
        HGDIOBJ oldObj = PInvoke.SelectObject(memDc, new HGDIOBJ(hBitmap));

        try
        {
            Point ptDst = screenPos;
            SIZE sz = new(size.Width, size.Height);
            Point ptSrc = Point.Empty;
            var blend = new BLENDFUNCTION
            {
                BlendOp = 0, // AC_SRC_OVER
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = 1 // AC_SRC_ALPHA
            };

            PInvoke.UpdateLayeredWindow(
                hwnd,
                screenDc,
                ptDst,
                sz,
                memDc,
                ptSrc,
                new COLORREF(0),
                blend,
                UPDATE_LAYERED_WINDOW_FLAGS.ULW_ALPHA);
        }
        finally
        {
            PInvoke.SelectObject(memDc, oldObj);
            PInvoke.DeleteObject(new HGDIOBJ(hBitmap));
            PInvoke.DeleteDC(memDc);
            PInvoke.ReleaseDC(HWND.Null, screenDc);
        }
    }

    static void DrawSunIcon(Graphics g, double cx, double cy, double scale)
    {
        // GDI+ Font and DrawString APIs only accept single-precision coordinates at the OS boundary.
        using var iconFont = new Font("Segoe Fluent Icons", (float)(11.5 * scale), FontStyle.Regular, GraphicsUnit.Pixel);
        if (string.Equals(iconFont.Name, "Segoe Fluent Icons", StringComparison.OrdinalIgnoreCase))
        {
            const string glyph = "\uE706"; // Brightness sun glyph
            using var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap
            };
            using var white = new SolidBrush(Color.FromArgb(245, 255, 255, 255));
            g.DrawString(glyph, iconFont, white, new PointF((float)cx, (float)(cy + 0.5 * scale)), sf);
            return;
        }

        // Vector sun fallback if font is unavailable.
        double rInner = 3.6 * scale;
        using var pen = new Pen(Color.FromArgb(245, 255, 255, 255), (float)(1.3 * scale));
        g.DrawEllipse(pen, (float)(cx - rInner), (float)(cy - rInner), (float)(rInner * 2.0), (float)(rInner * 2.0));
        for (int i = 0; i < 8; i++)
        {
            double ang = i * Math.PI / 4.0;
            double x1 = cx + Math.Cos(ang) * (5.4 * scale);
            double y1 = cy + Math.Sin(ang) * (5.4 * scale);
            double x2 = cx + Math.Cos(ang) * (6.9 * scale);
            double y2 = cy + Math.Sin(ang) * (6.9 * scale);
            g.DrawLine(pen, (float)x1, (float)y1, (float)x2, (float)y2);
        }
    }

    static Color BrightenForNeon(Color c)
    {
        int r = Math.Clamp(Math.Max((int)c.R, 90) + 35, 0, 255);
        int g = Math.Clamp((int)c.G + 45, 0, 255);
        int b = Math.Clamp((int)c.B + 55, 0, 255);
        return Color.FromArgb(255, r, g, b);
    }

    static Screen ResolveOsdScreen()
    {
        if (Settings.InternalPanelOnly.Value)
        {
            InternalPanelLocator.PanelInfo info = InternalPanelLocator.Locate();
            foreach (Screen s in Screen.AllScreens)
            {
                if (string.Equals(s.DeviceName, info.DeviceName, StringComparison.OrdinalIgnoreCase))
                    return s;
            }
        }
        return Screen.PrimaryScreen ?? Screen.AllScreens[0];
    }

    static unsafe double GetDpiScale(HWND hwnd)
    {
        using Graphics g = Graphics.FromHwnd((IntPtr)hwnd.Value);
        return g.DpiX / 96.0;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _hideTimer.Dispose();
        base.Dispose(disposing);
    }
}

internal static class GraphicsGeometryExtensions
{
    public static void FillPill(this Graphics g, Brush brush, double x, double y, double width, double height)
    {
        if (width <= 0.1 || height <= 0.1)
            return;

        double d = Math.Min(width, height);
        // GDI+ GraphicsPath.AddArc only exposes float overloads at the Win32/GDI+ boundary.
        float fx = (float)x;
        float fy = (float)y;
        float fd = (float)d;
        float fRightArcX = (float)(x + width - d);
        using var path = new GraphicsPath();
        path.AddArc(fx, fy, fd, fd, 90f, 180f);
        path.AddArc(fRightArcX, fy, fd, fd, 270f, 180f);
        path.CloseFigure();
        g.FillPath(brush, path);
    }

    public static void DrawRoundedRectangle(this Graphics g, Pen pen, double x, double y, double width, double height, double radius)
    {
        double d = Math.Min(Math.Min(width, height), radius * 2.0);
        float fx = (float)x;
        float fy = (float)y;
        float fd = (float)d;
        float fRight = (float)(x + width - d);
        float fBottom = (float)(y + height - d);
        using var path = new GraphicsPath();
        path.AddArc(fx, fy, fd, fd, 180f, 90f);
        path.AddArc(fRight, fy, fd, fd, 270f, 90f);
        path.AddArc(fRight, fBottom, fd, fd, 0f, 90f);
        path.AddArc(fx, fBottom, fd, fd, 90f, 90f);
        path.CloseFigure();
        g.DrawPath(pen, path);
    }
}

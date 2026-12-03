using System.Drawing;
using System.Drawing.Drawing2D;
using DeepDimmer.Interop;

namespace DeepDimmer.UI;

/// <summary>
/// Generates crisp, high-DPI programmatic application and tray icons in pure C# without external image dependencies,
/// properly releasing temporary Win32 <c>HICON</c> handles.
/// </summary>
internal static class AppIconFactory
{
    /// <summary>Creates a managed <see cref="Icon"/> at the requested pixel dimension.</summary>
    public static Icon CreateIcon(int sizePx = 32)
    {
        int s = Math.Clamp(sizePx, 16, 256);
        using var bmp = RenderIconBitmap(s);
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(hIcon);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            NativeExtra.DestroyIcon(hIcon);
        }
    }

    /// <summary>Renders the DeepDimmer emblem (dark squircle + half-dimmed sun &amp; crimson sub-zero arc) onto a 32bpp ARGB bitmap.</summary>
    public static Bitmap RenderIconBitmap(int sizePx)
    {
        var bmp = new Bitmap(sizePx, sizePx, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float pad = sizePx * 0.06f;
        float box = sizePx - pad * 2f;
        float radius = sizePx * 0.24f;

        // Rounded dark slate card background.
        using (GraphicsPath bgPath = CreateRoundedRect(pad, pad, box, box, radius))
        {
            using var bgBrush = new LinearGradientBrush(
                new PointF(0f, 0f),
                new PointF(sizePx, sizePx),
                Color.FromArgb(255, 28, 32, 42),
                Color.FromArgb(255, 16, 18, 24));
            g.FillPath(bgBrush, bgPath);

            using var borderPen = new Pen(Color.FromArgb(90, 255, 255, 255), Math.Max(1f, sizePx * 0.035f));
            g.DrawPath(borderPen, bgPath);
        }

        float cx = sizePx * 0.5f;
        float cy = sizePx * 0.5f;
        float rOuter = sizePx * 0.27f;

        // Left half: Windows cyan-blue arc (#67BCE8); Right half: sub-zero neon crimson arc (#FF5263).
        float stroke = Math.Max(1.6f, sizePx * 0.095f);
        RectangleF arcRect = new(cx - rOuter, cy - rOuter, rOuter * 2f, rOuter * 2f);
        using (var bluePen = new Pen(Color.FromArgb(255, 103, 188, 232), stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(bluePen, arcRect, 105f, 150f);

        using (var redPen = new Pen(Color.FromArgb(255, 255, 82, 99), stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(redPen, arcRect, 285f, 150f);

        // Center luminous core.
        float rCore = sizePx * 0.115f;
        using (var coreBrush = new SolidBrush(Color.FromArgb(245, 245, 248, 255)))
            g.FillEllipse(coreBrush, cx - rCore, cy - rCore, rCore * 2f, rCore * 2f);

        return bmp;
    }

    static GraphicsPath CreateRoundedRect(float x, float y, float w, float h, float r)
    {
        float d = Math.Min(Math.Min(w, h), r * 2f);
        var path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180f, 90f);
        path.AddArc(x + w - d, y, d, d, 270f, 90f);
        path.AddArc(x + w - d, y + h - d, d, d, 0f, 90f);
        path.AddArc(x, y + h - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }
}

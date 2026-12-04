using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DeepDimmer.UI;

/// <summary>
/// Modern WinUI 3 / Android Material-inspired sliding pill toggle switch with smooth 60 FPS thumb glide,
/// color interpolation, press micro-stretch, hover feedback, and keyboard accessibility.
/// </summary>
internal sealed class ToggleSwitch : Control
{
    const double TrackWidthDip = 40.0;
    const double TrackHeightDip = 20.0;
    const double ThumbDiameterDip = 13.5;
    const double ThumbPressStretchDip = 2.5;
    const double LabelGapDip = 10.0;

    static readonly Color OffTrackFill = Color.FromArgb(22, 25, 33);
    static readonly Color OffTrackHover = Color.FromArgb(36, 40, 52);
    static readonly Color OffBorder = Color.FromArgb(138, 148, 170);
    static readonly Color OffBorderHover = Color.FromArgb(182, 192, 214);
    static readonly Color OffThumb = Color.FromArgb(198, 206, 222);
    static readonly Color OffThumbHover = Color.FromArgb(236, 240, 248);

    static readonly Color OnTrackFill = Color.FromArgb(68, 166, 236);
    static readonly Color OnTrackHover = Color.FromArgb(92, 184, 248);
    static readonly Color OnTrackPressed = Color.FromArgb(52, 144, 212);
    static readonly Color OnThumb = Color.FromArgb(255, 255, 255);

    readonly System.Windows.Forms.Timer _animTimer;
    bool _checked;
    double _animProgress; // 0.0 (Off) .. 1.0 (On)
    long _animLastTick;
    bool _isHovered;
    bool _isPressed;

    /// <summary>Occurs when the <see cref="Checked"/> state changes.</summary>
    public event EventHandler? CheckedChanged;

    public ToggleSwitch()
    {
        SetStyle(
            ControlStyles.UserPaint
            | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.SupportsTransparentBackColor
            | ControlStyles.Selectable,
            true);

        BackColor = Color.Transparent;
        ForeColor = Color.FromArgb(240, 243, 249);
        Cursor = Cursors.Hand;
        AutoSize = true;
        TabStop = true;

        _animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        _animTimer.Tick += OnAnimationTick;
    }

    /// <summary>Gets or sets whether the toggle switch is in the ON position.</summary>
    [DefaultValue(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value)
                return;

            _checked = value;
            if (IsHandleCreated && Visible)
            {
                _animLastTick = Environment.TickCount64;
                if (!_animTimer.Enabled)
                    _animTimer.Start();
            }
            else
            {
                _animTimer.Stop();
                _animProgress = _checked ? 1.0 : 0.0;
            }

            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Sets <see cref="Checked"/> immediately without sliding animation (used when loading initial state).</summary>
    public void SetCheckedImmediate(bool value)
    {
        bool changed = _checked != value;
        _checked = value;
        _animTimer.Stop();
        _animProgress = value ? 1.0 : 0.0;
        Invalidate();
        if (changed)
            CheckedChanged?.Invoke(this, EventArgs.Empty);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        double scale = GetScale();
        int trackW = (int)Math.Ceiling(TrackWidthDip * scale);
        int trackH = (int)Math.Ceiling(TrackHeightDip * scale);
        int padY = (int)Math.Ceiling(6.0 * scale);

        if (string.IsNullOrEmpty(Text))
            return new Size(trackW + (int)Math.Ceiling(4.0 * scale), trackH + padY);

        int gap = (int)Math.Ceiling(LabelGapDip * scale);
        Size textSize = TextRenderer.MeasureText(
            Text,
            Font,
            new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

        int width = trackW + gap + textSize.Width + (int)Math.Ceiling(6.0 * scale);
        int height = Math.Max(trackH + padY, textSize.Height + padY);
        return new Size(width, height);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        if (AutoSize && Parent != null)
            Parent.PerformLayout();
        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (AutoSize && Parent != null)
            Parent.PerformLayout();
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _isHovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _isHovered = false;
        _isPressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && Enabled)
        {
            Focus();
            _isPressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && _isPressed)
        {
            _isPressed = false;
            if (Enabled && ClientRectangle.Contains(e.Location))
                Checked = !_checked;
            else
                Invalidate();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Enabled && e.KeyCode is Keys.Space or Keys.Enter)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            _isPressed = true;
            Invalidate();
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (Enabled && _isPressed && e.KeyCode is Keys.Space or Keys.Enter)
        {
            e.Handled = true;
            _isPressed = false;
            Checked = !_checked;
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        _isPressed = false;
        Invalidate();
    }

    void OnAnimationTick(object? sender, EventArgs e)
    {
        long now = Environment.TickCount64;
        double dt = Math.Clamp((now - _animLastTick) / 1000.0, 0.005, 0.050);
        _animLastTick = now;

        double target = _checked ? 1.0 : 0.0;
        double speed = 8.2; // ~125 ms crisp transition
        if (_animProgress < target)
            _animProgress = Math.Min(target, _animProgress + dt * speed);
        else if (_animProgress > target)
            _animProgress = Math.Max(target, _animProgress - dt * speed);

        if (Math.Abs(_animProgress - target) < 0.004)
        {
            _animProgress = target;
            _animTimer.Stop();
        }

        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        double scale = GetScale();
        double t = SmoothStep(_animProgress);

        double trackW = TrackWidthDip * scale;
        double trackH = TrackHeightDip * scale;
        double trackX = 1.5 * scale;
        double trackY = (Height - trackH) / 2.0;

        Color offBg = _isHovered ? OffTrackHover : OffTrackFill;
        Color onBg = _isPressed ? OnTrackPressed : (_isHovered ? OnTrackHover : OnTrackFill);
        Color trackFill = LerpColor(offBg, onBg, t);

        Color offBdr = _isHovered ? OffBorderHover : OffBorder;
        Color onBdr = _isHovered ? Color.FromArgb(118, 200, 255) : OnTrackFill;
        Color borderColor = LerpColor(offBdr, onBdr, t);

        using (GraphicsPath trackPath = CreateCapsulePath(trackX, trackY, trackW, trackH))
        {
            using (var fillBrush = new SolidBrush(trackFill))
                g.FillPath(fillBrush, trackPath);

            using (var borderPen = new Pen(borderColor, (float)(1.35 * scale)))
                g.DrawPath(borderPen, trackPath);
        }

        // Thumb geometry (expands slightly when pressed, matching WinUI 3 & Android Material 3 micro-interaction)
        double inset = (TrackHeightDip - ThumbDiameterDip) / 2.0 * scale;
        double thumbH = ThumbDiameterDip * scale;
        double stretch = _isPressed ? ThumbPressStretchDip * scale : 0.0;
        double thumbW = thumbH + stretch;

        double minThumbX = trackX + inset;
        double maxThumbX = trackX + trackW - inset - thumbW;
        double thumbX = minThumbX + (maxThumbX - minThumbX) * t;
        double thumbY = trackY + (trackH - thumbH) / 2.0;

        // Subtle drop shadow under thumb for physical depth
        using (GraphicsPath shadowPath = CreateCapsulePath(thumbX, thumbY + 0.9 * scale, thumbW, thumbH))
        using (var shadowBrush = new SolidBrush(Color.FromArgb((int)(28 + 38 * t), 6, 10, 18)))
        {
            g.FillPath(shadowBrush, shadowPath);
        }

        Color offKnob = _isHovered ? OffThumbHover : OffThumb;
        Color thumbColor = LerpColor(offKnob, OnThumb, t);
        using (GraphicsPath thumbPath = CreateCapsulePath(thumbX, thumbY, thumbW, thumbH))
        using (var thumbBrush = new SolidBrush(thumbColor))
        {
            g.FillPath(thumbBrush, thumbPath);
        }

        if (Focused && ShowFocusCues)
        {
            using GraphicsPath focusPath = CreateCapsulePath(trackX - 2.0 * scale, trackY - 2.0 * scale, trackW + 4.0 * scale, trackH + 4.0 * scale);
            using var focusPen = new Pen(Color.FromArgb(150, 130, 205, 255), 1f) { DashStyle = DashStyle.Dot };
            g.DrawPath(focusPen, focusPath);
        }

        if (!string.IsNullOrEmpty(Text))
        {
            int textLeft = (int)Math.Ceiling(trackX + trackW + LabelGapDip * scale);
            Rectangle textRect = new(textLeft, 0, Math.Max(0, Width - textLeft), Height);
            Color textColor = Enabled ? ForeColor : Color.FromArgb(120, ForeColor);
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                textRect,
                textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    static double SmoothStep(double x)
    {
        x = Math.Clamp(x, 0.0, 1.0);
        return x * x * (3.0 - 2.0 * x);
    }

    static Color LerpColor(Color a, Color b, double t)
    {
        int alpha = (int)Math.Round(a.A + (b.A - a.A) * t);
        int r = (int)Math.Round(a.R + (b.R - a.R) * t);
        int g = (int)Math.Round(a.G + (b.G - a.G) * t);
        int bl = (int)Math.Round(a.B + (b.B - a.B) * t);
        return Color.FromArgb(
            Math.Clamp(alpha, 0, 255),
            Math.Clamp(r, 0, 255),
            Math.Clamp(g, 0, 255),
            Math.Clamp(bl, 0, 255));
    }

    static GraphicsPath CreateCapsulePath(double x, double y, double width, double height)
    {
        double d = Math.Max(1.0, Math.Min(width, height));
        float fx = (float)x;
        float fy = (float)y;
        float fd = (float)d;
        float fRight = (float)(x + Math.Max(d, width) - d);

        var path = new GraphicsPath();
        path.AddArc(fx, fy, fd, fd, 90f, 180f);
        path.AddArc(fRight, fy, fd, fd, 270f, 180f);
        path.CloseFigure();
        return path;
    }

    double GetScale() => DeviceDpi > 0 ? DeviceDpi / 96.0 : 1.0;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _animTimer.Dispose();
        base.Dispose(disposing);
    }
}

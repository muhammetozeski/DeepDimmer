using System.Drawing;
using System.Windows.Forms;
using DeepDimmer.Localization;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;

namespace DeepDimmer.Overlay;

/// <summary>
/// Shows a gentle, click-through 20-second top-center reminder for the AAO 20-20-20 eye-rest rule
/// when enabled in settings, without stealing keyboard or mouse focus.
/// </summary>
internal sealed class EyeRestToastForm : Form
{
    readonly System.Windows.Forms.Timer _countdownTimer;
    readonly Label _label;
    int _remainingSeconds;
    bool _cornersApplied;

    public EyeRestToastForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        BackColor = Color.FromArgb(30, 34, 40);
        Opacity = 0.92;
        Size = new Size(420, 44);

        _label = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(235, 245, 255),
            Font = new Font("Segoe UI Semibold", 9.5f),
            TextAlign = ContentAlignment.MiddleCenter
        };
        Controls.Add(_label);

        _countdownTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _countdownTimer.Tick += OnTick;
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

    public unsafe void ShowReminder()
    {
        if (IsDisposed)
            return;

        HWND hwnd = new(Handle);
        if (!_cornersApplied)
        {
            _cornersApplied = true;
            int pref = (int)DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;
            PInvoke.DwmSetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &pref, sizeof(int));
        }

        _remainingSeconds = 20;
        UpdateText();

        Screen screen = Screen.PrimaryScreen ?? Screen.AllScreens[0];
        Rectangle wa = screen.WorkingArea;
        int w = Math.Max(380, TextRenderer.MeasureText(_label.Text, _label.Font).Width + 44);
        int h = (int)Math.Round(42 * (DeviceDpi / 96.0));
        int x = wa.Left + (wa.Width - w) / 2;
        int y = wa.Top + 18;

        PInvoke.SetWindowPos(
            hwnd,
            HWND.HWND_TOPMOST,
            x, y, w, h,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);

        _countdownTimer.Stop();
        _countdownTimer.Start();
    }

    void OnTick(object? sender, EventArgs e)
    {
        _remainingSeconds--;
        if (_remainingSeconds <= 0)
        {
            _countdownTimer.Stop();
            PInvoke.ShowWindow(new HWND(Handle), SHOW_WINDOW_CMD.SW_HIDE);
            return;
        }
        UpdateText();
    }

    void UpdateText()
    {
        _label.Text = string.Format(Strings.EyeRestToastMessage, _remainingSeconds);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _countdownTimer.Dispose();
        base.Dispose(disposing);
    }
}

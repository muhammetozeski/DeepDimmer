using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using DeepDimmer.Core;
using DeepDimmer.Localization;

namespace DeepDimmer.UI;

/// <summary>
/// Provides the Settings and Live Control window: real-time Windows 11 brightness (<c>0..+100</c>) and sub-zero
/// Blue-Noise filter control (<c>0..-NegativeScaleLimit</c>, default <c>-500</c>), hotkey capture, customizable
/// negative scale limit and integer step sizes, eye-care color filter presets + custom hex/RGB picker,
/// hide-to-background, and program termination.
/// </summary>
internal sealed class MainSettingsForm : Form
{
    const bool IsLogEnabled = true;

    static readonly Color BgForm = Color.FromArgb(24, 26, 32);
    static readonly Color BgCard = Color.FromArgb(32, 35, 44);
    static readonly Color BgInput = Color.FromArgb(20, 22, 28);
    static readonly Color BgInputCapture = Color.FromArgb(46, 58, 82);
    static readonly Color FgPrimary = Color.FromArgb(240, 243, 249);
    static readonly Color FgMuted = Color.FromArgb(172, 180, 196);
    static readonly Color AccentBlue = Color.FromArgb(72, 164, 226);
    static readonly Color AccentDanger = Color.FromArgb(196, 62, 76);
    static readonly Color BorderSubtle = Color.FromArgb(56, 62, 76);

    readonly DimmerApplicationContext _context;
    readonly DimmerController _controller;

    // Header
    readonly Label _lblHeaderTitle = new();
    readonly Label _lblHeaderDesc = new();
    readonly Label _lblLanguage = new();
    readonly ComboBox _cmbLanguage = new();

    // Group 1: Live Control
    readonly GroupBox _grpLive = new();
    readonly Label _lblWinBrightness = new();
    readonly TrackBar _trkWinBrightness = new();
    readonly TextBox _txtWinBrightness = new();
    readonly Label _lblFilterIntensity = new();
    readonly TrackBar _trkFilterIntensity = new();
    readonly TextBox _txtFilterIntensity = new();
    readonly Button _btnResetFilterZero = new();
    readonly Label _lblAlphaReadout = new();
    readonly Label _lblUnifiedReadout = new();

    // Group 2: Hotkeys
    readonly GroupBox _grpHotkeys = new();
    readonly Label _lblDecreaseHotkey = new();
    readonly TextBox _txtDecreaseHotkey = new();
    readonly Button _btnClearDecrease = new();
    readonly Label _lblIncreaseHotkey = new();
    readonly TextBox _txtIncreaseHotkey = new();
    readonly Button _btnClearIncrease = new();
    readonly Label _lblResetHotkey = new();
    readonly TextBox _txtResetHotkey = new();
    readonly Button _btnClearReset = new();
    readonly Button _btnDefaultHotkeys = new();

    // Group 3: Negative Scale & Step Settings
    readonly GroupBox _grpPrecision = new();
    readonly Label _lblScaleLimit = new();
    readonly TextBox _txtScaleLimit = new();
    readonly Label _lblFilterStep = new();
    readonly TextBox _txtFilterStep = new();
    readonly Label _lblWindowsStep = new();
    readonly TextBox _txtWindowsStep = new();
    readonly Label _lblMaxOpacity = new();
    readonly TextBox _txtMaxOpacity = new();
    readonly ToggleSwitch _tglHoldAcceleration = new();
    readonly ToggleSwitch _tglPerceptualCurve = new();

    // Group 4: Color & Eye Options
    readonly GroupBox _grpColorEye = new();
    readonly Label _lblColorPreset = new();
    readonly ComboBox _cmbColorPreset = new();
    readonly Label _lblHexColor = new();
    readonly TextBox _txtHexColor = new();
    readonly Panel _pnlColorSwatch = new();
    readonly Button _btnPickColor = new();
    readonly Label _lblPresetDesc = new();
    readonly ToggleSwitch _tglInternalOnly = new();
    readonly ToggleSwitch _tglShowOsd = new();
    readonly ToggleSwitch _tglRememberStartup = new();
    readonly ToggleSwitch _tglEyeRest = new();

    // Footer
    readonly Label _lblStatus = new();
    readonly Button _btnSaveApply = new();
    readonly Button _btnHideToBackground = new();
    readonly Button _btnTerminateApp = new();

    HotkeyBinding _editDecrease;
    HotkeyBinding _editIncrease;
    HotkeyBinding _editReset;

    bool _suppressEvents;

    sealed record LanguageOption(string Code, string Display);
    sealed record PresetOption(ColorFilterPresets.PresetDefinition Preset, string Title);

    public MainSettingsForm(DimmerApplicationContext context)
    {
        _context = context;
        _controller = context.Controller;

        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.25f, FontStyle.Regular);
        BackColor = BgForm;
        ForeColor = FgPrimary;
        Icon = context.SharedAppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = true;
        MinimumSize = new Size(720, 640);

        BuildLayout();
        LoadValuesFromSettings();
        ApplyLocalization();
        RefreshLiveStateFromController();

        _controller.StateChanged += OnControllerStateChanged;
        LocManager.LanguageChanged += ApplyLocalization;
    }

    void BuildLayout()
    {
        SuspendLayout();

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 6,
            Padding = new Padding(16, 14, 16, 14),
            BackColor = BgForm
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        // 0. Header bar
        var headerPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 3,
            Margin = new Padding(0, 0, 0, 10)
        };
        headerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        headerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        headerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var titleStack = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            AutoSize = true,
            WrapContents = false,
            Margin = Padding.Empty
        };
        _lblHeaderTitle.Font = new Font("Segoe UI Semibold", 13.5f, FontStyle.Bold);
        _lblHeaderTitle.AutoSize = true;
        _lblHeaderDesc.Font = new Font("Segoe UI", 8.75f);
        _lblHeaderDesc.ForeColor = FgMuted;
        _lblHeaderDesc.AutoSize = true;
        titleStack.Controls.Add(_lblHeaderTitle);
        titleStack.Controls.Add(_lblHeaderDesc);

        _lblLanguage.AutoSize = true;
        _lblLanguage.Anchor = AnchorStyles.Right;
        _lblLanguage.ForeColor = FgMuted;
        _lblLanguage.Margin = new Padding(8, 0, 6, 0);

        _cmbLanguage.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmbLanguage.BackColor = BgInput;
        _cmbLanguage.ForeColor = FgPrimary;
        _cmbLanguage.FlatStyle = FlatStyle.Flat;
        _cmbLanguage.Width = 148;
        _cmbLanguage.Anchor = AnchorStyles.Right;
        _cmbLanguage.SelectedIndexChanged += OnLanguageComboChanged;

        headerPanel.Controls.Add(titleStack, 0, 0);
        headerPanel.Controls.Add(_lblLanguage, 1, 0);
        headerPanel.Controls.Add(_cmbLanguage, 2, 0);
        root.Controls.Add(headerPanel, 0, 0);

        // 1. Live Control Group
        ConfigureGroupBox(_grpLive);
        var liveGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 4,
            Padding = new Padding(8, 6, 8, 6)
        };
        liveGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        liveGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        liveGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95f));
        liveGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        ConfigureFieldLabel(_lblWinBrightness);
        ConfigureSlider(_trkWinBrightness, max: 100, smallChange: 1, largeChange: 10);
        _trkWinBrightness.Scroll += (_, _) =>
        {
            if (_suppressEvents) return;
            _controller.SetWindowsBrightnessFromUi(_trkWinBrightness.Value);
        };
        ConfigureNumericBox(_txtWinBrightness);
        _txtWinBrightness.TextChanged += (_, _) => OnLiveWindowsTextEdited();
        _txtWinBrightness.Leave += (_, _) => SyncTextBoxesAfterBlur();

        ConfigureFieldLabel(_lblFilterIntensity);
        ConfigureSlider(_trkFilterIntensity, max: _controller.NegativeScaleLimit, smallChange: 1, largeChange: 25);
        _trkFilterIntensity.Scroll += (_, _) =>
        {
            if (_suppressEvents) return;
            _controller.SetFilterLevelFromUi(_trkFilterIntensity.Value);
        };
        ConfigureNumericBox(_txtFilterIntensity);
        _txtFilterIntensity.TextChanged += (_, _) => OnLiveFilterTextEdited();
        _txtFilterIntensity.Leave += (_, _) => SyncTextBoxesAfterBlur();

        ConfigureSecondaryButton(_btnResetFilterZero);
        _btnResetFilterZero.Click += (_, _) => _controller.ResetFilter(showOsd: false);

        var readoutRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            Margin = new Padding(0, 4, 0, 0)
        };
        readoutRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64f));
        readoutRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36f));

        _lblAlphaReadout.AutoSize = true;
        _lblAlphaReadout.ForeColor = Color.FromArgb(140, 210, 255);
        _lblAlphaReadout.Font = new Font("Consolas", 9f);

        _lblUnifiedReadout.AutoSize = true;
        _lblUnifiedReadout.Anchor = AnchorStyles.Right;
        _lblUnifiedReadout.ForeColor = FgMuted;
        _lblUnifiedReadout.Font = new Font("Consolas", 9f);

        readoutRow.Controls.Add(_lblAlphaReadout, 0, 0);
        readoutRow.Controls.Add(_lblUnifiedReadout, 1, 0);

        liveGrid.Controls.Add(_lblWinBrightness, 0, 0);
        liveGrid.Controls.Add(_trkWinBrightness, 1, 0);
        liveGrid.Controls.Add(_txtWinBrightness, 2, 0);

        liveGrid.Controls.Add(_lblFilterIntensity, 0, 1);
        liveGrid.Controls.Add(_trkFilterIntensity, 1, 1);
        liveGrid.Controls.Add(_txtFilterIntensity, 2, 1);
        liveGrid.Controls.Add(_btnResetFilterZero, 3, 1);

        liveGrid.Controls.Add(readoutRow, 0, 2);
        liveGrid.SetColumnSpan(readoutRow, 4);

        _grpLive.Controls.Add(liveGrid);
        root.Controls.Add(_grpLive, 0, 1);

        // 2. Hotkeys Group
        ConfigureGroupBox(_grpHotkeys);
        var hkGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 4,
            Padding = new Padding(8, 6, 8, 6)
        };
        hkGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        hkGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        hkGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        hkGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        ConfigureFieldLabel(_lblDecreaseHotkey);
        ConfigureHotkeyRecorder(_txtDecreaseHotkey, b => _editDecrease = b, () => _editDecrease);
        ConfigureSecondaryButton(_btnClearDecrease);
        _btnClearDecrease.Click += (_, _) =>
        {
            _editDecrease = default;
            RefreshHotkeyTexts();
            CommitAndApplyHotkeysLive();
        };

        ConfigureFieldLabel(_lblIncreaseHotkey);
        ConfigureHotkeyRecorder(_txtIncreaseHotkey, b => _editIncrease = b, () => _editIncrease);
        ConfigureSecondaryButton(_btnClearIncrease);
        _btnClearIncrease.Click += (_, _) =>
        {
            _editIncrease = default;
            RefreshHotkeyTexts();
            CommitAndApplyHotkeysLive();
        };

        ConfigureFieldLabel(_lblResetHotkey);
        ConfigureHotkeyRecorder(_txtResetHotkey, b => _editReset = b, () => _editReset);
        ConfigureSecondaryButton(_btnClearReset);
        _btnClearReset.Click += (_, _) =>
        {
            _editReset = default;
            RefreshHotkeyTexts();
            CommitAndApplyHotkeysLive();
        };

        ConfigureSecondaryButton(_btnDefaultHotkeys);
        _btnDefaultHotkeys.Click += (_, _) =>
        {
            _editDecrease = HotkeyBinding.GetDefaultDecrease();
            _editIncrease = HotkeyBinding.GetDefaultIncrease();
            _editReset = default;
            RefreshHotkeyTexts();
            CommitAndApplyHotkeysLive();
        };

        hkGrid.Controls.Add(_lblDecreaseHotkey, 0, 0);
        hkGrid.Controls.Add(_txtDecreaseHotkey, 1, 0);
        hkGrid.Controls.Add(_btnClearDecrease, 2, 0);
        hkGrid.Controls.Add(_btnDefaultHotkeys, 3, 0);
        hkGrid.SetRowSpan(_btnDefaultHotkeys, 2);
        _btnDefaultHotkeys.Anchor = AnchorStyles.Left | AnchorStyles.Right;

        hkGrid.Controls.Add(_lblIncreaseHotkey, 0, 1);
        hkGrid.Controls.Add(_txtIncreaseHotkey, 1, 1);
        hkGrid.Controls.Add(_btnClearIncrease, 2, 1);

        hkGrid.Controls.Add(_lblResetHotkey, 0, 2);
        hkGrid.Controls.Add(_txtResetHotkey, 1, 2);
        hkGrid.Controls.Add(_btnClearReset, 2, 2);

        _grpHotkeys.Controls.Add(hkGrid);
        root.Controls.Add(_grpHotkeys, 0, 2);

        // 3. Negative Scale & Step Settings Group (2x2 grid + perceptual checkbox)
        ConfigureGroupBox(_grpPrecision);
        var precGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 4,
            Padding = new Padding(8, 6, 8, 6)
        };
        precGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        precGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        precGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        precGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

        ConfigureFieldLabel(_lblScaleLimit);
        ConfigureNumericBox(_txtScaleLimit);
        WireScaleBoxEvents(_txtScaleLimit);

        ConfigureFieldLabel(_lblFilterStep);
        ConfigureNumericBox(_txtFilterStep);
        WireScaleBoxEvents(_txtFilterStep);

        ConfigureFieldLabel(_lblWindowsStep);
        ConfigureNumericBox(_txtWindowsStep);
        WireScaleBoxEvents(_txtWindowsStep);

        ConfigureFieldLabel(_lblMaxOpacity);
        ConfigureNumericBox(_txtMaxOpacity);
        WireScaleBoxEvents(_txtMaxOpacity);

        ConfigureToggleSwitch(_tglHoldAcceleration);
        _tglHoldAcceleration.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            Settings.EnableHoldAcceleration.Value = _tglHoldAcceleration.Checked;
        };

        ConfigureToggleSwitch(_tglPerceptualCurve);
        _tglPerceptualCurve.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            Settings.UsePerceptualCurve.Value = _tglPerceptualCurve.Checked;
            _controller.ApplySettingsChanged();
        };

        precGrid.Controls.Add(_lblScaleLimit, 0, 0);
        precGrid.Controls.Add(_txtScaleLimit, 1, 0);
        precGrid.Controls.Add(_lblFilterStep, 2, 0);
        precGrid.Controls.Add(_txtFilterStep, 3, 0);

        precGrid.Controls.Add(_lblWindowsStep, 0, 1);
        precGrid.Controls.Add(_txtWindowsStep, 1, 1);
        precGrid.Controls.Add(_lblMaxOpacity, 2, 1);
        precGrid.Controls.Add(_txtMaxOpacity, 3, 1);

        precGrid.Controls.Add(_tglHoldAcceleration, 0, 2);
        precGrid.SetColumnSpan(_tglHoldAcceleration, 4);

        precGrid.Controls.Add(_tglPerceptualCurve, 0, 3);
        precGrid.SetColumnSpan(_tglPerceptualCurve, 4);

        _grpPrecision.Controls.Add(precGrid);
        root.Controls.Add(_grpPrecision, 0, 3);

        // 4. Color Filter & Eye Options Group
        ConfigureGroupBox(_grpColorEye);
        var colorGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 5,
            Padding = new Padding(8, 6, 8, 6)
        };
        colorGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        colorGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f));
        colorGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        colorGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f));
        colorGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        ConfigureFieldLabel(_lblColorPreset);
        _cmbColorPreset.Dock = DockStyle.Fill;
        _cmbColorPreset.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmbColorPreset.BackColor = BgInput;
        _cmbColorPreset.ForeColor = FgPrimary;
        _cmbColorPreset.FlatStyle = FlatStyle.Flat;
        _cmbColorPreset.Margin = new Padding(3, 4, 10, 4);
        _cmbColorPreset.SelectedIndexChanged += OnColorPresetChanged;

        ConfigureFieldLabel(_lblHexColor);
        var hexFlow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            Margin = new Padding(3, 2, 6, 2)
        };
        hexFlow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28f));
        hexFlow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _pnlColorSwatch.Size = new Size(22, 22);
        _pnlColorSwatch.BorderStyle = BorderStyle.FixedSingle;
        _pnlColorSwatch.Anchor = AnchorStyles.Left;
        _pnlColorSwatch.Margin = new Padding(0, 2, 6, 2);

        ConfigureTextBoxAppearance(_txtHexColor);
        _txtHexColor.Dock = DockStyle.Fill;
        _txtHexColor.Font = new Font("Consolas", 9.5f);
        _txtHexColor.TextChanged += OnHexColorEdited;

        hexFlow.Controls.Add(_pnlColorSwatch, 0, 0);
        hexFlow.Controls.Add(_txtHexColor, 1, 0);

        ConfigureSecondaryButton(_btnPickColor);
        _btnPickColor.Click += OnPickColorClicked;

        _lblPresetDesc.AutoSize = true;
        _lblPresetDesc.ForeColor = FgMuted;
        _lblPresetDesc.Font = new Font("Segoe UI", 8.5f);
        _lblPresetDesc.Margin = new Padding(3, 2, 3, 6);

        var checksGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            Margin = new Padding(0, 2, 0, 0)
        };
        checksGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        checksGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        ConfigureToggleSwitch(_tglInternalOnly);
        _tglInternalOnly.Margin = new Padding(4, 4, 36, 3);
        _tglInternalOnly.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            Settings.InternalPanelOnly.Value = _tglInternalOnly.Checked;
            _controller.ApplySettingsChanged();
        };

        ConfigureToggleSwitch(_tglShowOsd);
        _tglShowOsd.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            Settings.ShowOsdIndicator.Value = _tglShowOsd.Checked;
        };

        ConfigureToggleSwitch(_tglRememberStartup);
        _tglRememberStartup.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            Settings.RememberFilterOnStartup.Value = _tglRememberStartup.Checked;
            if (_tglRememberStartup.Checked)
                Settings.SavedFilterLevel.Value = _controller.FilterLevel;
        };

        ConfigureToggleSwitch(_tglEyeRest);
        _tglEyeRest.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            Settings.EnableEyeRest202020.Value = _tglEyeRest.Checked;
            _controller.ApplySettingsChanged();
        };

        checksGrid.Controls.Add(_tglInternalOnly, 0, 0);
        checksGrid.Controls.Add(_tglShowOsd, 1, 0);
        checksGrid.Controls.Add(_tglRememberStartup, 0, 1);
        checksGrid.Controls.Add(_tglEyeRest, 1, 1);

        colorGrid.Controls.Add(_lblColorPreset, 0, 0);
        colorGrid.Controls.Add(_cmbColorPreset, 1, 0);
        colorGrid.Controls.Add(_lblHexColor, 2, 0);
        colorGrid.Controls.Add(hexFlow, 3, 0);
        colorGrid.Controls.Add(_btnPickColor, 4, 0);

        colorGrid.Controls.Add(_lblPresetDesc, 0, 1);
        colorGrid.SetColumnSpan(_lblPresetDesc, 5);

        colorGrid.Controls.Add(checksGrid, 0, 2);
        colorGrid.SetColumnSpan(checksGrid, 5);

        _grpColorEye.Controls.Add(colorGrid);
        root.Controls.Add(_grpColorEye, 0, 4);

        // 5. Footer status + action buttons
        var footerGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 4,
            Margin = new Padding(0, 8, 0, 0)
        };
        footerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        footerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _lblStatus.AutoSize = true;
        _lblStatus.Anchor = AnchorStyles.Left;
        _lblStatus.ForeColor = Color.FromArgb(145, 220, 165);

        ConfigureAccentButton(_btnSaveApply, AccentBlue);
        _btnSaveApply.Click += (_, _) => SaveAllSettings(showConfirmation: true);

        ConfigureSecondaryButton(_btnHideToBackground);
        _btnHideToBackground.Padding = new Padding(10, 4, 10, 4);
        _btnHideToBackground.Click += (_, _) => HideToBackground();

        ConfigureAccentButton(_btnTerminateApp, AccentDanger);
        _btnTerminateApp.Click += (_, _) => _context.TerminateApplication();

        footerGrid.Controls.Add(_lblStatus, 0, 0);
        footerGrid.Controls.Add(_btnSaveApply, 1, 0);
        footerGrid.Controls.Add(_btnHideToBackground, 2, 0);
        footerGrid.Controls.Add(_btnTerminateApp, 3, 0);

        root.Controls.Add(footerGrid, 0, 5);

        Controls.Add(root);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        ResumeLayout(performLayout: true);
    }

    void WireScaleBoxEvents(TextBox box)
    {
        box.Leave += (_, _) => TryApplyScaleAndStepLive();
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                TryApplyScaleAndStepLive();
            }
        };
    }

    void LoadValuesFromSettings()
    {
        _suppressEvents = true;
        try
        {
            _editDecrease = _context.GetEffectiveDecreaseHotkey();
            _editIncrease = _context.GetEffectiveIncreaseHotkey();
            _editReset = _context.GetEffectiveResetHotkey();

            _txtScaleLimit.Text = Settings.NegativeScaleLimit.Value.ToString(CultureInfo.InvariantCulture);
            _txtFilterStep.Text = Settings.FilterStep.Value.ToString(CultureInfo.InvariantCulture);
            _txtWindowsStep.Text = Settings.WindowsStep.Value.ToString(CultureInfo.InvariantCulture);
            _txtMaxOpacity.Text = Settings.MaxFilterOpacityPercent.Value.ToString(CultureInfo.InvariantCulture);
            _tglHoldAcceleration.SetCheckedImmediate(Settings.EnableHoldAcceleration.Value);
            _tglPerceptualCurve.SetCheckedImmediate(Settings.UsePerceptualCurve.Value);

            _txtHexColor.Text = Settings.CustomFilterHex.Value;
            _tglInternalOnly.SetCheckedImmediate(Settings.InternalPanelOnly.Value);
            _tglShowOsd.SetCheckedImmediate(Settings.ShowOsdIndicator.Value);
            _tglRememberStartup.SetCheckedImmediate(Settings.RememberFilterOnStartup.Value);
            _tglEyeRest.SetCheckedImmediate(Settings.EnableEyeRest202020.Value);

            _trkWinBrightness.Enabled = _controller.HardwareBrightnessSupported;
            _txtWinBrightness.Enabled = _controller.HardwareBrightnessSupported;
        }
        finally
        {
            _suppressEvents = false;
        }

        UpdateSwatchAndPresetDesc();
        ShowConflictWarningIfAny(_context.ActiveHotkeyConflicts);
    }

    void ApplyLocalization()
    {
        _suppressEvents = true;
        try
        {
            Text = Strings.AppTitle;
            _lblHeaderTitle.Text = Strings.AppTitle;
            _lblHeaderDesc.Text = Strings.AppDescription;
            _lblLanguage.Text = Strings.SettingLanguage + ":";

            PopulateLanguageCombo();

            _grpLive.Text = Strings.GroupLiveControl;
            _lblWinBrightness.Text = Strings.LabelWindowsBrightness;
            _btnResetFilterZero.Text = Strings.ButtonResetFilterZero;

            _grpHotkeys.Text = Strings.GroupHotkeys;
            _lblDecreaseHotkey.Text = Strings.LabelDecreaseHotkey;
            _lblIncreaseHotkey.Text = Strings.LabelIncreaseHotkey;
            _lblResetHotkey.Text = Strings.LabelResetHotkey;
            _btnClearDecrease.Text = Strings.ButtonClearHotkey;
            _btnClearIncrease.Text = Strings.ButtonClearHotkey;
            _btnClearReset.Text = Strings.ButtonClearHotkey;
            _btnDefaultHotkeys.Text = Strings.ButtonDefaultHotkeys;

            _grpPrecision.Text = Strings.GroupPrecision;
            _lblScaleLimit.Text = Strings.LabelNegativeScaleLimit;
            _lblFilterStep.Text = Strings.LabelFilterStep;
            _lblWindowsStep.Text = Strings.LabelWindowsStep;
            _lblMaxOpacity.Text = Strings.LabelMaxOpacity;
            _tglHoldAcceleration.Text = Strings.CheckHoldAcceleration;
            _tglPerceptualCurve.Text = Strings.CheckPerceptualCurve;

            _grpColorEye.Text = Strings.GroupColorAndEye;
            _lblColorPreset.Text = Strings.LabelColorPreset;
            _lblHexColor.Text = Strings.LabelHexColor;
            _btnPickColor.Text = Strings.ButtonPickColor;
            _tglInternalOnly.Text = Strings.CheckInternalOnly;
            _tglShowOsd.Text = Strings.CheckShowOsd;
            _tglRememberStartup.Text = Strings.CheckRememberStartup;
            _tglEyeRest.Text = Strings.CheckEyeRest202020;

            PopulatePresetCombo();
            RefreshHotkeyTexts();

            _btnSaveApply.Text = Strings.ButtonSaveApply;
            _btnHideToBackground.Text = Strings.ButtonHideToBackground;
            _btnTerminateApp.Text = Strings.ButtonTerminateApp;
        }
        finally
        {
            _suppressEvents = false;
        }

        UpdateSwatchAndPresetDesc();
        RefreshLiveStateFromController();
    }

    void PopulateLanguageCombo()
    {
        List<LanguageOption> items = [new(LocManager.SystemLanguage, Strings.LanguageSystem)];
        foreach ((string code, string name) in LocManager.Available)
            items.Add(new(code, name));

        _cmbLanguage.DataSource = items;
        _cmbLanguage.DisplayMember = nameof(LanguageOption.Display);
        _cmbLanguage.ValueMember = nameof(LanguageOption.Code);

        string configured = Settings.Language.Value;
        for (int i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i].Code, configured, StringComparison.OrdinalIgnoreCase))
            {
                _cmbLanguage.SelectedIndex = i;
                break;
            }
        }
    }

    void PopulatePresetCombo()
    {
        string activeId = Settings.FilterPresetId.Value;
        List<PresetOption> options = new(ColorFilterPresets.All.Count);
        int selectedIdx = 0;

        for (int i = 0; i < ColorFilterPresets.All.Count; i++)
        {
            ColorFilterPresets.PresetDefinition def = ColorFilterPresets.All[i];
            options.Add(new PresetOption(def, def.GetTitle()));
            if (string.Equals(def.Id, activeId, StringComparison.OrdinalIgnoreCase))
                selectedIdx = i;
        }

        _cmbColorPreset.DataSource = options;
        _cmbColorPreset.DisplayMember = nameof(PresetOption.Title);
        _cmbColorPreset.SelectedIndex = selectedIdx;
    }

    void OnControllerStateChanged()
    {
        if (IsDisposed || !IsHandleCreated)
            return;

        if (InvokeRequired)
        {
            BeginInvoke(RefreshLiveStateFromController);
            return;
        }

        RefreshLiveStateFromController();
    }

    void RefreshLiveStateFromController()
    {
        _suppressEvents = true;
        try
        {
            int limit = _controller.NegativeScaleLimit;
            _lblFilterIntensity.Text = string.Format(Strings.LabelFilterIntensityFormat, limit);

            if (_trkFilterIntensity.Maximum != limit)
            {
                if (_trkFilterIntensity.Value > limit)
                    _trkFilterIntensity.Value = limit;
                _trkFilterIntensity.Maximum = limit;
                _trkFilterIntensity.LargeChange = Math.Max(1, limit / 20);
            }

            _trkWinBrightness.Value = Math.Clamp(_controller.WindowsBrightness, 0, 100);
            _trkFilterIntensity.Value = Math.Clamp(_controller.FilterLevel, 0, limit);

            if (!_txtWinBrightness.Focused)
            {
                _txtWinBrightness.Text = _controller.HardwareBrightnessSupported
                    ? _controller.WindowsBrightness.ToString(CultureInfo.InvariantCulture)
                    : "—";
            }

            if (!_txtFilterIntensity.Focused)
                _txtFilterIntensity.Text = _controller.FilterLevel.ToString(CultureInfo.InvariantCulture);

            _lblAlphaReadout.Text = string.Format(
                Strings.LabelAlphaReadout,
                _controller.CurrentFineUnits4080,
                _controller.CurrentBaseByte,
                _controller.CurrentSubStep16);

            int unified = _controller.UnifiedScaleValue;
            string unifiedText = unified > 0 ? $"+{unified}" : unified.ToString(CultureInfo.InvariantCulture);
            _lblUnifiedReadout.Text = _controller.HardwareBrightnessSupported
                ? string.Format(Strings.LabelUnifiedReadout, limit, unifiedText)
                : Strings.HwBrightnessUnsupported;
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    void SyncTextBoxesAfterBlur()
    {
        if (_suppressEvents) return;
        RefreshLiveStateFromController();
    }

    void OnLiveWindowsTextEdited()
    {
        if (_suppressEvents || !_txtWinBrightness.Focused)
            return;

        if (int.TryParse(_txtWinBrightness.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int val)
            && val is >= 0 and <= 100)
        {
            _controller.SetWindowsBrightnessFromUi(val);
        }
    }

    void OnLiveFilterTextEdited()
    {
        if (_suppressEvents || !_txtFilterIntensity.Focused)
            return;

        int limit = _controller.NegativeScaleLimit;
        string raw = _txtFilterIntensity.Text.Trim();
        if (raw.StartsWith('-'))
            raw = raw[1..]; // Accept either "120" or "-120" naturally

        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val)
            && val >= 0 && val <= limit)
        {
            _controller.SetFilterLevelFromUi(val);
        }
    }

    void TryApplyScaleAndStepLive()
    {
        if (_suppressEvents)
            return;

        bool needControllerRefresh = false;

        if (TryParsePositiveScaleInt(_txtScaleLimit.Text, out int scaleLim)
            && scaleLim is >= 10 and <= ColorFilterPresets.MaxFineUnits
            && Settings.NegativeScaleLimit.Value != scaleLim)
        {
            Settings.NegativeScaleLimit.Value = scaleLim;
            needControllerRefresh = true;
        }

        int currentLimit = DimmerController.ClampScaleLimit(Settings.NegativeScaleLimit.Value);

        if (TryParsePositiveScaleInt(_txtFilterStep.Text, out int fStep) && fStep >= 1 && fStep <= currentLimit)
            Settings.FilterStep.Value = fStep;

        if (TryParsePositiveScaleInt(_txtWindowsStep.Text, out int wStep) && wStep is >= 1 and <= 100)
            Settings.WindowsStep.Value = wStep;

        if (TryParsePositiveScaleInt(_txtMaxOpacity.Text, out int maxOp) && maxOp is >= 10 and <= 100
            && Settings.MaxFilterOpacityPercent.Value != maxOp)
        {
            Settings.MaxFilterOpacityPercent.Value = maxOp;
            needControllerRefresh = true;
        }

        if (needControllerRefresh)
            _controller.ApplySettingsChanged();
    }

    static bool TryParsePositiveScaleInt(string? text, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        string trimmed = text.Trim();
        if (trimmed.StartsWith('-'))
            trimmed = trimmed[1..]; // Allow typing "-500" or "500" interchangeably
        return int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    void OnLanguageComboChanged(object? sender, EventArgs e)
    {
        if (_suppressEvents || _cmbLanguage.SelectedItem is not LanguageOption selected)
            return;

        ApplicationServices.ChangeLanguage(selected.Code, persist: true);
    }

    void OnColorPresetChanged(object? sender, EventArgs e)
    {
        if (_suppressEvents || _cmbColorPreset.SelectedItem is not PresetOption opt)
            return;

        Settings.FilterPresetId.Value = opt.Preset.Id;
        if (!string.Equals(opt.Preset.Id, ColorFilterPresets.CustomId, StringComparison.OrdinalIgnoreCase))
        {
            _suppressEvents = true;
            _txtHexColor.Text = opt.Preset.Hex;
            _suppressEvents = false;
        }

        UpdateSwatchAndPresetDesc();
        _controller.ApplySettingsChanged();
    }

    void OnHexColorEdited(object? sender, EventArgs e)
    {
        if (_suppressEvents)
            return;

        if (ColorFilterPresets.TryParseHexColor(_txtHexColor.Text, out Color parsed))
        {
            Settings.CustomFilterHex.Value = ColorFilterPresets.ToHex(parsed);
            Settings.FilterPresetId.Value = ColorFilterPresets.CustomId;
            SelectPresetComboById(ColorFilterPresets.CustomId);
            UpdateSwatchAndPresetDesc();
            _controller.ApplySettingsChanged();
            ClearStatusMessage();
        }
    }

    void OnPickColorClicked(object? sender, EventArgs e)
    {
        Color current = ColorFilterPresets.ResolveActiveColor(Settings.FilterPresetId.Value, _txtHexColor.Text);
        using var dlg = new ColorDialog
        {
            Color = current,
            FullOpen = true,
            AnyColor = true
        };

        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            string hex = ColorFilterPresets.ToHex(dlg.Color);
            Settings.CustomFilterHex.Value = hex;
            Settings.FilterPresetId.Value = ColorFilterPresets.CustomId;

            _suppressEvents = true;
            _txtHexColor.Text = hex;
            SelectPresetComboById(ColorFilterPresets.CustomId);
            _suppressEvents = false;

            UpdateSwatchAndPresetDesc();
            _controller.ApplySettingsChanged();
        }
    }

    void SelectPresetComboById(string presetId)
    {
        bool prev = _suppressEvents;
        _suppressEvents = true;
        try
        {
            for (int i = 0; i < _cmbColorPreset.Items.Count; i++)
            {
                if (_cmbColorPreset.Items[i] is PresetOption opt
                    && string.Equals(opt.Preset.Id, presetId, StringComparison.OrdinalIgnoreCase))
                {
                    _cmbColorPreset.SelectedIndex = i;
                    break;
                }
            }
        }
        finally
        {
            _suppressEvents = prev;
        }
    }

    void UpdateSwatchAndPresetDesc()
    {
        Color active = ColorFilterPresets.ResolveActiveColor(Settings.FilterPresetId.Value, _txtHexColor.Text);
        _pnlColorSwatch.BackColor = active;

        if (_cmbColorPreset.SelectedItem is PresetOption opt)
            _lblPresetDesc.Text = opt.Preset.GetDescription();
    }

    void ConfigureHotkeyRecorder(TextBox box, Action<HotkeyBinding> setter, Func<HotkeyBinding> getter)
    {
        ConfigureTextBoxAppearance(box);
        box.ReadOnly = true;
        box.Dock = DockStyle.Fill;
        box.TextAlign = HorizontalAlignment.Center;
        box.Cursor = Cursors.Hand;

        box.Enter += (_, _) =>
        {
            _context.SuspendHotkeys();
            box.BackColor = BgInputCapture;
            box.Text = Strings.HotkeyPressPrompt;
        };

        box.Leave += (_, _) =>
        {
            box.BackColor = BgInput;
            box.Text = getter().ToDisplayString(Strings.HotkeyUnassigned);
            CommitAndApplyHotkeysLive();
        };

        box.PreviewKeyDown += (_, e) => e.IsInputKey = true;

        box.KeyDown += (_, e) =>
        {
            e.SuppressKeyPress = true;
            e.Handled = true;

            if (e.KeyCode == Keys.Escape && !e.Control && !e.Alt && !e.Shift)
            {
                ActiveControl = _btnSaveApply;
                return;
            }

            if (e.KeyCode is Keys.Back or Keys.Delete && !e.Control && !e.Alt && !e.Shift)
            {
                setter(default);
                ActiveControl = _btnSaveApply;
                return;
            }

            if (HotkeyBinding.TryFromKeyEvent(e, out HotkeyBinding captured))
            {
                setter(captured);
                ActiveControl = _btnSaveApply;
            }
        };
    }

    void RefreshHotkeyTexts()
    {
        if (!_txtDecreaseHotkey.Focused)
            _txtDecreaseHotkey.Text = _editDecrease.ToDisplayString(Strings.HotkeyUnassigned);
        if (!_txtIncreaseHotkey.Focused)
            _txtIncreaseHotkey.Text = _editIncrease.ToDisplayString(Strings.HotkeyUnassigned);
        if (!_txtResetHotkey.Focused)
            _txtResetHotkey.Text = _editReset.ToDisplayString(Strings.HotkeyUnassigned);
    }

    void CommitAndApplyHotkeysLive()
    {
        Settings.DecreaseModifiers.Value = _editDecrease.Modifiers;
        Settings.DecreaseVirtualKey.Value = _editDecrease.VirtualKey;
        Settings.IncreaseModifiers.Value = _editIncrease.Modifiers;
        Settings.IncreaseVirtualKey.Value = _editIncrease.VirtualKey;
        Settings.ResetModifiers.Value = _editReset.Modifiers;
        Settings.ResetVirtualKey.Value = _editReset.VirtualKey;

        IReadOnlyList<string> conflicts = _context.ApplyAndRegisterHotkeys();
        ShowConflictWarningIfAny(conflicts);
    }

    bool SaveAllSettings(bool showConfirmation)
    {
        if (!TryParsePositiveScaleInt(_txtScaleLimit.Text, out int scaleLim)
            || scaleLim is < 10 or > ColorFilterPresets.MaxFineUnits)
        {
            ShowErrorStatus(string.Format(Strings.StatusInvalidNumber, Strings.LabelNegativeScaleLimit, 10, ColorFilterPresets.MaxFineUnits));
            _txtScaleLimit.Focus();
            return false;
        }

        if (!TryParsePositiveScaleInt(_txtFilterStep.Text, out int fStep)
            || fStep < 1 || fStep > scaleLim)
        {
            ShowErrorStatus(string.Format(Strings.StatusInvalidNumber, Strings.LabelFilterStep, 1, scaleLim));
            _txtFilterStep.Focus();
            return false;
        }

        if (!TryParsePositiveScaleInt(_txtWindowsStep.Text, out int wStep)
            || wStep is < 1 or > 100)
        {
            ShowErrorStatus(string.Format(Strings.StatusInvalidNumber, Strings.LabelWindowsStep, 1, 100));
            _txtWindowsStep.Focus();
            return false;
        }

        if (!TryParsePositiveScaleInt(_txtMaxOpacity.Text, out int maxOp)
            || maxOp is < 10 or > 100)
        {
            ShowErrorStatus(string.Format(Strings.StatusInvalidNumber, Strings.LabelMaxOpacity, 10, 100));
            _txtMaxOpacity.Focus();
            return false;
        }

        if (string.Equals(Settings.FilterPresetId.Value, ColorFilterPresets.CustomId, StringComparison.OrdinalIgnoreCase))
        {
            if (!ColorFilterPresets.TryParseHexColor(_txtHexColor.Text, out Color parsed))
            {
                ShowErrorStatus(Strings.StatusInvalidHex);
                _txtHexColor.Focus();
                return false;
            }
            Settings.CustomFilterHex.Value = ColorFilterPresets.ToHex(parsed);
        }

        Settings.NegativeScaleLimit.Value = scaleLim;
        Settings.FilterStep.Value = fStep;
        Settings.WindowsStep.Value = wStep;
        Settings.MaxFilterOpacityPercent.Value = maxOp;
        Settings.EnableHoldAcceleration.Value = _tglHoldAcceleration.Checked;
        Settings.UsePerceptualCurve.Value = _tglPerceptualCurve.Checked;
        Settings.InternalPanelOnly.Value = _tglInternalOnly.Checked;
        Settings.ShowOsdIndicator.Value = _tglShowOsd.Checked;
        Settings.RememberFilterOnStartup.Value = _tglRememberStartup.Checked;

        CommitAndApplyHotkeysLive();
        _controller.ApplySettingsChanged();
        Settings.SavedFilterLevel.Value = _tglRememberStartup.Checked ? _controller.FilterLevel : 0;

        OperationResult<bool> saveResult = ApplicationServices.SaveSettings();
        if (saveResult.Succeeded && showConfirmation && _context.ActiveHotkeyConflicts.Count == 0)
        {
            _lblStatus.ForeColor = Color.FromArgb(145, 220, 165);
            _lblStatus.Text = Strings.StatusSaved;
        }

        _suppressEvents = true;
        _txtScaleLimit.Text = scaleLim.ToString(CultureInfo.InvariantCulture);
        _txtFilterStep.Text = fStep.ToString(CultureInfo.InvariantCulture);
        _txtWindowsStep.Text = wStep.ToString(CultureInfo.InvariantCulture);
        _txtMaxOpacity.Text = maxOp.ToString(CultureInfo.InvariantCulture);
        _suppressEvents = false;

        Log($"Settings applied and persisted; scaleLimit={scaleLim}; filterStep={fStep}; winStep={wStep}; maxOpacity={maxOp}%", isRun: IsLogEnabled);
        return saveResult.Succeeded;
    }

    void HideToBackground()
    {
        SaveAllSettings(showConfirmation: false);
        Hide();
    }

    void ShowConflictWarningIfAny(IReadOnlyList<string> conflicts)
    {
        if (conflicts.Count > 0)
        {
            _lblStatus.ForeColor = Color.FromArgb(255, 196, 108);
            _lblStatus.Text = string.Format(Strings.HotkeyConflictWarning, string.Join(", ", conflicts));
        }
    }

    void ShowErrorStatus(string message)
    {
        _lblStatus.ForeColor = Color.FromArgb(255, 128, 138);
        _lblStatus.Text = message;
    }

    void ClearStatusMessage()
    {
        if (_context.ActiveHotkeyConflicts.Count == 0)
            _lblStatus.Text = string.Empty;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_context.IsTerminating && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideToBackground();
            return;
        }

        _controller.StateChanged -= OnControllerStateChanged;
        LocManager.LanguageChanged -= ApplyLocalization;
        base.OnFormClosing(e);
    }

    static void ConfigureGroupBox(GroupBox box)
    {
        box.Dock = DockStyle.Fill;
        box.AutoSize = true;
        box.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        box.BackColor = BgCard;
        box.ForeColor = Color.FromArgb(215, 224, 240);
        box.Margin = new Padding(0, 4, 0, 6);
        box.Padding = new Padding(6, 4, 6, 4);
    }

    static void ConfigureFieldLabel(Label lbl)
    {
        lbl.AutoSize = true;
        lbl.Anchor = AnchorStyles.Left;
        lbl.ForeColor = FgPrimary;
        lbl.Margin = new Padding(3, 6, 8, 6);
    }

    static void ConfigureSlider(TrackBar bar, int max, int smallChange, int largeChange)
    {
        bar.Minimum = 0;
        bar.Maximum = max;
        bar.TickStyle = TickStyle.None;
        bar.SmallChange = smallChange;
        bar.LargeChange = largeChange;
        bar.AutoSize = false;
        bar.Height = 28;
        bar.Dock = DockStyle.Fill;
        bar.BackColor = BgCard;
        bar.Margin = new Padding(2, 4, 8, 2);
    }

    static void ConfigureNumericBox(TextBox box)
    {
        ConfigureTextBoxAppearance(box);
        box.Dock = DockStyle.Fill;
        box.TextAlign = HorizontalAlignment.Right;
        box.Font = new Font("Consolas", 9.5f);
    }

    static void ConfigureTextBoxAppearance(TextBox box)
    {
        box.BackColor = BgInput;
        box.ForeColor = FgPrimary;
        box.BorderStyle = BorderStyle.FixedSingle;
        box.Margin = new Padding(3, 4, 6, 4);
    }

    static void ConfigureToggleSwitch(ToggleSwitch toggle)
    {
        toggle.AutoSize = true;
        toggle.ForeColor = FgPrimary;
        toggle.Margin = new Padding(4, 4, 8, 3);
    }

    static void ConfigureSecondaryButton(Button btn)
    {
        btn.AutoSize = true;
        btn.FlatStyle = FlatStyle.Flat;
        btn.FlatAppearance.BorderColor = BorderSubtle;
        btn.BackColor = Color.FromArgb(44, 48, 60);
        btn.ForeColor = FgPrimary;
        btn.Cursor = Cursors.Hand;
        btn.Margin = new Padding(4, 3, 2, 3);
        btn.Padding = new Padding(8, 3, 8, 3);
    }

    static void ConfigureAccentButton(Button btn, Color accent)
    {
        btn.AutoSize = true;
        btn.FlatStyle = FlatStyle.Flat;
        btn.FlatAppearance.BorderColor = accent;
        btn.BackColor = accent;
        btn.ForeColor = Color.White;
        btn.Font = new Font("Segoe UI Semibold", 9.25f, FontStyle.Bold);
        btn.Cursor = Cursors.Hand;
        btn.Margin = new Padding(6, 3, 0, 3);
        btn.Padding = new Padding(12, 4, 12, 4);
    }
}

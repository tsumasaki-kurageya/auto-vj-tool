using System.Drawing;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace AudioCaptureWs;

/// <summary>
/// ポート設定、起動
/// </summary>
internal sealed class MainForm : Form
{
    private const int MultiBandEnergyDisplayCount = 6;
    private static readonly Color ThemeBackground = Color.FromArgb(18, 20, 24);
    private static readonly Color ThemePanel = Color.FromArgb(28, 30, 34);
    private static readonly Color ThemePanelAlt = Color.FromArgb(24, 26, 30);
    private static readonly Color ThemeText = Color.FromArgb(230, 232, 235);
    private static readonly Color ThemeMuted = Color.FromArgb(156, 162, 170);
    private static readonly Color ThemeAccent = Color.FromArgb(94, 176, 255);
    private static readonly Color ThemeAccentDark = Color.FromArgb(68, 140, 210);
    private static readonly Color ThemeDanger = Color.FromArgb(214, 106, 106);
    private static readonly Color ThemeBorder = Color.FromArgb(48, 52, 58);
    private Label _deviceValueLabel = null!;
    private Label _captureStatusLabel = null!;
    private Label _serverStatusLabel = null!;
    private TextBox _portTextBox = null!;
    private ComboBox _renderModeComboBox = null!;
    private ComboBox _sendFpsComboBox = null!;
    private Label _volumeValueLabel = null!;
    private Label _dynamicsValueLabel = null!;
    private Label _spectralCentroidValueLabel = null!;
    private Label _spectralBandwidthValueLabel = null!;
    private Label _spectralRolloffValueLabel = null!;
    private CheckBox _zeroCrossingCheckBox = null!;
    private Label _zeroCrossingValueLabel = null!;
    private CheckBox _noiseFloorCheckBox = null!;
    private Label _noiseFloorValueLabel = null!;
    private CheckBox _energyEnvelopeCheckBox = null!;
    private Label _energyEnvelopeValueLabel = null!;
    private Label _multiBandEnergyValueLabel = null!;
    private CheckBox _spectralFlatnessCheckBox = null!;
    private Label _spectralFlatnessValueLabel = null!;
    private CheckBox _spectralFluxCheckBox = null!;
    private Label _spectralFluxValueLabel = null!;
    private CheckBox _transientCheckBox = null!;
    private Label _transientValueLabel = null!;
    private Label _bandRatioValueLabel = null!;
    private CheckBox _beatTrackingCheckBox = null!;
    private Label _beatTrackingValueLabel = null!;
    private SpectrumPanel _spectrumPanel = null!;
    private Button _applyPortButton = null!;
    private Button _toggleCaptureButton = null!;
    private Button _exitButton = null!;
    private bool _allowClose;

    /// <summary>
    /// キャプチャの開始・停止要求を通知します。
    /// </summary>
    public event EventHandler? ToggleCaptureRequested;

    /// <summary>
    /// 終了要求を通知します。
    /// </summary>
    public event EventHandler? ExitRequested;

    /// <summary>
    /// ポート適用要求を通知します。
    /// </summary>
    public event EventHandler<PortApplyRequestedEventArgs>? PortApplyRequested;

    /// <summary>
    /// 描画モード変更を通知します。
    /// </summary>
    public event EventHandler<RenderModeChangedEventArgs>? RenderModeChanged;

    /// <summary>
    /// 送信頻度変更を通知します。
    /// </summary>
    public event EventHandler<SendFpsChangedEventArgs>? SendFpsChanged;

    /// <summary>
    /// スペクトルフラットネス解析の有効/無効変更を通知します。
    /// </summary>
    public event EventHandler<SpectralFlatnessToggledEventArgs>? SpectralFlatnessToggled;

    /// <summary>
    /// スペクトルフラックス解析の有効/無効変更を通知します。
    /// </summary>
    public event EventHandler<SpectralFluxToggledEventArgs>? SpectralFluxToggled;

    /// <summary>
    /// オンセット/トランジェント解析の有効/無効変更を通知します。
    /// </summary>
    public event EventHandler<TransientToggledEventArgs>? TransientToggled;

    /// <summary>
    /// ゼロ交差率解析の有効/無効変更を通知します。
    /// </summary>
    public event EventHandler<ZeroCrossingToggledEventArgs>? ZeroCrossingToggled;

    /// <summary>
    /// ノイズフロア解析の有効/無効変更を通知します。
    /// </summary>
    public event EventHandler<NoiseFloorToggledEventArgs>? NoiseFloorToggled;

    /// <summary>
    /// 累積エネルギー/エンベロープ解析の有効/無効変更を通知します。
    /// </summary>
    public event EventHandler<EnergyEnvelopeToggledEventArgs>? EnergyEnvelopeToggled;

    /// <summary>
    /// BPM/拍位置解析の有効/無効変更を通知します。
    /// </summary>
    public event EventHandler<BeatTrackingToggledEventArgs>? BeatTrackingToggled;

    /// <summary>
    /// メインフォームを初期化します。
    /// </summary>
    public MainForm(int defaultPort, RenderMode initialRenderMode, int initialSendFps)
    {
        Text = "audio-capture-ws";
        Font = new Font("Yu Gothic UI", 9F);
        BackColor = ThemeBackground;
        ForeColor = ThemeText;
        MinimumSize = new Size(960, 520);
        StartPosition = FormStartPosition.CenterScreen;

        FormClosing += OnFormClosing;

        var table = BuildLayout(defaultPort, initialRenderMode, initialSendFps);
        Controls.Add(table);
        ClientSize = new Size(720, 430);
    }

    /// <summary>
    /// ポート入力欄の値を取得します。
    /// </summary>
    public int PortValue
    {
        get
        {
            return int.TryParse(_portTextBox.Text, out var port) ? port : -1;
        }
    }

    /// <summary>
    /// 出力デバイス名を表示します。
    /// </summary>
    public void SetOutputDeviceName(string name)
    {
        _deviceValueLabel.Text = name;
    }

    /// <summary>
    /// キャプチャ状態を更新します。
    /// </summary>
    public void SetCaptureState(bool isRunning)
    {
        _captureStatusLabel.Text = isRunning ? "稼働中" : "停止";
        _toggleCaptureButton.Text = isRunning ? "一時停止" : "再開";
    }

    /// <summary>
    /// ポート入力欄を更新します。
    /// </summary>
    public void SetPortValue(int port)
    {
        _portTextBox.Text = port.ToString();
    }

    /// <summary>
    /// 描画モードを更新します。
    /// </summary>
    public void SetRenderMode(RenderMode mode)
    {
        _renderModeComboBox.SelectedItem = mode;
    }

    /// <summary>
    /// 送信頻度を更新します。
    /// </summary>
    public void SetSendFps(int fps)
    {
        if (_sendFpsComboBox is null) return;
        var normalized = CaptureService.NormalizeSendFps(fps);
        if (_sendFpsComboBox.SelectedItem is int current && current == normalized) return;
        _sendFpsComboBox.SelectedItem = normalized;
    }

    /// <summary>
    /// スペクトラム表示を更新します。
    /// </summary>
    public void SetSpectrum(float[]? spectrum)
    {
        _spectrumPanel.SetSpectrum(spectrum);
    }

    /// <summary>
    /// 解析指標の表示を更新します。
    /// </summary>
    public void SetAnalysisMetrics(
        float volume,
        float peakRmsDiff,
        float crestFactor,
        float shortTermDynamicRange,
        float spectralCentroid,
        float spectralBandwidth,
        float spectralRolloff,
        float spectralFlatness,
        float spectralFlux,
        float transientStrength,
        float zeroCrossingRate,
        float noiseFloor,
        float energyEnvelope,
        float[] multiBandEnergies,
        float lowRatio,
        float midRatio,
        float highRatio,
        float bpm,
        float beatPhase)
    {
        _volumeValueLabel.Text = FormatValue(volume);
        _dynamicsValueLabel.Text =
            $"peak-rms: {FormatValue(peakRmsDiff)} / crest: {FormatValue(crestFactor)} / short: {FormatValue(shortTermDynamicRange)}";
        _spectralCentroidValueLabel.Text = FormatValue(spectralCentroid);
        _spectralBandwidthValueLabel.Text = FormatValue(spectralBandwidth);
        _spectralRolloffValueLabel.Text = FormatValue(spectralRolloff);
        _spectralFlatnessValueLabel.Text = _spectralFlatnessCheckBox.Checked ? FormatValue(spectralFlatness) : "off";
        _spectralFluxValueLabel.Text = _spectralFluxCheckBox.Checked ? FormatValue(spectralFlux) : "off";
        _transientValueLabel.Text = _transientCheckBox.Checked ? FormatValue(transientStrength) : "off";
        _zeroCrossingValueLabel.Text = _zeroCrossingCheckBox.Checked ? FormatValue(zeroCrossingRate) : "off";
        _noiseFloorValueLabel.Text = _noiseFloorCheckBox.Checked ? FormatValue(noiseFloor) : "off";
        _energyEnvelopeValueLabel.Text = _energyEnvelopeCheckBox.Checked ? FormatValue(energyEnvelope) : "off";
        _multiBandEnergyValueLabel.Text = FormatBandValues(multiBandEnergies);
        _bandRatioValueLabel.Text =
            $"low: {FormatValue(lowRatio)} / mid: {FormatValue(midRatio)} / high: {FormatValue(highRatio)}";
        _beatTrackingValueLabel.Text = _beatTrackingCheckBox.Checked
            ? $"bpm: {FormatBpm(bpm)} / phase: {FormatPhase(beatPhase)}"
            : "off";
    }

    /// <summary>
    /// スペクトルフラットネス解析の有効/無効を更新します。
    /// </summary>
    public void SetSpectralFlatnessEnabled(bool enabled)
    {
        if (_spectralFlatnessCheckBox.Checked == enabled) return;
        _spectralFlatnessCheckBox.Checked = enabled;
        if (!enabled)
        {
            _spectralFlatnessValueLabel.Text = "off";
        }
    }

    /// <summary>
    /// スペクトルフラックス解析の有効/無効を更新します。
    /// </summary>
    public void SetSpectralFluxEnabled(bool enabled)
    {
        if (_spectralFluxCheckBox.Checked == enabled) return;
        _spectralFluxCheckBox.Checked = enabled;
        if (!enabled)
        {
            _spectralFluxValueLabel.Text = "off";
        }
    }

    /// <summary>
    /// オンセット/トランジェント解析の有効/無効を更新します。
    /// </summary>
    public void SetTransientEnabled(bool enabled)
    {
        if (_transientCheckBox.Checked == enabled) return;
        _transientCheckBox.Checked = enabled;
        if (!enabled)
        {
            _transientValueLabel.Text = "off";
        }
    }

    /// <summary>
    /// ゼロ交差率解析の有効/無効を更新します。
    /// </summary>
    public void SetZeroCrossingRateEnabled(bool enabled)
    {
        if (_zeroCrossingCheckBox.Checked == enabled) return;
        _zeroCrossingCheckBox.Checked = enabled;
        if (!enabled)
        {
            _zeroCrossingValueLabel.Text = "off";
        }
    }

    /// <summary>
    /// ノイズフロア解析の有効/無効を更新します。
    /// </summary>
    public void SetNoiseFloorEnabled(bool enabled)
    {
        if (_noiseFloorCheckBox.Checked == enabled) return;
        _noiseFloorCheckBox.Checked = enabled;
        if (!enabled)
        {
            _noiseFloorValueLabel.Text = "off";
        }
    }

    /// <summary>
    /// 累積エネルギー/エンベロープ解析の有効/無効を更新します。
    /// </summary>
    public void SetEnergyEnvelopeEnabled(bool enabled)
    {
        if (_energyEnvelopeCheckBox.Checked == enabled) return;
        _energyEnvelopeCheckBox.Checked = enabled;
        if (!enabled)
        {
            _energyEnvelopeValueLabel.Text = "off";
        }
    }

    /// <summary>
    /// BPM/拍位置解析の有効/無効を更新します。
    /// </summary>
    public void SetBeatTrackingEnabled(bool enabled)
    {
        if (_beatTrackingCheckBox.Checked == enabled) return;
        _beatTrackingCheckBox.Checked = enabled;
        if (!enabled)
        {
            _beatTrackingValueLabel.Text = "off";
        }
    }

    /// <summary>
    /// ポート編集を有効/無効にします。
    /// </summary>
    public void SetPortEditingEnabled(bool enabled)
    {
        _portTextBox.Enabled = enabled;
        _applyPortButton.Enabled = enabled;
    }

    /// <summary>
    /// 閉じる操作を許可します。
    /// </summary>
    public void AllowClose()
    {
        _allowClose = true;
    }

    /// <summary>
    /// 画面レイアウトを構築します。
    /// </summary>
    private TableLayoutPanel BuildLayout(int defaultPort, RenderMode initialRenderMode, int initialSendFps)
    {
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10),
            ColumnCount = 2,
            RowCount = 2,
            BackColor = ThemeBackground
        };

        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30f));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70f));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // ------------------
        // 機能説明
        // ------------------
        var descriptionPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10),
            BackColor = ThemePanel,
            Margin = new Padding(0, 0, 0, 8)
        };
        var descriptionLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = ThemePanel
        };
        descriptionLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        descriptionLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var descriptionTitle = new Label
        {
            Text = "機能説明",
            AutoSize = true,
            Font = new Font(Font, FontStyle.Bold),
            ForeColor = ThemeText
        };
        var descriptionText = new Label
        {
            Text = "Windows の出力音声をループバックで取得し、WebSocket で配信します。",
            AutoSize = true,
            ForeColor = ThemeMuted,
            MaximumSize = new Size(640, 0)
        };
        descriptionLayout.Controls.Add(descriptionTitle, 0, 0);
        descriptionLayout.Controls.Add(descriptionText, 0, 1);
        descriptionPanel.Controls.Add(descriptionLayout);
        table.Controls.Add(descriptionPanel, 0, 0);
        table.SetColumnSpan(descriptionPanel, 2);

        // ------------------
        // 接続 / 制御
        // ------------------
        var controlGroup = new GroupBox
        {
            Text = "接続 / 制御",
            Dock = DockStyle.Fill,
            BackColor = ThemePanel,
            ForeColor = ThemeText,
            Padding = new Padding(8),
            Margin = new Padding(0, 0, 8, 0)
        };
        var controlTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            BackColor = ThemePanel
        };
        controlTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        controlTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        var controlRow = 0;

        Label BuildRowLabel(string text) => new()
        {
            Text = text,
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            Margin = new Padding(0, 2, 8, 2)
        };

        void AddControlRow(Control title, Control content)
        {
            controlTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            controlTable.Controls.Add(title, 0, controlRow);
            controlTable.Controls.Add(content, 1, controlRow);
            controlRow += 1;
        }

        _deviceValueLabel = new Label
        {
            Text = "取得中...",
            AutoSize = true,
            MaximumSize = new Size(280, 0),
            AutoEllipsis = true
        };
        AddControlRow(BuildRowLabel("音声出力先"), _deviceValueLabel);

        // ------------------
        // ポート
        // ------------------
        var portPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0)
        };
        _portTextBox = new TextBox { Width = 80, Text = defaultPort.ToString() };
        _applyPortButton = new Button { Text = "適用", AutoSize = true };
        StyleActionButton(_applyPortButton, ThemeAccentDark, ThemeAccentDark);
        _applyPortButton.Click += OnApplyPortClick;
        _serverStatusLabel = new Label { AutoSize = true, ForeColor = ThemeMuted, Margin = new Padding(6, 6, 0, 0) };
        portPanel.Controls.Add(_portTextBox);
        portPanel.Controls.Add(_applyPortButton);
        portPanel.Controls.Add(_serverStatusLabel);
        AddControlRow(BuildRowLabel("WebSocketポート"), portPanel);

        _renderModeComboBox = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 140,
            DataSource = Enum.GetValues<RenderMode>()
        };
        _renderModeComboBox.SelectedItem = initialRenderMode;
        _renderModeComboBox.SelectionChangeCommitted += OnRenderModeSelectionCommitted;
        AddControlRow(BuildRowLabel("描画モード"), _renderModeComboBox);

        // ------------------
        // 送信頻度
        // ------------------
        var sendFpsPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0)
        };
        _sendFpsComboBox = new ComboBox
        {
            Width = 80,
            DropDownStyle = ComboBoxStyle.DropDownList,
            DataSource = CaptureService.SendFpsOptions
        };
        _sendFpsComboBox.SelectedItem = CaptureService.NormalizeSendFps(initialSendFps);
        _sendFpsComboBox.SelectionChangeCommitted += OnSendFpsSelectionCommitted;
        var sendFpsUnit = new Label
        {
            Text = "fps",
            AutoSize = true,
            Margin = new Padding(6, 6, 0, 0)
        };
        sendFpsPanel.Controls.Add(_sendFpsComboBox);
        sendFpsPanel.Controls.Add(sendFpsUnit);
        AddControlRow(BuildRowLabel("送信頻度"), sendFpsPanel);

        _captureStatusLabel = new Label { Text = "停止", AutoSize = true };
        AddControlRow(BuildRowLabel("キャプチャ状態"), _captureStatusLabel);

        // ------------------
        // ボタン
        // ------------------
        var buttonPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0, 6, 0, 0)
        };
        _toggleCaptureButton = new Button { Text = "一時停止", AutoSize = true, Padding = new Padding(12, 4, 12, 4) };
        _exitButton = new Button { Text = "終了", AutoSize = true, Padding = new Padding(12, 4, 12, 4) };
        _toggleCaptureButton.Font = new Font(Font, FontStyle.Bold);
        StyleActionButton(_toggleCaptureButton, ThemeAccent, ThemeAccentDark);
        StyleActionButton(_exitButton, ThemeDanger, ThemeDanger);
        _toggleCaptureButton.Click += OnToggleCaptureClick;
        _exitButton.Click += OnExitClick;
        buttonPanel.Controls.Add(_toggleCaptureButton);
        buttonPanel.Controls.Add(_exitButton);
        controlTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        controlTable.Controls.Add(buttonPanel, 0, controlRow);
        controlTable.SetColumnSpan(buttonPanel, 2);

        controlGroup.Controls.Add(controlTable);

        // ------------------
        // 解析
        // ------------------
        var analysisGroup = new GroupBox
        {
            Text = "解析",
            Dock = DockStyle.Fill,
            BackColor = ThemePanel,
            ForeColor = ThemeText,
            Padding = new Padding(8),
            Margin = new Padding(8, 0, 0, 0)
        };
        var analysisTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            BackColor = ThemePanel
        };
        analysisTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        analysisTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        analysisTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        analysisTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // ------------------
        // スペクトラム
        // ------------------
        var spectrumLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 1,
            BackColor = ThemePanel
        };
        spectrumLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var levelTitle = new Label { Text = "スペクトラム", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 0, 4) };
        _spectrumPanel = new SpectrumPanel
        {
            Height = 60,
            MinimumSize = new Size(320, 60),
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 6),
            BackColor = ThemePanelAlt,
            ForeColor = ThemeAccent
        };
        spectrumLayout.Controls.Add(levelTitle, 0, 0);
        spectrumLayout.Controls.Add(_spectrumPanel, 0, 1);
        analysisTable.Controls.Add(spectrumLayout, 0, 0);
        analysisTable.SetColumnSpan(spectrumLayout, 2);

        // ------------------
        // 解析値
        // ------------------
        var metricsGroup = new GroupBox
        {
            Text = "解析値",
            Dock = DockStyle.Fill,
            BackColor = ThemePanelAlt,
            ForeColor = ThemeText,
            Padding = new Padding(8),
            Margin = new Padding(0, 0, 6, 0)
        };
        var metricsTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            BackColor = ThemePanelAlt
        };
        metricsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        metricsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        var metricsRow = 0;

        void AddMetricRow(string title, Label valueLabel)
        {
            metricsTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            metricsTable.Controls.Add(BuildRowLabel(title), 0, metricsRow);
            metricsTable.Controls.Add(valueLabel, 1, metricsRow);
            metricsRow += 1;
        }

        _volumeValueLabel = new Label { Text = "0.000", AutoSize = true };
        AddMetricRow("全体音量", _volumeValueLabel);

        _bandRatioValueLabel = new Label { Text = "low: 0.000 / mid: 0.000 / high: 0.000", AutoSize = true };
        AddMetricRow("バンド比率", _bandRatioValueLabel);

        _multiBandEnergyValueLabel = new Label
        {
            Text = "b1: 0.000 / b2: 0.000 / b3: 0.000 / b4: 0.000 / b5: 0.000 / b6: 0.000",
            AutoSize = true
        };
        AddMetricRow("複数バンドエネルギー", _multiBandEnergyValueLabel);

        _dynamicsValueLabel = new Label
        {
            Text = "peak-rms: 0.000 / crest: 0.000 / short: 0.000",
            AutoSize = true
        };
        AddMetricRow("ダイナミクス", _dynamicsValueLabel);

        _spectralCentroidValueLabel = new Label { Text = "0.000", AutoSize = true };
        AddMetricRow("スペクトル重心", _spectralCentroidValueLabel);

        _spectralBandwidthValueLabel = new Label { Text = "0.000", AutoSize = true };
        AddMetricRow("スペクトル帯域幅", _spectralBandwidthValueLabel);

        _spectralRolloffValueLabel = new Label { Text = "0.000", AutoSize = true };
        AddMetricRow("スペクトルロールオフ", _spectralRolloffValueLabel);

        metricsGroup.Controls.Add(metricsTable);

        // ------------------
        // 解析切替
        // ------------------
        var togglesGroup = new GroupBox
        {
            Text = "解析切替",
            Dock = DockStyle.Fill,
            BackColor = ThemePanelAlt,
            ForeColor = ThemeText,
            Padding = new Padding(8),
            Margin = new Padding(6, 0, 0, 0)
        };
        var togglesTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            BackColor = ThemePanelAlt
        };
        togglesTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        togglesTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        var togglesRow = 0;

        void AddToggleRow(string title, CheckBox checkBox, Label valueLabel, EventHandler handler)
        {
            var titleLabel = BuildRowLabel(title);
            checkBox.Text = "解析する";
            checkBox.AutoSize = true;
            checkBox.CheckedChanged += handler;
            valueLabel.Text = "off";
            valueLabel.AutoSize = true;
            valueLabel.Margin = new Padding(8, 4, 0, 0);
            var panel = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0)
            };
            panel.Controls.Add(checkBox);
            panel.Controls.Add(valueLabel);
            togglesTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            togglesTable.Controls.Add(titleLabel, 0, togglesRow);
            togglesTable.Controls.Add(panel, 1, togglesRow);
            togglesRow += 1;
        }

        _spectralFlatnessCheckBox = new CheckBox();
        _spectralFlatnessValueLabel = new Label { Text = "0.000", AutoSize = true };
        AddToggleRow("スペクトルフラットネス", _spectralFlatnessCheckBox, _spectralFlatnessValueLabel, OnSpectralFlatnessCheckedChanged);

        _spectralFluxCheckBox = new CheckBox();
        _spectralFluxValueLabel = new Label { Text = "0.000", AutoSize = true };
        AddToggleRow("スペクトルフラックス", _spectralFluxCheckBox, _spectralFluxValueLabel, OnSpectralFluxCheckedChanged);

        _transientCheckBox = new CheckBox();
        _transientValueLabel = new Label { Text = "0.000", AutoSize = true };
        AddToggleRow("オンセット/トランジェント", _transientCheckBox, _transientValueLabel, OnTransientCheckedChanged);

        _zeroCrossingCheckBox = new CheckBox();
        _zeroCrossingValueLabel = new Label { Text = "0.000", AutoSize = true };
        AddToggleRow("ゼロ交差率", _zeroCrossingCheckBox, _zeroCrossingValueLabel, OnZeroCrossingCheckedChanged);

        _noiseFloorCheckBox = new CheckBox();
        _noiseFloorValueLabel = new Label { Text = "0.000", AutoSize = true };
        AddToggleRow("ノイズフロア", _noiseFloorCheckBox, _noiseFloorValueLabel, OnNoiseFloorCheckedChanged);

        _energyEnvelopeCheckBox = new CheckBox();
        _energyEnvelopeValueLabel = new Label { Text = "0.000", AutoSize = true };
        AddToggleRow("累積エネルギー/エンベロープ", _energyEnvelopeCheckBox, _energyEnvelopeValueLabel, OnEnergyEnvelopeCheckedChanged);

        _beatTrackingCheckBox = new CheckBox();
        _beatTrackingValueLabel = new Label { AutoSize = true };
        AddToggleRow("BPM / 拍位置", _beatTrackingCheckBox, _beatTrackingValueLabel, OnBeatTrackingCheckedChanged);

        void UpdateBeatWrapWidth()
        {
            var columnWidths = togglesTable.GetColumnWidths();
            if (columnWidths.Length < 2)
            {
                return;
            }

            var available = columnWidths[1] - _beatTrackingCheckBox.Width - _beatTrackingValueLabel.Margin.Horizontal;
            available = Math.Max(80, available);
            _beatTrackingValueLabel.MaximumSize = new Size(available, 0);
        }

        togglesTable.Layout += (_, _) => UpdateBeatWrapWidth();
        togglesTable.SizeChanged += (_, _) => UpdateBeatWrapWidth();

        togglesGroup.Controls.Add(togglesTable);

        analysisTable.Controls.Add(metricsGroup, 0, 1);
        analysisTable.Controls.Add(togglesGroup, 1, 1);
        analysisGroup.Controls.Add(analysisTable);

        table.Controls.Add(controlGroup, 0, 1);
        table.Controls.Add(analysisGroup, 1, 1);

        return table;
    }

    /// <summary>
    /// キャプチャの切り替え操作を通知します。
    /// </summary>
    private void OnToggleCaptureClick(object? sender, EventArgs e)
    {
        ToggleCaptureRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 終了操作を通知します。
    /// </summary>
    private void OnExitClick(object? sender, EventArgs e)
    {
        ExitRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// ポート適用操作を通知します。
    /// </summary>
    private void OnApplyPortClick(object? sender, EventArgs e)
    {
        PortApplyRequested?.Invoke(this, new PortApplyRequestedEventArgs(PortValue));
    }

    /// <summary>
    /// 描画モード変更を通知します。
    /// </summary>
    private void OnRenderModeSelectionCommitted(object? sender, EventArgs e)
    {
        if (_renderModeComboBox.SelectedItem is RenderMode mode)
        {
            RenderModeChanged?.Invoke(this, new RenderModeChangedEventArgs(mode));
        }
    }

    /// <summary>
    /// 送信頻度変更を通知します。
    /// </summary>
    private void OnSendFpsSelectionCommitted(object? sender, EventArgs e)
    {
        if (_sendFpsComboBox.SelectedItem is int fps)
        {
            SendFpsChanged?.Invoke(this, new SendFpsChangedEventArgs(fps));
        }
    }

    /// <summary>
    /// スペクトルフラットネス解析の有効/無効変更を通知します。
    /// </summary>
    private void OnSpectralFlatnessCheckedChanged(object? sender, EventArgs e)
    {
        var enabled = _spectralFlatnessCheckBox.Checked;
        if (!enabled)
        {
            _spectralFlatnessValueLabel.Text = "off";
        }

        SpectralFlatnessToggled?.Invoke(this, new SpectralFlatnessToggledEventArgs(enabled));
    }

    /// <summary>
    /// スペクトルフラックス解析の有効/無効変更を通知します。
    /// </summary>
    private void OnSpectralFluxCheckedChanged(object? sender, EventArgs e)
    {
        var enabled = _spectralFluxCheckBox.Checked;
        if (!enabled)
        {
            _spectralFluxValueLabel.Text = "off";
        }

        SpectralFluxToggled?.Invoke(this, new SpectralFluxToggledEventArgs(enabled));
    }

    /// <summary>
    /// オンセット/トランジェント解析の有効/無効変更を通知します。
    /// </summary>
    private void OnTransientCheckedChanged(object? sender, EventArgs e)
    {
        var enabled = _transientCheckBox.Checked;
        if (!enabled)
        {
            _transientValueLabel.Text = "off";
        }

        TransientToggled?.Invoke(this, new TransientToggledEventArgs(enabled));
    }

    /// <summary>
    /// ゼロ交差率解析の有効/無効変更を通知します。
    /// </summary>
    private void OnZeroCrossingCheckedChanged(object? sender, EventArgs e)
    {
        var enabled = _zeroCrossingCheckBox.Checked;
        if (!enabled)
        {
            _zeroCrossingValueLabel.Text = "off";
        }

        ZeroCrossingToggled?.Invoke(this, new ZeroCrossingToggledEventArgs(enabled));
    }

    /// <summary>
    /// ノイズフロア解析の有効/無効変更を通知します。
    /// </summary>
    private void OnNoiseFloorCheckedChanged(object? sender, EventArgs e)
    {
        var enabled = _noiseFloorCheckBox.Checked;
        if (!enabled)
        {
            _noiseFloorValueLabel.Text = "off";
        }

        NoiseFloorToggled?.Invoke(this, new NoiseFloorToggledEventArgs(enabled));
    }

    /// <summary>
    /// 累積エネルギー/エンベロープ解析の有効/無効変更を通知します。
    /// </summary>
    private void OnEnergyEnvelopeCheckedChanged(object? sender, EventArgs e)
    {
        var enabled = _energyEnvelopeCheckBox.Checked;
        if (!enabled)
        {
            _energyEnvelopeValueLabel.Text = "off";
        }

        EnergyEnvelopeToggled?.Invoke(this, new EnergyEnvelopeToggledEventArgs(enabled));
    }

    /// <summary>
    /// BPM/拍位置解析の有効/無効変更を通知します。
    /// </summary>
    private void OnBeatTrackingCheckedChanged(object? sender, EventArgs e)
    {
        var enabled = _beatTrackingCheckBox.Checked;
        if (!enabled)
        {
            _beatTrackingValueLabel.Text = "off";
        }

        BeatTrackingToggled?.Invoke(this, new BeatTrackingToggledEventArgs(enabled));
    }

    /// <summary>
    /// ユーザー操作の閉じるをトレイ最小化に切り替えます。
    /// </summary>
    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_allowClose || e.CloseReason != CloseReason.UserClosing) return;

        e.Cancel = true;
        Hide();
    }

    private static string FormatValue(float value)
    {
        return value.ToString("0.000", CultureInfo.InvariantCulture);
    }

    private static string FormatBpm(float value)
    {
        return value.ToString("0.0", CultureInfo.InvariantCulture);
    }

    private static string FormatPhase(float value)
    {
        return value.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static string FormatBandValues(float[]? values)
    {
        var hasValues = values is { Length: > 0 };
        var count = hasValues ? values.Length : MultiBandEnergyDisplayCount;
        var builder = new StringBuilder();
        for (var i = 0; i < count; i += 1)
        {
            if (i > 0)
            {
                builder.Append(" / ");
            }

            builder.Append("b");
            builder.Append(i + 1);
            builder.Append(": ");
            builder.Append(FormatValue(hasValues ? values![i] : 0f));
        }

        return builder.ToString();
    }

    private static void StyleActionButton(Button button, Color backColor, Color borderColor)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.BackColor = backColor;
        button.ForeColor = ThemeText;
        button.FlatAppearance.BorderColor = borderColor;
        button.FlatAppearance.BorderSize = 1;
        button.UseVisualStyleBackColor = false;
    }
}

internal sealed class SpectrumPanel : Control
{
    private float[]? _spectrum;

    public SpectrumPanel()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = SystemColors.Window;
        ForeColor = Color.FromArgb(64, 120, 240);
    }

    public void SetSpectrum(float[]? spectrum)
    {
        _spectrum = spectrum is { Length: > 0 } ? spectrum : null;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        var rect = ClientRectangle;
        if (rect.Width <= 0 || rect.Height <= 0) return;

        var g = e.Graphics;
        g.Clear(BackColor);

        using var borderPen = new Pen(SystemColors.ControlDark);
        g.DrawRectangle(borderPen, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);

        if (_spectrum is null) return;

        var drawRect = Rectangle.Inflate(rect, -2, -2);
        if (drawRect.Width <= 0 || drawRect.Height <= 0) return;

        var maxBars = Math.Max(8, drawRect.Width / 3);
        var bars = Math.Min(_spectrum.Length, maxBars);
        var barWidth = drawRect.Width / (float)bars;
        var barGap = MathF.Min(2f, barWidth * 0.25f);

        using var barBrush = new SolidBrush(ForeColor);
        for (var i = 0; i < bars; i += 1)
        {
            var index = (int)MathF.Floor(i / (float)bars * _spectrum.Length);
            index = Math.Clamp(index, 0, _spectrum.Length - 1);
            var value = MathF.Min(1f, MathF.Max(0f, _spectrum[index]));
            var height = value * drawRect.Height;
            var x = drawRect.X + i * barWidth;
            var y = drawRect.Bottom - height;
            var width = MathF.Max(1f, barWidth - barGap);
            g.FillRectangle(barBrush, x, y, width, height);
        }
    }
}

internal sealed class PortApplyRequestedEventArgs : EventArgs
{
    /// <summary>
    /// 適用対象のポート番号です。
    /// </summary>
    public int Port { get; }

    /// <summary>
    /// ポート適用のイベント引数を生成します。
    /// </summary>
    public PortApplyRequestedEventArgs(int port)
    {
        Port = port;
    }
}

internal sealed class RenderModeChangedEventArgs : EventArgs
{
    /// <summary>
    /// 描画モードです。
    /// </summary>
    public RenderMode Mode { get; }

    /// <summary>
    /// 描画モード変更のイベント引数を生成します。
    /// </summary>
    public RenderModeChangedEventArgs(RenderMode mode)
    {
        Mode = mode;
    }
}

internal sealed class SendFpsChangedEventArgs : EventArgs
{
    /// <summary>
    /// 送信頻度（fps）です。
    /// </summary>
    public int Fps { get; }

    /// <summary>
    /// 送信頻度変更のイベント引数を生成します。
    /// </summary>
    public SendFpsChangedEventArgs(int fps)
    {
        Fps = fps;
    }
}

internal sealed class SpectralFlatnessToggledEventArgs : EventArgs
{
    /// <summary>
    /// スペクトルフラットネス解析の有効/無効です。
    /// </summary>
    public bool Enabled { get; }

    /// <summary>
    /// 有効/無効変更のイベント引数を生成します。
    /// </summary>
    public SpectralFlatnessToggledEventArgs(bool enabled)
    {
        Enabled = enabled;
    }
}

internal sealed class SpectralFluxToggledEventArgs : EventArgs
{
    /// <summary>
    /// スペクトルフラックス解析の有効/無効です。
    /// </summary>
    public bool Enabled { get; }

    /// <summary>
    /// 有効/無効変更のイベント引数を生成します。
    /// </summary>
    public SpectralFluxToggledEventArgs(bool enabled)
    {
        Enabled = enabled;
    }
}

internal sealed class TransientToggledEventArgs : EventArgs
{
    /// <summary>
    /// オンセット/トランジェント解析の有効/無効です。
    /// </summary>
    public bool Enabled { get; }

    /// <summary>
    /// 有効/無効変更のイベント引数を生成します。
    /// </summary>
    public TransientToggledEventArgs(bool enabled)
    {
        Enabled = enabled;
    }
}

internal sealed class ZeroCrossingToggledEventArgs : EventArgs
{
    /// <summary>
    /// ゼロ交差率解析の有効/無効です。
    /// </summary>
    public bool Enabled { get; }

    /// <summary>
    /// 有効/無効変更のイベント引数を生成します。
    /// </summary>
    public ZeroCrossingToggledEventArgs(bool enabled)
    {
        Enabled = enabled;
    }
}

internal sealed class NoiseFloorToggledEventArgs : EventArgs
{
    /// <summary>
    /// ノイズフロア解析の有効/無効です。
    /// </summary>
    public bool Enabled { get; }

    /// <summary>
    /// 有効/無効変更のイベント引数を生成します。
    /// </summary>
    public NoiseFloorToggledEventArgs(bool enabled)
    {
        Enabled = enabled;
    }
}

internal sealed class EnergyEnvelopeToggledEventArgs : EventArgs
{
    /// <summary>
    /// 累積エネルギー/エンベロープ解析の有効/無効です。
    /// </summary>
    public bool Enabled { get; }

    /// <summary>
    /// 有効/無効変更のイベント引数を生成します。
    /// </summary>
    public EnergyEnvelopeToggledEventArgs(bool enabled)
    {
        Enabled = enabled;
    }
}

internal sealed class BeatTrackingToggledEventArgs : EventArgs
{
    /// <summary>
    /// BPM/拍位置解析の有効/無効です。
    /// </summary>
    public bool Enabled { get; }

    /// <summary>
    /// 有効/無効変更のイベント引数を生成します。
    /// </summary>
    public BeatTrackingToggledEventArgs(bool enabled)
    {
        Enabled = enabled;
    }
}

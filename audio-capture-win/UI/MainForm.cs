using System.Drawing;
using System.Windows.Forms;

namespace AudioCaptureWs;

/// <summary>
/// ポート設定、起動
/// </summary>
internal sealed class MainForm : Form
{
    private Label _deviceValueLabel = null!;
    private Label _captureStatusLabel = null!;
    private Label _serverStatusLabel = null!;
    private TextBox _portTextBox = null!;
    private ComboBox _renderModeComboBox = null!;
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
    /// メインフォームを初期化します。
    /// </summary>
    public MainForm(int defaultPort, RenderMode initialRenderMode)
    {
        Text = "audio-capture-ws";
        MinimumSize = new Size(520, 360);
        StartPosition = FormStartPosition.CenterScreen;

        FormClosing += OnFormClosing;

        var table = BuildLayout(defaultPort, initialRenderMode);
        Controls.Add(table);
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
    /// スペクトラム表示を更新します。
    /// </summary>
    public void SetSpectrum(float[]? spectrum)
    {
        _spectrumPanel.SetSpectrum(spectrum);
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
    private TableLayoutPanel BuildLayout(int defaultPort, RenderMode initialRenderMode)
    {
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            Padding = new Padding(12),
            ColumnCount = 2,
            RowCount = 7
        };

        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (var i = 0; i < table.RowCount; i += 1)
        {
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        var descriptionTitle = new Label
        {
            Text = "機能説明",
            AutoSize = true,
            Font = new Font(Font, FontStyle.Bold)
        };
        var descriptionText = new Label
        {
            Text = "Windows の出力音声をループバックで取得し、WebSocket で配信します。",
            AutoSize = true,
            MaximumSize = new Size(360, 0)
        };
        table.Controls.Add(descriptionTitle, 0, 0);
        table.Controls.Add(descriptionText, 1, 0);

        var deviceTitle = new Label { Text = "音声出力先", AutoSize = true };
        _deviceValueLabel = new Label
        {
            Text = "取得中...",
            AutoSize = true,
            MaximumSize = new Size(360, 0),
            AutoEllipsis = true
        };
        table.Controls.Add(deviceTitle, 0, 1);
        table.Controls.Add(_deviceValueLabel, 1, 1);

        var portTitle = new Label { Text = "WebSocketポート", AutoSize = true };
        var portPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };
        _portTextBox = new TextBox { Width = 80, Text = defaultPort.ToString() };
        portPanel.Controls.Add(_portTextBox);
        portPanel.Controls.Add(_serverStatusLabel);
        table.Controls.Add(portTitle, 0, 2);
        table.Controls.Add(portPanel, 1, 2);

        var renderModeTitle = new Label { Text = "描画モード", AutoSize = true };
        _renderModeComboBox = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 120,
            DataSource = Enum.GetValues<RenderMode>()
        };
        _renderModeComboBox.SelectedItem = initialRenderMode;
        _renderModeComboBox.SelectionChangeCommitted += OnRenderModeSelectionCommitted;
        table.Controls.Add(renderModeTitle, 0, 3);
        table.Controls.Add(_renderModeComboBox, 1, 3);

        var levelTitle = new Label { Text = "スペクトラム", AutoSize = true };
        _spectrumPanel = new SpectrumPanel
        {
            Height = 70,
            MinimumSize = new Size(320, 70),
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 4)
        };
        table.Controls.Add(levelTitle, 0, 4);
        table.Controls.Add(_spectrumPanel, 1, 4);

        var statusTitle = new Label { Text = "キャプチャ状態", AutoSize = true };
        _captureStatusLabel = new Label { Text = "停止", AutoSize = true };
        table.Controls.Add(statusTitle, 0, 5);
        table.Controls.Add(_captureStatusLabel, 1, 5);

        var buttonPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };
        _toggleCaptureButton = new Button { Text = "一時停止", AutoSize = true };
        _exitButton = new Button { Text = "終了", AutoSize = true };
        _toggleCaptureButton.Click += OnToggleCaptureClick;
        _exitButton.Click += OnExitClick;
        buttonPanel.Controls.Add(_toggleCaptureButton);
        buttonPanel.Controls.Add(_exitButton);
        table.Controls.Add(buttonPanel, 0, 6);
        table.SetColumnSpan(buttonPanel, 2);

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
    /// ユーザー操作の閉じるをトレイ最小化に切り替えます。
    /// </summary>
    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_allowClose || e.CloseReason != CloseReason.UserClosing) return;

        e.Cancel = true;
        Hide();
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

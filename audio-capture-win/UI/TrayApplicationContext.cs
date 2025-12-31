using System.Drawing;
using System.Windows.Forms;

namespace AudioCaptureWs;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly CaptureService _service;
    private readonly MainForm _form;
    private readonly AppSettings _settings;
    private readonly NotifyIcon _trayIcon;
    private readonly ToolStripMenuItem _toggleCaptureMenuItem;
    private readonly System.Windows.Forms.Timer _deviceTimer;
    private readonly System.Windows.Forms.Timer _levelTimer;
    private bool _initialized;

    /// <summary>
    /// トレイ常駐のアプリケーションコンテキストを初期化します。
    /// </summary>
    public TrayApplicationContext()
    {
        _service = new CaptureService();
        _settings = SettingsStore.Load();
        var initialPort = NormalizePort(_settings.Port, CaptureService.DefaultPort);
        _settings.Render ??= new RenderSettings();
        var initialRenderMode = NormalizeRenderMode(_settings.Render.Mode);
        _settings.Render.Mode = initialRenderMode;
        var initialSendFps = CaptureService.NormalizeSendFps(_settings.SendFps);
        _settings.SendFps = initialSendFps;
        var initialSpectralFlatnessEnabled = _settings.SpectralFlatnessEnabled;
        var initialSpectralFluxEnabled = _settings.SpectralFluxEnabled;
        var initialTransientEnabled = _settings.TransientEnabled;
        var initialZeroCrossingRateEnabled = _settings.ZeroCrossingRateEnabled;
        var initialNoiseFloorEnabled = _settings.NoiseFloorEnabled;
        var initialEnergyEnvelopeEnabled = _settings.EnergyEnvelopeEnabled;
        var initialBeatTrackingEnabled = _settings.BeatTrackingEnabled;
        _form = new MainForm(initialPort, initialRenderMode, initialSendFps);
        _form.ToggleCaptureRequested += OnToggleCaptureRequested;
        _form.PortApplyRequested += OnPortApplyRequested;
        _form.RenderModeChanged += OnRenderModeChanged;
        _form.SendFpsChanged += OnSendFpsChanged;
        _form.SpectralFlatnessToggled += OnSpectralFlatnessToggled;
        _form.SpectralFluxToggled += OnSpectralFluxToggled;
        _form.TransientToggled += OnTransientToggled;
        _form.ZeroCrossingToggled += OnZeroCrossingToggled;
        _form.NoiseFloorToggled += OnNoiseFloorToggled;
        _form.EnergyEnvelopeToggled += OnEnergyEnvelopeToggled;
        _form.BeatTrackingToggled += OnBeatTrackingToggled;
        _form.ExitRequested += OnExitRequested;
        _form.Shown += OnFormShown;
        _service.SetRenderMode(initialRenderMode);
        _service.SetSendFps(initialSendFps);
        _service.SetSpectralFlatnessEnabled(initialSpectralFlatnessEnabled);
        _form.SetSpectralFlatnessEnabled(initialSpectralFlatnessEnabled);
        _service.SetSpectralFluxEnabled(initialSpectralFluxEnabled);
        _form.SetSpectralFluxEnabled(initialSpectralFluxEnabled);
        _service.SetTransientEnabled(initialTransientEnabled);
        _form.SetTransientEnabled(initialTransientEnabled);
        _service.SetZeroCrossingRateEnabled(initialZeroCrossingRateEnabled);
        _form.SetZeroCrossingRateEnabled(initialZeroCrossingRateEnabled);
        _service.SetNoiseFloorEnabled(initialNoiseFloorEnabled);
        _form.SetNoiseFloorEnabled(initialNoiseFloorEnabled);
        _service.SetEnergyEnvelopeEnabled(initialEnergyEnvelopeEnabled);
        _form.SetEnergyEnvelopeEnabled(initialEnergyEnvelopeEnabled);
        _service.SetBeatTrackingEnabled(initialBeatTrackingEnabled);
        _form.SetBeatTrackingEnabled(initialBeatTrackingEnabled);

        var openMenuItem = new ToolStripMenuItem("開く", null, OnOpenMenuItemClick);
        _toggleCaptureMenuItem = new ToolStripMenuItem("一時停止", null, OnToggleCaptureMenuItemClick);
        var exitMenuItem = new ToolStripMenuItem("終了", null, OnExitMenuItemClick);

        var menu = new ContextMenuStrip();
        menu.Items.Add(openMenuItem);
        menu.Items.Add(_toggleCaptureMenuItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitMenuItem);

        _trayIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "audio-capture-ws",
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += OnTrayIconDoubleClick;

        _deviceTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        _deviceTimer.Tick += OnDeviceTimerTick;

        _levelTimer = new System.Windows.Forms.Timer { Interval = 100 };
        _levelTimer.Tick += OnLevelTimerTick;

        ShowForm();
    }

    /// <summary>
    /// 初期化処理を開始します。
    /// </summary>
    private async void OnFormShown(object? sender, EventArgs e)
    {
        if (_initialized) return;
        _initialized = true;
        await InitializeAsync();
    }

    /// <summary>
    /// 初期状態の起動処理を行います。
    /// </summary>
    private async Task InitializeAsync()
    {
        var port = _form.PortValue;
        if (port <= 0)
        {
            port = CaptureService.DefaultPort;
            _form.SetPortValue(port);
        }

        try
        {
            await _service.StartServerAsync(port);
        }
        catch (Exception ex)
        {
            MessageBox.Show(_form, $"WebSocketサーバの起動に失敗しました。\n{ex.Message}", "起動エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        try
        {
            _service.StartCapture();
        }
        catch (Exception ex)
        {
            MessageBox.Show(_form, $"キャプチャの開始に失敗しました。\n{ex.Message}", "起動エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        UpdateServerUi();
        UpdateCaptureUi();
        UpdateDeviceName();
        _deviceTimer.Start();
        _levelTimer.Start();
    }

    /// <summary>
    /// トレイメニューからの起動要求を処理します。
    /// </summary>
    private void OnOpenMenuItemClick(object? sender, EventArgs e)
    {
        ShowForm();
    }

    /// <summary>
    /// トレイメニューからのキャプチャ切り替えを処理します。
    /// </summary>
    private void OnToggleCaptureMenuItemClick(object? sender, EventArgs e)
    {
        ToggleCapture();
    }

    /// <summary>
    /// フォームからのキャプチャ切り替え要求を処理します。
    /// </summary>
    private void OnToggleCaptureRequested(object? sender, EventArgs e)
    {
        ToggleCapture();
    }

    /// <summary>
    /// フォームからのポート適用要求を処理します。
    /// </summary>
    private async void OnPortApplyRequested(object? sender, PortApplyRequestedEventArgs e)
    {
        if (e.Port == _service.Port && _service.IsServerRunning) return;

        _form.SetPortEditingEnabled(false);
        try
        {
            await _service.RestartServerAsync(e.Port);
            _settings.Port = e.Port;
            SettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            MessageBox.Show(_form, $"WebSocketサーバの再起動に失敗しました。\n{ex.Message}", "再起動エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _form.SetPortEditingEnabled(true);
            UpdateServerUi();
        }
    }

    /// <summary>
    /// フォームからの描画モード変更要求を処理します。
    /// </summary>
    private void OnRenderModeChanged(object? sender, RenderModeChangedEventArgs e)
    {
        var mode = NormalizeRenderMode(e.Mode);
        _service.SetRenderMode(mode);
        _settings.Render.Mode = mode;
        SettingsStore.Save(_settings);
    }

    /// <summary>
    /// フォームからの送信頻度変更要求を処理します。
    /// </summary>
    private void OnSendFpsChanged(object? sender, SendFpsChangedEventArgs e)
    {
        var fps = CaptureService.NormalizeSendFps(e.Fps);
        _service.SetSendFps(fps);
        _settings.SendFps = fps;
        SettingsStore.Save(_settings);
        _form.SetSendFps(fps);
    }

    /// <summary>
    /// フォームからのスペクトルフラットネス解析切替要求を処理します。
    /// </summary>
    private void OnSpectralFlatnessToggled(object? sender, SpectralFlatnessToggledEventArgs e)
    {
        _service.SetSpectralFlatnessEnabled(e.Enabled);
        _settings.SpectralFlatnessEnabled = e.Enabled;
        SettingsStore.Save(_settings);
        _form.SetSpectralFlatnessEnabled(e.Enabled);
    }

    /// <summary>
    /// フォームからのスペクトルフラックス解析切替要求を処理します。
    /// </summary>
    private void OnSpectralFluxToggled(object? sender, SpectralFluxToggledEventArgs e)
    {
        _service.SetSpectralFluxEnabled(e.Enabled);
        _settings.SpectralFluxEnabled = e.Enabled;
        SettingsStore.Save(_settings);
        _form.SetSpectralFluxEnabled(e.Enabled);
    }

    /// <summary>
    /// フォームからのオンセット/トランジェント解析切替要求を処理します。
    /// </summary>
    private void OnTransientToggled(object? sender, TransientToggledEventArgs e)
    {
        _service.SetTransientEnabled(e.Enabled);
        _settings.TransientEnabled = e.Enabled;
        SettingsStore.Save(_settings);
        _form.SetTransientEnabled(e.Enabled);
    }

    /// <summary>
    /// フォームからのゼロ交差率解析切替要求を処理します。
    /// </summary>
    private void OnZeroCrossingToggled(object? sender, ZeroCrossingToggledEventArgs e)
    {
        _service.SetZeroCrossingRateEnabled(e.Enabled);
        _settings.ZeroCrossingRateEnabled = e.Enabled;
        SettingsStore.Save(_settings);
        _form.SetZeroCrossingRateEnabled(e.Enabled);
    }

    /// <summary>
    /// フォームからのノイズフロア解析切替要求を処理します。
    /// </summary>
    private void OnNoiseFloorToggled(object? sender, NoiseFloorToggledEventArgs e)
    {
        _service.SetNoiseFloorEnabled(e.Enabled);
        _settings.NoiseFloorEnabled = e.Enabled;
        SettingsStore.Save(_settings);
        _form.SetNoiseFloorEnabled(e.Enabled);
    }

    /// <summary>
    /// フォームからの累積エネルギー/エンベロープ解析切替要求を処理します。
    /// </summary>
    private void OnEnergyEnvelopeToggled(object? sender, EnergyEnvelopeToggledEventArgs e)
    {
        _service.SetEnergyEnvelopeEnabled(e.Enabled);
        _settings.EnergyEnvelopeEnabled = e.Enabled;
        SettingsStore.Save(_settings);
        _form.SetEnergyEnvelopeEnabled(e.Enabled);
    }

    /// <summary>
    /// フォームからのBPM/拍位置解析切替要求を処理します。
    /// </summary>
    private void OnBeatTrackingToggled(object? sender, BeatTrackingToggledEventArgs e)
    {
        _service.SetBeatTrackingEnabled(e.Enabled);
        _settings.BeatTrackingEnabled = e.Enabled;
        SettingsStore.Save(_settings);
        _form.SetBeatTrackingEnabled(e.Enabled);
    }

    /// <summary>
    /// フォームからの終了要求を処理します。
    /// </summary>
    private void OnExitRequested(object? sender, EventArgs e)
    {
        _ = ShutdownAsync();
    }

    /// <summary>
    /// トレイメニューからの終了要求を処理します。
    /// </summary>
    private void OnExitMenuItemClick(object? sender, EventArgs e)
    {
        _ = ShutdownAsync();
    }

    /// <summary>
    /// トレイアイコンのダブルクリックを処理します。
    /// </summary>
    private void OnTrayIconDoubleClick(object? sender, EventArgs e)
    {
        ShowForm();
    }

    /// <summary>
    /// 出力デバイス名の更新タイマーを処理します。
    /// </summary>
    private void OnDeviceTimerTick(object? sender, EventArgs e)
    {
        UpdateDeviceName();
    }

    /// <summary>
    /// 解析値の更新タイマーを処理します。
    /// </summary>
    private void OnLevelTimerTick(object? sender, EventArgs e)
    {
        if (!_service.IsCaptureRunning)
        {
            _form.SetSpectrum(null);
            _form.SetAnalysisMetrics(
                0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f,
                Array.Empty<float>(),
                0f, 0f, 0f, 0f, 0f);
            return;
        }

        var frame = _service.GetLatestFrame();
        _form.SetSpectrum(frame?.Spectrum);
        if (frame is null)
        {
            _form.SetAnalysisMetrics(
                0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f,
                Array.Empty<float>(),
                0f, 0f, 0f, 0f, 0f);
            return;
        }

        _form.SetAnalysisMetrics(
            frame.Volume,
            frame.PeakRmsDiff,
            frame.CrestFactor,
            frame.ShortTermDynamicRange,
            frame.SpectralCentroid,
            frame.SpectralBandwidth,
            frame.SpectralRolloff,
            frame.SpectralFlatness,
            frame.SpectralFlux,
            frame.TransientStrength,
            frame.ZeroCrossingRate,
            frame.NoiseFloor,
            frame.EnergyEnvelope,
            frame.MultiBandEnergies,
            frame.LowRatio,
            frame.MidRatio,
            frame.HighRatio,
            frame.Bpm,
            frame.BeatPhase
        );
    }

    /// <summary>
    /// フォームを表示して前面に出します。
    /// </summary>
    private void ShowForm()
    {
        if (!_form.Visible)
        {
            _form.Show();
        }

        if (_form.WindowState == FormWindowState.Minimized)
        {
            _form.WindowState = FormWindowState.Normal;
        }

        _form.Activate();
    }

    /// <summary>
    /// キャプチャの開始・停止を切り替えます。
    /// </summary>
    private void ToggleCapture()
    {
        try
        {
            if (_service.IsCaptureRunning)
            {
                _service.StopCapture();
            }
            else
            {
                _service.StartCapture();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(_form, $"キャプチャの切り替えに失敗しました。\n{ex.Message}", "操作エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        UpdateCaptureUi();
    }

    /// <summary>
    /// キャプチャ状態の表示を更新します。
    /// </summary>
    private void UpdateCaptureUi()
    {
        var isRunning = _service.IsCaptureRunning;
        _form.SetCaptureState(isRunning);
        _toggleCaptureMenuItem.Text = isRunning ? "一時停止" : "再開";
    }

    /// <summary>
    /// WebSocketサーバ状態の表示を更新します。
    /// </summary>
    private void UpdateServerUi()
    {
        _form.SetPortValue(_service.Port);
    }

    /// <summary>
    /// 出力デバイス名を更新します。
    /// </summary>
    private void UpdateDeviceName()
    {
        var name = _service.GetCurrentOutputDeviceName();
        _form.SetOutputDeviceName(name);
    }

    private static int NormalizePort(int port, int fallback)
    {
        return port is >= 1 and <= 65535 ? port : fallback;
    }

    private static RenderMode NormalizeRenderMode(RenderMode mode)
    {
        return Enum.IsDefined(typeof(RenderMode), mode) ? mode : RenderMode.Auto;
    }

    /// <summary>
    /// 終了処理を行います。
    /// </summary>
    private async Task ShutdownAsync()
    {
        _deviceTimer.Stop();
        _levelTimer.Stop();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        await _service.DisposeAsync();
        _form.AllowClose();
        _form.Close();
        ExitThread();
    }
}

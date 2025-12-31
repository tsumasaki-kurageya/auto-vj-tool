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
        _form = new MainForm(initialPort, initialRenderMode);
        _form.ToggleCaptureRequested += OnToggleCaptureRequested;
        _form.PortApplyRequested += OnPortApplyRequested;
        _form.RenderModeChanged += OnRenderModeChanged;
        _form.ExitRequested += OnExitRequested;
        _form.Shown += OnFormShown;
        _service.SetRenderMode(initialRenderMode);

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
            return;
        }

        var frame = _service.GetLatestFrame();
        _form.SetSpectrum(frame?.Spectrum);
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

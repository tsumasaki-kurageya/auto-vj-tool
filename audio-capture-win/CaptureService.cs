using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using NAudio.CoreAudioApi;

namespace AudioCaptureWs;

internal sealed class CaptureService : IAsyncDisposable
{
    public const int DefaultPort = 8787;
    public const int DefaultSendFps = 30;
    public static readonly int[] SendFpsOptions = { 10, 20, 30 };

    private readonly AudioLoopbackAnalyzer _analyzer = new();
    private readonly object _gate = new();
    private volatile int _renderMode = (int)RenderMode.Auto;
    private WebApplication? _app;
    private int _port = DefaultPort;
    private volatile int _sendFps = DefaultSendFps;
    private volatile bool _spectralFlatnessEnabled;
    private volatile bool _spectralFluxEnabled;
    private volatile bool _transientEnabled;
    private volatile bool _beatTrackingEnabled;
    private volatile bool _zeroCrossingRateEnabled;
    private volatile bool _noiseFloorEnabled;
    private volatile bool _energyEnvelopeEnabled;

    /// <summary>
    /// 現在のWebSocketポートを返します。
    /// </summary>
    public int Port => _port;

    /// <summary>
    /// 現在の送信頻度（fps）を返します。
    /// </summary>
    public int SendFps => _sendFps;

    /// <summary>
    /// WebSocketサーバが稼働中かどうかを返します。
    /// </summary>
    public bool IsServerRunning => _app is not null;

    /// <summary>
    /// ループバックキャプチャが稼働中かどうかを返します。
    /// </summary>
    public bool IsCaptureRunning => _analyzer.IsRunning;

    /// <summary>
    /// 描画モードを設定します。
    /// </summary>
    public void SetRenderMode(RenderMode mode)
    {
        _renderMode = (int)mode;
    }

    /// <summary>
    /// 送信頻度（fps）を設定します。
    /// </summary>
    public void SetSendFps(int fps)
    {
        _sendFps = NormalizeSendFps(fps);
    }

    /// <summary>
    /// スペクトルフラットネス解析の有効/無効を設定します。
    /// </summary>
    public void SetSpectralFlatnessEnabled(bool enabled)
    {
        _spectralFlatnessEnabled = enabled;
        _analyzer.SetSpectralFlatnessEnabled(enabled);
    }

    /// <summary>
    /// スペクトルフラックス解析の有効/無効を設定します。
    /// </summary>
    public void SetSpectralFluxEnabled(bool enabled)
    {
        _spectralFluxEnabled = enabled;
        _analyzer.SetSpectralFluxEnabled(enabled);
    }

    /// <summary>
    /// オンセット/トランジェント解析の有効/無効を設定します。
    /// </summary>
    public void SetTransientEnabled(bool enabled)
    {
        _transientEnabled = enabled;
        _analyzer.SetTransientEnabled(enabled);
    }

    /// <summary>
    /// ゼロ交差率解析の有効/無効を設定します。
    /// </summary>
    public void SetZeroCrossingRateEnabled(bool enabled)
    {
        _zeroCrossingRateEnabled = enabled;
        _analyzer.SetZeroCrossingRateEnabled(enabled);
    }

    /// <summary>
    /// ノイズフロア解析の有効/無効を設定します。
    /// </summary>
    public void SetNoiseFloorEnabled(bool enabled)
    {
        _noiseFloorEnabled = enabled;
        _analyzer.SetNoiseFloorEnabled(enabled);
    }

    /// <summary>
    /// 累積エネルギー/エンベロープ解析の有効/無効を設定します。
    /// </summary>
    public void SetEnergyEnvelopeEnabled(bool enabled)
    {
        _energyEnvelopeEnabled = enabled;
        _analyzer.SetEnergyEnvelopeEnabled(enabled);
    }

    /// <summary>
    /// BPM/拍位置解析の有効/無効を設定します。
    /// </summary>
    public void SetBeatTrackingEnabled(bool enabled)
    {
        _beatTrackingEnabled = enabled;
        _analyzer.SetBeatTrackingEnabled(enabled);
    }

    /// <summary>
    /// WebSocketサーバを開始します。
    /// </summary>
    public async Task StartServerAsync(int port, CancellationToken cancellationToken = default)
    {
        WebApplication app;
        lock (_gate)
        {
            if (_app is not null) return;
            _port = port;
            app = BuildApp(port);
            _app = app;
        }

        try
        {
            await app.StartAsync(cancellationToken);
        }
        catch
        {
            lock (_gate)
            {
                if (_app == app)
                {
                    _app = null;
                }
            }

            await app.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// WebSocketサーバを停止します。
    /// </summary>
    public async Task StopServerAsync(CancellationToken cancellationToken = default)
    {
        WebApplication? app;
        lock (_gate)
        {
            app = _app;
            _app = null;
        }

        if (app is null) return;

        await app.StopAsync(cancellationToken);
        await app.DisposeAsync();
    }

    /// <summary>
    /// WebSocketサーバを再起動します。
    /// </summary>
    public async Task RestartServerAsync(int port, CancellationToken cancellationToken = default)
    {
        await StopServerAsync(cancellationToken);
        await StartServerAsync(port, cancellationToken);
    }

    /// <summary>
    /// ループバック解析を開始します。
    /// </summary>
    public void StartCapture() => _analyzer.Start();

    /// <summary>
    /// ループバック解析を停止します。
    /// </summary>
    public void StopCapture() => _analyzer.Stop();

    /// <summary>
    /// 最新の解析フレームを取得します。
    /// </summary>
    public AudioFrame? GetLatestFrame() => _analyzer.GetLatestFrame();

    /// <summary>
    /// 既定の出力デバイス名を取得します。
    /// </summary>
    public string GetCurrentOutputDeviceName()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return device?.FriendlyName ?? "不明";
        }
        catch
        {
            return "不明";
        }
    }

    /// <summary>
    /// 保持しているリソースを解放します。
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await StopServerAsync();
        _analyzer.Dispose();
    }

    /// <summary>
    /// WebSocket配信用のWebアプリを構築します。
    /// </summary>
    private WebApplication BuildApp(int port)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls($"http://localhost:{port}");
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        });

        var app = builder.Build();
        app.UseWebSockets();

        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        app.Map("/", HandleWebSocketAsync);

        return app;
    }

    /// <summary>
    /// WebSocketの接続を処理します。
    /// </summary>
    private async Task HandleWebSocketAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Expected WebSocket request.");
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();

        while (socket.State == WebSocketState.Open && !context.RequestAborted.IsCancellationRequested)
        {
            var renderMode = (RenderMode)_renderMode;
            var payload = BuildPayload(_analyzer.GetLatestFrame(), renderMode);
            var json = JsonSerializer.Serialize(payload);
            var buffer = Encoding.UTF8.GetBytes(json);

            await socket.SendAsync(
                buffer,
                WebSocketMessageType.Text,
                endOfMessage: true,
                cancellationToken: context.RequestAborted
            );

            var delay = GetSendDelay(_sendFps);
            await Task.Delay(delay, context.RequestAborted);
        }
    }

    /// <summary>
    /// WebSocket送信向けのペイロードを作成します。
    /// </summary>
    private static object BuildPayload(AudioFrame? frame, RenderMode renderMode)
    {
        var render = new { mode = ToRenderModeValue(renderMode) };
        return frame is null
            ? new
            {
                low = 0f,
                mid = 0f,
                high = 0f,
                volume = 0f,
                peakRmsDiff = 0f,
                crestFactor = 0f,
                shortTermDynamicRange = 0f,
                spectralCentroid = 0f,
                spectralBandwidth = 0f,
                spectralRolloff = 0f,
                spectralFlatness = 0f,
                spectralFlux = 0f,
                transientStrength = 0f,
                zeroCrossingRate = 0f,
                noiseFloor = 0f,
                energyEnvelope = 0f,
                lowRatio = 0f,
                midRatio = 0f,
                highRatio = 0f,
                multiBandEnergies = Array.Empty<float>(),
                bpm = 0f,
                beatPhase = 0f,
                spectrum = Array.Empty<float>(),
                sampleRate = 0,
                ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                render
            }
            : new
            {
                low = frame.Low,
                mid = frame.Mid,
                high = frame.High,
                volume = frame.Volume,
                peakRmsDiff = frame.PeakRmsDiff,
                crestFactor = frame.CrestFactor,
                shortTermDynamicRange = frame.ShortTermDynamicRange,
                spectralCentroid = frame.SpectralCentroid,
                spectralBandwidth = frame.SpectralBandwidth,
                spectralRolloff = frame.SpectralRolloff,
                spectralFlatness = frame.SpectralFlatness,
                spectralFlux = frame.SpectralFlux,
                transientStrength = frame.TransientStrength,
                zeroCrossingRate = frame.ZeroCrossingRate,
                noiseFloor = frame.NoiseFloor,
                energyEnvelope = frame.EnergyEnvelope,
                lowRatio = frame.LowRatio,
                midRatio = frame.MidRatio,
                highRatio = frame.HighRatio,
                multiBandEnergies = frame.MultiBandEnergies,
                bpm = frame.Bpm,
                beatPhase = frame.BeatPhase,
                spectrum = frame.Spectrum,
                sampleRate = frame.SampleRate,
                ts = frame.CapturedAtUnixMs,
                render
            };
    }

    private static string ToRenderModeValue(RenderMode mode)
    {
        return mode == RenderMode.Manual ? "manual" : "auto";
    }

    public static int NormalizeSendFps(int fps)
    {
        var options = SendFpsOptions;
        if (options.Length == 0)
        {
            return DefaultSendFps;
        }

        var closest = options[0];
        var minDelta = Math.Abs(fps - closest);
        for (var i = 1; i < options.Length; i += 1)
        {
            var candidate = options[i];
            var delta = Math.Abs(fps - candidate);
            if (delta < minDelta)
            {
                minDelta = delta;
                closest = candidate;
            }
        }

        return closest;
    }

    private static TimeSpan GetSendDelay(int fps)
    {
        var normalized = NormalizeSendFps(fps);
        return TimeSpan.FromMilliseconds(1000d / normalized);
    }
}

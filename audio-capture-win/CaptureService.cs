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

    private readonly AudioLoopbackAnalyzer _analyzer = new();
    private readonly object _gate = new();
    private volatile int _renderMode = (int)RenderMode.Auto;
    private WebApplication? _app;
    private int _port = DefaultPort;

    /// <summary>
    /// 現在のWebSocketポートを返します。
    /// </summary>
    public int Port => _port;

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

            await Task.Delay(16, context.RequestAborted);
        }
    }

    /// <summary>
    /// WebSocket送信向けのペイロードを作成します。
    /// </summary>
    private static object BuildPayload(AudioFrame? frame, RenderMode renderMode)
    {
        var render = new { mode = ToRenderModeValue(renderMode) };
        return frame is null
            ? new { low = 0f, mid = 0f, high = 0f, spectrum = Array.Empty<float>(), sampleRate = 0, ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), render }
            : new { low = frame.Low, mid = frame.Mid, high = frame.High, spectrum = frame.Spectrum, sampleRate = frame.SampleRate, ts = frame.CapturedAtUnixMs, render };
    }

    private static string ToRenderModeValue(RenderMode mode)
    {
        return mode == RenderMode.Manual ? "manual" : "auto";
    }
}

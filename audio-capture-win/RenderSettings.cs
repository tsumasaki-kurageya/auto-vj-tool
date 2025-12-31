namespace AudioCaptureWs;

/// <summary>
/// レンダーモード
/// </summary>
internal enum RenderMode
{
    Auto,
    Manual
}

/// <summary>
/// レンダー設定
/// </summary>
internal sealed class RenderSettings
{
    public RenderMode Mode { get; set; } = RenderMode.Auto;
}

using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AudioCaptureWs;

/// <summary>
/// アプリ設定
/// </summary>
internal sealed class AppSettings
{
    public int Port { get; set; }
    public int SendFps { get; set; } = CaptureService.DefaultSendFps;
    public bool SpectralFlatnessEnabled { get; set; }
    public bool SpectralFluxEnabled { get; set; }
    public bool TransientEnabled { get; set; }
    public bool BeatTrackingEnabled { get; set; }
    public bool ZeroCrossingRateEnabled { get; set; }
    public bool NoiseFloorEnabled { get; set; }
    public bool EnergyEnvelopeEnabled { get; set; }
    public RenderSettings Render { get; set; } = new();
}

/// <summary>
/// 設定ストア（非揮発）
/// </summary>
internal static class SettingsStore
{
    private const string AppFolderName = "audio-capture-ws";
    private const string SettingsFileName = "settings.json";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// アプリ設定を呼び出します。
    /// </summary>
    /// <returns></returns>
    public static AppSettings Load()
    {
        var path = GetSettingsPath();
        if (!File.Exists(path))
        {
            return new AppSettings();
        }

        try
        {
            var json = File.ReadAllText(path);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            settings.Render ??= new RenderSettings();
            return settings;
        }
        catch (Exception ex)
        {
            System.Windows.Forms.MessageBox.Show(
                $"設定の読み込みに失敗しました。\n{ex.Message}",
                "設定エラー",
                System.Windows.Forms.MessageBoxButtons.OK,
                System.Windows.Forms.MessageBoxIcon.Error);
            return new AppSettings();
        }
    }

    /// <summary>
    /// 設定を保存します。
    /// </summary>
    /// <param name="settings">アプリ設定</param>
    public static void Save(AppSettings settings)
    {
        try
        {
            var path = GetSettingsPath();
            settings.Render ??= new RenderSettings();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            // 設定保存に失敗してもアプリは継続できるようにする。
            System.Windows.Forms.MessageBox.Show(
                $"設定の保存に失敗しました。\n{ex.Message}",
                "設定エラー",
                System.Windows.Forms.MessageBoxButtons.OK,
                System.Windows.Forms.MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// 設定ファイルのパスを取得します。
    /// </summary>
    /// <returns></returns>
    private static string GetSettingsPath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, AppFolderName, SettingsFileName);
    }
}

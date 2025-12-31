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
        catch
        {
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
        catch
        {
            // 設定保存に失敗してもアプリは継続できるようにする。
            // Todo: エラーメッセージを表示する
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

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tuxtend;

public sealed class Settings
{
    private string? _pathOverride;

    public string? MonitorDevice { get; set; }
    public int Fps { get; set; } = 60;
    public int Quality { get; set; } = 70;
    public bool DrawCursor { get; set; } = true;
    public string? LastHost { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter<AppLanguage>))]
    public AppLanguage Language { get; set; } = AppLanguage.System;

    public Settings() { }
    internal Settings(string path) => _pathOverride = path;

    private static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tuxtend", "settings.json");

    public static Settings Load()
    {
        var p = DefaultPath();
        try
        {
            if (File.Exists(p))
            {
                var loaded = JsonSerializer.Deserialize<Settings>(File.ReadAllText(p)) ?? new Settings();
                loaded._pathOverride = p;
                return loaded;
            }
        }
        catch { }
        return new Settings(p);
    }

    public void Save()
    {
        try
        {
            var p = _pathOverride ?? DefaultPath();
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllText(p, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

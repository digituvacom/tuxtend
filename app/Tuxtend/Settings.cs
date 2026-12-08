using System.Text.Json;

namespace Tuxtend;

public sealed class Settings
{
    public string? MonitorDevice { get; set; }
    public int Fps { get; set; } = 60;
    public int Quality { get; set; } = 70;
    public bool DrawCursor { get; set; } = true;
    public string? LastHost { get; set; }

    private static string PathOf() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tuxtend", "settings.json");

    public static Settings Load()
    {
        try
        {
            var p = PathOf();
            if (File.Exists(p)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(p)) ?? new();
        }
        catch { }
        return new();
    }

    public void Save()
    {
        try
        {
            var p = PathOf();
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllText(p, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

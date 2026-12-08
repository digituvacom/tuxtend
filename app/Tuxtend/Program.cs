using Avalonia;

namespace Tuxtend;

internal static class Program
{
    /// <summary>
    /// Komut satırı (isteğe bağlı, otomatik başlatma için):
    ///   Tuxtend --receive [--host 192.168.1.20] [--port 47800]
    ///   Tuxtend --send [--monitor 2]
    /// </summary>
    public static string[] Args { get; private set; } = [];

    [STAThread]
    public static void Main(string[] args)
    {
        Args = args;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    public static string? Arg(string name)
    {
        int i = Array.IndexOf(Args, name);
        return i >= 0 && i + 1 < Args.Length ? Args[i + 1] : null;
    }

    public static bool Flag(string name) => Args.Contains(name);
}

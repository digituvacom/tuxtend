namespace Tuxtend;

/// <summary>İsteğe bağlı günlük: Tuxtend --log tuxtend.log</summary>
public static class Log
{
    private static readonly string? PathOf = Program.Arg("--log");
    private static readonly object Gate = new();

    public static void Write(string msg)
    {
        if (PathOf is null) return;
        lock (Gate)
        {
            try { File.AppendAllText(PathOf, $"{DateTime.Now:HH:mm:ss.fff} {msg}{Environment.NewLine}"); } catch { }
        }
    }
}

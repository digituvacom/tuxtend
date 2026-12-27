using System.Diagnostics;

namespace Tuxtend;

/// <summary>
/// Avalonia's Linux tray uses StatusNotifierItem. There is no public API to tell whether a
/// watcher is running, so ask the session bus before enabling close-to-tray. This keeps
/// the main window reachable on desktops without a tray host.
/// </summary>
internal static class TraySupport
{
    private const string WatcherName = "org.kde.StatusNotifierWatcher";

    public static bool IsAvailable()
    {
        if (OperatingSystem.IsWindows()) return true;
        if (!OperatingSystem.IsLinux()) return false;

        foreach (var probe in Probes())
        {
            var output = Run(probe.File, probe.Args);
            if (output is null) continue;
            if (ParseNameHasOwner(output) is { } present) return present;
        }
        return false;
    }

    /// <summary>Parses the reply of org.freedesktop.DBus.NameHasOwner.</summary>
    internal static bool? ParseNameHasOwner(string output)
    {
        var hasTrue = output.Contains("true", StringComparison.OrdinalIgnoreCase);
        var hasFalse = output.Contains("false", StringComparison.OrdinalIgnoreCase);
        return (hasTrue, hasFalse) switch
        {
            (true, false) => true,
            (false, true) => false,
            _ => null,
        };
    }

    private static IEnumerable<(string File, string[] Args)> Probes()
    {
        yield return ("gdbus",
        [
            "call", "--session",
            "--dest", "org.freedesktop.DBus",
            "--object-path", "/org/freedesktop/DBus",
            "--method", "org.freedesktop.DBus.NameHasOwner",
            WatcherName,
        ]);
        yield return ("dbus-send",
        [
            "--session", "--print-reply=literal",
            "--dest=org.freedesktop.DBus", "/org/freedesktop/DBus",
            "org.freedesktop.DBus.NameHasOwner", "string:" + WatcherName,
        ]);
        yield return ("busctl",
        [
            "--user", "call", "org.freedesktop.DBus", "/org/freedesktop/DBus",
            "org.freedesktop.DBus", "NameHasOwner", "s", WatcherName,
        ]);
    }

    private static string? Run(string file, string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(file)
            {
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            foreach (var arg in args) psi.ArgumentList.Add(arg);

            using var probe = Process.Start(psi);
            if (probe is null) return null;
            var stdout = probe.StandardOutput.ReadToEndAsync();
            var stderr = probe.StandardError.ReadToEndAsync();
            if (!probe.WaitForExit(750))
            {
                try { probe.Kill(true); } catch { }
                return null;
            }
            if (probe.ExitCode != 0) return null;
            return stdout.GetAwaiter().GetResult();
        }
        catch
        {
            return null;
        }
    }
}

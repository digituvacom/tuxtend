using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace Tuxtend;

public partial class App : Application
{
    private TrayController? _tray;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = Settings.Load();
            L.SetLanguage(settings.Language);
            var window = new MainWindow(settings);
            desktop.MainWindow = window;
            desktop.Exit += (_, _) => DisposeTray();

            if (!Program.Flag("--no-tray") && (OperatingSystem.IsWindows() || OperatingSystem.IsLinux()))
            {
                try
                {
                    _tray = new TrayController(window, () => Dispatcher.UIThread.Post(() => desktop.Shutdown()));
                    window.CloseToTray = TraySupport.IsAvailable();
                }
                catch (Exception e)
                {
                    Log.Write("tray setup failed: " + e.Message);
                    DisposeTray();
                }
            }
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void DisposeTray()
    {
        _tray?.Dispose();
        _tray = null;
    }
}

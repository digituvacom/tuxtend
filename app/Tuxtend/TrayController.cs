using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;

namespace Tuxtend;

/// <summary>Owns the native tray icon, its localized menu and lifecycle.</summary>
internal sealed class TrayController : IDisposable
{
    private readonly MainWindow _window;
    private readonly NativeMenu _menu = new();
    private readonly NativeMenuItem _openItem;
    private readonly NativeMenuItem _exitItem;
    private readonly NativeMenuItem? _streamItem;
    private readonly TrayIcon _icon;
    private bool _disposed;

    public TrayController(MainWindow window, Action exit)
    {
        _window = window;

        _openItem = new NativeMenuItem();
        _openItem.Click += (_, _) => _window.ShowFromTray();
        _menu.Items.Add(_openItem);

        if (OperatingSystem.IsWindows())
        {
            _streamItem = new NativeMenuItem();
            _streamItem.Click += (_, _) => _window.ToggleSendingFromTray();
            _menu.Items.Add(_streamItem);
        }

        _menu.Items.Add(new NativeMenuItemSeparator());
        _exitItem = new NativeMenuItem();
        _exitItem.Click += (_, _) => exit();
        _menu.Items.Add(_exitItem);

        _icon = new TrayIcon
        {
            Icon = window.Icon,
            Menu = _menu,
        };
        _icon.Clicked += (_, _) => _window.ShowFromTray();

        RefreshState();

        L.Current.PropertyChanged += OnLanguageChanged;
        _window.TrayStateChanged += OnTrayStateChanged;
        _menu.NeedsUpdate += OnMenuNeedsUpdate;

        try
        {
            TrayIcon.SetIcons(Application.Current!, new TrayIcons { _icon });
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void ApplyLanguage()
    {
        _openItem.Header = L.TrayOpen;
        _exitItem.Header = L.TrayExit;
        if (_streamItem is not null) _streamItem.Header = _window.IsSending ? L.Stop : L.Start;
        _icon.ToolTipText = "Tuxtend — " + L.Tagline;
    }

    private void RefreshState()
    {
        ApplyLanguage();
        if (_streamItem is not null) _streamItem.IsEnabled = _window.CanToggleSending;
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e) => RefreshState();
    private void OnTrayStateChanged(object? sender, EventArgs e) => RefreshState();
    private void OnMenuNeedsUpdate(object? sender, EventArgs e) => RefreshState();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        L.Current.PropertyChanged -= OnLanguageChanged;
        _window.TrayStateChanged -= OnTrayStateChanged;
        _menu.NeedsUpdate -= OnMenuNeedsUpdate;

        try
        {
            if (Application.Current is { } app) TrayIcon.SetIcons(app, null);
        }
        catch { }
        _icon.Dispose();
    }
}

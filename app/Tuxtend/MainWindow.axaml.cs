using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Tuxtend.Capture;
using Tuxtend.Net;

namespace Tuxtend;

public partial class MainWindow : Window
{
    private readonly Settings _settings;
    private List<MonitorInfo> _monitors = [];
    private object? _sender;                 // SenderService (yalnızca Windows)
    private DiscoveryListener? _discovery;
    private readonly ObservableCollection<SenderInfo> _found = [];
    private readonly DispatcherTimer _pruneTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _languageUi;
    private bool _showIdle = true;
    private string? _connectedClient;

    public event EventHandler? TrayStateChanged;
    public bool CloseToTray { get; set; }
    public bool IsSending => _sender is not null;
    public bool CanToggleSending =>
        OperatingSystem.IsWindows() && (IsSending || (MonitorList.SelectedIndex >= 0 && MonitorList.SelectedIndex < _monitors.Count));

    public MainWindow() : this(Settings.Load()) { }

    internal MainWindow(Settings settings)
    {
        _settings = settings;
        DataContext = L.Current;
        InitializeComponent();

        LanguageBox.DisplayMemberBinding = new Binding(nameof(LanguageOption.Display));
        LanguageBox.SelectionChanged += OnLanguageSelectionChanged;
        RefreshLanguageChoices();
        L.Current.PropertyChanged += OnLanguageChanged;

        FpsSlider.Value = _settings.Fps;
        QualitySlider.Value = _settings.Quality;
        CursorCheck.IsChecked = _settings.DrawCursor;
        HostBox.Text = _settings.LastHost;
        FpsSlider.PropertyChanged += (_, e) => { if (e.Property.Name == "Value") UpdateSliderTexts(); };
        QualitySlider.PropertyChanged += (_, e) => { if (e.Property.Name == "Value") UpdateSliderTexts(); };
        UpdateSliderTexts();

        FoundList.ItemsSource = _found;
        FoundList.DisplayMemberBinding = new Binding(nameof(SenderInfo.Display));
        MonitorList.SelectionChanged += (_, _) => TrayStateChanged?.Invoke(this, EventArgs.Empty);
        FoundList.DoubleTapped += (_, _) => ConnectToSelected();
        FoundList.SelectionChanged += (_, _) =>
        {
            if (FoundList.SelectedItem is SenderInfo s) HostBox.Text = s.Port == Protocol.DefaultPort ? s.Host : $"{s.Host}:{s.Port}";
        };
        ConnectBtn.Click += (_, _) => ConnectToHostBox();
        HostBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) ConnectToHostBox(); };

        StartBtn.Click += (_, _) => ToggleSending();
        RefreshBtn.Click += (_, _) => LoadMonitors();
        ClearUsageBtn.Click += (_, _) => ClearUsage();

        ThisPcText.Text = string.Format(L.ThisPc, Environment.MachineName, string.Join(", ", LocalIPv4s()));

        if (OperatingSystem.IsWindows())
        {
            LoadMonitors();
            Tabs.SelectedItem = SendTab;
        }
        else
        {
            // Linux / macOS: gönderme yok
            foreach (var c in new Control[] { MonitorList, RefreshBtn, FpsSlider, QualitySlider, CursorCheck, StartBtn })
                c.IsEnabled = false;
            SendIntro.Text = L.WindowsOnly;
            UsageCard.IsVisible = false;
            SendStatus.Text = "";
            Tabs.SelectedItem = ReceiveTab;
        }

        Tabs.SelectionChanged += (_, _) => UpdateDiscovery();
        _pruneTimer.Tick += (_, _) => PruneFound();
        Opened += (_, _) =>
        {
            UpdateScreenHint();
            UpdateDiscovery();
            HandleCommandLine();
        };
        Closing += OnClosing;
    }

    // ---------------------------------------------------------------- Dil

    private sealed record LanguageOption(AppLanguage Value, string Display);

    private void RefreshLanguageChoices()
    {
        _languageUi = true;
        try
        {
            var choices = new[]
            {
                new LanguageOption(AppLanguage.System, L.LanguageSystem),
                new LanguageOption(AppLanguage.English, "English"),
                new LanguageOption(AppLanguage.Turkish, "Türkçe"),
                new LanguageOption(AppLanguage.SimplifiedChinese, "简体中文"),
            };
            LanguageBox.ItemsSource = choices;
            LanguageBox.SelectedItem = choices.First(c => c.Value == _settings.Language);
        }
        finally
        {
            _languageUi = false;
        }
    }

    private void OnLanguageSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_languageUi || LanguageBox.SelectedItem is not LanguageOption option || option.Value == _settings.Language)
            return;

        _settings.Language = option.Value;
        SaveSettings();
        L.SetLanguage(option.Value);
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        RefreshLanguageChoices();
        RefreshLocalizedUi();
    }

    private void RefreshLocalizedUi()
    {
        ThisPcText.Text = string.Format(L.ThisPc, Environment.MachineName, string.Join(", ", LocalIPv4s()));
        UpdateScreenHint();
        if (_monitors.Count > 0)
        {
            var selected = MonitorList.SelectedIndex;
            MonitorList.ItemsSource = _monitors.Select(m => m.Display).ToList();
            MonitorList.SelectedIndex = selected;
        }

        if (OperatingSystem.IsWindows())
        {
            SetSendingUi(IsSending);
            if (!IsSending && _showIdle) SendStatus.Text = L.Idle;
            ClientText.Text = IsSending
                ? (_connectedClient is null ? L.NotConnected : string.Format(L.ConnectedTo, _connectedClient))
                : "";
        }
        else
        {
            SendIntro.Text = L.WindowsOnly;
        }

        SearchText.Text = _discovery?.Error is { } err ? string.Format(L.DiscoveryBlocked, err) : L.Searching;

        if (_usageSeconds > 0)
        {
            double avg = _usageBytes * 8 / _usageSeconds / 1e6;
            UsageHourText.Text = string.Format(L.PerHour, FormatBytes((long)(avg * 1e6 / 8 * 3600)));
        }
    }

    // ---------------------------------------------------------------- Gönder

    private void UpdateSliderTexts()
    {
        FpsText.Text = $"{(int)FpsSlider.Value} fps";
        QualityText.Text = $"{(int)QualitySlider.Value}";
    }

    private void LoadMonitors()
    {
        if (!OperatingSystem.IsWindows()) return;
        try { _monitors = MonitorInfo.List(); }
        catch (Exception e) { _monitors = []; SendStatus.Text = e.Message; }
        MonitorList.ItemsSource = _monitors.Select(m => m.Display).ToList();

        int pick = _monitors.FindIndex(m => m.DeviceName == _settings.MonitorDevice);
        if (pick < 0) pick = _monitors.FindIndex(m => m.LooksVirtual);
        if (pick < 0) pick = _monitors.FindIndex(m => !m.IsPrimary);
        if (pick < 0) pick = 0;
        MonitorList.SelectedIndex = _monitors.Count > 0 ? pick : -1;
        NoVirtualPanel.IsVisible = !_monitors.Any(m => m.LooksVirtual) && _monitors.Count < 2;
        TrayStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ToggleSending()
    {
        if (!OperatingSystem.IsWindows()) return;
        if (_sender is SenderService running)
        {
            running.Dispose();
            _sender = null;
            _connectedClient = null;
            _showIdle = true;
            SetSendingUi(false);
            ConsoleLine($"{L.ConsoleStopped} · {L.ConsoleTotal} {FormatBytes(_usageBytes)}");
            UsageNowText.Text = "0 Mbit/s";
            UsageNowMBText.Text = "0 MB/s";
            SendStatus.Text = L.Idle;
            ClientText.Text = "";
            StatsText.Text = "";
            return;
        }

        int idx = MonitorList.SelectedIndex;
        if (idx < 0 || idx >= _monitors.Count) return;
        var mon = _monitors[idx];
        SaveSettings();

        var svc = new SenderService(new SenderOptions(mon, (int)FpsSlider.Value, (int)QualitySlider.Value,
            CursorCheck.IsChecked == true,
            int.TryParse(Program.Arg("--port"), out var sendPort) ? sendPort : Protocol.DefaultPort));
        svc.Status += s => { Log.Write("send: " + s); Ui(() => { SendStatus.Text = s; _showIdle = false; }); };
        svc.ClientChanged += c => { Log.Write("send client: " + (c ?? "-")); }; svc.ClientChanged += c => Ui(() =>
        {
            _connectedClient = c;
            ClientText.Text = c is null ? L.NotConnected : string.Format(L.ConnectedTo, c);
            if (c is not null) ConsoleLine(string.Format(L.ConsoleClient, c));
            else if (_hadClient) ConsoleLine(L.ConsoleNoClient);
            _hadClient = c is not null;
        });
        svc.Remote += r => Log.Write($"recv stats: {r}");
        svc.Remote += r => Ui(() => ConsoleLine(string.Format(L.ConsoleRemote, Num(r.NetFps, "0"), Num(r.ShownFps, "0"),
            Num(r.MaxGapMs, "0"), Num(r.DecodeMs, "0.0"), Num(r.PresentMs, "0.0"))));
        svc.Stats += st => Log.Write($"send stats: {st}"); svc.Stats += st => Ui(() =>
        {
            StatsText.Text = st.Fps <= 0 ? "" : string.Format(L.SendStats, st.Fps, st.Mbps, st.EncodeMs, st.SendMs);
            AddUsage(st);
        });
        svc.Failed += err => Log.Write("send failed: " + err); svc.Failed += err => Ui(() =>
        {
            _showIdle = false;
            SendStatus.Text = string.Format(L.StartFailed, err);
            if (_sender == svc && OperatingSystem.IsWindows()) { svc.Dispose(); _sender = null; SetSendingUi(false); }
        });
        try
        {
            svc.Start();
            _sender = svc;
            _showIdle = false;
            SetSendingUi(true);
            ConsoleLine($"{L.ConsoleStarted}: {mon.Display}");
        }
        catch (Exception e)
        {
            svc.Dispose();
            _showIdle = false;
            SendStatus.Text = string.Format(L.StartFailed, e.Message);
        }
    }

    internal void ToggleSendingFromTray()
    {
        if (CanToggleSending) ToggleSending();
    }

    // ---------------------------------------------------------------- Ağ kullanımı konsolu

    private bool _hadClient;
    private long _usageBytes;
    private double _usageSeconds, _usagePeak;
    private readonly Queue<string> _consoleLines = new();
    private const int ConsoleMax = 500;

    private void AddUsage(SenderStats st)
    {
        _usageBytes += st.Bytes;
        _usageSeconds += st.Seconds;
        _usagePeak = Math.Max(_usagePeak, st.Mbps);
        UsageGraphView.Push(st.Mbps);

        double avg = _usageSeconds > 0 ? _usageBytes * 8 / _usageSeconds / 1e6 : 0;
        UsageNowText.Text = $"{Num(st.Mbps, "0.0")} Mbit/s";
        UsageNowMBText.Text = $"{Num(st.Mbps / 8, "0.00")} MB/s";
        UsageTotalText.Text = FormatBytes(_usageBytes);
        UsageTimeText.Text = TimeSpan.FromSeconds(Math.Round(_usageSeconds)).ToString(@"hh\:mm\:ss");
        UsageAvgText.Text = $"{Num(avg, "0.0")} Mbit/s";
        UsageHourText.Text = string.Format(L.PerHour, FormatBytes((long)(avg * 1e6 / 8 * 3600)));
        UsagePeakText.Text = $"{Num(_usagePeak, "0.0")} Mbit/s";

        if (st.QualityChange < 0) ConsoleLine(string.Format(L.QualityDown, st.Quality));
        else if (st.QualityChange > 0) ConsoleLine(string.Format(L.QualityUp, st.Quality));
        if (st.Seconds > 0)
            ConsoleLine($"{Num(st.Mbps, "0.00"),7} Mbit/s  {Num(st.Mbps / 8, "0.00"),6} MB/s  {st.Fps,3:0} fps  {L.QShort} {st.Quality,2}   {L.ConsoleTotal} {FormatBytes(_usageBytes)}");
    }

    private void ClearUsage()
    {
        _usageBytes = 0; _usageSeconds = 0; _usagePeak = 0;
        UsageGraphView.Clear();
        _consoleLines.Clear();
        UsageConsole.Text = "";
        UsageNowText.Text = UsageAvgText.Text = UsagePeakText.Text = "0 Mbit/s";
        UsageNowMBText.Text = "0 MB/s";
        UsageTotalText.Text = "0 MB";
        UsageTimeText.Text = "00:00:00";
        UsageHourText.Text = "";
    }

    private void ConsoleLine(string text)
    {
        _consoleLines.Enqueue($"{DateTime.Now:HH:mm:ss}  {text}");
        while (_consoleLines.Count > ConsoleMax) _consoleLines.Dequeue();
        UsageConsole.Text = string.Join('\n', _consoleLines);
        UsageConsole.CaretIndex = UsageConsole.Text.Length;   // en alta kaydır
    }

    // Uygulama InvariantGlobalization ile derlenir; Türkçe arayüzde ondalık ayıracı virgül olsun.
    private static string Num(double v, string fmt)
    {
        var s = v.ToString(fmt, System.Globalization.CultureInfo.InvariantCulture);
        return L.Tr ? s.Replace('.', ',') : s;
    }

    private static string FormatBytes(long b)
    {
        if (b < 1024 * 1024) return $"{Num(b / 1024.0, "0")} KB";
        if (b < 1024L * 1024 * 1024) return $"{Num(b / 1048576.0, "0.0")} MB";
        return $"{Num(b / 1073741824.0, "0.00")} GB";
    }

    private void SetSendingUi(bool on)
    {
        StartBtn.Content = on ? L.Stop : L.Start;
        foreach (var c in new Control[] { MonitorList, RefreshBtn, FpsSlider, QualitySlider, CursorCheck })
            c.IsEnabled = !on;
        TrayStateChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---------------------------------------------------------------- Al

    private void UpdateDiscovery()
    {
        bool want = Tabs.SelectedItem == ReceiveTab;
        if (want && _discovery is null)
        {
            _discovery = new DiscoveryListener();
            if (_discovery.Error is { } err)
            {
                SearchText.Text = string.Format(L.DiscoveryBlocked, err);
            }
            _discovery.Found += info => Ui(() => AddFound(info));
            _pruneTimer.Start();
        }
        else if (!want && _discovery is not null)
        {
            _discovery.Dispose();
            _discovery = null;
            _pruneTimer.Stop();
        }
    }

    private void AddFound(SenderInfo info)
    {
        int i = _found.ToList().FindIndex(f => f.Host == info.Host && f.Port == info.Port);
        if (i >= 0) _found[i] = info;
        else
        {
            _found.Add(info);
            if (_found.Count == 1) FoundList.SelectedIndex = 0;
        }
        SearchText.IsVisible = false;
    }

    private void PruneFound()
    {
        var sel = FoundList.SelectedItem;
        foreach (var stale in _found.Where(f => DateTime.UtcNow - f.LastSeen > TimeSpan.FromSeconds(5)).ToList())
            _found.Remove(stale);
        if (sel is SenderInfo s && _found.Contains(s)) FoundList.SelectedItem = s;
        if (_found.Count == 0) SearchText.IsVisible = true;
    }

    private void ConnectToSelected()
    {
        if (FoundList.SelectedItem is SenderInfo s) OpenViewer(s.Host, s.Port);
    }

    private void ConnectToHostBox()
    {
        var text = HostBox.Text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            ConnectToSelected();
            return;
        }
        int port = Protocol.DefaultPort;
        int colon = text.LastIndexOf(':');
        if (colon > 0 && int.TryParse(text[(colon + 1)..], out var p)) { port = p; text = text[..colon]; }
        _settings.LastHost = HostBox.Text?.Trim();
        SaveSettings();
        OpenViewer(text, port);
    }

    private void OpenViewer(string host, int port)
    {
        var viewer = new ViewerWindow(host, port, fullscreen: !Program.Flag("--windowed"), screenOf: this);
        viewer.Show();
    }

    private void UpdateScreenHint()
    {
        var b = Screens.ScreenFromWindow(this)?.Bounds ?? Screens.Primary?.Bounds;
        if (b is { } r) ScreenHintText.Text = string.Format(L.ScreenHint, r.Width, r.Height);
    }

    // ---------------------------------------------------------------- Diğer

    private void HandleCommandLine()
    {
        if (Program.Flag("--receive"))
        {
            Tabs.SelectedItem = ReceiveTab;
            var host = Program.Arg("--host");
            int port = int.TryParse(Program.Arg("--port"), out var p) ? p : Protocol.DefaultPort;
            if (host != null) OpenViewer(host, port);
            else
            {
                // İlk bulunan göndericiye bağlan
                void Once(SenderInfo s)
                {
                    _discovery!.Found -= Once;
                    Ui(() => OpenViewer(s.Host, s.Port));
                }
                if (_discovery != null) _discovery.Found += Once;
            }
        }
        else if (Program.Flag("--send") && OperatingSystem.IsWindows())
        {
            if (int.TryParse(Program.Arg("--monitor"), out var n))
            {
                int i = _monitors.FindIndex(m => m.Number == n);
                if (i >= 0) MonitorList.SelectedIndex = i;
            }
            ToggleSending();
        }
    }

    private void SaveSettings()
    {
        _settings.Fps = (int)FpsSlider.Value;
        _settings.Quality = (int)QualitySlider.Value;
        _settings.DrawCursor = CursorCheck.IsChecked == true;
        if (MonitorList.SelectedIndex >= 0 && MonitorList.SelectedIndex < _monitors.Count)
            _settings.MonitorDevice = _monitors[MonitorList.SelectedIndex].DeviceName;
        _settings.Save();
    }

    public void ShowFromTray()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (CloseToTray && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        Shutdown();
    }

    private void Shutdown()
    {
        L.Current.PropertyChanged -= OnLanguageChanged;
        SaveSettings();
        (_sender as IDisposable)?.Dispose();
        _discovery?.Dispose();
    }

    private static void Ui(Action a) => Dispatcher.UIThread.Post(a);

    private static IEnumerable<string> LocalIPv4s()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType is not NetworkInterfaceType.Loopback and not NetworkInterfaceType.Tunnel)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
                .Select(a => a.Address.ToString())
                .Where(s => !s.StartsWith("169.254."))
                .Distinct()
                .Take(3);
        }
        catch { return []; }
    }
}

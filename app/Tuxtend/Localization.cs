using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Tuxtend;

public enum AppLanguage
{
    System,
    English,
    Turkish,
    SimplifiedChinese,
}

/// <summary>
/// Binds to this singleton so all visible text follows language changes without restarting.
/// </summary>
public sealed class Localization : INotifyPropertyChanged
{
    public static Localization Current { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    private string _code = DetectSystemLanguage();

    private Localization() { }

    public bool IsTurkish => _code == "tr";
    public bool IsChinese => _code == "zh";

    public void SetLanguage(AppLanguage preference)
    {
        var code = preference switch
        {
            AppLanguage.English => "en",
            AppLanguage.Turkish => "tr",
            AppLanguage.SimplifiedChinese => "zh",
            _ => DetectSystemLanguage(),
        };
        SetCode(code);
    }

    private void SetCode(string code)
    {
        if (_code == code) return;
        _code = code;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    /// <summary>
    /// Returns the supported language code for a locale name (e.g. zh_CN.UTF-8 → zh),
    /// or null when the locale is not supported.
    /// </summary>
    public static string? NormalizeLanguageTag(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var tag = value.Trim().Replace('_', '-').Split('.', 2)[0].ToLowerInvariant();
        if (tag == "tr" || tag.StartsWith("tr-", StringComparison.Ordinal)) return "tr";
        if (tag == "zh" || tag.StartsWith("zh-", StringComparison.Ordinal)) return "zh";
        if (tag == "en" || tag.StartsWith("en-", StringComparison.Ordinal)) return "en";
        return null;
    }

    // The app is built with InvariantGlobalization so it runs without libicu. Read the
    // operating system language directly instead of relying on CurrentUICulture.
    private static string DetectSystemLanguage()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var primary = GetUserDefaultUILanguage() & 0x3FF;
                return primary switch
                {
                    0x1F => "tr",   // LANG_TURKISH
                    0x04 => "zh",   // LANG_CHINESE (Simplified Chinese is used for all Chinese locales)
                    _ => "en",
                };
            }

            foreach (var name in new[] { "LANGUAGE", "LC_ALL", "LC_MESSAGES", "LANG" })
            {
                var value = Environment.GetEnvironmentVariable(name);
                if (string.IsNullOrEmpty(value)) continue;
                return NormalizeLanguageTag(value.Split(':', 2)[0]) ?? "en";
            }
        }
        catch { }
        return "en";
    }

    [DllImport("kernel32.dll")]
    private static extern ushort GetUserDefaultUILanguage();

    private string T(string tr, string en, string zh) => _code switch
    {
        "tr" => tr,
        "zh" => zh,
        _ => en,
    };

    public string Tagline => T("Linux bilgisayarınızı Windows'a ek monitör yapın",
                               "Use a Linux PC as an extra monitor for Windows",
                               "将 Linux 电脑用作 Windows 的扩展显示器");

    // Sekmeler
    public string SendTab => T("Ekranı gönder", "Send screen", "发送屏幕");
    public string ReceiveTab => T("Ek monitör ol", "Be the monitor", "用作扩展屏");

    // Gönder
    public string SendIntro => T(
        "Bu Windows bilgisayarın bir monitörünü ağdaki Linux bilgisayara yayınlar. Genelde Virtual Display Driver ile eklenen sanal monitörü seçin.",
        "Streams one monitor of this Windows PC to a Linux PC on your network. Usually pick the virtual monitor added with Virtual Display Driver.",
        "将此 Windows 电脑的一块屏幕内容发送到局域网中的 Linux 电脑。通常请选择通过 Virtual Display Driver 添加的虚拟显示器。");
    public string Monitor => T("Monitör", "Monitor", "显示器");

    // Ağ kullanımı konsolu
    public string NetUsage => T("Ağ kullanımı", "Network usage", "网络用量");
    public string NetUsageHint => T(
        "Görüntü yerel ağdan (modem / Wi-Fi) gider, internet kotanızdan düşmez.",
        "The picture travels over your local network (router / Wi-Fi); it does not use your internet quota.",
        "画面通过本地网络（路由器 / Wi-Fi）传输，不消耗互联网流量额度。");
    public string Clear => T("Temizle", "Clear", "清除");
    public string UsageNow => T("Şu an", "Now", "当前");
    public string UsageTotal => T("Toplam gönderilen", "Total sent", "已发送总量");
    public string UsageAvg => T("Ortalama", "Average", "平均");
    public string UsagePeak => T("En yüksek", "Peak", "峰值");
    public string PerHour => T("≈ {0} / saat", "≈ {0} / hour", "≈ {0} / 小时");
    public string ConsoleRemote => T("  Alıcı: {0} fps geldi, {1} fps gösterildi · en uzun bekleme {2} ms · çözme {3} ms · ekrana basma {4} ms",
                                     "  Receiver: {0} fps in, {1} fps shown · longest gap {2} ms · decode {3} ms · present {4} ms",
                                     "  接收端：收到 {0} fps，显示 {1} fps · 最长间隔 {2} ms · 解码 {3} ms · 显示 {4} ms");
    public string QShort => T("kalite", "quality", "画质");
    public string QualityDown => T("Bağlantı yetmiyor, akıcılık için kalite {0}'a düşürüldü",
                                   "Network can't keep up, quality lowered to {0} to keep it smooth",
                                   "网络带宽不足，为保证流畅，画质已降至 {0}");
    public string QualityUp => T("Bağlantı rahatladı, kalite {0}'a çıkarıldı",
                                 "Network has room again, quality raised to {0}",
                                 "网络状况改善，画质已提升至 {0}");
    public string ConsoleStarted => T("Yayın başladı", "Streaming started", "串流已开始");
    public string ConsoleStopped => T("Yayın durdu", "Streaming stopped", "串流已停止");
    public string ConsoleClient => T("Alıcı bağlandı: {0}", "Receiver connected: {0}", "接收端已连接：{0}");
    public string ConsoleNoClient => T("Alıcı ayrıldı", "Receiver left", "接收端已断开");
    public string ConsoleTotal => T("toplam", "total", "总计");
    public string Refresh => T("Yenile", "Refresh", "刷新");
    public string Primary => T("ana ekran", "primary", "主显示器");
    public string Virtual => T("sanal", "virtual", "虚拟");
    public string NoVirtual => T(
        "Sanal monitör bulunamadı. Virtual Display Driver'ı kurun, sonra Ayarlar → Ekran'da \"Bu ekranları genişlet\"i seçin.",
        "No virtual monitor found. Install Virtual Display Driver, then pick \"Extend these displays\" in Settings → Display.",
        "未找到虚拟显示器。请安装 Virtual Display Driver，然后在“设置 → 系统 → 显示”中选择“扩展这些显示器”。");
    public string GetDriver => T("Virtual Display Driver'ı indir", "Get Virtual Display Driver", "获取 Virtual Display Driver");
    public string FrameRate => T("Kare hızı", "Frame rate", "帧率");
    public string Quality => T("Görüntü kalitesi", "Image quality", "图像质量");
    public string QualityHint => T(
        "Üst sınır. Ağ yetmezse kare hızı düşmesin diye kalite kendiliğinden azalır.",
        "Upper limit. If the network can't keep up, quality drops automatically to keep the frame rate.",
        "这是画质上限。如果网络跟不上，会自动降低画质以保持帧率。");
    public string ShowCursor => T("Fare imlecini göster", "Show mouse cursor", "显示鼠标指针");
    public string Start => T("Yayını başlat", "Start streaming", "开始串流");
    public string Stop => T("Durdur", "Stop", "停止串流");
    public string Idle => T("Hazır. Yayını başlatınca Linux tarafı bu bilgisayarı kendisi bulur.",
                            "Ready. Once you start, the Linux side finds this PC by itself.",
                            "已就绪。开始串流后，Linux 端会自动发现这台电脑。");
    public string WaitingOn => T("Alıcı bekleniyor (TCP {0})...", "Waiting for a receiver (TCP {0})...", "正在等待接收端（TCP {0}）...");
    public string ConnectedTo => T("Bağlı: {0}", "Connected: {0}", "已连接：{0}");
    public string NotConnected => T("Bağlı alıcı yok", "No receiver connected", "未连接接收端");
    public string Streaming => T("Yayınlanıyor: {0}×{1} → {2}×{3}", "Streaming: {0}×{1} → {2}×{3}", "正在串流：{0}×{1} → {2}×{3}");
    public string ConnectionEnded => T("Bağlantı bitti: {0}", "Connection ended: {0}", "连接已结束：{0}");
    public string ThisPc => T("Bu PC: {0}   ·   IP: {1}", "This PC: {0}   ·   IP: {1}", "本机：{0}   ·   IP：{1}");
    public string SendStats => T("{0:0} fps  ·  {1:0.0} Mbit/s  ·  kodlama {2:0.0} ms  ·  ağ {3:0.0} ms",
                                 "{0:0} fps  ·  {1:0.0} Mbit/s  ·  encode {2:0.0} ms  ·  network {3:0.0} ms",
                                 "{0:0} fps  ·  {1:0.0} Mbit/s  ·  编码 {2:0.0} ms  ·  网络 {3:0.0} ms");
    public string WindowsOnly => T(
        "Ekran gönderme yalnızca Windows'ta çalışır. Bu bilgisayarı ek monitör yapmak için \"Ek monitör ol\" sekmesini kullanın.",
        "Sending a screen only works on Windows. Use the \"Be the monitor\" tab to turn this PC into a monitor.",
        "发送屏幕仅支持 Windows。如果想把这台电脑用作扩展显示器，请使用“用作扩展屏”选项卡。");
    public string StartFailed => T("Başlatılamadı: {0}", "Could not start: {0}", "无法启动：{0}");

    // Al
    public string ReceiveIntro => T(
        "Bu bilgisayarın ekranı, Windows'un ek monitörü olur. Windows'ta Tuxtend'de \"Yayını başlat\"a basın; bilgisayar aşağıda belirir.",
        "This PC's screen becomes an extra monitor for Windows. Press \"Start streaming\" in Tuxtend on Windows; that PC shows up below.",
        "这台电脑的屏幕将作为 Windows 的扩展显示器。请在 Windows 的 Tuxtend 中点击“开始串流”，这台电脑随后会显示在下方。");
    public string FoundPcs => T("Ağda bulunan Windows bilgisayarlar", "Windows PCs found on your network", "在网络中找到的 Windows 电脑");
    public string Searching => T("Aranıyor... Windows tarafında yayının açık olduğundan emin olun.",
                                 "Searching... make sure streaming is started on the Windows side.",
                                 "正在搜索... 请确认 Windows 端已开始串流。");
    public string OrEnterIp => T("ya da IP adresi girin", "or enter an IP address", "或输入 IP 地址");
    public string Connect => T("Bağlan", "Connect", "连接");
    public string ScreenHint => T("Bu ekran {0}×{1}. Windows'taki sanal monitörü aynı çözünürlüğe ayarlayın.",
                                  "This screen is {0}×{1}. Set the virtual monitor on Windows to the same resolution.",
                                  "此屏幕为 {0}×{1}。请将 Windows 上的虚拟显示器设置为相同分辨率。");
    public string ViewerKeys => T("Tam ekranda:  F = pencere / tam ekran   ·   Esc = kapat",
                                  "In fullscreen:  F = window / fullscreen   ·   Esc = close",
                                  "全屏时：  F = 窗口 / 全屏   ·   Esc = 关闭");
    public string DiscoveryBlocked => T("Otomatik bulma kapalı ({0}). IP adresini elle girin; Linux'ta: sudo ufw allow 47801/udp",
                                        "Auto discovery is unavailable ({0}). Enter the IP by hand; on Linux: sudo ufw allow 47801/udp",
                                        "自动发现不可用（{0}）。请手动输入 IP 地址；在 Linux 上：sudo ufw allow 47801/udp");
    public string ConnectingTo => T("Bağlanıyor: {0}:{1}", "Connecting: {0}:{1}", "正在连接：{0}:{1}");
    public string Connected => T("Bağlandı", "Connected", "已连接");
    public string Reconnecting => T("Bağlantı yok ({0}). Yeniden deneniyor...", "Not connected ({0}). Retrying...", "未连接（{0}）。正在重试...");
    public string ViewerTitle => T("Tuxtend — Windows ek monitör", "Tuxtend — Windows extra monitor", "Tuxtend — Windows 扩展显示器");

    public string Footer => T("Açık kaynak · MIT · Digituva Yazılım", "Open source · MIT · Digituva Yazılım", "开源 · MIT · Digituva Yazılım");

    // Dil seçici ve sistem tepsisi
    public string LanguageLabel => T("Dil", "Language", "语言");
    public string LanguageSystem => T("Sistem varsayılanı", "System default", "跟随系统");
    public string TrayOpen => T("Tuxtend'ı aç", "Open Tuxtend", "打开 Tuxtend");
    public string TrayExit => T("Çıkış", "Exit", "退出");
}

/// <summary>Kısayol: mevcut dile ait metinler.</summary>
public static class L
{
    public static Localization Current => Localization.Current;
    public static bool Tr => Current.IsTurkish;
    public static bool IsChinese => Current.IsChinese;
    public static void SetLanguage(AppLanguage preference) => Current.SetLanguage(preference);

    public static string Tagline => Current.Tagline;
    public static string SendTab => Current.SendTab;
    public static string ReceiveTab => Current.ReceiveTab;
    public static string SendIntro => Current.SendIntro;
    public static string Monitor => Current.Monitor;
    public static string NetUsage => Current.NetUsage;
    public static string NetUsageHint => Current.NetUsageHint;
    public static string Clear => Current.Clear;
    public static string UsageNow => Current.UsageNow;
    public static string UsageTotal => Current.UsageTotal;
    public static string UsageAvg => Current.UsageAvg;
    public static string UsagePeak => Current.UsagePeak;
    public static string PerHour => Current.PerHour;
    public static string ConsoleRemote => Current.ConsoleRemote;
    public static string QShort => Current.QShort;
    public static string QualityDown => Current.QualityDown;
    public static string QualityUp => Current.QualityUp;
    public static string ConsoleStarted => Current.ConsoleStarted;
    public static string ConsoleStopped => Current.ConsoleStopped;
    public static string ConsoleClient => Current.ConsoleClient;
    public static string ConsoleNoClient => Current.ConsoleNoClient;
    public static string ConsoleTotal => Current.ConsoleTotal;
    public static string Refresh => Current.Refresh;
    public static string Primary => Current.Primary;
    public static string Virtual => Current.Virtual;
    public static string NoVirtual => Current.NoVirtual;
    public static string GetDriver => Current.GetDriver;
    public static string FrameRate => Current.FrameRate;
    public static string Quality => Current.Quality;
    public static string QualityHint => Current.QualityHint;
    public static string ShowCursor => Current.ShowCursor;
    public static string Start => Current.Start;
    public static string Stop => Current.Stop;
    public static string Idle => Current.Idle;
    public static string WaitingOn => Current.WaitingOn;
    public static string ConnectedTo => Current.ConnectedTo;
    public static string NotConnected => Current.NotConnected;
    public static string Streaming => Current.Streaming;
    public static string ConnectionEnded => Current.ConnectionEnded;
    public static string ThisPc => Current.ThisPc;
    public static string SendStats => Current.SendStats;
    public static string WindowsOnly => Current.WindowsOnly;
    public static string StartFailed => Current.StartFailed;
    public static string ReceiveIntro => Current.ReceiveIntro;
    public static string FoundPcs => Current.FoundPcs;
    public static string Searching => Current.Searching;
    public static string OrEnterIp => Current.OrEnterIp;
    public static string Connect => Current.Connect;
    public static string ScreenHint => Current.ScreenHint;
    public static string ViewerKeys => Current.ViewerKeys;
    public static string DiscoveryBlocked => Current.DiscoveryBlocked;
    public static string ConnectingTo => Current.ConnectingTo;
    public static string Connected => Current.Connected;
    public static string Reconnecting => Current.Reconnecting;
    public static string ViewerTitle => Current.ViewerTitle;
    public static string Footer => Current.Footer;
    public static string LanguageLabel => Current.LanguageLabel;
    public static string LanguageSystem => Current.LanguageSystem;
    public static string TrayOpen => Current.TrayOpen;
    public static string TrayExit => Current.TrayExit;
}

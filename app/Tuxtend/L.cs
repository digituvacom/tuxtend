using System.Globalization;

namespace Tuxtend;

/// <summary>Arayüz metinleri: sistem dili Türkçe ise Türkçe, değilse İngilizce.</summary>
public static class L
{
    public static readonly bool Tr = DetectTurkish();

    // Uygulama InvariantGlobalization ile derlenir (Linux'ta libicu gerekmesin diye);
    // bu modda CurrentUICulture hep "invariant" olur, o yüzden dili işletim sisteminden okuyoruz.
    private static bool DetectTurkish()
    {
        try
        {
            if (OperatingSystem.IsWindows())
                return (GetUserDefaultUILanguage() & 0x3FF) == 0x1F;   // LANG_TURKISH
            foreach (var v in new[] { "LANGUAGE", "LC_ALL", "LC_MESSAGES", "LANG" })
            {
                var s = Environment.GetEnvironmentVariable(v);
                if (string.IsNullOrEmpty(s)) continue;
                return s.StartsWith("tr", StringComparison.OrdinalIgnoreCase);
            }
        }
        catch { }
        return false;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern ushort GetUserDefaultUILanguage();
    private static string T(string tr, string en) => Tr ? tr : en;

    public static string Tagline => T("Linux bilgisayarınızı Windows'a ek monitör yapın",
                                      "Use a Linux PC as an extra monitor for Windows");

    // Sekmeler
    public static string SendTab => T("Ekranı gönder", "Send screen");
    public static string ReceiveTab => T("Ek monitör ol", "Be the monitor");

    // Gönder
    public static string SendIntro => T(
        "Bu Windows bilgisayarın bir monitörünü ağdaki Linux bilgisayara yayınlar. Genelde Virtual Display Driver ile eklenen sanal monitörü seçin.",
        "Streams one monitor of this Windows PC to a Linux PC on your network. Usually pick the virtual monitor added with Virtual Display Driver.");
    public static string Monitor => T("Monitör", "Monitor");

    // Ağ kullanımı konsolu
    public static string NetUsage => T("Ağ kullanımı", "Network usage");
    public static string NetUsageHint => T(
        "Görüntü yerel ağdan (modem / Wi-Fi) gider, internet kotanızdan düşmez.",
        "The picture travels over your local network (router / Wi-Fi); it does not use your internet quota.");
    public static string Clear => T("Temizle", "Clear");
    public static string UsageNow => T("Şu an", "Now");
    public static string UsageTotal => T("Toplam gönderilen", "Total sent");
    public static string UsageAvg => T("Ortalama", "Average");
    public static string UsagePeak => T("En yüksek", "Peak");
    public static string PerHour => T("≈ {0} / saat", "≈ {0} / hour");
    public static string ConsoleRemote => T("  Alıcı: {0} fps geldi, {1} fps gösterildi · en uzun bekleme {2} ms · çözme {3} ms · ekrana basma {4} ms",
                                            "  Receiver: {0} fps in, {1} fps shown · longest gap {2} ms · decode {3} ms · present {4} ms");
    public static string QShort => T("kalite", "quality");
    public static string QualityDown => T("Bağlantı yetmiyor, akıcılık için kalite {0}'a düşürüldü",
                                          "Network can't keep up, quality lowered to {0} to keep it smooth");
    public static string QualityUp => T("Bağlantı rahatladı, kalite {0}'a çıkarıldı", "Network has room again, quality raised to {0}");
    public static string ConsoleStarted => T("Yayın başladı", "Streaming started");
    public static string ConsoleStopped => T("Yayın durdu", "Streaming stopped");
    public static string ConsoleClient => T("Alıcı bağlandı: {0}", "Receiver connected: {0}");
    public static string ConsoleNoClient => T("Alıcı ayrıldı", "Receiver left");
    public static string ConsoleTotal => T("toplam", "total");
    public static string Refresh => T("Yenile", "Refresh");
    public static string Primary => T("ana ekran", "primary");
    public static string Virtual => T("sanal", "virtual");
    public static string NoVirtual => T(
        "Sanal monitör bulunamadı. Virtual Display Driver'ı kurun, sonra Ayarlar → Ekran'da \"Bu ekranları genişlet\"i seçin.",
        "No virtual monitor found. Install Virtual Display Driver, then pick \"Extend these displays\" in Settings → Display.");
    public static string GetDriver => T("Virtual Display Driver'ı indir", "Get Virtual Display Driver");
    public static string FrameRate => T("Kare hızı", "Frame rate");
    public static string Quality => T("Görüntü kalitesi", "Image quality");
    public static string QualityHint => T("Üst sınır. Ağ yetmezse kare hızı düşmesin diye kalite kendiliğinden azalır.", "Upper limit. If the network can't keep up, quality drops automatically to keep the frame rate.");
    public static string ShowCursor => T("Fare imlecini göster", "Show mouse cursor");
    public static string Start => T("Yayını başlat", "Start streaming");
    public static string Stop => T("Durdur", "Stop");
    public static string Idle => T("Hazır. Yayını başlatınca Linux tarafı bu bilgisayarı kendisi bulur.",
                                   "Ready. Once you start, the Linux side finds this PC by itself.");
    public static string WaitingOn => T("Alıcı bekleniyor (TCP {0})...", "Waiting for a receiver (TCP {0})...");
    public static string ConnectedTo => T("Bağlı: {0}", "Connected: {0}");
    public static string NotConnected => T("Bağlı alıcı yok", "No receiver connected");
    public static string Streaming => T("Yayınlanıyor: {0}×{1} → {2}×{3}", "Streaming: {0}×{1} → {2}×{3}");
    public static string ConnectionEnded => T("Bağlantı bitti: {0}", "Connection ended: {0}");
    public static string ThisPc => T("Bu PC: {0}   ·   IP: {1}", "This PC: {0}   ·   IP: {1}");
    public static string SendStats => T("{0:0} fps  ·  {1:0.0} Mbit/s  ·  kodlama {2:0.0} ms  ·  ağ {3:0.0} ms",
                                        "{0:0} fps  ·  {1:0.0} Mbit/s  ·  encode {2:0.0} ms  ·  network {3:0.0} ms");
    public static string WindowsOnly => T(
        "Ekran gönderme yalnızca Windows'ta çalışır. Bu bilgisayarı ek monitör yapmak için \"Ek monitör ol\" sekmesini kullanın.",
        "Sending a screen only works on Windows. Use the \"Be the monitor\" tab to turn this PC into a monitor.");
    public static string StartFailed => T("Başlatılamadı: {0}", "Could not start: {0}");

    // Al
    public static string ReceiveIntro => T(
        "Bu bilgisayarın ekranı, Windows'un ek monitörü olur. Windows'ta Tuxtend'de \"Yayını başlat\"a basın; bilgisayar aşağıda belirir.",
        "This PC's screen becomes an extra monitor for Windows. Press \"Start streaming\" in Tuxtend on Windows; that PC shows up below.");
    public static string FoundPcs => T("Ağda bulunan Windows bilgisayarlar", "Windows PCs found on your network");
    public static string Searching => T("Aranıyor... Windows tarafında yayının açık olduğundan emin olun.",
                                        "Searching... make sure streaming is started on the Windows side.");
    public static string OrEnterIp => T("ya da IP adresi girin", "or enter an IP address");
    public static string Connect => T("Bağlan", "Connect");
    public static string ScreenHint => T("Bu ekran {0}×{1}. Windows'taki sanal monitörü aynı çözünürlüğe ayarlayın.",
                                         "This screen is {0}×{1}. Set the virtual monitor on Windows to the same resolution.");
    public static string ViewerKeys => T("Tam ekranda:  F = pencere / tam ekran   ·   Esc = kapat",
                                         "In fullscreen:  F = window / fullscreen   ·   Esc = close");
    public static string DiscoveryBlocked => T("Otomatik bulma kapalı ({0}). IP adresini elle girin; Linux'ta: sudo ufw allow 47801/udp",
                                               "Auto discovery is unavailable ({0}). Enter the IP by hand; on Linux: sudo ufw allow 47801/udp");
    public static string ConnectingTo => T("Bağlanıyor: {0}:{1}", "Connecting: {0}:{1}");
    public static string Connected => T("Bağlandı", "Connected");
    public static string Reconnecting => T("Bağlantı yok ({0}). Yeniden deneniyor...", "Not connected ({0}). Retrying...");
    public static string ViewerTitle => T("Tuxtend — Windows ek monitör", "Tuxtend — Windows extra monitor");

    public static string Footer => T("Açık kaynak · MIT · Digituva Yazılım", "Open source · MIT · Digituva Yazılım");
}

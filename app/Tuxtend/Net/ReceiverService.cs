using System.Diagnostics;
using System.Net.Sockets;

namespace Tuxtend.Net;

/// <summary>Çözülmüş kare (BGRA). Alıcı iki tampon arasında gidip gelir.</summary>
public sealed class DecodedFrame
{
    public int Width;
    public int Height;
    public byte[] Pixels = [];
}

/// <summary>Göndericiye bağlanır, kareleri çözer; yalnızca en son kare tutulur (gecikme birikmesin).</summary>
public sealed class ReceiverService : IDisposable
{
    private readonly string _host;
    private readonly int _port;
    private readonly Func<(int W, int H)> _screenSize;
    private readonly CancellationTokenSource _cts = new();
    private TcpClient? _client;

    private readonly object _lock = new();
    private DecodedFrame _back = new(), _ready = new();
    private bool _hasReady;

    public event Action<string>? Status;
    /// <summary>Yeni kare hazır; ağ iş parçacığından çağrılır.</summary>
    public event Action? FrameReady;
    public event Action<double>? NetFps;

    private long _lastPacketTicks;
    private int _shown;
    private double _presentMsSum;
    /// <summary>Görüntüleyici bir kareyi ekrana bastığında çağırır (tanı istatistiği).</summary>
    public void MarkShown(double presentMs)
    {
        Interlocked.Increment(ref _shown);
        lock (_lock) _presentMsSum += presentMs;
    }
    /// <summary>Göndericiden son veri (değişmeyen ekran için gelen canlılık karesi dahil) ne zaman geldi.</summary>
    public DateTime LastPacketUtc => new(Interlocked.Read(ref _lastPacketTicks), DateTimeKind.Utc);

    public ReceiverService(string host, int port, Func<(int W, int H)> screenSize)
    {
        _host = host;
        _port = port;
        _screenSize = screenSize;
    }

    public void Start() => new Thread(Loop) { IsBackground = true, Name = "receiver" }.Start();

    /// <summary>Hazır kareyi alır. Dönen nesne bir sonraki TakeFrame'e kadar geçerlidir.</summary>
    public DecodedFrame? TakeFrame(DecodedFrame? giveBack)
    {
        lock (_lock)
        {
            if (!_hasReady) return null;
            var f = _ready;
            _ready = giveBack ?? new DecodedFrame();
            _hasReady = false;
            return f;
        }
    }

    private void Loop()
    {
        var ct = _cts.Token;
        byte[] buf = new byte[1 << 20];
        while (!ct.IsCancellationRequested)
        {
            try
            {
                Status?.Invoke(string.Format(L.ConnectingTo, _host, _port));
                _client = new TcpClient();
                if (!_client.ConnectAsync(_host, _port, ct).AsTask().Wait(5000, ct))
                    throw new SocketException((int)SocketError.TimedOut);
                Protocol.Tune(_client.Client, sender: false);
                var ns = _client.GetStream();
                ns.ReadTimeout = 10_000;
                var (w, h) = _screenSize();
                ns.Write(Protocol.EncodeHello(w, h));
                Status?.Invoke(L.Connected);

                var clock = Stopwatch.StartNew();
                int frames = 0, packets = 0;
                double maxGap = 0, decMs = 0;
                var lastArrival = clock.Elapsed;
                var reporter = new StatsReporter(ns);
                while (!ct.IsCancellationRequested)
                {
                    int len = Protocol.ReadFrame(ns, ref buf, out bool striped);
                    Interlocked.Exchange(ref _lastPacketTicks, DateTime.UtcNow.Ticks);
                    var arrival = clock.Elapsed;
                    if (packets > 0) maxGap = Math.Max(maxGap, (arrival - lastArrival).TotalMilliseconds);
                    lastArrival = arrival;
                    packets++;
                    bool changed = striped ? _decoder.DecodeStrips(buf, len) : _decoder.DecodeSingle(buf.AsSpan(0, len));
                    decMs += (clock.Elapsed - arrival).TotalMilliseconds;
                    if (changed && Publish())
                    {
                        FrameReady?.Invoke();
                        frames++;
                    }
                    if (clock.Elapsed.TotalSeconds >= 1)
                    {
                        double dt = clock.Elapsed.TotalSeconds;
                        int shown = Interlocked.Exchange(ref _shown, 0);
                        double pres;
                        lock (_lock) { pres = _presentMsSum; _presentMsSum = 0; }
                        NetFps?.Invoke(frames / dt);
                        reporter.Post(new RemoteStats(frames / dt, shown / dt, maxGap,
                            decMs / Math.Max(packets, 1), pres / Math.Max(shown, 1), Environment.ProcessorCount));
                        frames = 0; packets = 0; maxGap = 0; decMs = 0;
                        clock.Restart();
                        lastArrival = clock.Elapsed;
                    }
                }
            }
            catch (Exception) when (ct.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                var msg = e is AggregateException ae ? ae.InnerException?.Message ?? e.Message : e.Message;
                Status?.Invoke(string.Format(L.Reconnecting, msg));
                NetFps?.Invoke(0);
                ct.WaitHandle.WaitOne(2000);
            }
            finally
            {
                _client?.Dispose();
                _client = null;
            }
        }
    }

    private readonly StripDecoder _decoder = new();

    /// <summary>Çözücünün tuvalini sıradaki tampona kopyalayıp UI'a hazır olarak işaretler.</summary>
    private bool Publish()
    {
        var f = _back;
        var c = _decoder.Canvas;
        if (f.Pixels.Length != c.Length) f.Pixels = new byte[c.Length];
        Buffer.BlockCopy(c, 0, f.Pixels, 0, c.Length);
        f.Width = _decoder.Width;
        f.Height = _decoder.Height;
        lock (_lock)
        {
            (_back, _ready) = (_ready, _back);
            _hasReady = true;
        }
        return true;
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _client?.Dispose(); } catch { }
    }
}

/// <summary>Alıcının ölçümleri: gelen/gösterilen kare hızı, kareler arası en uzun bekleme, çözme ve ekrana basma süresi.</summary>
public record RemoteStats(double NetFps, double ShownFps, double MaxGapMs, double DecodeMs, double PresentMs, int Cores);

/// <summary>
/// Ölçümleri ayrı bir iş parçacığında göndericiye yazar (satır başına bir JSON). Eski gönderici okumazsa
/// yalnızca bu iş parçacığı bekler; görüntü akışı etkilenmez.
/// </summary>
internal sealed class StatsReporter
{
    private readonly Stream _s;
    private RemoteStats? _next;
    private readonly SemaphoreSlim _signal = new(0);

    public StatsReporter(Stream s)
    {
        _s = s;
        new Thread(Run) { IsBackground = true, Name = "rx-stats" }.Start();
    }

    public void Post(RemoteStats st)
    {
        if (Interlocked.Exchange(ref _next, st) == null) _signal.Release();
    }

    private void Run()
    {
        try
        {
            while (true)
            {
                _signal.Wait();
                var st = Interlocked.Exchange(ref _next, null);
                if (st == null) continue;
                var line = System.Text.Json.JsonSerializer.Serialize(new
                {
                    rx = 1, fps = Math.Round(st.NetFps, 1), shown = Math.Round(st.ShownFps, 1),
                    gap = Math.Round(st.MaxGapMs), dec = Math.Round(st.DecodeMs, 1), pres = Math.Round(st.PresentMs, 1), cores = st.Cores,
                }) + "\n";
                _s.Write(System.Text.Encoding.UTF8.GetBytes(line));
            }
        }
        catch { /* bağlantı kapandı */ }
    }
}

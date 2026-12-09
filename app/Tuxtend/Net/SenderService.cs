using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using SkiaSharp;
using Tuxtend.Capture;

namespace Tuxtend.Net;

public record SenderOptions(MonitorInfo Monitor, int Fps, int Quality, bool DrawCursor, int Port = Protocol.DefaultPort);

public record SenderStats(double Fps, double Mbps, double EncodeMs, double SendMs, double AcquireMs = 0, double PrepMs = 0, long Bytes = 0, double Seconds = 0, int Quality = 0, int QualityChange = 0);

/// <summary>Windows: seçilen monitörü yakalar, JPEG'e sıkıştırır, bağlanan alıcıya yollar.</summary>
[SupportedOSPlatform("windows")]
public sealed class SenderService : IDisposable
{
    private readonly SenderOptions _o;
    private readonly CancellationTokenSource _cts = new();
    private TcpListener? _listener;
    private TcpClient? _client;
    private DiscoveryBroadcaster? _beacon;
    private DxgiCapture? _cap;

    public event Action<string>? Status;
    public event Action<string?>? ClientChanged;   // bağlı alıcının adresi, null = yok
    public event Action<SenderStats>? Stats;
    public event Action<string>? Failed;
    /// <summary>Alıcının geri bildirdiği ölçümler (yeni alıcılar gönderir).</summary>
    public event Action<RemoteStats>? Remote;

    public SenderService(SenderOptions o) => _o = o;

    [System.Runtime.InteropServices.DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
    [System.Runtime.InteropServices.DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);
    private bool _timerRaised;

    public void Start()
    {
        // Windows varsayılan zamanlayıcı çözünürlüğü ~15.6 ms; 60 fps için kısa beklemeler 1 ms hassasiyet ister
        _timerRaised = timeBeginPeriod(1) == 0;
        _cap = new DxgiCapture(_o.Monitor);
        _listener = new TcpListener(IPAddress.Any, _o.Port);
        _listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        _listener.Start(1);
        if (!Program.Flag("--no-discovery")) _beacon = new DiscoveryBroadcaster(_o.Port);
        new Thread(AcceptLoop) { IsBackground = true, Name = "sender" }.Start();
    }

    private void AcceptLoop()
    {
        var ct = _cts.Token;
        while (!ct.IsCancellationRequested)
        {
            Status?.Invoke(string.Format(L.WaitingOn, _o.Port));
            ClientChanged?.Invoke(null);
            try
            {
                _client = _listener!.AcceptTcpClient();
            }
            catch (Exception) when (ct.IsCancellationRequested) { return; }
            catch (SocketException e) { Failed?.Invoke(e.Message); return; }

            var who = (_client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "?";
            ClientChanged?.Invoke(who);
            try
            {
                Stream(_client, ct);
            }
            catch (Exception e) when (e is IOException or SocketException or InvalidDataException or ObjectDisposedException)
            {
                if (!ct.IsCancellationRequested) Status?.Invoke(string.Format(L.ConnectionEnded, e.Message));
            }
            catch (Exception e)
            {
                Failed?.Invoke(e.Message);
                return;
            }
            finally
            {
                _client.Dispose();
                _client = null;
            }
        }
    }

    /// <summary>
    /// İki aşamalı boru hattı: bu iş parçacığı kareyi yakalar ve hazırlar (imleç, ölçekleme),
    /// kodlayıcı iş parçacığı bir önceki kareyi JPEG'e çevirip gönderir. İki tampon dönüşümlü kullanılır.
    /// </summary>
    private unsafe void Stream(TcpClient client, CancellationToken outerCt)
    {
        Protocol.Tune(client.Client, sender: true);
        var ns = client.GetStream();
        ns.ReadTimeout = 10_000;
        var hello = Protocol.ReadHello(ns);
        ns.ReadTimeout = Timeout.Infinite;
        new Thread(() => ReadRemoteStats(ns)) { IsBackground = true, Name = "rx-stats-in" }.Start();

        var cap = _cap!;
        while (!cap.HasFrame && !outerCt.IsCancellationRequested) cap.Acquire(200);

        double scale = 1.0;
        if (hello.W > 0 && hello.H > 0)
            scale = Math.Min(1.0, Math.Min((double)hello.W / cap.Width, (double)hello.H / cap.Height));
        Status?.Invoke(string.Format(L.Streaming, cap.Width, cap.Height,
            (int)(cap.Width * scale), (int)(cap.Height * scale)));

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(outerCt);
        var ct = linked.Token;
        var interval = TimeSpan.FromSeconds(1.0 / Math.Clamp(_o.Fps, 1, 240));
        var keepAlive = TimeSpan.FromSeconds(1);
        var clock = Stopwatch.StartNew();
        bool testPattern = Program.Flag("--test-pattern");   // tanı: tam hareket yük testi

        // Hazırlanan kareler (çıktı boyutunda, sabitlenmiş bellek)
        byte[][] slots = [[], []];
        int slotW = 0, slotH = 0, next = 0;
        int pending = -1;
        bool pendingKeep = false;
        var ready = new SemaphoreSlim(0);
        var idle = new ManualResetEventSlim(true);
        Exception? encoderError = null;

        double acqMs = 0, prepMs = 0;
        // Son gerçek gönderim (kodlayıcı yazar). Canlılık karesi buna göre: hazırlanan ama değişiklik
        // olmadığı için gönderilmeyen kareler (ör. imleç başka monitördeyken) zamanlayıcıyı sıfırlamasın.
        long lastSentTicks = 0;
        var encoder = new Thread(() => EncodeLoop()) { IsBackground = true, Name = "encoder" };

        void EncodeLoop()
        {
            var header = new byte[8];
            var jpegOpts = new SKJpegEncoderOptions(Math.Clamp(_o.Quality, 1, 100),
                SKJpegEncoderDownsample.Downsample420, SKJpegEncoderAlphaOption.Ignore);
            // Yeni alıcı: şeritli paralel kodlama; eski (Python) alıcı: tek JPEG
            using var strips = hello.V >= FrameCodec.Version ? new StripEncoder(_o.Quality) : null;
            int frames = 0;
            long bytes = 0;
            // Otomatik kalite: ağ yazması kare süresinin belirgin bir kısmını bekletiyorsa bağlantı
            // yetmiyor demektir; kare hızını korumak için kaliteyi düşür, bağlantı rahatlayınca geri çık.
            double frameMs = interval.TotalMilliseconds;
            int maxQ = Math.Clamp(_o.Quality, 1, 100), minQ = Math.Min(maxQ, 30), goodSecs = 0;
            double encMs = 0, sendMs = 0;
            var statStart = clock.Elapsed;
            try
            {
                while (true)
                {
                    ready.Wait(ct);
                    var buf = slots[pending];
                    int w = slotW, h = slotH;
                    var t0 = clock.Elapsed;
                    bool sent = false;
                    fixed (byte* p = buf)
                    {
                        if (strips != null)
                        {
                            var packet = strips.Encode(p, w, h, pendingKeep, out _);
                            var t1 = clock.Elapsed;
                            if (!packet.IsEmpty)
                            {
                                ns.Write(packet.Span);
                                bytes += packet.Length;
                                sent = true;
                            }
                            encMs += (t1 - t0).TotalMilliseconds;
                            sendMs += (clock.Elapsed - t1).TotalMilliseconds;
                        }
                        else
                        {
                            using var pm = new SKPixmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque), (nint)p, w * 4);
                            using var data = pm.Encode(jpegOpts);
                            var t1 = clock.Elapsed;
                            if (data != null)
                            {
                                var span = data.AsSpan();
                                Protocol.WriteHeader(header, span.Length);
                                ns.Write(header);
                                ns.Write(span);
                                bytes += span.Length + 8;
                                sent = true;
                            }
                            encMs += (t1 - t0).TotalMilliseconds;
                            sendMs += (clock.Elapsed - t1).TotalMilliseconds;
                        }
                    }
                    if (sent)
                    {
                        frames++;
                        Interlocked.Exchange(ref lastSentTicks, clock.Elapsed.Ticks);
                    }
                    idle.Set();

                    var now = clock.Elapsed;
                    if (now - statStart >= TimeSpan.FromSeconds(1))
                    {
                        double dt = (now - statStart).TotalSeconds;
                        int n = Math.Max(frames, 1);
                        int change = 0;
                        if (strips != null && frames >= 5)
                        {
                            double perFrame = sendMs / n;
                            if (perFrame > frameMs * 0.35 && strips.Quality > minQ)
                            {
                                change = -Math.Min(10, strips.Quality - minQ);
                                goodSecs = 0;
                            }
                            else if (perFrame < frameMs * 0.10 && strips.Quality < maxQ && ++goodSecs >= 5)
                            {
                                change = Math.Min(5, maxQ - strips.Quality);
                                goodSecs = 0;
                            }
                            else if (perFrame >= frameMs * 0.10) goodSecs = 0;
                            if (change != 0) strips.Quality += change;
                        }
                        Stats?.Invoke(new SenderStats(frames / dt, bytes * 8 / dt / 1e6, encMs / n, sendMs / n, acqMs / n, prepMs / n, bytes, dt,
                            strips?.Quality ?? _o.Quality, change));
                        frames = 0; bytes = 0; encMs = sendMs = acqMs = prepMs = 0; statStart = now;
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                encoderError = e;
                linked.Cancel();
            }
            finally { idle.Set(); }
        }

        encoder.Start();
        var lastSend = TimeSpan.FromDays(-1);
        bool dirty = true;
        int lastPx = int.MinValue, lastPy = int.MinValue;
        bool lastVis = false;
        int tick = 0;
        byte[] work = [];
        var linear = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None);

        try
        {
            while (!ct.IsCancellationRequested && client.Connected)
            {
                var now = clock.Elapsed;
                var wait = dirty || testPattern ? interval - (now - lastSend)
                    : keepAlive - (now - TimeSpan.FromTicks(Interlocked.Read(ref lastSentTicks)));
                int waitMs = (int)Math.Clamp(wait.TotalMilliseconds, 0, 100);

                var ta = clock.Elapsed;
                var r = cap.Acquire(waitMs);
                acqMs += (clock.Elapsed - ta).TotalMilliseconds;
                if (r == CaptureResult.NewFrame || testPattern) dirty = true;
                // İmleç bu monitörde değilse (görünmez) konumu değişse de görüntü değişmez
                if (_o.DrawCursor && (cap.PointerVisible || lastVis) &&
                    (cap.PointerX != lastPx || cap.PointerY != lastPy || cap.PointerVisible != lastVis))
                {
                    dirty = true;
                    lastPx = cap.PointerX; lastPy = cap.PointerY; lastVis = cap.PointerVisible;
                }

                now = clock.Elapsed;
                bool keep = now - TimeSpan.FromTicks(Interlocked.Read(ref lastSentTicks)) >= keepAlive;
                bool due = dirty ? now - lastSend >= interval : keep;
                if (!due || !cap.HasFrame) continue;
                // Kodlayıcı hâlâ meşgulse kısa bekle; yeni ekran değişiklikleri birikir, kaybolmaz
                if (!idle.Wait(dirty ? 5 : 0, ct)) continue;

                // ---- Kareyi hazırla: temiz kare + imleç (+ ölçekleme) -> boş tampon
                var tp = clock.Elapsed;
                int w = cap.Width, h = cap.Height;
                int ow = Math.Max(1, (int)(w * scale)), oh = Math.Max(1, (int)(h * scale));
                if (slotW != ow || slotH != oh)
                {
                    slotW = ow; slotH = oh;
                    slots = [GC.AllocateArray<byte>(ow * oh * 4, pinned: true), GC.AllocateArray<byte>(ow * oh * 4, pinned: true)];
                }
                var slot = slots[next];
                bool scaling = ow != w || oh != h;
                var target = scaling ? (work.Length == cap.Frame.Length ? work : work = new byte[cap.Frame.Length]) : slot;
                Buffer.BlockCopy(cap.Frame, 0, target, 0, cap.Frame.Length);
                if (testPattern) DrawTestPattern(target, w, h, tick++);
                if (_o.DrawCursor && cap.PointerVisible)
                    (cap.Pointer ?? CursorShape.Arrow).DrawOnto(target, w, h, cap.PointerX, cap.PointerY);
                if (scaling)
                {
                    fixed (byte* src = work)
                    fixed (byte* dst = slot)
                    {
                        using var surface = SKSurface.Create(new SKImageInfo(ow, oh, SKColorType.Bgra8888, SKAlphaType.Opaque), (nint)dst, ow * 4);
                        using var img = SKImage.FromPixels(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque), (nint)src, w * 4);
                        surface.Canvas.DrawImage(img, new SKRect(0, 0, ow, oh), linear);
                        surface.Canvas.Flush();
                    }
                }
                prepMs += (clock.Elapsed - tp).TotalMilliseconds;

                // ---- Kodlayıcıya ver
                idle.Reset();
                pending = next;
                pendingKeep = keep;
                next ^= 1;
                ready.Release();
                lastSend = tp; // kare başlangıcı: kodlama süresi de aralığa dahil
                dirty = false;
            }
        }
        finally
        {
            linked.Cancel();
            encoder.Join(2000);
            Stats?.Invoke(new SenderStats(0, 0, 0, 0));
        }
        if (encoderError != null) throw encoderError;
    }

    private void ReadRemoteStats(Stream ns)
    {
        try
        {
            using var reader = new StreamReader(ns, System.Text.Encoding.UTF8, false, 1024, leaveOpen: true);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                try
                {
                    using var d = System.Text.Json.JsonDocument.Parse(line);
                    var r = d.RootElement;
                    double G(string k) => r.TryGetProperty(k, out var v) && v.TryGetDouble(out var x) ? x : 0;
                    Remote?.Invoke(new RemoteStats(G("fps"), G("shown"), G("gap"), G("dec"), G("pres"), (int)G("cores")));
                }
                catch (System.Text.Json.JsonException) { }
            }
        }
        catch { /* bağlantı kapandı */ }
    }

    private static byte[]? _pattern;

    /// <summary>Bir kez çizilen deseni her karede kaydırır: her şerit değişir (kaydırma gibi).</summary>
    private static unsafe void DrawTestPattern(byte[] buf, int w, int h, int t)
    {
        int stride = w * 4;
        if (_pattern is null || _pattern.Length != buf.Length)
        {
            _pattern = new byte[buf.Length];
            fixed (byte* p = _pattern)
            {
                using var bmp = new SKBitmap();
                bmp.InstallPixels(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque), (nint)p, stride);
                using var c = new SKCanvas(bmp);
                using var paint = new SKPaint { IsAntialias = true };
                paint.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(w, h),
                    [new SKColor(14, 17, 22), new SKColor(255, 176, 0), new SKColor(40, 80, 160)], SKShaderTileMode.Mirror);
                c.DrawRect(0, 0, w, h, paint);
                paint.Shader = null;
                paint.Color = SKColors.White;
                using var font = new SKFont(SKTypeface.Default, 28);
                for (int y = 40; y < h; y += 34)
                    c.DrawText($"Tuxtend test pattern  line {y}  ABCDEFGHIJKLMNOPQRSTUVWXYZ 0123456789 abcdefghijklmnopqrstuvwxyz", 20 + y % 300, y, font, paint);
            }
        }
        int shift = t * 9 % h;
        Buffer.BlockCopy(_pattern, shift * stride, buf, 0, (h - shift) * stride);
        Buffer.BlockCopy(_pattern, 0, buf, (h - shift) * stride, shift * stride);
    }

    public void Dispose()
    {
        if (_timerRaised) { timeEndPeriod(1); _timerRaised = false; }
        _cts.Cancel();
        _beacon?.Dispose();
        try { _listener?.Stop(); } catch { }
        try { _client?.Dispose(); } catch { }
        // Yakalama nesnesini akış iş parçacığı bitince bırak
        var cap = _cap;
        _cap = null;
        if (cap != null) Task.Delay(500).ContinueWith(_ => cap.Dispose());
    }
}

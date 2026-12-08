using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Tuxtend.Net;

public record SenderInfo(string Name, string Host, int Port)
{
    public DateTime LastSeen { get; init; } = DateTime.UtcNow;
    public string Display => $"{Name}  ({Host}:{Port})";
}

/// <summary>Gönderici: Linux tarafı IP girmeden bulabilsin diye her saniye UDP yayını.</summary>
public sealed class DiscoveryBroadcaster : IDisposable
{
    private readonly CancellationTokenSource _cts = new();

    public DiscoveryBroadcaster(int port)
    {
        var msg = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
            new { app = "tuxtend", port, name = Environment.MachineName }));
        var token = _cts.Token;
        new Thread(() =>
        {
            using var udp = new UdpClient { EnableBroadcast = true };
            var ep = new IPEndPoint(IPAddress.Broadcast, Protocol.DiscoveryPort);
            while (!token.IsCancellationRequested)
            {
                try { udp.Send(msg, msg.Length, ep); } catch (SocketException) { }
                token.WaitHandle.WaitOne(1000);
            }
        }) { IsBackground = true, Name = "discovery-tx" }.Start();
    }

    public void Dispose() => _cts.Cancel();
}

/// <summary>Alıcı: ağdaki göndericileri dinler, listeyi günceller.</summary>
public sealed class DiscoveryListener : IDisposable
{
    private readonly UdpClient _udp;
    private volatile bool _stopped;
    public event Action<SenderInfo>? Found;
    public string? Error { get; }

    public DiscoveryListener()
    {
        _udp = new UdpClient(AddressFamily.InterNetwork);
        try
        {
            _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udp.Client.Bind(new IPEndPoint(IPAddress.Any, Protocol.DiscoveryPort));
        }
        catch (SocketException e)
        {
            Error = e.Message;
            return;
        }
        new Thread(Loop) { IsBackground = true, Name = "discovery-rx" }.Start();
    }

    private void Loop()
    {
        var any = new IPEndPoint(IPAddress.Any, 0);
        while (!_stopped)
        {
            try
            {
                var data = _udp.Receive(ref any);
                using var doc = JsonDocument.Parse(data);
                var r = doc.RootElement;
                if (r.TryGetProperty("app", out var app) && app.GetString() == "tuxtend")
                {
                    int port = r.TryGetProperty("port", out var p) && p.TryGetInt32(out var pi) ? pi : Protocol.DefaultPort;
                    string name = r.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    Found?.Invoke(new SenderInfo(name, any.Address.ToString(), port));
                }
            }
            catch (JsonException) { }
            catch (SocketException) { if (_stopped) return; }
            catch (ObjectDisposedException) { return; }
        }
    }

    public void Dispose()
    {
        _stopped = true;
        _udp.Dispose();
    }
}

# Tuxtend — Use a Linux PC as an extra monitor for Windows

🇹🇷 [Türkçe](README.tr.md)

[![Tuxtend — watch the 60-second intro](https://img.youtube.com/vi/kbK_qB42ji8/hqdefault.jpg)](https://youtu.be/kbK_qB42ji8)

▶ **Watch the intro:** [English](https://youtu.be/kbK_qB42ji8) · [Türkçe](https://youtu.be/Iw_ikxIsa9c)

Got a spare Linux machine next to your Windows PC? Turn its screen into a real
**extended display** for Windows — over Ethernet or Wi-Fi, no cables between them.

```
 Windows PC                                  Linux PC
 ┌─────────────────────────┐   LAN / Wi-Fi  ┌──────────────────────┐
 │ Virtual monitor (VDD)   │                │                      │
 │   └─ sender.py ─ JPEG ──┼──── TCP ──────▶│ receiver.py          │
 │      (DXGI capture)     │   47800        │ (fullscreen viewer)  │
 └─────────────────────────┘                └──────────────────────┘
```

Windows gets a **virtual monitor** and extends the desktop onto it. `sender.py`
captures that monitor with the DXGI Desktop Duplication API, compresses it and
streams it; `receiver.py` shows it fullscreen on Linux. Move your mouse off the
edge of your Windows screen and it lands on the Linux screen — drag windows over
like any other monitor.

**Features**
- 1080p at 60 fps on gigabit Ethernet (DXGI capture via `dxcam`)
- Zero-config: the receiver finds the Windows PC automatically (UDP discovery)
- Sends only changed frames — near-zero traffic on a static screen
- Auto-reconnect, cursor overlay, automatic scaling to the Linux resolution
- ~400 lines of plain Python, MIT licensed

## 1. Windows: install a virtual monitor (one time)

Install the free, open-source **Virtual Display Driver**:
https://github.com/VirtualDrivers/Virtual-Display-Driver

Then in **Settings → System → Display**:
1. Choose "Extend these displays".
2. Set the virtual monitor's resolution to **match the Linux screen** (e.g. 1920×1080).
3. Arrange the monitors to match where the Linux PC physically sits.

> No driver? A cheap **HDMI dummy plug** works too.

## 2. Windows: run the sender

Requires Python 3.10+. Double-click `windows\start.bat` — it creates a venv,
installs dependencies, lists your monitors and asks which one to stream.

Or manually:
```powershell
cd windows
pip install -r requirements.txt
python sender.py --list
python sender.py --monitor 2
```

Allow it through Windows Firewall on **Private networks** when asked, or:
```powershell
New-NetFirewallRule -DisplayName "Tuxtend" -Direction Inbound -Protocol TCP -LocalPort 47800 -Action Allow -Profile Private
```

## 3. Linux: run the receiver

```bash
cd linux
chmod +x start.sh
./start.sh                       # finds Windows automatically
./start.sh --host 192.168.1.20   # or give the IP
```

If discovery fails and `ufw` is enabled: `sudo ufw allow 47801/udp`

Keys: **F** toggle fullscreen, **Esc / Q** quit.

## Sender options

| Option         | Default | Description |
|----------------|---------|-------------|
| `--monitor N`  | 2       | Monitor to stream (see `--list`) |
| `--fps N`      | 60      | Target frame rate |
| `--quality N`  | 70      | JPEG quality (lower = less bandwidth) |
| `--port N`     | 47800   | TCP port |
| `--no-cursor`  | —       | Don't draw the mouse cursor |
| `--mss`        | —       | Use slow GDI capture instead of DXGI (troubleshooting) |

Both sides print live stats every 5 seconds (fps, Mbit/s, encode time), so
you can see which side is the bottleneck. A full-motion 1080p stream uses
~90 Mbit/s; on slow Wi-Fi try `--quality 50 --fps 30`.

## Limitations

- Frames are JPEG: great for code, docs and browsing; video and games work but
  aren't latency-perfect.
- Input stays on Windows (that's the point — it's an extended monitor).
- No encryption — use it on a network you trust.

For gaming-grade latency, use **Sunshine + Moonlight** with the same virtual
display driver.

## License

MIT

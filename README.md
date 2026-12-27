# Tuxtend — Use a Linux PC as an extra monitor for Windows

🇹🇷 [Türkçe](README.tr.md) · 🇨🇳 [简体中文](README.zh-CN.md)

[![Tuxtend — watch the 60-second intro](https://img.youtube.com/vi/kbK_qB42ji8/hqdefault.jpg)](https://youtu.be/kbK_qB42ji8)

▶ **Watch the intro:** [English](https://youtu.be/kbK_qB42ji8) · [Türkçe](https://youtu.be/Iw_ikxIsa9c)

Got a spare Linux machine next to your Windows PC? Turn its screen into a real
**extended display** for Windows — over Ethernet or Wi-Fi, no cables between them.

```
 Windows PC                                   Linux PC
 ┌──────────────────────────┐   LAN / Wi-Fi  ┌───────────────────────┐
 │ Virtual monitor (VDD)    │                │                       │
 │   └─ Tuxtend ─ JPEG ─────┼──── TCP ──────▶│ Tuxtend               │
 │      "Send screen"       │   47800        │ "Be the monitor"      │
 └──────────────────────────┘                └───────────────────────┘
```

Windows gets a **virtual monitor** and extends the desktop onto it. Tuxtend captures that
monitor and streams it; Tuxtend on Linux shows it fullscreen. Move your mouse off the edge
of your Windows screen and it lands on the Linux screen — drag windows over like any other
monitor.

**One app, both sides:** the same Tuxtend program sends the screen on Windows and becomes
the monitor on Linux. A single file, no installer, no Python.

| Windows — send screen | Linux — be the monitor |
|---|---|
| ![Tuxtend on Windows, streaming with the live network usage panel](docs/windows-send.png) | ![Tuxtend on Linux, finding the Windows PC on the network](docs/linux-receive.png) |

## Download

From the [**Releases**](https://github.com/digituvacom/tuxtend/releases/latest) page:

| System | File |
|--------|------|
| Windows 10/11 (64-bit) | `Tuxtend.exe` |
| Linux (64-bit x86) | `Tuxtend-linux-x64` |
| Linux (ARM64, e.g. Raspberry Pi 4/5) | `Tuxtend-linux-arm64` |

## System tray and language

Tuxtend keeps running in the Windows/Linux system tray. Closing the main window hides it to
the tray instead of stopping an active stream or discovery. Click the tray icon to bring the
window back, or use the tray menu: **Open Tuxtend**, **Start streaming / Stop** (Windows),
and **Exit**. Use **Exit** when you actually want to quit. Pass `--no-tray` to disable the
tray and exit normally when the window is closed.

The Linux tray uses StatusNotifierItem / AppIndicator. On a desktop without a compatible tray
host (for example GNOME without the AppIndicator extension), close-to-tray is disabled and
closing the window exits normally.

The interface is available in English, Türkçe and Simplified Chinese. It follows the Windows
or Linux UI language by default; use the **Language** selector in the top-right corner to
override it. The choice is saved in the settings file.

## 1. Windows: install a virtual monitor (one time)

Install the free, open-source **Virtual Display Driver**:
https://github.com/VirtualDrivers/Virtual-Display-Driver

Then in **Settings → System → Display**:
1. Choose "Extend these displays".
2. Set the virtual monitor's resolution to **match the Linux screen** (e.g. 1920×1080).
3. Arrange the monitors to match where the Linux PC physically sits.

> No driver? A cheap **HDMI dummy plug** works too.

## 2. Windows: send the screen

1. Open `Tuxtend.exe` and pick the virtual monitor on the **Send screen** tab
   (Tuxtend tries to find and select it for you).
2. Press **Start streaming**.
3. Allow it through Windows Firewall on **Private networks** when asked.

The **Network usage** panel shows how much data is being sent right now, in total and on
average, with a 60-second graph and a per-second log. The stream stays on your local network
(router / Wi-Fi); it does not count against your internet quota.

Or (admin PowerShell):
```powershell
New-NetFirewallRule -DisplayName "Tuxtend" -Direction Inbound -Protocol TCP -LocalPort 47800 -Action Allow -Profile Private
```

## 3. Linux: be the monitor

```bash
chmod +x Tuxtend-linux-x64
./Tuxtend-linux-x64
```

On the **Be the monitor** tab the Windows PC shows up within a few seconds; double-click it
and the screen opens fullscreen. If it doesn't show up, type its IP and press **Connect**.

Keys: **F** window / fullscreen, **Esc / Q** close.

- If discovery fails and `ufw` is enabled: `sudo ufw allow 47801/udp`
- On very minimal installs, if a library is missing:
  `sudo apt install libice6 libsm6 libfontconfig1`

## Performance

- Capture uses the DXGI Desktop Duplication API and reads back only the regions that changed.
- Each frame is split into horizontal strips that are compressed and decoded in parallel on all CPU cores.
- **Unchanged strips are never sent:** while typing only that line goes over the wire; a static screen costs almost nothing.
- 1080p at 60 fps on gigabit Ethernet (~60 fps even in a worst-case test where every frame fully changes).
- The live stats line in the app shows fps, Mbit/s and encode time.
- On slow Wi-Fi lower **Image quality** to 50 and **Frame rate** to 30; put both machines on 5 GHz if you can.

## Command line (optional)

For autostart:

```bash
./Tuxtend-linux-x64 --receive                       # connect to the first Windows PC found
./Tuxtend-linux-x64 --receive --host 192.168.1.20   # connect to a given IP
./Tuxtend-linux-x64 --no-tray                       # do not create a tray icon
```
```powershell
Tuxtend.exe --send --monitor 2                      # stream monitor 2
Tuxtend.exe --no-tray                               # do not create a tray icon
```

## Build from source

Requires the .NET 10 SDK (`winget install Microsoft.DotNet.SDK.10`). The app is written in C# with [Avalonia](https://avaloniaui.net/).

```powershell
powershell -ExecutionPolicy Bypass -File app\build.ps1   # win-x64, linux-x64, linux-arm64 into dist\
```

Run the tests with:

```powershell
dotnet test tests\Tuxtend.Tests\Tuxtend.Tests.csproj
```

## Python version (legacy)

The original `windows/sender.py` and `linux/receiver.py` scripts still work and interoperate
with the app (Python sender → Tuxtend receiver, Tuxtend sender → Python receiver).

```powershell
cd windows; pip install -r requirements.txt; python sender.py --monitor 2
```
```bash
cd linux && ./start.sh
```

## Limitations

- Frames are JPEG: great for code, docs and browsing; video and games work but
  aren't latency-perfect.
- Input stays on Windows (that's the point — it's an extended monitor).
- No encryption — use it on a network you trust.

For gaming-grade latency, use **Sunshine + Moonlight** with the same virtual
display driver.

## License

MIT · Digituva Yazılım

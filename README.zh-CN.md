# Tuxtend — 把 Linux 电脑用作 Windows 的扩展显示器

🇬🇧 [English](README.md) · 🇹🇷 [Türkçe](README.tr.md)

[![Tuxtend 60 秒介绍视频](https://img.youtube.com/vi/kbK_qB42ji8/hqdefault.jpg)](https://youtu.be/kbK_qB42ji8)

▶ **观看介绍：** [English](https://youtu.be/kbK_qB42ji8) · [Türkçe](https://youtu.be/Iw_ikxIsa9c)

手边有一台闲置的 Linux 电脑？通过以太网或 Wi-Fi，把它的屏幕变成 Windows 真正的
**扩展显示器**，两台电脑之间无需线缆连接。

```
 Windows 电脑                                 Linux 电脑
 ┌──────────────────────────┐   局域网 / Wi-Fi ┌───────────────────────┐
 │ 虚拟显示器（VDD）         │                  │                       │
 │   └─ Tuxtend ─ JPEG ─────┼──── TCP ────────▶│ Tuxtend               │
 │      “发送屏幕”           │   47800          │ “用作扩展屏”            │
 └──────────────────────────┘                  └───────────────────────┘
```

Windows 会获得一台**虚拟显示器**，并把桌面扩展到这台显示器上。Tuxtend 采集这块显示器的画面并
发送出去，Linux 端的 Tuxtend 则全屏显示。把鼠标移到 Windows 屏幕边缘，指针会进入 Linux 屏幕；
也可以像操作普通显示器一样把窗口拖过去。

**同一个应用，两端通用：** Windows 上的 Tuxtend 发送屏幕，Linux 上的 Tuxtend 用作扩展显示器。
只有一个文件，无需安装，也无需 Python。

| Windows — 发送屏幕 | Linux — 用作扩展显示器 |
|---|---|
| ![Windows 上的 Tuxtend，正在串流并显示实时网络用量](docs/windows-send.png) | ![Linux 上的 Tuxtend，已找到网络中的 Windows 电脑](docs/linux-receive.png) |

## 下载

在 [**Releases**](https://github.com/digituvacom/tuxtend/releases/latest) 页面下载：

| 系统 | 文件 |
|------|------|
| Windows 10/11（64 位） | `Tuxtend.exe` |
| Linux（64 位 x86） | `Tuxtend-linux-x64` |
| Linux（ARM64，例如 Raspberry Pi 4/5） | `Tuxtend-linux-arm64` |

## 系统托盘与语言

Tuxtend 会在 Windows / Linux 的系统托盘中继续运行。关闭主窗口时，程序会隐藏到托盘，正在进行的
串流或网络发现不会停止。点击托盘图标可以重新显示窗口；托盘菜单提供 **打开 Tuxtend**、
**开始/停止串流**（Windows）和 **退出**。要完全退出程序，请使用 **退出**。使用 `--no-tray`
可禁用托盘，此时关闭窗口会直接退出程序。

Linux 托盘使用 StatusNotifierItem / AppIndicator。如果桌面没有兼容的托盘宿主（例如未安装
AppIndicator 扩展的 GNOME），关闭窗口时不会隐藏到托盘，而是正常退出。

界面支持 English、Türkçe 和简体中文。默认跟随 Windows 或 Linux 的系统界面语言；可以用右上角的
**语言** 下拉框手动切换，选择会保存到设置文件。

## 1. Windows：安装虚拟显示器（仅需一次）

安装免费开源的 **Virtual Display Driver**：
https://github.com/VirtualDrivers/Virtual-Display-Driver

然后在 **设置 → 系统 → 显示** 中：
1. 选择“扩展这些显示器”。
2. 将虚拟显示器的分辨率设为与 Linux 屏幕一致（例如 1920×1080）。
3. 根据 Linux 电脑的实际摆放位置安排显示器顺序。

> 没有安装驱动？一个便宜的 **HDMI 欺骗插头**（dummy plug）也能达到同样效果。

## 2. Windows：发送屏幕

1. 打开 `Tuxtend.exe`，在 **发送屏幕** 选项卡中，在 **显示器** 列表里选择虚拟显示器
   （Tuxtend 会尝试自动找到并选中它）。
2. 点击 **开始串流**。
3. 如果 Windows 防火墙弹出提示，请允许 **专用网络** 访问。

**网络用量** 面板会显示当前速率、已发送总量和平均速率，并提供 60 秒图表和按秒记录的日志。
画面只经过本地网络（路由器 / Wi-Fi），不会占用互联网流量额度。

或者（以管理员身份运行 PowerShell）：
```powershell
New-NetFirewallRule -DisplayName "Tuxtend" -Direction Inbound -Protocol TCP -LocalPort 47800 -Action Allow -Profile Private
```

## 3. Linux：用作扩展显示器

```bash
chmod +x Tuxtend-linux-x64
./Tuxtend-linux-x64
```

在 **用作扩展屏** 选项卡中，Windows 电脑会在几秒内出现在列表里。双击它即可全屏显示画面。
如果没有出现，可以手动输入 IP 地址，再点击 **连接**。

按键：**F** 切换窗口 / 全屏，**Esc / Q** 关闭。

- 如果自动发现不可用且启用了 `ufw`：`sudo ufw allow 47801/udp`
- 如果精简系统缺少依赖库：`sudo apt install libice6 libsm6 libfontconfig1`

## 性能

- 使用 DXGI Desktop Duplication API 采集屏幕，只读取发生变化的区域。
- 每一帧会拆分为多个横向条带，在所有 CPU 核心上并行压缩和解码。
- **未变化的条带从不发送：** 打字时只传输有变化的那一行，静态屏幕几乎不产生流量。
- 在千兆以太网下可达 1080p 60 fps（即使最坏情况下每一帧都完全变化，也能接近 60 fps）。
- 应用内的实时统计会显示 fps、Mbit/s 和编码耗时。
- Wi-Fi 较慢时，把 **图像质量** 调到 50、**帧率** 调到 30；条件允许时让两台设备都连接 5 GHz。

## 命令行（可选）

用于开机自动启动：

```bash
./Tuxtend-linux-x64 --receive                       # 连接到找到的第一台 Windows 电脑
./Tuxtend-linux-x64 --receive --host 192.168.1.20   # 连接到指定 IP
./Tuxtend-linux-x64 --no-tray                       # 不创建托盘图标
```
```powershell
Tuxtend.exe --send --monitor 2                      # 串流 2 号显示器
Tuxtend.exe --no-tray                               # 不创建托盘图标
```

## 从源码构建

需要 .NET 10 SDK（`winget install Microsoft.DotNet.SDK.10`）。应用使用 C# 和 [Avalonia](https://avaloniaui.net/) 编写。

```powershell
powershell -ExecutionPolicy Bypass -File app\build.ps1   # 在 dist\ 中生成 win-x64、linux-x64、linux-arm64
```

运行测试：

```powershell
dotnet test tests\Tuxtend.Tests\Tuxtend.Tests.csproj
```

## Python 版本（旧版）

最初的 `windows/sender.py` 和 `linux/receiver.py` 仍可使用，并且能与新版应用互通
（Python 发送端 → Tuxtend 接收端，Tuxtend 发送端 → Python 接收端）。

```powershell
cd windows; pip install -r requirements.txt; python sender.py --monitor 2
```
```bash
cd linux && ./start.sh
```

## 限制

- 画面使用 JPEG 压缩：适合办公、代码和浏览网页；视频和游戏可用，但延迟不完美。
- 输入仍留在 Windows（这正是“扩展显示器”的意义）。
- 没有加密——请在信任的局域网中使用。

如果追求游戏级低延迟，可以改用 **Sunshine + Moonlight**，搭配同一个虚拟显示驱动。

## 许可证

MIT · Digituva Yazılım

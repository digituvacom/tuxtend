"""
Tuxtend Sender (Windows)
-------------------------
Seçilen monitörü (tercihen sanal monitör) yakalar, JPEG olarak sıkıştırır
ve Wi-Fi üzerinden Linux'taki receiver.py'ye gönderir.

Kullanım:
    python sender.py --list              # monitörleri listele
    python sender.py --monitor 2         # 2 numaralı monitörü yayınla
    python sender.py --monitor 2 --fps 30 --quality 70
"""

import argparse
import ctypes
import json
import socket
import struct
import sys
import threading
import time

import cv2
import mss
import numpy as np

_MSS = getattr(mss, "MSS", None) or mss.mss

MAGIC = b"TUXT"
DISCOVERY_PORT = 47801
DEFAULT_PORT = 47800


def enable_dpi_awareness():
    # Ölçekleme (%125, %150 ...) olsa bile gerçek piksel koordinatları alalım.
    try:
        ctypes.windll.shcore.SetProcessDpiAwareness(2)
    except Exception:
        try:
            ctypes.windll.user32.SetProcessDPIAware()
        except Exception:
            pass


class POINT(ctypes.Structure):
    _fields_ = [("x", ctypes.c_long), ("y", ctypes.c_long)]


def get_cursor_pos():
    pt = POINT()
    ctypes.windll.user32.GetCursorPos(ctypes.byref(pt))
    return pt.x, pt.y


# Basit ok imleci (yakalanan görüntüde imleç olmadığı için kendimiz çiziyoruz)
CURSOR_SHAPE = np.array(
    [[0, 0], [0, 17], [4, 13], [7, 20], [10, 19], [7, 12], [12, 12]], dtype=np.int32
)


def draw_cursor(frame, mon, cursor, scale=1.0):
    x, y = cursor[0] - mon["left"], cursor[1] - mon["top"]
    if 0 <= x < mon["width"] and 0 <= y < mon["height"]:
        pts = CURSOR_SHAPE + np.array([int(x * scale), int(y * scale)], dtype=np.int32)
        cv2.fillPoly(frame, [pts], (255, 255, 255))
        cv2.polylines(frame, [pts], True, (0, 0, 0), 1, cv2.LINE_AA)


class Capturer:
    """Ekran yakalayıcı. Önce DXGI Desktop Duplication (dxcam, hızlı),
    olmazsa mss/GDI (yavaş) kullanır."""

    def __init__(self, mon, fps, force_mss=False):
        self.mon = mon
        self.cam = None
        self.sct = None
        if not force_mss:
            try:
                import dxcam
                factory = getattr(dxcam, "__factory")
                for d, outs in enumerate(factory.outputs):
                    for o, out in enumerate(outs):
                        r = out.desc.DesktopCoordinates
                        if (r.left, r.top) == (mon["left"], mon["top"]) and self.cam is None:
                            self.cam = dxcam.create(device_idx=d, output_idx=o,
                                                    output_color="BGR")
                if self.cam is None:
                    print("dxcam bu monitörü bulamadı, mss kullanılacak.")
                else:
                    self.cam.start(target_fps=fps, video_mode=True)
            except Exception as e:
                print(f"UYARI: dxcam kullanılamıyor ({e}) -> yavaş mss kullanılacak.\n"
                      f"  Düzeltmek için: python -m pip install dxcam")
                self.cam = None
        if self.cam is None:
            self.sct = _MSS()
        self.name = "DXGI (dxcam)" if self.cam else "GDI (mss, yavaş)"

    def grab(self):
        if self.cam is not None:
            return self.cam.get_latest_frame()  # yeni kare gelene kadar bekler
        return np.asarray(self.sct.grab(self.mon))[:, :, :3]


def list_monitors():
    with _MSS() as sct:
        for i, m in enumerate(sct.monitors):
            label = "TÜM EKRANLAR (birleşik)" if i == 0 else f"Monitör {i}"
            print(f"  [{i}] {label}: {m['width']}x{m['height']} @ ({m['left']},{m['top']})")


def discovery_broadcaster(port, stop_event):
    """Linux tarafı IP girmeden bulabilsin diye her saniye UDP yayını yapar."""
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    s.setsockopt(socket.SOL_SOCKET, socket.SO_BROADCAST, 1)
    msg = json.dumps({"app": "tuxtend", "port": port, "name": socket.gethostname()}).encode()
    while not stop_event.is_set():
        try:
            s.sendto(msg, ("255.255.255.255", DISCOVERY_PORT))
        except OSError:
            pass
        stop_event.wait(1.0)


def recv_line(conn, limit=4096):
    data = b""
    while not data.endswith(b"\n"):
        chunk = conn.recv(1)
        if not chunk:
            raise ConnectionError("bağlantı kapandı")
        data += chunk
        if len(data) > limit:
            raise ValueError("geçersiz el sıkışma")
    return data


def stream_to_client(conn, args, cap):
    conn.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
    conn.setsockopt(socket.SOL_SOCKET, socket.SO_SNDBUF, 4 << 20)

    # Receiver ekran çözünürlüğünü bildirir: {"w": 1920, "h": 1080}
    hello = json.loads(recv_line(conn).decode())
    target_w, target_h = int(hello.get("w", 0)), int(hello.get("h", 0))

    mon = cap.mon
    scale = 1.0
    if target_w and target_h:
        scale = min(1.0, target_w / mon["width"], target_h / mon["height"])
    out_size = (int(mon["width"] * scale), int(mon["height"] * scale))
    print(f"Yayınlanan: Monitör {args.monitor} {mon['width']}x{mon['height']} -> "
          f"{out_size[0]}x{out_size[1]}  [yakalama: {cap.name}]")
    if scale < 1.0:
        print("  İpucu: Sanal monitörün çözünürlüğünü Linux ekranıyla aynı yaparsanız "
              "görüntü daha keskin ve daha hızlı olur.")

    encode_params = [int(cv2.IMWRITE_JPEG_QUALITY), args.quality]
    frame_interval = 1.0 / args.fps
    prev = None
    last_cursor = None
    last_send = 0.0
    frames, t_stat, bytes_sent = 0, time.time(), 0
    t_cap = t_enc = t_net = 0.0

    while True:
        t0 = time.perf_counter()
        raw = cap.grab()
        t1 = time.perf_counter()
        t_cap += t1 - t0
        if raw is None:
            continue
        cursor = None if args.no_cursor else get_cursor_pos()

        # Sadece değişen kareleri gönder; bağlantı canlı kalsın diye 1 sn'de bir yine gönder.
        changed = prev is None or cursor != last_cursor or not np.array_equal(raw, prev)
        if changed or t1 - last_send > 1.0:
            if changed:
                prev = raw.copy()
                last_cursor = cursor
            if scale < 1.0:
                img = cv2.resize(raw, out_size, interpolation=cv2.INTER_AREA)
            else:
                img = np.array(raw, copy=True, order="C")
            if cursor is not None:
                draw_cursor(img, mon, cursor, scale)
            ok, buf = cv2.imencode(".jpg", img, encode_params)
            t2 = time.perf_counter()
            t_enc += t2 - t1
            if ok:
                conn.sendall(MAGIC + struct.pack("!I", len(buf)) + buf.tobytes())
                bytes_sent += len(buf) + 8
                frames += 1
                last_send = t2
            t_net += time.perf_counter() - t2

        if time.time() - t_stat >= 5:
            dt = time.time() - t_stat
            n = max(frames, 1)
            print(f"  {frames / dt:5.1f} fps gönderildi, {bytes_sent * 8 / dt / 1e6:6.1f} Mbit/s"
                  f" | kare başı: kodlama {t_enc / n * 1000:4.1f} ms,"
                  f" ağ {t_net / n * 1000:4.1f} ms")
            frames, bytes_sent, t_stat = 0, 0, time.time()
            t_cap = t_enc = t_net = 0.0

        if cap.cam is None:  # dxcam kendi hızını ayarlıyor, mss için biz bekleyelim
            sleep = frame_interval - (time.perf_counter() - t0)
            if sleep > 0:
                time.sleep(sleep)


def main():
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass
    p = argparse.ArgumentParser(description="Windows ekranını Linux'a yayınla")
    p.add_argument("--list", action="store_true", help="monitörleri listele")
    p.add_argument("--monitor", type=int, default=2, help="yayınlanacak monitör (vars: 2)")
    p.add_argument("--port", type=int, default=DEFAULT_PORT)
    p.add_argument("--fps", type=int, default=60)
    p.add_argument("--mss", action="store_true", help="dxcam yerine mss (yavaş) kullan")
    p.add_argument("--quality", type=int, default=70, help="JPEG kalitesi 1-100")
    p.add_argument("--no-cursor", action="store_true", help="imleci çizme")
    p.add_argument("--no-discovery", action="store_true", help="UDP otomatik bulmayı kapat")
    args = p.parse_args()

    enable_dpi_awareness()

    if args.list:
        list_monitors()
        return

    stop = threading.Event()
    if not args.no_discovery:
        threading.Thread(target=discovery_broadcaster, args=(args.port, stop), daemon=True).start()

    with _MSS() as sct:
        if not 1 <= args.monitor < len(sct.monitors):
            raise SystemExit(f"Monitör {args.monitor} yok. --list ile bakın.")
        mon = dict(sct.monitors[args.monitor])
    cap = Capturer(mon, args.fps, force_mss=args.mss)
    print(f"Yakalama yöntemi: {cap.name}")

    srv = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    srv.bind(("0.0.0.0", args.port))
    srv.listen(1)
    print(f"Bekleniyor: TCP {args.port} (bu PC: {socket.gethostname()})")
    list_monitors()

    try:
        while True:
            conn, addr = srv.accept()
            print(f"Bağlandı: {addr[0]}")
            try:
                stream_to_client(conn, args, cap)
            except (ConnectionError, OSError, ValueError) as e:
                print(f"Bağlantı bitti: {e}")
            finally:
                conn.close()
    except KeyboardInterrupt:
        pass
    finally:
        stop.set()
        srv.close()


if __name__ == "__main__":
    main()

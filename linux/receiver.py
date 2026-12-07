"""
Tuxtend Receiver (Linux)
-------------------------
Windows'taki sender.py'den gelen görüntüyü tam ekran gösterir.
Böylece Linux bilgisayarın ekranı Windows'un ek monitörü gibi çalışır.

Kullanım:
    python3 receiver.py                 # Windows'u ağda otomatik bul
    python3 receiver.py --host 192.168.1.20
    python3 receiver.py --windowed      # pencere modunda

Kısayollar:  F = tam ekran aç/kapa   Esc / Q = çıkış
"""

import argparse
import json
import os
import socket
import struct
import sys
import threading
import time

import cv2
import numpy as np

os.environ.setdefault("PYGAME_HIDE_SUPPORT_PROMPT", "1")
import pygame  # noqa: E402

MAGIC = b"TUXT"
DISCOVERY_PORT = 47801
DEFAULT_PORT = 47800


def discover(timeout=None):
    """Windows sender'ın UDP yayınını dinleyip IP/port döndürür."""
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    s.bind(("", DISCOVERY_PORT))
    s.settimeout(timeout)
    try:
        while True:
            data, addr = s.recvfrom(1024)
            try:
                info = json.loads(data.decode())
            except ValueError:
                continue
            if info.get("app") == "tuxtend":
                return addr[0], int(info.get("port", DEFAULT_PORT)), info.get("name", "")
    finally:
        s.close()


def recv_exact(sock, n):
    buf = bytearray(n)
    view = memoryview(buf)
    got = 0
    while got < n:
        r = sock.recv_into(view[got:], n - got)
        if r == 0:
            raise ConnectionError("bağlantı kapandı")
        got += r
    return bytes(buf)


class Receiver(threading.Thread):
    """Ağdan kare alır; yalnızca en son kareyi tutar (gecikme birikmesin)."""

    def __init__(self, host, port, screen_size):
        super().__init__(daemon=True)
        self.host, self.port = host, port
        self.screen_size = screen_size
        self.lock = threading.Lock()
        self.latest = None
        self.view_size = screen_size  # pencere boyutu (ana döngü günceller)
        self.received = 0
        self.dropped = 0
        self.status = "Bağlanıyor..."
        self.running = True

    def run(self):
        while self.running:
            try:
                self.status = f"Bağlanıyor: {self.host}:{self.port}"
                sock = socket.create_connection((self.host, self.port), timeout=5)
                sock.settimeout(10)
                sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
                sock.setsockopt(socket.SOL_SOCKET, socket.SO_RCVBUF, 1 << 20)
                w, h = self.screen_size
                sock.sendall((json.dumps({"w": w, "h": h}) + "\n").encode())
                self.status = "Bağlandı"
                while self.running:
                    hdr = recv_exact(sock, 8)
                    if hdr[:4] != MAGIC:
                        raise ConnectionError("geçersiz veri")
                    (length,) = struct.unpack("!I", hdr[4:])
                    data = recv_exact(sock, length)
                    # Çözme + ölçekleme burada (ağ iş parçacığında) yapılır,
                    # ana döngü sadece ekrana basar.
                    img = cv2.imdecode(np.frombuffer(data, np.uint8), cv2.IMREAD_COLOR)
                    if img is None:
                        continue
                    sw, sh = self.view_size
                    ih, iw = img.shape[:2]
                    if (iw, ih) != (sw, sh):
                        sc = min(sw / iw, sh / ih)
                        img = cv2.resize(img, (max(1, int(iw * sc)), max(1, int(ih * sc))),
                                         interpolation=cv2.INTER_LINEAR)
                    with self.lock:
                        if self.latest is not None:
                            self.dropped += 1
                        self.latest = img
                        self.received += 1
            except (OSError, ConnectionError) as e:
                self.status = f"Bağlantı yok ({e}). Yeniden deneniyor..."
                time.sleep(2)
            finally:
                try:
                    sock.close()
                except Exception:
                    pass

    def take(self):
        with self.lock:
            img, self.latest = self.latest, None
        return img


def main():
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass
    p = argparse.ArgumentParser(description="Windows ek monitör alıcısı")
    p.add_argument("--host", help="Windows PC IP adresi (boşsa otomatik bulunur)")
    p.add_argument("--port", type=int, default=DEFAULT_PORT)
    p.add_argument("--windowed", action="store_true", help="tam ekran yerine pencere")
    args = p.parse_args()

    pygame.init()
    info = pygame.display.Info()
    screen_w, screen_h = info.current_w, info.current_h
    print(f"Linux ekran çözünürlüğü: {screen_w}x{screen_h}")
    print(f"  -> Windows'taki sanal monitörü {screen_w}x{screen_h} yapın.")

    host, port = args.host, args.port
    if not host:
        print("Windows aranıyor (sender.py çalışıyor olmalı)...")
        host, port, name = discover()
        print(f"Bulundu: {name} @ {host}:{port}")

    rx = Receiver(host, port, (screen_w, screen_h))
    rx.start()

    fullscreen = not args.windowed
    if fullscreen:
        screen = pygame.display.set_mode((screen_w, screen_h), pygame.FULLSCREEN)
    else:
        screen = pygame.display.set_mode((screen_w // 2, screen_h // 2), pygame.RESIZABLE)
    pygame.display.set_caption("Tuxtend - Windows Ek Monitör")
    pygame.mouse.set_visible(False)  # imleci Windows tarafı çiziyor
    font = pygame.font.SysFont(None, 36)
    last_frame_time = 0.0
    shown, t_stat = 0, time.time()

    running = True
    while running:
        for ev in pygame.event.get():
            if ev.type == pygame.QUIT:
                running = False
            elif ev.type == pygame.KEYDOWN:
                if ev.key in (pygame.K_ESCAPE, pygame.K_q):
                    running = False
                elif ev.key == pygame.K_f:
                    fullscreen = not fullscreen
                    if fullscreen:
                        screen = pygame.display.set_mode((screen_w, screen_h), pygame.FULLSCREEN)
                    else:
                        screen = pygame.display.set_mode((screen_w // 2, screen_h // 2),
                                                         pygame.RESIZABLE)
                    pygame.mouse.set_visible(not fullscreen)
            elif ev.type == pygame.VIDEORESIZE and not fullscreen:
                screen = pygame.display.set_mode(ev.size, pygame.RESIZABLE)

        rx.view_size = screen.get_size()
        img = rx.take()
        if img is not None:
            last_frame_time = time.time()
            sw, sh = screen.get_size()
            ih, iw = img.shape[:2]
            surf = pygame.image.frombuffer(img.data, (iw, ih), "BGR")  # kopyasız
            if (iw, ih) != (sw, sh):
                screen.fill((0, 0, 0))
            screen.blit(surf, ((sw - iw) // 2, (sh - ih) // 2))
            pygame.display.flip()
            shown += 1
        elif time.time() - last_frame_time > 3:
            screen.fill((20, 20, 30))
            txt = font.render(rx.status, True, (220, 220, 220))
            sw, sh = screen.get_size()
            screen.blit(txt, ((sw - txt.get_width()) // 2, (sh - txt.get_height()) // 2))
            pygame.display.flip()

        if time.time() - t_stat >= 5:
            dt = time.time() - t_stat
            print(f"  ekranda {shown / dt:5.1f} fps, ağdan {rx.received / dt:5.1f} fps, "
                  f"atlanan {rx.dropped}")
            shown, rx.received, rx.dropped, t_stat = 0, 0, 0, time.time()

        # Yeni kare yokken CPU'yu yakmamak için kısa bekle
        if img is None:
            time.sleep(0.002)

    rx.running = False
    pygame.quit()


if __name__ == "__main__":
    main()

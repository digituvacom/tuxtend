# Tuxtend — Linux bilgisayarı Windows'a ek monitör yapma

🇬🇧 [English](README.md)

[![Tuxtend — 60 saniyelik tanıtım videosu](https://img.youtube.com/vi/Iw_ikxIsa9c/hqdefault.jpg)](https://youtu.be/Iw_ikxIsa9c)

▶ **Tanıtım videosu:** [Türkçe](https://youtu.be/Iw_ikxIsa9c) · [English](https://youtu.be/kbK_qB42ji8)

```
 Windows PC                                  Linux PC
 ┌─────────────────────────┐   Wi-Fi/LAN    ┌──────────────────────┐
 │ Sanal monitör (VDD)     │                │                      │
 │   └─ sender.py ─ JPEG ──┼──── TCP ──────▶│ receiver.py          │
 │      (yakala+sıkıştır)  │   47800        │ (tam ekran göster)   │
 └─────────────────────────┘                └──────────────────────┘
```

Windows'ta bir **sanal monitör** oluşturulur; Windows bunu gerçek bir ikinci ekran
sanır ve masaüstünü genişletir. `sender.py` o monitörü yakalayıp ağdan yollar,
Linux'taki `receiver.py` tam ekran gösterir. Fareyi Windows'ta sağa kaydırınca
Linux ekranına geçer, pencereleri oraya sürükleyebilirsiniz.

## 1. Windows: sanal monitör kurun (tek seferlik)

Windows'un fiziksel olarak takılı olmayan bir ekrana "genişletme" yapabilmesi için
sanal ekran sürücüsü gerekir. Ücretsiz ve açık kaynak olan:

- **Virtual Display Driver** — https://github.com/VirtualDrivers/Virtual-Display-Driver
  (Releases'tan kurulum dosyasını indirip kurun.)

Kurduktan sonra **Ayarlar → Sistem → Ekran**:
1. Yeni monitör görünür. "Bu ekranları genişlet" seçili olsun.
2. Sanal monitörün çözünürlüğünü **Linux ekranınızla aynı** yapın (ör. 1920×1080).
3. Ekranları sürükleyerek Linux bilgisayarın fiziksel konumuna göre yerleştirin.

> Alternatif: Sürücü kurmak istemezseniz ~5$'lık bir **HDMI dummy plug** takmak da aynı işi görür.

## 2. Windows: göndericiyi çalıştırın

Python 3.10+ gerekli. `windows` klasöründe `start.bat`'a çift tıklayın — ilk seferde
bağımlılıkları kurar, monitörleri listeler ve hangisini yayınlayacağınızı sorar.
(Listede `[0]` tüm ekranlardır; sanal monitör genelde `[2]`.)

Elle:
```powershell
cd windows
pip install -r requirements.txt
python sender.py --list
python sender.py --monitor 2
```

İlk çalıştırmada Windows Güvenlik Duvarı sorarsa **Özel ağlar** için izin verin.
Sormazsa (yönetici PowerShell'de):
```powershell
New-NetFirewallRule -DisplayName "Tuxtend" -Direction Inbound -Protocol TCP -LocalPort 47800 -Action Allow -Profile Private
```

## 3. Linux: alıcıyı çalıştırın

```bash
cd linux
chmod +x start.sh
./start.sh                       # Windows'u ağda otomatik bulur
./start.sh --host 192.168.1.20   # bulamazsa IP'yi elle verin
```

`start.sh` ilk seferde `.venv` oluşturup `numpy`, `opencv-python-headless`, `pygame`
kurar. (Debian/Ubuntu'da gerekirse: `sudo apt install python3-venv`)

Otomatik bulma çalışmazsa ve `ufw` açıksa: `sudo ufw allow 47801/udp`

Kısayollar: **F** tam ekran aç/kapa, **Esc / Q** çıkış.

## Ayarlar (sender.py)

| Parametre      | Varsayılan | Açıklama |
|----------------|-----------|----------|
| `--monitor N`  | 2         | Yayınlanacak monitör |
| `--fps N`      | 60        | Hedef kare hızı |
| `--mss`        | —         | DXGI yerine eski GDI yakalama (yavaş, sadece sorun giderme) |
| `--quality N`  | 70        | JPEG kalitesi (düşük = daha az bant, daha bulanık) |
| `--port N`     | 47800     | TCP portu |
| `--no-cursor`  | —         | Fare imlecini çizme |

Ekran Windows'un DXGI Desktop Duplication API'si (`dxcam`) ile yakalanır; gigabit ethernette 1080p 60 fps.
Değişmeyen kareler gönderilmez, bu yüzden durağan ekranda ağ trafiği neredeyse sıfırdır.
Wi-Fi yavaşsa `--quality 50 --fps 20` deneyin. Mümkünse iki cihazı da 5 GHz ağa bağlayın.

## Sınırlamalar

- Görüntü JPEG ile gider: ofis/kod/tarayıcı için çok iyi, oyun/video için gecikmeli olabilir.
- Linux ekranına dokunma/klavye girişi Windows'a gitmez (gerek de yok: fare ve klavye
  Windows'unki; ekran genişletildiği için fare Linux ekranına doğal olarak geçer).
- Şifreleme yok — yalnızca güvendiğiniz ev/ofis ağında kullanın.

## Daha yüksek performans gerekirse (hazır çözümler)

- **Sunshine (Windows) + Moonlight (Linux)** + yukarıdaki sanal monitör: H.264/H.265
  donanım kodlama, 60 fps, çok düşük gecikme.
- **spacedesk**: Windows'a kurulur, Linux'ta sadece tarayıcıdan HTML5 görüntüleyiciyle bağlanılır.

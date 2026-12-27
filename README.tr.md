# Tuxtend — Linux bilgisayarı Windows'a ek monitör yapma

🇬🇧 [English](README.md) · 🇨🇳 [简体中文](README.zh-CN.md)

[![Tuxtend — 60 saniyelik tanıtım videosu](https://img.youtube.com/vi/Iw_ikxIsa9c/hqdefault.jpg)](https://youtu.be/Iw_ikxIsa9c)

▶ **Tanıtım videosu:** [Türkçe](https://youtu.be/Iw_ikxIsa9c) · [English](https://youtu.be/kbK_qB42ji8)

```
 Windows PC                                   Linux PC
 ┌──────────────────────────┐   Wi-Fi/LAN    ┌───────────────────────┐
 │ Sanal monitör (VDD)      │                │                       │
 │   └─ Tuxtend ─ JPEG ─────┼──── TCP ──────▶│ Tuxtend               │
 │      "Ekranı gönder"     │   47800        │ "Ek monitör ol"       │
 └──────────────────────────┘                └───────────────────────┘
```

Windows'ta bir **sanal monitör** oluşturulur; Windows bunu gerçek bir ikinci ekran
sanır ve masaüstünü genişletir. Tuxtend o monitörü yakalayıp ağdan yollar, Linux'taki
Tuxtend tam ekran gösterir. Fareyi Windows'ta sağa kaydırınca Linux ekranına geçer,
pencereleri oraya sürükleyebilirsiniz.

**Tek uygulama, iki taraf:** aynı Tuxtend programı Windows'ta ekranı gönderir, Linux'ta
ek monitör olur. Tek dosya, kurulum yok, Python gerekmez.

| Windows — ekranı gönder | Linux — ek monitör ol |
|---|---|
| ![Windows'ta Tuxtend, anlık ağ kullanımı paneliyle yayın yaparken](docs/windows-send.png) | ![Linux'ta Tuxtend, ağdaki Windows bilgisayarı bulmuş](docs/linux-receive.png) |

## İndir

[**Releases**](https://github.com/digituvacom/tuxtend/releases/latest) sayfasından:

| Sistem | Dosya |
|--------|-------|
| Windows 10/11 (64 bit) | `Tuxtend.exe` |
| Linux (64 bit, x86) | `Tuxtend-linux-x64` |
| Linux (ARM64, ör. Raspberry Pi 4/5) | `Tuxtend-linux-arm64` |

## Sistem tepsisi ve dil

Tuxtend Windows ve Linux'ta sistem tepsisinde çalışmaya devam eder. Ana pencereyi kapattığınızda
etkin yayın veya ağ taraması durmaz; pencere tepsiye gizlenir. Tepsi simgesine tıklayarak pencereyi
geri getirebilirsiniz. Tepsi menüsünde **Tuxtend'ı aç**, **Yayını başlat / Durdur** (Windows) ve
**Çıkış** bulunur. Uygulamadan tamamen çıkmak için **Çıkış**'ı seçin. `--no-tray` bayrağı sistem
tepsisini kapatır ve pencere kapatıldığında uygulamadan çıkar.

Linux'ta sistem tepsisi StatusNotifierItem / AppIndicator kullanır. Uyumlu bir tepsi yöneticisi
olmayan masaüstlerinde (ör. AppIndicator uzantısı olmayan GNOME) pencereyi tepsiye gizleme
devre dışı kalır ve pencereyi kapatmak uygulamadan çıkar.

Arayüz İngilizce, Türkçe ve Basitleştirilmiş Çince olarak kullanılabilir. Varsayılan olarak
Windows ya da Linux'un arayüz dilini izler; sağ üst köşedeki **Dil** menüsünden değiştirebilirsiniz.
Seçiminiz ayar dosyasına kaydedilir.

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

## 2. Windows: ekranı gönderin

1. `Tuxtend.exe`'yi açın, **Ekranı gönder** sekmesinde sanal monitörü seçin
   (Tuxtend sanal monitörü kendisi bulup seçmeye çalışır).
2. **Yayını başlat**'a basın.
3. Windows Güvenlik Duvarı sorarsa **Özel ağlar** için izin verin.

**Ağ kullanımı** paneli o an, toplamda ve ortalama ne kadar veri gittiğini 60 saniyelik
grafik ve saniye saniye günlükle gösterir. Görüntü yerel ağda (modem / Wi-Fi) kalır,
internet kotanızdan düşmez.

Sormazsa (yönetici PowerShell'de):
```powershell
New-NetFirewallRule -DisplayName "Tuxtend" -Direction Inbound -Protocol TCP -LocalPort 47800 -Action Allow -Profile Private
```

## 3. Linux: ek monitör olun

```bash
chmod +x Tuxtend-linux-x64
./Tuxtend-linux-x64
```

**Ek monitör ol** sekmesinde Windows bilgisayar birkaç saniye içinde listede belirir;
çift tıklayın, ekran tam ekran açılır. Bulamazsa IP adresini elle girip **Bağlan**'a basın.

Kısayollar: **F** pencere / tam ekran, **Esc / Q** kapat.

- Otomatik bulma çalışmazsa ve `ufw` açıksa: `sudo ufw allow 47801/udp`
- Çok sade kurulumlarda eksik kütüphane hatası alırsanız:
  `sudo apt install libice6 libsm6 libfontconfig1`

## Performans

- Ekran Windows'un DXGI Desktop Duplication arayüzüyle yakalanır; yalnızca değişen bölgeler okunur.
- Görüntü yatay şeritlere bölünür, şeritler tüm işlemci çekirdeklerinde paralel sıkıştırılır ve çözülür.
- **Değişmeyen şeritler hiç gönderilmez:** yazı yazarken sadece o satır gider, durağan ekranda trafik neredeyse sıfırdır.
- Gigabit ethernette 1080p 60 fps (en kötü durum testinde, her kare tamamen değişirken bile ~60 fps).
- Uygulama içi istatistik satırı fps, Mbit/s ve kodlama süresini canlı gösterir.
- Wi-Fi yavaşsa **Görüntü kalitesi**'ni 50'ye, **Kare hızı**'nı 30'a indirin. Mümkünse iki cihazı da 5 GHz ağa bağlayın.

## Komut satırı (isteğe bağlı)

Açılışta otomatik başlatmak için:

```bash
./Tuxtend-linux-x64 --receive                       # ilk bulunan Windows'a bağlan
./Tuxtend-linux-x64 --receive --host 192.168.1.20   # belirli IP'ye bağlan
./Tuxtend-linux-x64 --no-tray                       # sistem tepsisi simgesi oluşturma
```
```powershell
Tuxtend.exe --send --monitor 2                      # 2 numaralı monitörü yayınla
Tuxtend.exe --no-tray                               # sistem tepsisi simgesi oluşturma
```

## Kaynaktan derleme

.NET 10 SDK gerekir (`winget install Microsoft.DotNet.SDK.10`). Uygulama C# + [Avalonia](https://avaloniaui.net/) ile yazıldı.

```powershell
powershell -ExecutionPolicy Bypass -File app\build.ps1   # dist\ altına win-x64, linux-x64, linux-arm64
```

Testleri çalıştırmak için:

```powershell
dotnet test tests\Tuxtend.Tests\Tuxtend.Tests.csproj
```

## Python sürümü (eski)

İlk sürüm `windows/sender.py` ve `linux/receiver.py` betikleri hâlâ çalışır ve yeni uygulamayla
uyumludur (Python gönderici → Tuxtend alıcı, Tuxtend gönderici → Python alıcı).

```powershell
cd windows; pip install -r requirements.txt; python sender.py --monitor 2
```
```bash
cd linux && ./start.sh
```

## Sınırlamalar

- Görüntü JPEG ile gider: ofis/kod/tarayıcı için çok iyi, oyun/video için gecikmeli olabilir.
- Linux ekranına dokunma/klavye girişi Windows'a gitmez (gerek de yok: fare ve klavye
  Windows'unki; ekran genişletildiği için fare Linux ekranına doğal olarak geçer).
- Şifreleme yok — yalnızca güvendiğiniz ev/ofis ağında kullanın.

## Daha yüksek performans gerekirse (hazır çözümler)

- **Sunshine (Windows) + Moonlight (Linux)** + yukarıdaki sanal monitör: H.264/H.265
  donanım kodlama, 60 fps, çok düşük gecikme.
- **spacedesk**: Windows'a kurulur, Linux'ta sadece tarayıcıdan HTML5 görüntüleyiciyle bağlanılır.

## Lisans

MIT · Digituva Yazılım

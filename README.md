<p align="center"><img src="logo/logo.png" width="160" alt="Göstergeler logosu"></p>

<h1 align="center">Göstergeler</h1>

<p align="center">Bilgisayarın sensörlerini masaüstünde, arkadan sarı ışıkla aydınlanan ibreli kadranlarda gösteren Windows paneli.</p>

![Ana panel](logo/ekran.png)

## Neler gösterir

- **İşlemci:** yük, sıcaklık, saat hızı, güç, her iş parçacığı için ayrı ibre
- **Ekran kartı:** yük, sıcaklık, sıcak nokta, saat hızı, güç, VRAM, gerilim, PCIe trafiği
- **Bellek ve disk:** RAM, sanal bellek, SSD sıcaklığı, okuma/yazma hızı, sürücü doluluğu
- **Ağ ve pil:** indirme, yükleme, pil doluluğu, akışı ve gerilimi

Sağ üstteki **ANA / TÜMÜ** anahtarı, bilgisayarda okunabilen bütün sensörleri tek tek açar.

## Kurulum

1. [Releases](../../releases) sayfasından `Gostergeler.exe` dosyasını indir ve bir klasöre koy. Kurulum gerekmez.
2. [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) programını çalıştır ve **Options → Remote Web Server → Run** seçeneğini aç (port 8085).
3. `Gostergeler.exe` dosyasını aç.

LibreHardwareMonitor olmadan da açılır, ama işlemci sıcaklığı ve gücü gibi değerler boş kalır.

Exe imzalı olmadığı için Windows ilk açılışta uyarı gösterebilir. İstersen kaynaktan kendin derleyebilirsin.

## Kullanım

| İşlem | Nasıl |
|---|---|
| Taşı | Paneli sürükle |
| Boyutlandır | Ctrl + fare tekerleği |
| Işık şiddeti, üstte tutma, otomatik başlatma, kapatma | Sağ tık |
| En düşük ve en yüksek değer | Fareyi kadranın üstünde beklet |

Ayarlar exe'nin yanındaki `ayarlar.ini` dosyasında durur.

## Hız

Yük, saat hızı, ekran kartı, bellek, disk ve ağ saniyede 30 kez doğrudan Windows'tan ve NVIDIA sürücüsünden okunur. İşlemci sıcaklığı ve gücü gibi değerler LibreHardwareMonitor'ün hızında, genelde saniyede bir yenilenir.

## Kaynaktan derleme

Windows ile gelen C# derleyicisi yeterli:

```powershell
powershell -ExecutionPolicy Bypass -File .\derle.ps1
```

## Bilinen sınırlar

- Windows 10/11, 64 bit.
- Ana panelin kadran aralıkları 16 GB RAM, 6 GB VRAM, 16 iş parçacığı ve NVIDIA ekran kartı olan bir dizüstüne göre ayarlı. Farklı donanımda `src/Panel.cs` içindeki ölçekleri değiştirmek gerekebilir.
- **TÜMÜ** görünümü aralıkları donanıma göre kendisi seçer.

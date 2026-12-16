# Uygulama kataloğu

13 Aralık 2026 tarihinde verilen 100 uygulamalık liste, mevcut katalog korunarak genişletildi.

- Ana kataloğa 73 yeni kayıt eklendi; toplam 98 kayıt var. Bunların 97'si `winget` kaynağından kuruluyor, mevcut SplitWire kaydı doğrudan GitHub indirmesi kullanıyor.
- Microsoft Store kataloğu (`Data/store_apps.json`) yalnızca Store'a özel / MSIX öncelikli **59 Store uygulamasını** A–Z sıralı olarak içerir (Winget kataloğuyla çakışan kopya kayıtlar tek kaynak ilkesi gereği ana katalogda tutulur).
- `msstore` kaynağında yer almayan veya bölgede/ön-yüklü olarak farklı dağıtımda olan 18 uygulama Store kataloğuna eklenmedi: Discord, Telegram Desktop, Krita, OneDrive, CrystalDiskMark ve Proton VPN zaten Winget kataloğunda yer alır; Microsoft Designer, Messenger, X, Reddit, Amazon Music, Twitch, Tubi, TickTick, Microsoft Whiteboard, BreeZip, ModernFlyouts ve Telefon Bağlantısı için `winget --source msstore` eşleşmesi bulunamadı.
- Verilen listedeki 98 uygulama ana katalog veya Store bölümünde bulunuyor.
- Mevcut dört sütun korundu: Tarayıcılar, Araçlar, Oyun Başlatıcıları, Uygulamalar. Arama alanıyla ad, açıklama veya kategori üzerinden filtrelenebilir.
- Tarayıcılar yalnızca web tarayıcılarını (7); Oyun Başlatıcıları oyun mağazası ve kütüphane istemcilerini (7) içerir. Sistem, donanım, disk, arşiv, dosya, ağ/VPN, güvenlik, ekran görüntüsü ve komut satırı geliştirici yardımcıları Araçlar altındadır (40). İletişim, medya, tasarım, ofis, not alma, bulut depolama, uzak masaüstü, geliştirme ve sanallaştırma yazılımları Uygulamalar altındadır (44). Her kategori kendi içinde alfabetik (A–Z) sıralıdır.

## Kaynak seçimi

Paket kimlikleri `winget search --source winget --id . --disable-interactivity` çıktısına karşı doğrulandı. Ana katalogdaki 97 Winget paketinin yükleyici manifesti [Microsoft Winget deposundan](https://github.com/microsoft/winget-pkgs) okundu. Paket sürümleri kataloğa sabitlenmedi; kurulumda Winget'in sunduğu sürüm kullanılır. Python için doğrulanan dal `Python.Python.3.15`, GIMP için `GIMP.GIMP.3`, mpv için resmi CI paketi `mpv-player.mpv-CI.MSVC` seçildi.

| Uygulama | Kaynak / durum |
| --- | --- |
| WhatsApp | Mevcut Store kaydı: `9NKSQGP7F2NH` |
| Spotify | Mevcut Store kaydı: `9NCBCSZSJRSB`. [Winget yükleyicisi](https://github.com/microsoft/winget-pkgs/blob/master/manifests/s/Spotify/Spotify/1.3.13.2972.g6a2b09afd11e/Spotify.Spotify.installer.yaml) yönetici olarak çalışmayı yasakladığından ana kataloğa eklenmedi. |
| Microsoft OneNote | Store: `XPFFZHVGQWWLHB`, yayıncı Microsoft Corporation |
| MusicBee | Store: `9P4CLT2RJ1RS`, yayıncı Steven Mayall |
| NVIDIA App | Store: `XP8CLZL93F5Z4P`; gösterilen yükleyici NVIDIA alan adından geliyor |
| DaVinci Resolve | Kontrol sırasında Winget ve Store aramalarında uygun paket bulunamadı; benzer adlı RPC eklentisi eklenmedi. |
| FreeFileSync | Kontrol sırasında Winget ve Store aramalarında uygun paket bulunamadı; eklenmedi. |

Yeni kayıtlarda özel kurulum klasörü desteği, yükleyici manifestinde açık `InstallLocation` anahtarı bulunan paketlerde etkinleştirildi. Diğer yeni kayıtlar varsayılan konumla kurulur; doğrulanmamış özel klasör parametreleri gönderilmez. Katalogda yer almak uygulamanın tüm özelliklerinin ücretsiz olduğu anlamına gelmez.

Doğrulama yalnızca paket kimliği, kaynak, manifest ve katalog/arayüz kontrollerini kapsar. Listedeki yazılımlar bu işlem sırasında kurulmadı.

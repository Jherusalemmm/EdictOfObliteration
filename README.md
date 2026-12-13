# Edict of Obliteration

**Edict of Obliteration**, `.NET 11` (`net11.0-windows`) WinForms ile geliştirilmiş, **sıfır çekirdek sürücülü** ve **yalnızca resmi Windows araçlarını** kullanan masaüstü sistem kontrol, yazılım kurulum, güncelleme ve bakım merkezidir.

## Temalar ve Dil Desteği

Üst çubuktaki dil düğmesiyle Türkçe ve İngilizce arasında geçiş yapabilir, **Tema ▾** düğmesinden dört görünümden birini seçebilirsiniz. Uygulama pencere konumunu korur ve geçiş sırasında UAC penceresini tekrar açmaz.
- **Diller:** Türkçe ve İngilizce (tüm arayüz, onay pencereleri, canlı loglar, kuyruk mesajları ve resmi Türkçe/İngilizce Adeptus Mechanicus yemini).
- **Cogitator 884-OMEGA (Warhammer 40K):** Koyu CRT ekran, fosfor yeşili, kararmış demir/pirinç perçinli çerçeveler ve Adeptus Mechanicus açılış yemini.
- **Retro Classic 98 (Klasik Windows 95/98):** 3D kabartmalı klasik gri kasa, lacivert başlık çubuğu, yüksek kontrastlı beyaz listeler (bu temada açılış yemini otomatik atlanır).
- **Yuki.** Açık pastel lila zemin, kırık beyaz paneller, koyu mor metin ve lila seçim vurguları.
- **Sade.** Sıcak bej zemin, koyu metin ve mavi vurgular. Ana işlem düğmeleri dolgu rengiyle, seçili sekme açık maviyle belirginleşir.

## Özellikler
- **Sol Sistem Kontrol Paneli:**
  - **Kapanma Zamanlayıcı:** Süreli kapatma (`shutdown.exe`), hızlı dakika butonları ve canlı geri sayım.
  - **Güç Planı Değiştirme:** Resmi `powercfg` üzerinden tek tıkla güç planı geçişi.
  - **Diskler & Sistem Bileşenleri:** Takılı disk doluluk çubukları ve WMI donanım özeti (İşletim Sistemi, İşlemci, Anakart, Ekran Kartı, RAM).
  - **DNS & Ağ Sıfırlama:** Aktif ağ bağdaştırıcısı için Cloudflare / Google / Quad9 / DHCP profilleri (`netsh`) ve onaylı ağ sıfırlama (`winsock` + `int ip` + `flushdns`). Bir adım başarısız olursa uygulama eksik kalan adımı bildirir.
- **Üst Canlı Telemetri Barı (2×4):**
  - Sıfır çekirdek sürücüsüyle arka planda çalışan canlı metrikler: `CPU Hızı (GHz)`, `CPU Kullanımı`, `GPU Sıcaklık` (AMD ADL2 / NVIDIA NVML), `GPU Kullanımı`, `RAM Kullanımı`, `Ana SSD`, `Ağ Kullanımı` ve `Açık Kalma`.
- **Merkezi Sıra Motorlu Yazılım, Güncelleme & Bakım Merkezi:**
  - **Merkezi İşlem Kuyruğu:** Uygulamanın başlattığı Winget, Microsoft Store, Windows Update, DISM/SFC ve temizlik görevleri tek tek yürütülür. Bekleyen işler iptal edilebilir. Kuyrukta iş varken kullanıcı tarafından uygulamanın kapatılması engellenir; Windows'un kapanışı engellenmez.
  - **Winget Kurulum & Yönetim:** 98 kayıtlık kategori panosu, kurulu tarama, seçerek güncelleme, onaylı kaldırma ve desteklenen yükleyicilerde özel kurulum konumu. Paketlerin kaynak ve uyumluluk notları [katalog notlarında](docs/CATALOG.md) bulunur.
  - **Microsoft Store (`--source msstore`):** Hazır ikonlu Store kataloğu, canlı Store arama ve seçerek güncelleme.
  - **Windows Update (Resmi WUA COM API):** Eksik yazılım güncellemelerini tarama, indirme ve kurulum; zorla yeniden başlatma yapmaz.
  - **Bakım, Onarım & Alan Açma:** Açıklayıcı onay pencereleriyle `DISM /RestoreHealth`, `SFC /scannow`, 8 resmi Windows yönetim kısayolu, 6 güvenli geçici dosya temizlik kategorisi (`ReparsePoint` korumalı), resmi Geri Dönüşüm Kutusu temizliği, `DISM /StartComponentCleanup` ve `Hazırda Bekletme (hiberfil.sys)` aç/kapat.

## Güvenlik ve Stabilite İlkeleri
- **Çekirdek (kernel) sürücüsü içermez** (WinRing0, LibreHardwareMonitor vb. kullanılmaz).
- **Kayıt Defteri'ne (Registry) müdahale etmez** (tercihler yalnızca `%LocalAppData%\SistemKontrolMerkezi\` altında düz dosya olarak saklanır).
- **Resmi kaynak kilidi:** Winget ve Microsoft Store kurulumları `--exact`, `--source winget|msstore` ve hash doğrulaması aktif olarak çalışır; `--ignore-security-hash` veya `--force` kullanılmaz.
- **Doğrudan GitHub sürüm indirimi:** Resmi Winget deposunda bulunmayan katalog girdileri yalnızca kullanıcı onayıyla yerleşik `System32\curl.exe` (`--proto =https`) üzerinden `İndirilenler` klasörüne indirilir, SHA-256 özeti loga yazılır ve sessiz otomatik kurulum yapılmaz.

## Sistem Gereksinimleri ve Çalıştırma
- **İşletim Sistemi:** Microsoft'un .NET 11 için desteklediği Windows 10 veya Windows 11 sürümlerinden biri (64 bit, `win-x64`). [Desteklenen Windows sürümleri](https://github.com/dotnet/core/blob/main/release-notes/11.0/supported-os.md#windows)
- **Yetki:** Ağ (`netsh`), güç planı (`powercfg`), sistem onarımı (`DISM`/`SFC`) ve temizlik işlemleri için Yönetici yetkisi gerekir (manifest ile otomatik istenir).
- **Dağıtım:** Windows x64 için .NET 11 içeren tek EXE hazırlanır; ayrıca çalışma zamanı kurulumu gerekmez. Paket hazırlama ve GitHub sürüm yayımlama adımları [yayın rehberinde](docs/RELEASING.md) bulunur. İlk dağıtımda güncelleme ayarı ve düzenlenebilir kataloglar için ZIP paketinin tamamını kullanın.
- **Kataloglar:** Uygulama, yanındaki `Data\` klasöründeki JSON dosyalarını öncelikli okur. Dış katalog eksik, okunamaz veya geçersizse gömülü kopyayı kullanır.
- **Windows SmartScreen Notu:** Uygulama ticari dijital kod imzalama sertifikası içermediği için ilk çalıştırmada Windows SmartScreen uyarısı çıkabilir; *"Ek bilgi → Yine de çalıştır"* seçeneği ile devam edebilirsiniz.

## Otomatik kontroller

Windows üzerinde .NET 11 SDK ile proje kökünde `dotnet run --project tests/Checks -c Release` komutunu çalıştırın. Kontroller katalogları, işlem başlatma koşullarını, görev kuyruğunu, DNS komutlarını ve geçici test dosyaları üzerinde silme/taşıma/aynı içerik tespitini sınar. Kullanıcının İndirilenler klasöründeki dosyalara dokunmaz. Yayın iş akışı ayrıca örnek bir sürüm numarasının derlemeye aktarıldığını doğrular.

Arayüz testini etkileşimli Windows oturumunda `dotnet run --project tests/UiChecks -c Debug` ile çalıştırın. Dört tema ve iki dilde ana pencereyi ekran dışında üçer kez açar. Her açılışta on alt sekmenin görünürlüğünü denetler, kapanışta kaynak kullanımını raporlar. Sensörlerin bulunabilirliği donanıma bağlıdır. Bu test yönetici izni isteyen başlangıç akışını ve tercihlerin diske kaydedilmesini kapsamaz.

Arayüz testi ayrıca aktif işlem sırasında kullanıcı kapanışının engellendiğini, boşta kapanışın ve Windows kapanışının engellenmediğini doğrular. Yalnızca bu kontrolü çalıştırmak için `dotnet run --project tests/UiChecks -c Debug -- --close-only` kullanabilirsiniz.

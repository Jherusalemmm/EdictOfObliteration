# Windows sürümü yayımlama

GitHub hesabı ve depo hazır olduğunda `Data/updates.json` içindeki `repository` alanına `kullanıcı/depo` yazın. Kaynak dosya `src/SistemKontrolMerkezi/Data/updates.json` konumundadır. Gizli anahtar veya erişim belirteci koymayın. Güncelleme kontrolü herkese açık GitHub Releases kullanır.

## Paket hazırlama

Yerel .NET 11 SDK ile depo kökünde çalıştırın:

```powershell
./scripts/Publish-Release.ps1 -Version 1.0.1 -Repository kullanici/depo
```

Alternatif olarak GitHub Actions içinde **Prepare Windows release** iş akışını çalıştırıp sürüm numarasını girin. İş akışı paket üretir; kendiliğinden yayın yapmaz. Oluşan `windows-release` artifact dosyasını indirin.

## GitHub Releases

1. Yeni bir Release açın. Etiket `v1.0.1` gibi paketle aynı sürüm olmalıdır.
2. EXE, `EdictOfObliteration.exe.sha256` ve sürümlü ZIP dosyasını ekleyin.
3. Sürüm notlarını yazın, paketleri kontrol edin ve kararlı sürüm olarak yayımlayın.

EXE .NET 11'i içerir ve Windows x64 içindir. İlk dağıtımda ZIP kullanın; dış Data katalogları ve güncelleme ayarı böylece birlikte gelir. Sonraki güncelleme yalnızca yeni EXE indirir; kullanıcı kataloglarını değiştirmez. Yeni EXE'yi mevcut Data klasörünün yanında kullanın.

## Uygulama içinden güncelleme

Alt çubuktaki **Uygulamayı güncelle** düğmesi son kararlı sürümü kontrol eder. Daha yeni sürüm varsa onay ve kayıt konumu ister. İndirme ayrı geçici dosyada tamamlanıp boyut ve SHA-256 eşleşmesinden sonra seçilen konuma taşınır. Kullanıcı devam eden işleri bitirip eski uygulamayı kapatarak yeni EXE'yi açar.

SHA-256 indirme bütünlüğünü kontrol eder; yayıncıya ait dijital imza değildir. Kesilen indirme mevcut uygulamayı değiştirmez. Taslak ve ön sürümler bu akışa dahil değildir.

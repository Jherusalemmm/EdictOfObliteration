using Microsoft.Win32;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

public sealed partial class AdvancedSystemService
{
    private static readonly Dictionary<string, HashSet<string>> Presets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Standard"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "WPFTweaksRestorePoint", "WPFTweaksActivity", "WPFTweaksConsumerFeatures",
            "WPFTweaksDisableExplorerAutoDiscovery", "WPFTweaksWPBT", "WPFTweaksLocation",
            "WPFTweaksServices", "WPFTweaksTelemetry", "WPFTweaksDeliveryOptimization",
            "WPFTweaksDiskCleanup", "WPFTweaksDeleteTempFiles", "WPFTweaksEndTaskOnTaskbar"
        },
        ["Minimal"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "WPFTweaksConsumerFeatures", "WPFTweaksWPBT", "WPFTweaksServices", "WPFTweaksTelemetry"
        },
        ["Advanced"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "WPFTweaksRestorePoint", "WPFTweaksActivity", "WPFTweaksConsumerFeatures",
            "WPFTweaksDisableExplorerAutoDiscovery", "WPFTweaksWPBT", "WPFTweaksLocation",
            "WPFTweaksServices", "WPFTweaksTelemetry", "WPFTweaksDeliveryOptimization",
            "WPFTweaksDeleteTempFiles", "WPFTweaksEndTaskOnTaskbar", "WPFTweaksDisableStoreSearch",
            "WPFTweaksRevertStartMenu", "WPFTweaksWidget", "WPFTweaksWindowsAI", "WPFTweaksRightClickMenu"
        }
    };

    private static readonly IReadOnlyList<AdvancedTweakItem> Tweaks =
    [
        // ==================== 1. TEMEL İNCE AYARLAR (Essential Tweaks — 18) ====================
        new("WPFTweaksRestorePoint", AdvancedTweakGroup.Essential,
            "Geri Yükleme Noktası Oluştur", "Create Restore Point",
            "İnce ayarlara başlamadan önce Windows Sistem Geri Yükleme noktası oluşturur.",
            "Creates a Windows System Restore point before applying tweaks.",
            "Uygularsanız ne olur? Değişikliklerden memnun kalmazsanız Windows'u tek adımda bu ana geri döndürebilirsiniz. Sistem Koruması kapalıysa etkinleştirmeyi dener.",
            "What happens? Lets you roll Windows back to this exact state if anything feels off.",
            "Oluşturulan geri yükleme noktası sistemde güvenle saklanır; geri alma gerektirmez.",
            "The created restore point stays safely stored; no undo needed.",
            [], CommandActionId: "restore-point"),

        new("WPFTweaksTelemetry", AdvancedTweakGroup.Essential,
            "Telemetriyi Kapat", "Disable Telemetry",
            "Windows tanılama verisi toplamayı ve bağlı telemetri hizmetlerini en düşük düzeye indirir.",
            "Reduces Windows diagnostic telemetry and disables telemetry services.",
            "Kapatırsanız ne olur? Arka planda Microsoft'a giden tanılama trafiği azalır. Windows Update ve güvenlik yamaları normal çalışır; yalnızca Windows Insider önizleme sürümleri telemetri isteyebilir.",
            "What happens? Minimizes background diagnostic data sent to Microsoft. Windows Update keeps working normally.",
            "Varsayılana döndürdüğünüzde tanılama düzeyi ve DiagTrack hizmeti eski hâline döner.",
            "Restoring default re-enables standard telemetry and the DiagTrack service.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", RegistryValueKind.DWord, 0, 3, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", RegistryValueKind.DWord, 0, 3, DeleteOnRevert: true),
                new(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338393Enabled", RegistryValueKind.DWord, 0, 1),
                new(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353694Enabled", RegistryValueKind.DWord, 0, 1),
                new(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353696Enabled", RegistryValueKind.DWord, 0, 1),
                new(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", RegistryValueKind.DWord, 0, null, DeleteOnRevert: true)
            ],
            Services: [new("DiagTrack", "disabled", "auto"), new("dmwappushservice", "disabled", "demand")]),

        new("WPFTweaksActivity", AdvancedTweakGroup.Essential,
            "Etkinlik Geçmişini Kapat", "Disable Activity History",
            "Windows'un açtığınız uygulama ve belge geçmişini kaydedip eşitlemesini kapatır.",
            "Disables Windows activity history tracking and cloud sync.",
            "Kapatırsanız ne olur? Kullanım geçmişiniz Microsoft hesabınıza gönderilmez; cihazlar arası 'kaldığın yerden devam et' özelliği kapanır. Programlara zararı yoktur.",
            "What happens? Stops recording/syncing activity history to Microsoft. Cross-device resume is disabled.",
            "Varsayılana döndürdüğünüzde etkinlik geçmişi kaydı yeniden izinli olur.",
            "Restoring default re-enables activity history tracking.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed", RegistryValueKind.DWord, 0, 1, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", RegistryValueKind.DWord, 0, 1, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", RegistryValueKind.DWord, 0, 1, DeleteOnRevert: true)
            ]),

        new("WPFTweaksLocation", AdvancedTweakGroup.Essential,
            "Konum İzlemeyi Kapat", "Disable Location Tracking",
            "Windows konum sensörünü, harita otomatik güncellemelerini ve konum hizmetini kapatır.",
            "Disables Windows location sensors, map auto-updates, and the location service.",
            "Kapatırsanız ne olur? Uygulamalar coğrafi konumunuzu okuyamaz. Hava durumu, harita veya 'Cihazımı Bul' gibi konum isteyen özellikler otomatik konum alamaz.",
            "What happens? Apps cannot read your location. Weather, Maps, and 'Find My Device' will not auto-detect location.",
            "Varsayılana döndürdüğünüzde konum izni ve lfsvc hizmeti yeniden açılır.",
            "Restoring default re-enables location consent and the lfsvc service.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "Value", RegistryValueKind.String, "Deny", "Allow"),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Sensor\Overrides\{BFA794E4-F964-4FDB-90F6-51056BFE4B44}", "SensorPermissionState", RegistryValueKind.DWord, 0, 1),
                new(RegistryHive.LocalMachine, @"SYSTEM\Maps", "AutoUpdateEnabled", RegistryValueKind.DWord, 0, 1)
            ],
            Services: [new("lfsvc", "disabled", "demand")]),

        new("WPFTweaksHiber", AdvancedTweakGroup.Essential,
            "Hazırda Bekletmeyi (Hibernation) Kapat", "Disable Hibernation",
            "Hazırda bekletme modunu kapatır ve C: sürücüsündeki hiberfil.sys dosyasını kaldırır.",
            "Disables Hibernation and frees disk space used by hiberfil.sys.",
            "Kapatırsanız ne olur? RAM boyutunuz kadar (genellikle 6–16 GB) disk alanı açılır ve Hızlı Başlatma da kapanır. Dizüstü bilgisayarda pili bitmeden derin uykuya alma (Hibernate) özelliğini kullanıyorsanız kapatmayın.",
            "What happens? Frees several GB on C: (hiberfil.sys) and disables Fast Startup. Keep enabled on laptops if you use Hibernate.",
            "Varsayılana döndürdüğünüzde powercfg /h on ile Hazırda Bekletme yeniden açılır.",
            "Restoring default re-enables Hibernation via powercfg /h on.",
            [
                new(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HibernateEnabled", RegistryValueKind.DWord, 0, 1),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\FlyoutMenuSettings", "ShowHibernateOption", RegistryValueKind.DWord, 0, 1)
            ], CommandActionId: "hibernation"),

        new("WPFTweaksWidget", AdvancedTweakGroup.Essential,
            "Widget'ları (Haberler ve İlgi Alanları) Kapat", "Disable Widgets",
            "Görev çubuğundaki Widget / Haberler panelini ve arka plan akışını kapatır.",
            "Disables the Windows 11 Widgets / News feed panel and background refresh.",
            "Kapatırsanız ne olur? Görev çubuğundaki hava durumu/haber simgesi kalkar ve arka planda çalışan WebView2 RAM tüketimi azalır.",
            "What happens? Removes the taskbar Widgets/News button and stops its background WebView2 RAM usage.",
            "Varsayılana döndürdüğünüzde Widget ilkesi kaldırılır ve panel tekrar açılabilir.",
            "Restoring default removes the Widgets policy so the panel can be re-enabled.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", RegistryValueKind.DWord, 0, 1, DeleteOnRevert: true),
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", RegistryValueKind.DWord, 0, 1)
            ], RequiresExplorerRestart: true),

        new("WPFTweaksRevertStartMenu", AdvancedTweakGroup.Essential,
            "Başlat Menüsü Klasik Düzenini Aç", "Enable Previous Start Menu Layout",
            "Windows 11 24H2+ yeni Başlat menüsü yerine önceki klasik düzeni etkinleştirir.",
            "Reverts to the previous Windows 11 Start Menu layout.",
            "Uygularsanız ne olur? Başlat menüsü önceki sade düzenine döner. Etki için Dosya Gezgini veya oturum yeniden başlatılmalıdır.",
            "What happens? Switches the Start Menu back to the previous layout after restarting Explorer.",
            "Varsayılana döndürdüğünüzde güncel Windows Başlat menüsü düzeni geri gelir.",
            "Restoring default returns to the current Windows Start Menu layout.",
            [
                new(RegistryHive.LocalMachine, @"SYSTEM\ControlSet001\Control\FeatureManagement\Overrides\8\3036241548", "EnabledState", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true)
            ], RequiresExplorerRestart: true),

        new("WPFTweaksDisableStoreSearch", AdvancedTweakGroup.Essential,
            "Store Önerilen Arama Sonuçlarını Kapat", "Disable Store Recommended Search",
            "Dosya/uygulama aramalarında Microsoft Store reklam ve öneri bağlantılarını gizler.",
            "Hides Microsoft Store app suggestions in Windows Search.",
            "Kapatırsanız ne olur? Windows araması yalnızca kurulu programları gösterir; Store mağazasının kendisi normal çalışmaya devam eder.",
            "What happens? Search shows installed apps instead of Store promos; Microsoft Store itself still works normally.",
            "Varsayılana döndürdüğünüzde arama önerileri eski hâline döner.",
            "Restoring default re-enables Store search recommendations.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\SearchSettings", "IsDynamicSearchBoxEnabled", RegistryValueKind.DWord, 0, 1)
            ]),

        new("WPFTweaksServices", AdvancedTweakGroup.Essential,
            "Gereksiz Hizmetleri Elle (Manual) Yap", "Set Non-Essential Services to Manual",
            "Sürekli otomatik başlayan yardımcı hizmetleri (Fax, Harita, Uzak Kayıt, Yazdırma vb. dışı güvenli grup) 'Elle' moduna alır.",
            "Sets safe non-essential background services to Manual startup instead of Automatic.",
            "Uygularsanız ne olur? Bu hizmetler Windows açılışında boşuna RAM tüketmez; ihtiyaç duyan bir program açıldığında Windows bunları otomatik başlatır. Hiçbir hizmet tamamen silinmez.",
            "What happens? Services only start on demand instead of at boot, lowering idle RAM usage without breaking apps.",
            "Varsayılana döndürdüğünüzde hizmetlerin başlangıç türü önceki ayarına döner.",
            "Restoring default resets the affected services' startup modes.",
            [],
            Services: [
                new("SysMain", "demand", "auto"),
                new("WpcMonSvc", "demand", "demand"),
                new("MapsBroker", "demand", "auto"),
                new("RemoteRegistry", "disabled", "disabled"),
                new("WerSvc", "demand", "demand")
            ]),

        new("WPFTweaksConsumerFeatures", AdvancedTweakGroup.Essential,
            "Tüketici Özelliklerini (Önerilen Uygulamalar) Kapat", "Disable Consumer Features",
            "Windows'un arka planda otomatik sponsorlu/önerilen uygulama ve oyun kurmasını engeller.",
            "Prevents Windows from silently installing promoted/suggested Store apps.",
            "Kapatırsanız ne olur? Yeni kullanıcı oturumlarında veya güncellemelerde Başlat menüsüne kendiliğinden reklam uygulamaları eklenmez.",
            "What happens? Stops Windows from auto-installing promoted apps on updates or new accounts.",
            "Varsayılana döndürdüğünüzde Windows tüketici önerileri politikası kaldırılır.",
            "Restoring default removes the DisableWindowsConsumerFeatures policy.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true)
            ]),

        new("WPFTweaksDeliveryOptimization", AdvancedTweakGroup.Essential,
            "Teslim En İyileştirmeyi (P2P Güncelleme) Kapat", "Disable Delivery Optimization (P2P)",
            "Windows güncellemelerinin internet üzerinden başka bilgisayarlarla P2P paylaşılmasını kapatır.",
            "Disables P2P Windows Update sharing over the internet (keeps local/direct downloads).",
            "Kapatırsanız ne olur? Windows güncellemeleri yalnızca doğrudan Microsoft sunucularından indirilir; yükleme (upload) bant genişliğiniz diğer kullanıcılara harcanmaz.",
            "What happens? Updates download directly from Microsoft without consuming your upload bandwidth for P2P peers.",
            "Varsayılana döndürdüğünüzde yerel/P2P Teslim En İyileştirme modu (1) geri yüklenir.",
            "Restoring default sets Delivery Optimization back to mode 1.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Config", "DODownloadMode", RegistryValueKind.DWord, 0, 1)
            ]),

        new("WPFTweaksDisableBitLocker", AdvancedTweakGroup.Essential,
            "BitLocker Otomatik Cihaz Şifrelemeyi Kapat", "Prevent Automatic BitLocker Encryption",
            "Yeni oturumlarda Windows'un diski kullanıcıya sormadan otomatik BitLocker ile şifrelemesini engeller.",
            "Prevents Windows from automatically enabling BitLocker device encryption without asking.",
            "Uygularsanız ne olur? Mevcut şifreli diskinizin şifresini çözmez, yalnızca Windows'un habersiz otomatik şifreleme başlatmasını engeller.",
            "What happens? Does not decrypt already encrypted drives; prevents Windows from auto-encrypting unexpectedly.",
            "Varsayılana döndürdüğünüzde otomatik cihaz şifreleme engeli kaldırılır.",
            "Restoring default removes the PreventDeviceEncryption key.",
            [
                new(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\BitLocker", "PreventDeviceEncryption", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true)
            ]),

        new("WPFTweaksEndTaskOnTaskbar", AdvancedTweakGroup.Essential,
            "Görev Çubuğundan Görevi Sonlandır", "Enable End Task on Taskbar",
            "Görev çubuğundaki uygulama simgesine sağ tıklandığında 'Görevi sonlandır' seçeneğini ekler.",
            "Adds 'End task' directly to Windows 11 taskbar right-click menus.",
            "Açarsanız ne olur? Donan bir programı Görev Yöneticisi'ni açmadan doğrudan görev çubuğundan kapatabilirsiniz. Riski yoktur.",
            "What happens? Lets you force-close unresponsive apps right from the taskbar.",
            "Varsayılana döndürdüğünüzde seçenek görev çubuğu menüsünden kaldırılır.",
            "Restoring default removes 'End task' from taskbar context menus.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarDeveloperSettings", "TaskbarEndTask", RegistryValueKind.DWord, 1, 0, DeleteOnRevert: true)
            ]),

        new("WPFTweaksWPBT", AdvancedTweakGroup.Essential,
            "WPBT (Anakart Yazılım Enjeksiyonu) Kapat", "Disable WPBT",
            "Anakart BIOS/UEFI'sinin Windows açılışında üretici yazılımlarını otomatik yüklemesini engeller.",
            "Prevents motherboard firmware from auto-injecting vendor bloatware via WPBT.",
            "Kapatırsanız ne olur? Temiz Windows kurulumunda anakartın kendiliğinden yardımcı yazılım kurması engellenir; güvenlik artar ve normal sürücülere zarar vermez.",
            "What happens? Blocks firmware-injected vendor apps at boot, improving security without harming drivers.",
            "Varsayılana döndürdüğünüzde WPBT yürütme engeli kaldırılır.",
            "Restoring default removes the DisableWpbtExecution value.",
            [
                new(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager", "DisableWpbtExecution", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true)
            ]),

        new("WPFTweaksPreventDeviceMetadataFromNetwork", AdvancedTweakGroup.Essential,
            "Cihaz Yardımcı Uygulama İndirmelerini Engelle", "Prevent Device Companion Apps",
            "Donanım takıldığında Windows'un internetten otomatik üretici yardımcı uygulaması indirmesini engeller.",
            "Stops Windows from downloading vendor companion apps automatically when hardware is plugged in.",
            "Uygularsanız ne olur? Fare, klavye veya yazıcı taktığınızda sürücü normal kurulur fakat istenmeyen üretici paketleri otomatik inmez.",
            "What happens? Hardware drivers still install normally, but automatic vendor companion apps are skipped.",
            "Varsayılana döndürdüğünüzde ağdan cihaz üst verisi indirme yeniden açılır.",
            "Restoring default removes PreventDeviceMetadataFromNetwork.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Device Metadata", "PreventDeviceMetadataFromNetwork", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true)
            ]),

        new("WPFTweaksDiskCleanup", AdvancedTweakGroup.Essential,
            "Windows Disk Temizleme Aracını Çalıştır", "Run Windows Disk Cleanup",
            "Windows yerleşik cleanmgr.exe aracını standart temizlik profiliyle çalıştırır.",
            "Runs built-in Windows Disk Cleanup (cleanmgr.exe).",
            "Uygularsanız ne olur? Eski Windows geçici dosyaları ve önbellekler güvenli şekilde temizlenir. Kişisel belgelerinize dokunulmaz.",
            "What happens? Safely cleans temporary Windows files without touching personal documents.",
            "Tek seferlik temizlik işlemidir; geri alma gerektirmez.",
            "One-time cleanup operation; no undo required.",
            [], CommandActionId: "disk-cleanup"),

        new("WPFTweaksDeleteTempFiles", AdvancedTweakGroup.Essential,
            "Geçici Dosyaları (Temp) Temizle", "Remove Temporary Files",
            "Kullanıcı ve Windows Temp klasörlerindeki kilitli olmayan geçici dosyaları güvenli şekilde temizler.",
            "Safely removes unlocked temporary files in user and Windows Temp folders.",
            "Uygularsanız ne olur? Kullanımda olmayan geçici artıklar silinerek disk alanı açılır; çalışan programların kilitli dosyaları ve sembolik bağlantılar (ReparsePoint) atlanır.",
            "What happens? Frees space from unused temp files while skipping locked files and reparse points.",
            "Tek seferlik temizlik işlemidir; geri alma gerektirmez.",
            "One-time cleanup operation; no undo required.",
            [], CommandActionId: "delete-temp"),

        new("WPFTweaksDisableExplorerAutoDiscovery", AdvancedTweakGroup.Essential,
            "Dosya Gezgini Otomatik Klasör Algılamayı Kapat", "Disable Explorer Auto Folder Discovery",
            "Dosya Gezgini'nin her klasörün türünü (Resim/Müzik/Video) tek tek tarayıp görünümü değiştirmesini kapatır.",
            "Stops File Explorer from auto-detecting folder types and slowing down large folders.",
            "Kapatırsanız ne olur? Özellikle çok dosya içeren İndirilenler ve medya klasörleri çok daha hızlı açılır; tüm klasörler tutarlı 'Genel Öğeler' görünümünde kalır.",
            "What happens? Large folders open much faster and keep a consistent General Items view.",
            "Varsayılana döndürdüğünüzde otomatik klasör türü algılama yeniden açılır.",
            "Restoring default removes the FolderType override.",
            [
                new(RegistryHive.CurrentUser, @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell", "FolderType", RegistryValueKind.String, "NotSpecified", null, DeleteOnRevert: true)
            ], RequiresExplorerRestart: true),

        // ==================== 2. GELİŞMİŞ İNCE AYARLAR — DİKKAT (Advanced Tweaks — 20) ====================
        new("WPFTweaksRightClickMenu", AdvancedTweakGroup.Advanced,
            "Windows 11 Klasik Sağ Tık Menüsü", "Windows 11 Classic Context Menu",
            "Windows 11'de 'Daha fazla seçenek göster' olmadan tam sağ tık menüsünü açar.",
            "Restores the full classic right-click context menu on Windows 11.",
            "Uygularsanız ne olur? Sağ tıkladığınızda 7-Zip, WinRAR, Notepad++ gibi tüm seçenekler doğrudan görünür. Dosya Gezgini yeniden başlatılınca aktif olur.",
            "What happens? All right-click entries show immediately without clicking 'Show more options'.",
            "Varsayılana döndürdüğünüzde Windows 11 modern sağ tık menüsü geri gelir.",
            "Restoring default brings back the modern Windows 11 compact context menu.",
            [
                new(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "", RegistryValueKind.String, "", null, DeleteSubKeyOnRevert: true)
            ], RequiresExplorerRestart: true),

        new("WPFTweaksWindowsAI", AdvancedTweakGroup.Advanced,
            "Windows Copilot ve AI Özelliklerini Kapat", "Disable Windows Copilot & AI",
            "Windows Copilot, Recall ve görev çubuğu yapay zekâ entegrasyonunu ilke üzerinden kapatır.",
            "Disables Windows Copilot and Recall via official Windows Group Policy keys.",
            "Kapatırsanız ne olur? Görev çubuğundaki Copilot düğmesi ve arka plan yapay zekâ bileşenleri devre dışı kalır. Tarayıcıdaki ChatGPT/Claude gibi web araçlarını etkilemez.",
            "What happens? Turns off Windows Copilot and Recall policies. Does not affect web AI tools.",
            "Varsayılana döndürdüğünüzde Copilot ve Recall kısıtlama ilkeleri kaldırılır.",
            "Restoring default removes the Copilot and Recall disable policies.",
            [
                new(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true),
                new(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true)
            ], RequiresExplorerRestart: true),

        new("WPFTweaksEdgeDebloat", AdvancedTweakGroup.Advanced,
            "Microsoft Edge Sadeleştirme (Debloat)", "Microsoft Edge Debloat",
            "Edge içindeki kenar çubuğu, öneriler, ilk çalıştırma ekranı ve telemetriyi ilke üzerinden kapatır.",
            "Disables Edge sidebar, recommendations, first-run clutter, and telemetry via Edge policies.",
            "Uygularsanız ne olur? Edge kaldırılmaz (WebView2 kullanan Windows uygulamaları bozulmaz), yalnızca gereksiz reklam/kenar çubuğu özellikleri kapanır.",
            "What happens? Keeps Edge/WebView2 intact while disabling telemetry, sidebar clutter, and promos.",
            "Varsayılana döndürdüğünüzde tüm Edge ilke anahtarları temizlenir.",
            "Restoring default removes the Edge debloat policy keys.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\EdgeUpdate", "CreateDesktopShortcutDefault", RegistryValueKind.DWord, 0, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "PersonalizationReportingEnabled", RegistryValueKind.DWord, 0, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "ShowRecommendationsEnabled", RegistryValueKind.DWord, 0, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "HideFirstRunExperience", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "UserFeedbackAllowed", RegistryValueKind.DWord, 0, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "DiagnosticData", RegistryValueKind.DWord, 0, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "EdgeShoppingAssistantEnabled", RegistryValueKind.DWord, 0, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled", RegistryValueKind.DWord, 0, null, DeleteOnRevert: true)
            ]),

        new("WPFTweaksBraveDebloat", AdvancedTweakGroup.Advanced,
            "Brave Tarayıcı Sadeleştirme (Debloat)", "Brave Browser Debloat",
            "Brave içindeki Rewards, Cüzdan, VPN, Leo AI, Haberler ve telemetriyi ilke üzerinden kapatır.",
            "Disables Brave Rewards, Wallet, VPN, AI Chat, News, and telemetry via Brave policies.",
            "Uygularsanız ne olur? Brave çok daha sade ve hızlı bir tarayıcıya dönüşür. Brave Rewards veya kripto cüzdanını kullanıyorsanız bu ayarı seçmeyin.",
            "What happens? Turns off Brave crypto/VPN/AI extras for a cleaner browser. Skip if you use Brave Rewards or Wallet.",
            "Varsayılana döndürdüğünüzde Brave ilke anahtarları silinir.",
            "Restoring default removes the Brave policy entries.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\BraveSoftware\Brave", "BraveRewardsDisabled", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\BraveSoftware\Brave", "BraveWalletDisabled", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\BraveSoftware\Brave", "BraveVPNDisabled", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\BraveSoftware\Brave", "BraveAIChatEnabled", RegistryValueKind.DWord, 0, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\BraveSoftware\Brave", "BraveNewsDisabled", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\BraveSoftware\Brave", "BraveStatsPingEnabled", RegistryValueKind.DWord, 0, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\BraveSoftware\Brave", "BraveP3AEnabled", RegistryValueKind.DWord, 0, null, DeleteOnRevert: true),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\BraveSoftware\Brave", "MetricsReportingEnabled", RegistryValueKind.DWord, 0, null, DeleteOnRevert: true)
            ]),

        new("WPFTweaksRemoveHomeAndGallery", AdvancedTweakGroup.Advanced,
            "Dosya Gezgini Giriş & Galeri Gizle", "Hide Explorer Home & Gallery",
            "Dosya Gezgini sol menüsündeki 'Giriş' ve 'Galeri' öğelerini gizleyip doğrudan 'Bu Bilgisayar' ile açar.",
            "Hides Home & Gallery in File Explorer and opens directly to This PC.",
            "Uygularsanız ne olur? Dosya Gezgini açıldığında doğrudan sürücülerinizi ('Bu Bilgisayar') görürsünüz. Hiçbir fotoğrafınız veya dosyanız silinmez.",
            "What happens? Explorer opens directly to This PC without clutter; no files or photos are deleted.",
            "Varsayılana döndürdüğünüzde Giriş ve Galeri görünümü geri gelir.",
            "Restoring default brings back Explorer Home and Gallery.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo", RegistryValueKind.DWord, 1, 2)
            ], RequiresExplorerRestart: true),

        new("WPFTweaksDisplay", AdvancedTweakGroup.Advanced,
            "Görsel Efektleri En İyi Performansa Al", "Set Visual Effects to Best Performance",
            "Pencere gölgeleri ve animasyonları kapatıp yazı tipi yumuşatmayı koruyarak masaüstünü hızlandırır.",
            "Disables heavy window animations and shadows while keeping font smoothing crisp.",
            "Uygularsanız ne olur? Eski veya düşük güçlü sistemlerde pencere açılış/kapanış tepkisi belirgin şekilde hızlanır; görsel animasyonlar sadeleşir.",
            "What happens? Makes window transitions snappier on older PCs by turning off animations and shadows.",
            "Varsayılana döndürdüğünüzde Windows otomatik görsel efekt seçimine (VisualFXSetting=0) döner.",
            "Restoring default lets Windows choose visual effects automatically.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", RegistryValueKind.DWord, 2, 0),
                new(RegistryHive.CurrentUser, @"Control Panel\Desktop", "FontSmoothing", RegistryValueKind.String, "2", "2"),
                new(RegistryHive.CurrentUser, @"Control Panel\Desktop\WindowMetrics", "MinAnimate", RegistryValueKind.String, "0", "1")
            ]),

        new("WPFTweaksDisableBGapps", AdvancedTweakGroup.Advanced,
            "Arka Plan Uygulamalarını Kapat", "Disable Background Apps",
            "Microsoft Store / UWP uygulamalarının kapalıyken arka planda çalışmasını engeller.",
            "Prevents Microsoft Store / UWP apps from running in the background.",
            "Kapatırsanız ne olur? RAM, CPU ve pil kullanımı düşer. Store üzerinden gelen Posta, Takvim veya Alarm gibi uygulamaların arka plan bildirimleri gecikebilir.",
            "What happens? Reduces idle RAM/battery usage, though Store apps like Mail/Alarms may pause background notifications.",
            "Varsayılana döndürdüğünüzde arka plan uygulama izni yeniden açılır.",
            "Restoring default re-enables background app execution.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", RegistryValueKind.DWord, 1, 0)
            ]),

        new("WPFTweaksDisableNotifications", AdvancedTweakGroup.Advanced,
            "Sistem Tepsisi Bildirimlerini Kapat", "Disable System Tray Notifications",
            "Windows bildirim merkezini ve açılır (toast) bildirim baloncuklarını tamamen kapatır.",
            "Disables Windows Notification Center and toast popups.",
            "Kapatırsanız ne olur? Sağ alttan hiçbir Windows veya uygulama bildirimi çıkmaz. Önemli sistem/mesaj bildirimlerini görmek istiyorsanız kapatmayın.",
            "What happens? Silences all Windows and app toast popups. Skip if you rely on desktop notifications.",
            "Varsayılana döndürdüğünüzde bildirim merkezi ve bildirimler yeniden açılır.",
            "Restoring default re-enables Notification Center and toast notifications.",
            [
                new(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableNotificationCenter", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true),
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\PushNotifications", "ToastEnabled", RegistryValueKind.DWord, 0, 1)
            ], RequiresExplorerRestart: true),

        new("WPFTweaksStorage", AdvancedTweakGroup.Advanced,
            "Depolama Algısını (Storage Sense) Kapat", "Disable Storage Sense",
            "Windows'un belirli aralıklarla Geri Dönüşüm Kutusu ve İndirilenler'i otomatik temizlemesini kapatır.",
            "Turns off Windows automatic Storage Sense cleanup.",
            "Kapatırsanız ne olur? Windows kendi başına İndirilenler veya Geri Dönüşüm Kutusu'ndaki eski dosyaları silmez; temizlik kontrolü tamamen sizde olur.",
            "What happens? Windows will never auto-delete old Downloads or Recycle Bin items on its own.",
            "Varsayılana döndürdüğünüzde Depolama Algısı yeniden etkinleşir.",
            "Restoring default re-enables Storage Sense.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy", "01", RegistryValueKind.DWord, 0, 1)
            ]),

        new("WPFTweaksReservedStorage", AdvancedTweakGroup.Advanced,
            "Ayrılmış Depolama Alanını Kapat", "Disable Reserved Storage",
            "Windows güncellemeleri için diskte kalıcı olarak ayrılan ~7 GB alanı serbest bırakır.",
            "Disables the ~7 GB Windows Reserved Storage space set aside for updates.",
            "Kapatırsanız ne olur? C: sürücüsünde birkaç GB boş alan açılır. Büyük Windows güncellemelerinde yeterli boş disk alanı bulundurmanız gerekir.",
            "What happens? Reclaims ~7 GB on C:. Just ensure you keep some free space for major Windows updates.",
            "Varsayılana döndürdüğünüzde DISM ile Ayrılmış Depolama yeniden etkinleştirilir.",
            "Restoring default re-enables Reserved Storage via DISM.",
            [], CommandActionId: "reserved-storage"),

        new("WPFTweaksDisableSearchIndexing", AdvancedTweakGroup.Advanced,
            "Windows Arama Dizinlemeyi Kapat", "Disable Windows Search Indexing",
            "Arka planda disk tarayan Windows Search (WSearch) dizinleme hizmetini kapatır.",
            "Disables the Windows Search (WSearch) background disk indexing service.",
            "Kapatırsanız ne olur? Arka plan disk kullanımı düşer; ancak Dosya Gezgini içi aramalar ve Outlook aramaları yavaşlar. Everything kullanıyorsanız güvenle kapatabilirsiniz.",
            "What happens? Reduces background disk I/O, but built-in File Explorer & Outlook search become slower. Safe if you use Everything.",
            "Varsayılana döndürdüğünüzde WSearch hizmeti otomatik başlangıca döner.",
            "Restoring default re-enables WSearch automatic startup.",
            [], Services: [new("WSearch", "disabled", "delayed-auto")]),

        new("WPFTweaksIPv46", AdvancedTweakGroup.Advanced,
            "IPv4'ü IPv6'ya Tercih Et", "Prefer IPv4 over IPv6",
            "IPv6'yı kapatmadan bağlantılarda IPv4'e öncelik verir (DisabledComponents=32).",
            "Prefers IPv4 over IPv6 without disabling IPv6 completely (DisabledComponents=32).",
            "Uygularsanız ne olur? Hatalı IPv6 yönlendirmesi olan internet sağlayıcılarında gecikme ve kopma sorunlarını çözer; yeniden başlatma sonrası geçerli olur.",
            "What happens? Fixes slow/flaky ISP IPv6 routing while keeping IPv6 intact (requires restart).",
            "Varsayılana döndürdüğünüzde standart çift yığın (IPv6 öncelikli) ayarına dönülür.",
            "Restoring default resets DisabledComponents to 0.",
            [
                new(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", "DisabledComponents", RegistryValueKind.DWord, 32, 0)
            ]),

        new("WPFTweaksDisableIPv6", AdvancedTweakGroup.Advanced,
            "IPv6'yı Devre Dışı Bırak", "Disable IPv6",
            "Sistem genelinde IPv6 protokolünü devre dışı bırakır (DisabledComponents=255).",
            "Disables IPv6 across network interfaces (DisabledComponents=255).",
            "Kapatırsanız ne olur? Yalnızca IPv4 kullanılır. Bazı kurumsal VPN'ler veya IPv6 gerektiren ağ servisleri çalışmayabilir; emin değilseniz 'IPv4'ü Tercih Et' daha güvenlidir.",
            "What happens? Forces IPv4 only. Some VPNs or IPv6-only services may fail; 'Prefer IPv4' is safer.",
            "Varsayılana döndürdüğünüzde IPv6 yeniden etkinleşir (yeniden başlatma gerekir).",
            "Restoring default re-enables IPv6 (restart required).",
            [
                new(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", "DisabledComponents", RegistryValueKind.DWord, 255, 0)
            ]),

        new("WPFTweaksTeredo", AdvancedTweakGroup.Advanced,
            "Teredo Tünelini Kapat", "Disable Teredo Tunneling",
            "Eski IPv4-üzerinden-IPv6 Teredo tünel arayüzünü kapatır.",
            "Disables the legacy Teredo IPv6 tunneling interface.",
            "Kapatırsanız ne olur? Gereksiz ağ tüneli kapanır. DİKKAT: Forza Horizon veya Xbox Party Chat gibi bazı Xbox oyunları çok oyunculu bağlantı için Teredo kullanabilir.",
            "What happens? Disables legacy tunneling. CAUTION: Some Xbox games (e.g., Forza) and Xbox Party Chat rely on Teredo.",
            "Varsayılana döndürdüğünüzde Teredo varsayılan durumuna (default) alınır.",
            "Restoring default re-enables Teredo via netsh.",
            [
                new(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", "DisabledComponents", RegistryValueKind.DWord, 1, 0)
            ], CommandActionId: "teredo"),

        new("WPFTweaksUTC", AdvancedTweakGroup.Advanced,
            "Donanım Saatini UTC Yap (Linux Dual-Boot)", "Set Hardware Clock to UTC (Dual-Boot)",
            "Windows'un BIOS saatini yerel saat yerine UTC olarak okumasını sağlar.",
            "Configures Windows to treat the BIOS hardware clock as UTC for Linux dual-boot.",
            "Uygularsanız ne olur? Aynı bilgisayarda Linux + Windows kullanıyorsanız işletim sistemleri arası geçişte saatin 3 saat kayması sorunu tamamen çözülür. Yalnızca Windows kullanıyorsanız gerek yoktur.",
            "What happens? Fixes clock drift when dual-booting Linux and Windows. Not needed for Windows-only PCs.",
            "Varsayılana döndürdüğünüzde Windows tekrar yerel BIOS saatine döner.",
            "Restoring default reverts RealTimeIsUniversal.",
            [
                new(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\TimeZoneInformation", "RealTimeIsUniversal", RegistryValueKind.DWord, 1, 0, DeleteOnRevert: true)
            ]),

        new("WPFTweaksRazerBlock", AdvancedTweakGroup.Advanced,
            "Razer / Otomatik Sürücü Yardımcı Kurulumunu Engelle", "Block Automatic Device Co-Installers",
            "Donanım takıldığında Razer Synapse vb. yardımcı yazılımların otomatik yüklenmesini engeller.",
            "Disables automatic device co-installers (e.g., Razer Synapse auto-install).",
            "Uygularsanız ne olur? Yeni cihaz taktığınızda üretici yazılımı kendiliğinden kurulmaz; sürücüleri kendiniz kurmak istersiniz.",
            "What happens? Stops auto-installing vendor suites when plugging in peripherals.",
            "Varsayılana döndürdüğünüzde cihaz yardımcı yükleyicileri yeniden açılır.",
            "Restoring default re-enables device co-installers.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\DriverSearching", "SearchOrderConfig", RegistryValueKind.DWord, 0, 1),
                new(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Device Installer", "DisableCoInstallers", RegistryValueKind.DWord, 1, 0)
            ]),

        new("WPFTweaksDisableWarningForUnsignedRdp", AdvancedTweakGroup.Advanced,
            "İmzalanmamış RDP Uyarılarını Kapat", "Disable Unsigned RDP Warnings",
            "Uzak Masaüstü (.rdp) dosyalarını açarken çıkan imzasız yayıncı onay penceresini kapatır.",
            "Suppresses unsigned publisher warnings when launching .rdp connections.",
            "Uygularsanız ne olur? Kendi yerel ağınızdaki RDP kısayolları uyarı sormadan açılır. Bilinmeyen kaynaklardan gelen .rdp dosyalarını açmamaya dikkat edin.",
            "What happens? Trusted local .rdp shortcuts open without extra prompts. Avoid untrusted .rdp files.",
            "Varsayılana döndürdüğünüzde RDP güvenlik uyarıları geri gelir.",
            "Restoring default re-enables unsigned RDP warnings.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services\Client", "RedirectionWarningDialogVersion", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true),
                new(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Terminal Server Client", "RdpLaunchConsentAccepted", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true)
            ]),

        new("WPFTweaksSvcHostSplitting", AdvancedTweakGroup.Advanced,
            "svchost.exe Hizmet Bölünmesini Kapat", "Disable svchost.exe Splitting",
            "Hizmetlerin ayrı svchost süreçlerine bölünme RAM eşiğini yükselterek Görev Yöneticisi'ni sadeleştirir.",
            "Raises the svchost split RAM threshold to group services into fewer processes.",
            "Uygularsanız ne olur? Görev Yöneticisi'nde daha az svchost.exe görünür ve az miktar RAM tasarrufu sağlar; ancak tek bir hizmet çökerse aynı gruptaki diğer hizmetleri de etkileyebilir (yeniden başlatma gerekir).",
            "What happens? Fewer svchost processes and slightly less RAM, at the cost of reduced service crash isolation.",
            "Varsayılana döndürdüğünüzde Windows standart svchost eşiğine (3.5 GB) döner.",
            "Restoring default resets SvcHostSplitThresholdInKB to 3670016.",
            [
                new(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control", "SvcHostSplitThresholdInKB", RegistryValueKind.DWord, 67108864, 3670016)
            ]),

        new("WPFTweaksFastStartup", AdvancedTweakGroup.Advanced,
            "Hızlı Başlatmayı (Fast Startup) Kapat", "Disable Fast Startup",
            "Bilgisayarı kapattığınızda çekirdeği hazırda bekletmek yerine tam kapatma yapar.",
            "Disables Fast Startup so Shut Down performs a true full restart.",
            "Kapatırsanız ne olur? Sürücü, ses, ağ, dual-boot ve BIOS'a giriş sorunları çözülür. SSD'li sistemlerde açılış yalnızca 1–3 saniye uzar.",
            "What happens? Fixes lingering driver, network, and dual-boot issues; adds ~1–3s to SSD boot.",
            "Varsayılana döndürdüğünüzde Windows Hızlı Başlatma yeniden açılır.",
            "Restoring default re-enables Windows Fast Startup.",
            [
                new(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", RegistryValueKind.DWord, 0, 1)
            ]),

        new("WPFTweaksDisableOneDrivePolicy", AdvancedTweakGroup.Advanced,
            "OneDrive Eşitlemesini İlke ile Kapat", "Disable OneDrive Sync via Policy",
            "OneDrive'ı sistemden zorla kazımak yerine resmi Windows ilkesiyle devre dışı bırakır.",
            "Disables OneDrive file sync via official Group Policy without destructive uninstall.",
            "Kapatırsanız ne olur? OneDrive otomatik başlamaz ve dosyalarınızı buluta taşımaz. Buluttaki mevcut OneDrive dosyalarınız silinmez.",
            "What happens? Stops OneDrive from auto-starting or hijacking folders; your cloud files stay untouched.",
            "Varsayılana döndürdüğünüzde OneDrive ilke engeli kaldırılır ve tekrar kullanılabilir.",
            "Restoring default removes the OneDrive disable policy.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true)
            ]),

        // ==================== 3. TERCİHLERİ ÖZELLEŞTİR (Customize Preferences — 25) ====================
        new("WPFToggleDarkMode", AdvancedTweakGroup.Customize,
            "Windows Koyu Tema", "Dark Theme for Windows",
            "Windows sistem arayüzünü ve uygulamaları koyu temaya geçirir.",
            "Switches Windows system UI and apps to Dark Mode.",
            "Uygularsanız ne olur? Göz yorgunluğu ve ekran parlaması azalır; OLED ekranlarda güç tasarrufu sağlar.",
            "What happens? Reduces screen glare and eye strain.",
            "Varsayılana döndürdüğünüzde Windows açık temaya (Light Mode) döner.",
            "Restoring default switches back to Light Mode.",
            [
                new(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", RegistryValueKind.DWord, 0, 1),
                new(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", RegistryValueKind.DWord, 0, 1)
            ]),

        new("WPFToggleShowExt", AdvancedTweakGroup.Customize,
            "Dosya Uzantılarını Göster", "Show File Extensions",
            "Dosya Gezgini'nde .exe, .pdf gibi dosya uzantılarını görünür yapar.",
            "Shows known file extensions in File Explorer.",
            "Açarsanız ne olur? 'fatura.pdf.exe' gibi sahte uzantılı zararlı dosyaları hemen fark edersiniz.",
            "What happens? Helps you spot disguised file extensions like 'invoice.pdf.exe'.",
            "Varsayılana döndürdüğünüzde bilinen uzantılar tekrar gizlenir.",
            "Restoring default hides known file extensions.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", RegistryValueKind.DWord, 0, 1)
            ], RequiresExplorerRestart: true),

        new("WPFToggleHiddenFiles", AdvancedTweakGroup.Customize,
            "Gizli Dosyaları Göster", "Show Hidden Files",
            "Dosya Gezgini'nde AppData gibi gizli dosya ve klasörleri görünür yapar.",
            "Shows hidden files and folders such as AppData in File Explorer.",
            "Açarsanız ne olur? Gizli yapılandırma klasörlerine kolayca ulaşırsınız; masaüstünde soluk 'desktop.ini' görünebilir, zararlı değildir.",
            "What happens? Makes hidden folders accessible; faint desktop.ini files may appear.",
            "Varsayılana döndürdüğünüzde gizli dosyalar tekrar gizlenir.",
            "Restoring default hides hidden files again.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden", RegistryValueKind.DWord, 1, 2)
            ], RequiresExplorerRestart: true),

        new("WPFToggleBingSearch", AdvancedTweakGroup.Customize,
            "Başlat Menüsü Bing Web Aramasını Kapat", "Disable Start Menu Bing Search",
            "Başlat menüsü aramalarında Bing internet sonuçlarını kapatır.",
            "Disables Bing web search results in Start Menu.",
            "Kapatırsanız ne olur? Başlat araması yalnızca bilgisayarınızdaki uygulama ve dosyaları çok daha hızlı arar.",
            "What happens? Start search becomes local-only and faster.",
            "Varsayılana döndürdüğünüzde Bing web araması yeniden açılır.",
            "Restoring default re-enables Bing search in Start.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", RegistryValueKind.DWord, 0, 1),
                new(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true)
            ], RequiresExplorerRestart: true),

        new("WPFToggleMouseAcceleration", AdvancedTweakGroup.Customize,
            "Fare İvmesini (İşaretçi Hassasiyeti) Kapat", "Disable Mouse Acceleration",
            "Windows'un 'İşaretçi hassasiyetini artır' fare ivmesini kapatır.",
            "Turns off 'Enhance pointer precision' mouse acceleration.",
            "Kapatırsanız ne olur? Fare hareketi 1:1 doğal tepki verir; FPS oyunlarında nişan tutarlılığı artar.",
            "What happens? Gives 1:1 raw cursor movement for consistent aiming in games.",
            "Varsayılana döndürdüğünüzde fare ivmesi yeniden açılır.",
            "Restoring default re-enables mouse acceleration.",
            [
                new(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", RegistryValueKind.String, "0", "1"),
                new(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold1", RegistryValueKind.String, "0", "6"),
                new(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold2", RegistryValueKind.String, "0", "10")
            ]),

        new("WPFToggleStickyKeys", AdvancedTweakGroup.Customize,
            "Yapışkan Tuşlar Kısayolunu Kapat", "Disable Sticky Keys Shortcut",
            "5× Shift basıldığında çıkan Yapışkan Tuşlar penceresini ve bip sesini kapatır.",
            "Disables the 5× Shift Sticky Keys popup and beep.",
            "Kapatırsanız ne olur? Oyunlarda art arda Shift'e basınca oyun alta düşmez. Erişilebilirlik için kullanıyorsanız kapatmayın.",
            "What happens? Stops games from minimizing on rapid Shift presses.",
            "Varsayılana döndürdüğünüzde 5× Shift kısayolu geri gelir.",
            "Restoring default re-enables the Sticky Keys shortcut.",
            [
                new(RegistryHive.CurrentUser, @"Control Panel\Accessibility\StickyKeys", "Flags", RegistryValueKind.String, "506", "510")
            ]),

        new("WPFToggleGameMode", AdvancedTweakGroup.Customize,
            "Oyun Modu ve GPU Zamanlamasını Aç", "Enable Game Mode & GPU Scheduling",
            "Windows Oyun Modu ve Donanım Hızlandırmalı GPU Zamanlaması'nı (HAGS) açar.",
            "Enables Windows Game Mode and Hardware-Accelerated GPU Scheduling.",
            "Açarsanız ne olur? Oyun sırasında arka plan kesintileri azalır ve modern ekran kartlarında Frame Generation vb. özellikler açılır.",
            "What happens? Reduces background interference while gaming and enables modern GPU scheduling.",
            "Varsayılana döndürdüğünüzde önceki Oyun Modu / HAGS değerine dönülür.",
            "Restoring default reverts Game Mode and HAGS.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AllowAutoGameMode", RegistryValueKind.DWord, 1, 0),
                new(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", RegistryValueKind.DWord, 1, 0),
                new(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", RegistryValueKind.DWord, 2, 1)
            ]),

        new("WPFToggleLongPaths", AdvancedTweakGroup.Customize,
            "Uzun Dosya Yollarını (260+ Karakter) Aç", "Enable Long File Paths",
            "Windows'un 260 karakterlik klasik dosya yolu sınırını kaldırır.",
            "Removes the legacy 260-character MAX_PATH limit in Windows.",
            "Açarsanız ne olur? Derin klasör yapılarında (Node.js, Git, geliştirme projeleri) 'yol çok uzun' hataları ortadan kalkar. Bilinen olumsuz etkisi yoktur.",
            "What happens? Prevents 'path too long' errors in deep folders and dev projects.",
            "Varsayılana döndürdüğünüzde 260 karakter sınırı geri gelir.",
            "Restoring default sets LongPathsEnabled back to 0.",
            [
                new(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled", RegistryValueKind.DWord, 1, 0)
            ]),

        new("WPFToggleVerboseLogon", AdvancedTweakGroup.Customize,
            "Ayrıntılı Açılış / Kapanış Mesajları", "Verbose Logon / Shutdown Mode",
            "Açılış ve kapanışta 'Hoş geldiniz' yerine çalışan hizmet aşamalarını gösterir.",
            "Displays detailed service status messages during logon and shutdown.",
            "Açarsanız ne olur? Bilgisayar yavaş açılırsa hangi hizmetin beklediğini ekranda doğrudan görürsünüz.",
            "What happens? Shows exactly which service is waiting during slow boot/shutdown.",
            "Varsayılana döndürdüğünüzde sade açılış mesajlarına dönülür.",
            "Restoring default restores minimal logon messages.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "VerboseStatus", RegistryValueKind.DWord, 1, 0, DeleteOnRevert: true)
            ]),

        new("WPFToggleDetailedBSoD", AdvancedTweakGroup.Customize,
            "Ayrıntılı Mavi Ekran (BSoD) Bilgisi", "Detailed BSoD Parameters",
            "Olası bir sistem çökmesinde (BSoD) hata parametrelerini ayrıntılı gösterir.",
            "Displays detailed diagnostic parameters on Blue Screen errors.",
            "Açarsanız ne olur? Sistem hiç çökmezse hiçbir şey değişmez; çökerse hatanın kaynağını bulmayı kolaylaştıran teknik kodları gösterir.",
            "What happens? No change during normal use; shows helpful crash parameters if a BSoD occurs.",
            "Varsayılana döndürdüğünüzde standart sade mavi ekran görünümüne dönülür.",
            "Restoring default reverts DisplayParameters and DisableEmoticon.",
            [
                new(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\CrashControl", "DisplayParameters", RegistryValueKind.DWord, 1, 0),
                new(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\CrashControl", "DisableEmoticon", RegistryValueKind.DWord, 1, 0)
            ]),

        new("WPFToggleBatteryPercentage", AdvancedTweakGroup.Customize,
            "Sistem Tepsisi Pil Yüzdesi", "System Tray Battery Percentage",
            "Dizüstü bilgisayarlarda görev çubuğu pil simgesinin yanında yüzde bilgisini açar.",
            "Shows battery percentage next to the taskbar battery icon on laptops.",
            "Açarsanız ne olur? Fareyi pil simgesinin üstüne getirmeden şarj yüzdesini doğrudan görürsünüz. Masaüstü PC'lerde etkisi yoktur.",
            "What happens? Displays exact battery percentage on the taskbar (laptops only).",
            "Varsayılana döndürdüğünüzde pil yüzdesi ayarı kaldırılır.",
            "Restoring default removes IsBatteryPercentageEnabled.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "IsBatteryPercentageEnabled", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true)
            ]),

        new("WPFToggleNumLock", AdvancedTweakGroup.Customize,
            "Açılışta Num Lock Açık Olsun", "Enable Num Lock on Startup",
            "Windows açıldığında sayısal tuş takımının (Num Lock) otomatik açık gelmesini sağlar.",
            "Turns Num Lock on automatically at Windows startup.",
            "Açarsanız ne olur? Giriş ekranında PIN girerken her seferinde Num Lock'a basmanız gerekmez.",
            "What happens? Numeric keypad is ready immediately at the login screen.",
            "Varsayılana döndürdüğünüzde Num Lock başlangıç ayarı varsayılana döner.",
            "Restoring default resets InitialKeyboardIndicators.",
            [
                new(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "InitialKeyboardIndicators", RegistryValueKind.String, "2", "0")
            ]),

        new("WPFToggleScrollbars", AdvancedTweakGroup.Customize,
            "Kaydırma Çubuklarını Her Zaman Göster", "Always Show Scrollbars",
            "Windows Ayarlar ve modern uygulamalarda kaydırma çubuklarının otomatik gizlenmesini kapatır.",
            "Prevents scrollbars in Windows Settings and UWP apps from auto-hiding.",
            "Açarsanız ne olur? Sayfaların aşağı kaydırılabileceğini her zaman net biçimde görürsünüz.",
            "What happens? Scrollbars remain visible instead of fading out.",
            "Varsayılana döndürdüğünüzde otomatik gizlenen kaydırma çubuklarına dönülür.",
            "Restoring default re-enables dynamic auto-hiding scrollbars.",
            [
                new(RegistryHive.CurrentUser, @"Control Panel\Accessibility", "DynamicScrollbars", RegistryValueKind.DWord, 0, 1)
            ]),

        new("WPFMultiplaneOverlay", AdvancedTweakGroup.Customize,
            "Çoklu Düzlem Yerleşimini (MPO) Kapat", "Disable Multiplane Overlay (MPO)",
            "Bazı GPU sürücülerinde titreme/siyah ekran yapabilen DWM Multiplane Overlay özelliğini kapatır.",
            "Disables DWM Multiplane Overlay to fix flickering/black-screen glitches on some GPUs.",
            "Kapatırsanız ne olur? Tarayıcı/video geçişlerinde veya alt-tab yaparken oluşan ekran titremeleri düzelebilir. Sorun yaşamıyorsanız varsayılanda bırakabilirsiniz.",
            "What happens? Often fixes browser/game alt-tab flicker on AMD/NVIDIA GPUs. Leave default if you have no flicker.",
            "Varsayılana döndürdüğünüzde OverlayTestMode silinir ve MPO tekrar açılır.",
            "Restoring default removes OverlayTestMode to re-enable MPO.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", RegistryValueKind.DWord, 5, null, DeleteOnRevert: true)
            ]),

        new("WPFToggleWindowSnapping", AdvancedTweakGroup.Customize,
            "Pencere Tutturmayı (Snap) Kapat", "Disable Window Snapping",
            "Pencereleri ekran kenarına sürükleyince otomatik boyutlandırmayı kapatır.",
            "Disables automatic window snapping when dragging windows to screen edges.",
            "Kapatırsanız ne olur? Pencereleri kenara taşırken yanlışlıkla yarı ekrana yapışmaz. Windows Snap düzenlerini seviyorsanız kapatmayın.",
            "What happens? Windows will no longer auto-snap to screen edges when dragged.",
            "Varsayılana döndürdüğünüzde Pencere Tutturma yeniden açılır.",
            "Restoring default re-enables Window Snapping.",
            [
                new(RegistryHive.CurrentUser, @"Control Panel\Desktop", "WindowArrangementActive", RegistryValueKind.String, "0", "1")
            ]),

        new("WPFToggleHideSettingsHome", AdvancedTweakGroup.Customize,
            "Ayarlar Ana Sayfasını Gizle", "Hide Settings Home Page",
            "Windows 11 Ayarlar açıldığında çıkan reklam/öneri ağırlıklı 'Ana Sayfa' sekmesini gizler.",
            "Hides the promotional 'Home' landing page in Windows 11 Settings.",
            "Uygularsanız ne olur? Ayarlar açıldığında doğrudan 'Sistem' bölümüne girer; hiçbir ayar kaybolmaz.",
            "What happens? Settings opens directly to System instead of the Home promo cards.",
            "Varsayılana döndürdüğünüzde Ayarlar Ana Sayfası tekrar görünür.",
            "Restoring default removes SettingsPageVisibility.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "SettingsPageVisibility", RegistryValueKind.String, "hide:home", null, DeleteOnRevert: true)
            ]),

        new("WPFToggleLoginBlur", AdvancedTweakGroup.Customize,
            "Giriş Ekranı Bulanıklığını Kapat", "Disable Logon Screen Blur",
            "Windows kilit/giriş ekranındaki arka plan bulanıklaştırma (Acrylic) efektini kapatır.",
            "Disables the Acrylic blur effect on the Windows sign-in screen.",
            "Kapatırsanız ne olur? Giriş ekranındaki duvar kâğıdınız net görünür ve giriş ekranı daha hızlı çizilir.",
            "What happens? Sign-in wallpaper stays sharp instead of blurred.",
            "Varsayılana döndürdüğünüzde giriş ekranı bulanıklığı geri gelir.",
            "Restoring default re-enables logon screen blur.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "DisableAcrylicBackgroundOnLogon", RegistryValueKind.DWord, 1, 0, DeleteOnRevert: true)
            ]),

        new("WPFToggleDisableLockscreen", AdvancedTweakGroup.Customize,
            "Kilit Ekranını Kapat", "Disable Lock Screen",
            "Bilgisayarı açtığınızda kaydırma ekranını atlayıp doğrudan parola/PIN alanına geçer.",
            "Skips the swipe-up lock screen and goes straight to the password/PIN prompt.",
            "Kapatırsanız ne olur? Parola/PIN güvenliğiniz aynen kalır, yalnızca açılışta fazladan bir tıklama/kaydırma yapmazsınız.",
            "What happens? Keeps your password/PIN security while skipping the extra lock-screen swipe.",
            "Varsayılana döndürdüğünüzde kilit ekranı geri gelir.",
            "Restoring default removes NoLockScreen.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Personalization", "NoLockScreen", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true)
            ]),

        new("WPFToggleStartMenuRecommendations", AdvancedTweakGroup.Customize,
            "Başlat Menüsü Önerilerini Kapat", "Hide Start Menu Recommendations",
            "Başlat menüsü altındaki 'Önerilen' son dosya ve ipuçları bölümünü gizler.",
            "Hides the 'Recommended' section in the Windows 11 Start Menu.",
            "Kapatırsanız ne olur? Başlat menüsü daha sade ve gizli kalır; son açtığınız dosyalar Başlat'ta listelenmez.",
            "What happens? Keeps the Start Menu clean by hiding recent files and tips.",
            "Varsayılana döndürdüğünüzde Başlat menüsü önerileri yeniden gösterilir.",
            "Restoring default re-enables Start Menu recommendations.",
            [
                new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "HideRecommendedSection", RegistryValueKind.DWord, 1, null, DeleteOnRevert: true)
            ], RequiresExplorerRestart: true),

        new("WPFToggleTaskbarAlignment", AdvancedTweakGroup.Customize,
            "Görev Çubuğu Simgelerini Sola Hizala", "Align Taskbar Icons Left",
            "Windows 11'de ortalanmış görev çubuğu simgelerini klasik Windows düzenindeki gibi sola alır.",
            "Moves Windows 11 taskbar icons from Center to the classic Left alignment.",
            "Uygularsanız ne olur? Başlat düğmesi her zaman ekranın sol alt köşesinde sabit durur.",
            "What happens? Keeps the Start button anchored in the classic bottom-left corner.",
            "Varsayılana döndürdüğünüzde görev çubuğu simgeleri yeniden ortaya alınır.",
            "Restoring default centers taskbar icons again.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAl", RegistryValueKind.DWord, 0, 1)
            ]),

        new("WPFToggleTaskbarSearch", AdvancedTweakGroup.Customize,
            "Görev Çubuğu Arama Simgesini Gizle", "Hide Taskbar Search Icon",
            "Görev çubuğundaki arama kutusunu/simgesini gizleyerek alan açar.",
            "Hides the Search box/icon on the taskbar to free up space.",
            "Gizlerseniz ne olur? Görev çubuğunda daha fazla uygulama simgesi sığar; Başlat'a basıp yazarak yine anında arama yapabilirsiniz.",
            "What happens? Frees taskbar space; you can still press Win and type to search anytime.",
            "Varsayılana döndürdüğünüzde arama simgesi geri gelir.",
            "Restoring default shows the taskbar search icon again.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode", RegistryValueKind.DWord, 0, 1)
            ]),

        new("WPFToggleTaskView", AdvancedTweakGroup.Customize,
            "Görev Görünümü (Task View) Simgesini Gizle", "Hide Task View Button",
            "Görev çubuğundaki sanal masaüstü / Görev Görünümü düğmesini gizler.",
            "Hides the Task View button on the taskbar.",
            "Gizlerseniz ne olur? Görev çubuğu sadeleşir; Win+Tab kısayolu ile Görev Görünümü'nü yine kullanabilirsiniz.",
            "What happens? Declutters the taskbar; Win+Tab shortcut still works.",
            "Varsayılana döndürdüğünüzde Görev Görünümü düğmesi geri gelir.",
            "Restoring default shows the Task View button again.",
            [
                new(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowTaskViewButton", RegistryValueKind.DWord, 0, 1)
            ]),

        new("WPFToggleNewOutlook", AdvancedTweakGroup.Customize,
            "Klasik Outlook'ta Yeni Outlook Geçişini Engelle", "Block Auto-Migration to New Outlook",
            "Klasik Microsoft Outlook'un otomatik olarak web tabanlı Yeni Outlook'a geçmesini engeller.",
            "Prevents Classic Outlook from auto-migrating to the new web-based Outlook.",
            "Uygularsanız ne olur? Klasik Masaüstü Outlook kullanıyorsanız zorunlu geçiş ekranı çıkmaz.",
            "What happens? Keeps Classic Desktop Outlook without forced migration prompts.",
            "Varsayılana döndürdüğünüzde Yeni Outlook geçiş kısıtlaması kaldırılır.",
            "Restoring default removes the Outlook migration policy keys.",
            [
                new(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Office\16.0\Outlook\Preferences", "UseNewOutlook", RegistryValueKind.DWord, 0, 1),
                new(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Office\16.0\Outlook\Options\General", "DoNewOutlookAutoMigration", RegistryValueKind.DWord, 0, null, DeleteOnRevert: true)
            ]),

        new("WPFToggleStandbyFix", AdvancedTweakGroup.Customize,
            "S0 Uykuda Ağ Bağlantısını Kapat", "Disable S0 Sleep Network Connectivity",
            "Modern Bekleme (S0) uyku modundayken dizüstünün ağa bağlanıp ısınmasını/pil yemesini engeller.",
            "Disables network connectivity during Modern Standby (S0) sleep to stop battery drain.",
            "Kapatırsanız ne olur? Dizüstü uyku modundayken çantada ısınma ve gece pil bitmesi sorunu azalır.",
            "What happens? Prevents laptop battery drain and heat during Modern Standby sleep.",
            "Varsayılana döndürdüğünüzde S0 uyku ağ bağlantısı varsayılana döner.",
            "Restoring default re-enables S0 network connectivity.",
            [
                new(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Power\PowerSettings\f15576e8-98b7-4186-b944-eafa664402d9", "ACSettingIndex", RegistryValueKind.DWord, 0, 1, DeleteOnRevert: true)
            ]),

        new("WPFToggleS3Sleep", AdvancedTweakGroup.Customize,
            "Klasik S3 Uyku Modunu Etkinleştir", "Enable Classic S3 Sleep",
            "Modern Bekleme (S0) yerine klasik derin S3 uyku modunu tercih eder (donanım destekliyorsa).",
            "Switches from Modern Standby (S0) to classic S3 sleep if supported by firmware.",
            "Uygularsanız ne olur? Dizüstü uykuya alındığında gerçekten düşük güç tüketimine geçer. DİKKAT: Bazı yeni anakartlar S3 desteklemez; sorun yaşarsanız varsayılana döndürün.",
            "What happens? Enables true low-power S3 sleep on compatible hardware. Revert if wake issues occur.",
            "Varsayılana döndürdüğünüzde PlatformAoAcOverride silinir ve Modern Bekleme'ye dönülür.",
            "Restoring default removes PlatformAoAcOverride.",
            [
                new(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "PlatformAoAcOverride", RegistryValueKind.DWord, 0, null, DeleteOnRevert: true)
            ])
    ];

    private static readonly IReadOnlyList<WindowsFeatureItem> OptionalFeatures =
    [
        new("WPFFeaturesdotnet", ".NET Framework (2.0, 3.0 ve 3.5)", ".NET Framework (2.0, 3.0 & 3.5)",
            "Eski Windows uygulamaları ve oyunları için .NET Framework 3.5 bileşenini etkinleştirir.",
            "Enables .NET Framework 3.5 for legacy Windows apps and games.",
            ["NetFx3"]),
        new("WPFFeatureshyperv", "Hyper-V Sanallaştırma", "Hyper-V Virtualization",
            "Windows yerleşik Hyper-V sanal makine platformunu etkinleştirir (Pro/Enterprise).",
            "Enables built-in Windows Hyper-V virtualization (Pro/Enterprise).",
            ["Microsoft-Hyper-V-All"]),
        new("WPFFeatureslegacymedia", "Eski Medya Bileşenleri (DirectPlay)", "Legacy Media Components (DirectPlay)",
            "Klasik Windows oyunları için DirectPlay ve eski medya bileşenlerini etkinleştirir.",
            "Enables DirectPlay and legacy media components for classic games.",
            ["LegacyComponents", "DirectPlay"]),
        new("WPFFeaturewsl", "Windows Subsystem for Linux (WSL)", "Windows Subsystem for Linux (WSL)",
            "Ubuntu vb. Linux dağıtımları için WSL ve Sanal Makine Platformu'nu açar.",
            "Enables WSL and Virtual Machine Platform for Linux distros.",
            ["Microsoft-Windows-Subsystem-Linux", "VirtualMachinePlatform"]),
        new("WPFFeaturenfs", "Ağ Dosya Sistemi (NFS İstemcisi)", "Network File System (NFS Client)",
            "Linux/NAS sunucularındaki NFS paylaşımlarına Windows'tan erişimi etkinleştirir.",
            "Enables Windows NFS client support for Linux/NAS shares.",
            ["ServicesForNFS-ClientOnly", "ClientForNFS-Infrastructure"]),
        new("WPFFeaturesSandbox", "Windows Sandbox", "Windows Sandbox",
            "Şüpheli dosyaları izole test etmek için tek kullanımlık sanal Windows ortamını açar (Pro/Enterprise).",
            "Enables disposable isolated Windows Sandbox environment (Pro/Enterprise).",
            ["Containers-DisposableClientVM"]),
        new("WPFWinUtilSSHServer", "OpenSSH Sunucusu", "OpenSSH Server",
            "Windows yerleşik OpenSSH sunucu özelliğini ekler.",
            "Adds the built-in Windows OpenSSH Server capability.",
            ["OpenSSH.Server~~~~0.0.1.0"], IsCapability: true),
        new("WPFFeatureRegBackup", "Günlük Kayıt Defteri Yedeği (RegIdleBackup)", "Daily Registry Backup Task",
            "Windows'un günlük otomatik Kayıt Defteri yedeği almasını (EnablePeriodicBackup) açar.",
            "Enables Windows periodic Registry backup (EnablePeriodicBackup).",
            [], IsRegBackupTask: true)
    ];

    public IReadOnlySet<string> GetPresetTweakIds(string presetName) =>
        Presets.TryGetValue(presetName, out var set) ? set : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<LegacyPanelItem> GetLegacyPanels() =>
    [
        new("control", "Denetim Masası", "Control Panel", "Klasik Windows Denetim Masası'nı açar.", "Opens classic Windows Control Panel.", SystemTools.Control, []),
        new("compmgmt", "Bilgisayar Yönetimi", "Computer Management", "Disk Yönetimi, Olay Görüntüleyici ve Hizmetler konsolunu açar.", "Opens Computer Management console.", SystemTools.Mmc, [Path.Combine(Environment.SystemDirectory, "compmgmt.msc")]),
        new("programs", "Programlar ve Özellikler", "Programs and Features", "Klasik program ekle/kaldır penceresini açar.", "Opens classic Programs and Features.", SystemTools.Control, ["appwiz.cpl"]),
        new("network", "Ağ Bağlantıları", "Network Connections", "Ethernet ve Wi-Fi bağdaştırıcı ayarlarını açar.", "Opens Network Connections (ncpa.cpl).", SystemTools.Control, ["ncpa.cpl"]),
        new("power", "Güç Seçenekleri", "Power Options", "Klasik Windows güç planları penceresini açar.", "Opens classic Power Options.", SystemTools.Control, ["powercfg.cpl"]),
        new("sound", "Klasik Ses Ayarları", "Classic Sound Settings", "Kayıt/kayıttan yürütme aygıtları klasik penceresini açar.", "Opens classic Sound devices dialog.", SystemTools.Control, ["mmsys.cpl"]),
        new("mouse", "Fare Özellikleri", "Mouse Properties", "Fare hızı, işaretçi hassasiyeti ve tekerlek ayarlarını açar.", "Opens classic Mouse Properties.", SystemTools.Control, ["main.cpl"]),
        new("printers", "Yazıcılar ve Aygıtlar", "Devices and Printers", "Klasik Aygıtlar ve Yazıcılar penceresini açar.", "Opens Devices and Printers.", SystemTools.Control, ["printers"]),
        new("system", "Sistem Özellikleri", "System Properties", "Bilgisayar adı, sanal bellek ve ortam değişkenlerini açar.", "Opens System Properties (sysdm.cpl).", SystemTools.Control, ["sysdm.cpl"]),
        new("timedate", "Tarih ve Saat", "Date and Time", "Klasik tarih, saat dilimi ve internet saati ayarlarını açar.", "Opens Date and Time settings.", SystemTools.Control, ["timedate.cpl"]),
        new("region", "Bölge Ayarları", "Region Settings", "Tarih/saat biçimi ve sistem yerel ayarlarını açar.", "Opens Region settings (intl.cpl).", SystemTools.Control, ["intl.cpl"]),
        new("firewall", "Windows Güvenlik Duvarı", "Windows Defender Firewall", "Klasik Windows Güvenlik Duvarı ayarlarını açar.", "Opens Windows Defender Firewall.", SystemTools.Control, ["firewall.cpl"]),
        new("security", "Güvenlik ve Bakım", "Security and Maintenance", "Klasik Güvenlik ve Bakım merkezini açar.", "Opens Security and Maintenance.", SystemTools.Control, ["wscui.cpl"]),
        new("rstrui", "Sistem Geri Yükleme", "System Restore", "Windows Sistem Geri Yükleme sihirbazını açar.", "Opens System Restore wizard.", SystemTools.Rstrui, [])
    ];
}

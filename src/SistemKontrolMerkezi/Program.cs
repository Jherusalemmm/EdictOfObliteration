using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI;
using SistemKontrolMerkezi.UI.Controls;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\SistemKontrolMerkezi.SingleInstance";

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        GlobalExceptionHandler.Register();

        AppLanguage activeLanguage = LanguagePreferenceStore.Load();
        L.Apply(activeLanguage);

        // Tek kopya koruması: iki kopyanın aynı anda winget/MSI kurulumu başlatmasını önler
        using var singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            MessageBox.Show(
                L.T("Edict of Obliteration zaten çalışıyor.", "Edict of Obliteration is already running."),
                "Edict of Obliteration",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        ThemePreset activePreset = ThemePreferenceStore.Load();

        using ITaskQueueService taskQueueService = new TaskQueueService();
        using IPerformanceMonitorService performanceMonitorService = new PerformanceMonitorService();

        // Yemin ekranı veya ilk pencere açılırken ağır PerformanceCounter soğuk başlangıcını arka planda önceden ısıt
        _ = performanceMonitorService.InitializeAsync();

        // Warhammer açılış yemini yalnızca Cogitator temasında (ve kullanıcı atlamadıysa) gösterilir
        if (activePreset == ThemePreset.Cogitator && !CogitatorOathForm.ShouldSkipOath())
        {
            using var oathTheme = new CogitatorTheme(ThemePreset.Cogitator);
            using var oathForm = new CogitatorOathForm(oathTheme);
            if (oathForm.ShowDialog() != DialogResult.OK)
            {
                return;
            }
        }

        IProcessRunner processRunner = new ProcessRunner();
        IPowerService powerService = new PowerService(processRunner);
        ISystemInfoService systemInfoService = new SystemInfoService();
        IDiskService diskService = new DiskService();
        IDnsService dnsService = new DnsService(processRunner);
        IWingetService wingetService = new WingetService(processRunner);
        IMsStoreService msStoreService = new MsStoreService(processRunner);
        IWindowsUpdateService windowsUpdateService = new WindowsUpdateService();
        IMaintenanceService maintenanceService = new MaintenanceService(processRunner);
        var windowsHealthService = new WindowsHealthService(processRunner, diskService);
        IDiskCleanupService diskCleanupService = new DiskCleanupService(processRunner);
        IDownloadsCleanerService downloadsCleanerService = new DownloadsCleanerService();
        IAdvancedSystemService advancedSystemService = new AdvancedSystemService(processRunner);

        Rectangle? restoredBounds = null;
        bool restoredMaximized = false;

        // Tema değişiminde Windows UAC'yi tekrar tetiklemeden aynı süreç içinde temiz yeniden kurulum
        while (true)
        {
            using var theme = new CogitatorTheme(activePreset);
            using var mainForm = new MainForm(theme, restoredBounds, restoredMaximized);

            var shutdownTimerPanel = new ShutdownTimerPanel(theme, powerService);
            shutdownTimerPanel.StatusMessageChanged += mainForm.SetStatusMessage;
            mainForm.MountShutdownTimerModule(shutdownTimerPanel);

            var powerPlansPanel = new PowerPlansPanel(theme, powerService);
            powerPlansPanel.StatusMessageChanged += mainForm.SetStatusMessage;
            mainForm.MountPowerPlansModule(powerPlansPanel);

            var disksPanel = new DisksPanel(theme, diskService);
            disksPanel.StatusMessageChanged += mainForm.SetStatusMessage;
            mainForm.MountDisksModule(disksPanel);

            var systemSpecsPanel = new SystemSpecsPanel(theme, systemInfoService);
            mainForm.MountSystemSpecsModule(systemSpecsPanel);

            var dnsPanel = new DnsPanel(theme, dnsService, maintenanceService, taskQueueService);
            dnsPanel.StatusMessageChanged += mainForm.SetStatusMessage;
            mainForm.MountDnsModule(dnsPanel);

            var liveMetricsBar = new LiveMetricsBar(theme, performanceMonitorService);
            mainForm.MountLiveMetricsModule(liveMetricsBar);

            var wingetPanel = new WingetAppsPanel(theme, wingetService, taskQueueService, maintenanceService);
            var msStorePanel = new MsStorePanel(theme, msStoreService, taskQueueService);
            var installedAppsPanel = new InstalledAppsPanel(theme, wingetService, taskQueueService);
            var installHub = new InstallHubPanel(theme, wingetPanel, msStorePanel, installedAppsPanel);

            var wingetUpgradesPanel = new WingetUpgradesPanel(theme, wingetService, taskQueueService);
            var msStoreUpgradesPanel = new MsStoreUpgradesPanel(theme, msStoreService, taskQueueService);
            var windowsUpdatePanel = new WindowsUpdatePanel(theme, windowsUpdateService, taskQueueService);
            var updatesHub = new UpdatesHubPanel(theme, wingetUpgradesPanel, msStoreUpgradesPanel, windowsUpdatePanel);

            var maintenancePanel = new MaintenancePanel(theme, maintenanceService, windowsHealthService, diskCleanupService, downloadsCleanerService, taskQueueService, windowsUpdateService);
            var operationsHub = new OperationsHubPanel(theme, taskQueueService, installHub, updatesHub, maintenancePanel);
            operationsHub.StatusMessageChanged += mainForm.SetStatusMessage;
            mainForm.MountOperationsHubModule(operationsHub);
            mainForm.ConfigureAdvancedMenu(advancedSystemService, taskQueueService);

            Application.Run(mainForm);

            if (mainForm.PendingThemeSwitch is { } nextPreset)
            {
                activePreset = nextPreset;
                restoredBounds = mainForm.RestoredWindowBounds;
                restoredMaximized = mainForm.RestoredMaximizedState;
                continue;
            }

            if (mainForm.PendingLanguageSwitch is { } nextLanguage)
            {
                activeLanguage = nextLanguage;
                L.Apply(activeLanguage);
                restoredBounds = mainForm.RestoredWindowBounds;
                restoredMaximized = mainForm.RestoredMaximizedState;
                continue;
            }

            break;
        }
    }
}

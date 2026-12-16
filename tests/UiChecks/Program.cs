using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI;
using SistemKontrolMerkezi.UI.Controls;
using SistemKontrolMerkezi.UI.Themes;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Reflection;

static class UiChecks
{
    [DllImport("user32.dll")]
    static extern int GetGuiResources(IntPtr process, int flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetClassNameW(IntPtr window, [System.Runtime.InteropServices.Out] System.Text.StringBuilder name, int count);
    [DllImport("user32.dll")]
    static extern bool EnumThreadWindows(uint threadId, WindowCallback callback, IntPtr parameter);
    delegate bool WindowCallback(IntPtr window, IntPtr parameter);
    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    sealed class BusyControl : Control, IBusyModule
    {
        public bool Busy = true;
        public bool IsBusy => Busy;
        public string BusyWarningMessage => "Test task is running.";
    }

    static void CheckCloseGuard()
    {
        using var theme = new CogitatorTheme(ThemePreset.Sade);
        using var form = new MainForm(theme);
        var busy = new BusyControl();
        form.MountOperationsHubModule(busy);
        _ = form.Handle;
        bool warningSeen = false;
        using var dismiss = new System.Windows.Forms.Timer { Interval = 50 };
        // Dismiss only a dialog on this test's UI thread; no keyboard input is sent.
        dismiss.Tick += (_, _) => EnumThreadWindows(GetCurrentThreadId(), (window, _) =>
        {
            var className = new System.Text.StringBuilder(64);
            GetClassNameW(window, className, className.Capacity);
            if (className.ToString() == "#32770")
            {
                warningSeen = true;
                PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
            }
            return true;
        }, IntPtr.Zero);
        dismiss.Start();
        void Closing(FormClosingEventArgs e) => typeof(MainForm)
            .GetMethod("OnFormClosing", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [e]);
        var activeClose = new FormClosingEventArgs(CloseReason.UserClosing, false);
        Closing(activeClose);
        dismiss.Stop();
        if (!activeClose.Cancel || !warningSeen) throw new Exception("Active task must prevent user closing");
        var shutdown = new FormClosingEventArgs(CloseReason.WindowsShutDown, false);
        Closing(shutdown);
        if (shutdown.Cancel) throw new Exception("Windows shutdown must not be blocked");
        busy.Busy = false;
        var idleClose = new FormClosingEventArgs(CloseReason.UserClosing, false);
        Closing(idleClose);
        if (idleClose.Cancel) throw new Exception("Idle application must close");
        Console.WriteLine("OK  Close guard: busy blocked, idle allowed, Windows shutdown allowed");
    }

    static void SelectPage(Control panel, string method, int page) =>
        panel.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(panel, [page]);

    static void AuditLayout(Control root, string context, List<string> issues)
    {
        if (!root.Visible || root.Width <= 0 || root.Height <= 0) return;

        bool isScrollContainer = root.GetType().Name == "CogitatorScrollPanel"
            || (root is ScrollableControl sc && sc.AutoScroll);

        var children = new List<Control>();
        foreach (Control child in root.Controls)
        {
            if (!child.Visible || child.Width <= 0 || child.Height <= 0) continue;
            if (child is VScrollBar or HScrollBar) continue;
            children.Add(child);
        }

        // 1) Aynı ebeveyn içindeki görünür kardeş kontrollerin çakışma ve taşma kontrolü
        if (root.GetType().Name != "CogitatorScrollPanel")
        {
            for (int i = 0; i < children.Count; i++)
            {
                var a = children[i];
                if (!isScrollContainer)
                {
                    if (a.Left < -2 || a.Top < -2
                        || a.Right > root.ClientSize.Width + 2
                        || a.Bottom > root.ClientSize.Height + 2)
                    {
                        issues.Add($"{context}: Child '{a.Name}|{a.GetType().Name}' ({a.Bounds}) overflows parent '{root.Name}|{root.GetType().Name}' ClientSize={root.ClientSize}");
                    }
                }
                else if (root is ScrollableControl sctl && !sctl.HorizontalScroll.Enabled && a.Right > root.ClientSize.Width + 2)
                {
                    issues.Add($"{context}: Child '{a.Name}|{a.GetType().Name}' ({a.Bounds}) overflows horizontal ClientSize={root.ClientSize.Width} in '{root.Name}|{root.GetType().Name}'");
                }

                for (int j = i + 1; j < children.Count; j++)
                {
                    var b = children[j];
                    var inter = Rectangle.Intersect(a.Bounds, b.Bounds);
                    if (inter.Width > 2 && inter.Height > 2)
                    {
                        issues.Add($"{context}: Sibling overlap {inter} between '{a.GetType().Name}({a.Text})' {a.Bounds} and '{b.GetType().Name}({b.Text})' {b.Bounds} in '{root.GetType().Name}'");
                    }
                }
            }
        }

        // 2) Etiket ve düğme metin kırpma / yükseklik kontrolü
        if (root is Label lbl && !string.IsNullOrWhiteSpace(lbl.Text) && lbl.ClientSize.Height < lbl.Font.Height - 2)
        {
            issues.Add($"{context}: Clipped Label '{lbl.Text}' ClientSize={lbl.ClientSize} FontH={lbl.Font.Height}");
        }
        else if (root is CogitatorButton btn && !string.IsNullOrWhiteSpace(btn.ButtonText))
        {
            if (btn.ClientSize.Height < btn.Font.Height + 2 || btn.ClientSize.Width < 18)
            {
                issues.Add($"{context}: Crushed CogitatorButton '{btn.ButtonText}' ClientSize={btn.ClientSize} FontH={btn.Font.Height}");
            }
            else if (btn.AutoSize)
            {
                int prefW = btn.GetPreferredSize(Size.Empty).Width;
                if (btn.Width < prefW - 2)
                {
                    issues.Add($"{context}: Clipped AutoSize CogitatorButton '{btn.ButtonText}' Width={btn.Width} < PrefWidth={prefW}");
                }
            }
        }

        foreach (var child in children)
        {
            AuditLayout(child, context, issues);
        }
    }

    static void AuditAdvancedPanel(CogitatorTheme theme, IAdvancedSystemService advService, ITaskQueueService queue, string prefix, List<string> issues)
    {
        using var host = new Form
        {
            AutoScaleMode = AutoScaleMode.None,
            ClientSize = new Size(1060, 680),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(SystemInformation.VirtualScreen.Left - 1200, 0),
            ShowInTaskbar = false,
            Opacity = 0.01,
            BackColor = theme.CrtScreenBack,
            Font = theme.BodyFont
        };
        using var advPanel = new AdvancedPanel(theme, advService, queue) { Dock = DockStyle.Fill };
        host.Controls.Add(advPanel);
        Exception? err = null;
        host.Shown += async (_, _) =>
        {
            try
            {
                await Task.Delay(80);
                for (int page = 0; page < 2; page++)
                {
                    SelectPage(advPanel, "SelectPage", page);
                    host.PerformLayout();
                    Application.DoEvents();
                    await Task.Delay(40);
                    AuditLayout(advPanel, $"{prefix} AdvPage={page} 1060x680", issues);
                }
            }
            catch (Exception ex) { err = ex; }
            finally { host.Close(); }
        };
        Application.Run(host);
        if (err is not null) throw new Exception("AdvancedPanel audit failed", err);
    }

    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        CheckCloseGuard();
        if (args.Contains("--close-only")) return;
        using ITaskQueueService taskQueueService = new TaskQueueService();
        using IPerformanceMonitorService performanceMonitorService = new PerformanceMonitorService();
        _ = performanceMonitorService.InitializeAsync();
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

        using var process = Process.GetCurrentProcess();
        Rectangle? restoredBounds = null;
        bool restoredMaximized = false;
        var layoutIssues = new List<string>();
        IAdvancedSystemService advService = new AdvancedSystemService(processRunner, powerService);
        for (int cycle = 0; cycle < 3; cycle++)
            foreach (var activePreset in Enum.GetValues<ThemePreset>())
                foreach (var language in Enum.GetValues<AppLanguage>())
                {
                    L.Apply(language);
                    var watch = Stopwatch.StartNew();
                    Console.Write($"{cycle} {activePreset} {language} ");
                    using (var theme = new CogitatorTheme(activePreset))
                    using (var mainForm = new MainForm(theme, restoredBounds, restoredMaximized))
                    {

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

                        var maintenancePanel = new MaintenancePanel(theme, maintenanceService, windowsHealthService, diskCleanupService, downloadsCleanerService, taskQueueService);
                        var operationsHub = new OperationsHubPanel(theme, taskQueueService, installHub, updatesHub, maintenancePanel);
                        operationsHub.StatusMessageChanged += mainForm.SetStatusMessage;
                        mainForm.MountOperationsHubModule(operationsHub);
                        Control[][] pages = [
                            [wingetPanel, msStorePanel, installedAppsPanel],
                [wingetUpgradesPanel, msStoreUpgradesPanel, windowsUpdatePanel],
                new[] { "_repairPanel", "_cleanupViewRoot", "_downloadsPanel", "_toolsPanel" }
                    .Select(name => (Control)typeof(MaintenancePanel).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(maintenancePanel)!).ToArray()
                        ];
                        mainForm.ShowInTaskbar = false;
                        mainForm.Opacity = 0.01;
                        mainForm.StartPosition = FormStartPosition.Manual;
                        mainForm.Location = new Point(SystemInformation.VirtualScreen.Left - mainForm.Width - 50, 0);
                        mainForm.Shown += async (_, _) =>
                        {
                            await Task.Delay(150);
                            Console.Write($"open={watch.ElapsedMilliseconds}ms ");
                            watch.Restart();
                            for (int i = 0; i < 3; i++)
                            {
                                SelectPage(operationsHub, "SelectTab", i);
                                for (int j = 0; j < pages[i].Length; j++)
                                {
                                    SelectPage(i == 0 ? installHub : i == 1 ? updatesHub : maintenancePanel, "SelectSubTab", j);
                                    mainForm.PerformLayout();
                                    Application.DoEvents();
                                    await Task.Delay(45);
                                    if (!pages[i][j].Visible || pages[i].Count(page => page.Visible) != 1)
                                        throw new Exception($"Page visibility {i}/{j}");
                                    if (cycle == 0)
                                    {
                                        AuditLayout(mainForm, $"{activePreset}/{language} default tab={i}/{j}", layoutIssues);
                                    }
                                }
                                await Task.Delay(60);
                            }
                            mainForm.Size = mainForm.MinimumSize;
                            mainForm.PerformLayout();
                            Application.DoEvents();
                            await Task.Delay(50);
                            if (cycle == 0)
                            {
                                for (int i = 0; i < 3; i++)
                                {
                                    SelectPage(operationsHub, "SelectTab", i);
                                    for (int j = 0; j < pages[i].Length; j++)
                                    {
                                        SelectPage(i == 0 ? installHub : i == 1 ? updatesHub : maintenancePanel, "SelectSubTab", j);
                                        mainForm.PerformLayout();
                                        Application.DoEvents();
                                        AuditLayout(mainForm, $"{activePreset}/{language} min({mainForm.Size.Width}x{mainForm.Size.Height}) tab={i}/{j}", layoutIssues);
                                    }
                                }
                            }
                            restoredBounds = new Rectangle(Point.Empty, mainForm.Size);
                            mainForm.Close();
                        };
                        Application.Run(mainForm);
                        if (cycle == 0)
                        {
                            AuditAdvancedPanel(theme, advService, taskQueueService, $"{activePreset}/{language}", layoutIssues);
                        }
                    }
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    process.Refresh();
                    Console.WriteLine($"tabs={watch.ElapsedMilliseconds}ms GDI={GetGuiResources(process.Handle, 0)} USER={GetGuiResources(process.Handle, 1)} handles={process.HandleCount} managed={GC.GetTotalMemory(true) / 1024}KiB");
                }
        if (layoutIssues.Count > 0)
        {
            throw new Exception($"LayoutAudit detected {layoutIssues.Count} issue(s):\n" + string.Join("\n", layoutIssues.Take(30)));
        }
        Console.WriteLine("OK  LayoutAudit: 0 overlap/overflow/clip issues across 4 themes x 2 languages x default & min sizes");
        var specs = systemInfoService.GetSystemSpecsAsync().Result;
        var m = performanceMonitorService.ReadSample();
        Console.WriteLine($"RAM detected={specs.TotalRamBytes > 0} telemetry={m.IsAvailable} CPU={m.CpuPercent.HasValue} RAM={m.RamPercent.HasValue} GPU={m.GpuPercent.HasValue} Temp={m.GpuTempC.HasValue} SSD={m.MainSsdPercent.HasValue} network={m.NetworkBytesPerSec.HasValue} clock={m.CpuClockGhz.HasValue} uptime={m.SystemUptime.TotalSeconds > 0}");
        Console.WriteLine($"plans={powerService.GetPowerPlansAsync().Result.Count} disks={diskService.GetDisksAsync().Result.Count} adapters={dnsService.GetActiveAdaptersAsync().Result.Count} presets={dnsService.LoadPresetsAsync().Result.Count}");
    }
}



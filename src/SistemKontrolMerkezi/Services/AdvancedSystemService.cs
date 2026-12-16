using System.Diagnostics;
using Microsoft.Win32;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Uyarı ekranı onayıyla erişilen Gelişmiş Menü (WinUtil düzeni) işlemlerini yürütür:
/// geri alınabilir Kayıt Defteri/hizmet ince ayarları, DISM Windows özellikleri,
/// gelişmiş onarım komutları ve klasik Windows panelleri.
/// </summary>
public sealed partial class AdvancedSystemService : IAdvancedSystemService
{
    private const string UltimatePerformanceGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";
    private readonly IProcessRunner _processRunner;
    private readonly IPowerService? _powerService;

    public AdvancedSystemService(IProcessRunner processRunner, IPowerService? powerService = null)
    {
        _processRunner = processRunner;
        _powerService = powerService;
    }

    public IReadOnlyList<AdvancedTweakItem> GetTweaks() => Tweaks;

    public bool IsTweakApplied(AdvancedTweakItem tweak)
    {
        if (tweak.Entries.Count == 0)
        {
            return false;
        }

        foreach (var entry in tweak.Entries)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(entry.Hive, RegistryView.Registry64);
                using var subKey = baseKey.OpenSubKey(entry.SubKeyPath, writable: false);
                if (subKey is null)
                {
                    return false;
                }

                object? current = subKey.GetValue(entry.ValueName);
                if (current is null)
                {
                    return false;
                }

                if (!string.Equals(Convert.ToString(current), Convert.ToString(entry.ApplyValue), StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        return true;
    }

    public async Task<QueueJobOutcome> ApplyTweakAsync(
        AdvancedTweakItem tweak,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            foreach (var entry in tweak.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var baseKey = RegistryKey.OpenBaseKey(entry.Hive, RegistryView.Registry64);
                using var subKey = baseKey.CreateSubKey(entry.SubKeyPath, writable: true)
                    ?? throw new InvalidOperationException($"Kayıt Defteri anahtarı açılamadı: {entry.SubKeyPath}");
                subKey.SetValue(entry.ValueName, entry.ApplyValue, entry.ValueKind);
            }

            if (tweak.Services is not null)
            {
                foreach (var svc in tweak.Services)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await _processRunner.RunAsync(
                        SystemTools.Sc,
                        ["config", svc.ServiceName, "start=", svc.ApplyStartMode],
                        onOutputLine,
                        onOutputLine,
                        SystemTools.OemEncoding,
                        cancellationToken).ConfigureAwait(false);
                }
            }

            if (!string.IsNullOrWhiteSpace(tweak.CommandActionId))
            {
                var cmdOutcome = await RunTweakCommandAsync(tweak.CommandActionId, revert: false, onOutputLine, cancellationToken).ConfigureAwait(false);
                if (!cmdOutcome.Succeeded)
                {
                    return cmdOutcome;
                }
            }

            string note = tweak.RequiresExplorerRestart
                ? L.T(" (Etki için Dosya Gezgini veya oturum yeniden başlatılabilir.)", " (Restart File Explorer or sign out to see changes.)")
                : string.Empty;
            return new QueueJobOutcome(true, L.T($"Uygulandı: {tweak.NameTr}{note}", $"Applied: {tweak.NameEn}{note}"));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new QueueJobOutcome(false, L.T($"Uygulanamadı ({tweak.NameTr}): {ex.Message}", $"Could not apply ({tweak.NameEn}): {ex.Message}"));
        }
    }

    public async Task<QueueJobOutcome> RevertTweakAsync(
        AdvancedTweakItem tweak,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            foreach (var entry in tweak.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var baseKey = RegistryKey.OpenBaseKey(entry.Hive, RegistryView.Registry64);
                if (entry.DeleteSubKeyOnRevert)
                {
                    baseKey.DeleteSubKeyTree(entry.SubKeyPath, throwOnMissingSubKey: false);
                    continue;
                }

                using var subKey = baseKey.OpenSubKey(entry.SubKeyPath, writable: true);
                if (subKey is null)
                {
                    continue;
                }

                if (entry.DeleteOnRevert || entry.DefaultValue is null)
                {
                    subKey.DeleteValue(entry.ValueName, throwOnMissingValue: false);
                }
                else
                {
                    subKey.SetValue(entry.ValueName, entry.DefaultValue, entry.ValueKind);
                }
            }

            if (tweak.Services is not null)
            {
                foreach (var svc in tweak.Services)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await _processRunner.RunAsync(
                        SystemTools.Sc,
                        ["config", svc.ServiceName, "start=", svc.DefaultStartMode],
                        onOutputLine,
                        onOutputLine,
                        SystemTools.OemEncoding,
                        cancellationToken).ConfigureAwait(false);
                }
            }

            if (!string.IsNullOrWhiteSpace(tweak.CommandActionId))
            {
                var cmdOutcome = await RunTweakCommandAsync(tweak.CommandActionId, revert: true, onOutputLine, cancellationToken).ConfigureAwait(false);
                if (!cmdOutcome.Succeeded)
                {
                    return cmdOutcome;
                }
            }

            return new QueueJobOutcome(true, L.T($"Varsayılana döndürüldü: {tweak.NameTr}", $"Restored default: {tweak.NameEn}"));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new QueueJobOutcome(false, L.T($"Geri alınamadı ({tweak.NameTr}): {ex.Message}", $"Could not revert ({tweak.NameEn}): {ex.Message}"));
        }
    }

    private async Task<QueueJobOutcome> RunTweakCommandAsync(
        string commandId,
        bool revert,
        Action<string>? onOutputLine,
        CancellationToken cancellationToken)
    {
        switch (commandId)
        {
            case "restore-point":
                return revert
                    ? new QueueJobOutcome(true, L.T("Geri yükleme noktası zaten korunur.", "Restore point stays intact."))
                    : await CreateRestorePointAsync(onOutputLine, cancellationToken).ConfigureAwait(false);

            case "reserved-storage":
                var rsRes = await _processRunner.RunAsync(
                    SystemTools.Dism, ["/Online", "/Set-ReservedStorageState", revert ? "/State:Enabled" : "/State:Disabled"],
                    onOutputLine, onOutputLine, SystemTools.OemEncoding, cancellationToken).ConfigureAwait(false);
                return new QueueJobOutcome(rsRes.IsSuccess, rsRes.IsSuccess
                    ? L.T(revert ? "Ayrılmış Depolama etkinleştirildi." : "Ayrılmış Depolama kapatıldı.", revert ? "Reserved Storage enabled." : "Reserved Storage disabled.")
                    : L.T($"DISM hatası (kod {rsRes.ExitCode}).", $"DISM error (code {rsRes.ExitCode})."));

            case "teredo":
                var tRes = await _processRunner.RunAsync(
                    SystemTools.Netsh, ["interface", "teredo", "set", "state", revert ? "default" : "disabled"],
                    onOutputLine, onOutputLine, SystemTools.OemEncoding, cancellationToken).ConfigureAwait(false);
                return new QueueJobOutcome(tRes.IsSuccess, L.T(revert ? "Teredo varsayılana döndürüldü." : "Teredo kapatıldı.", revert ? "Teredo restored." : "Teredo disabled."));

            default:
                return new QueueJobOutcome(true, string.Empty);
        }
    }

    public IReadOnlyList<WindowsFeatureItem> GetOptionalFeatures() => OptionalFeatures;

    public async Task<QueueJobOutcome> EnableOptionalFeatureAsync(
        WindowsFeatureItem feature,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        if (feature.IsRegBackupTask)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                using var subKey = baseKey.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Configuration Manager", writable: true);
                subKey?.SetValue("EnablePeriodicBackup", 1, RegistryValueKind.DWord);
                return new QueueJobOutcome(true, L.T("Günlük Kayıt Defteri yedeği (EnablePeriodicBackup) etkinleştirildi.", "Daily Registry backup (EnablePeriodicBackup) enabled."));
            }
            catch (Exception ex)
            {
                return new QueueJobOutcome(false, L.T($"Etkinleştirilemedi: {ex.Message}", $"Could not enable: {ex.Message}"));
            }
        }

        bool rebootRequired = false;
        foreach (string item in feature.DismFeatureNames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<string> args = feature.IsCapability
                ? ["/Online", "/Add-Capability", $"/CapabilityName:{item}", "/NoRestart"]
                : ["/Online", "/Enable-Feature", $"/FeatureName:{item}", "/All", "/NoRestart"];

            onOutputLine?.Invoke(L.T($"[DISM] Etkinleştiriliyor: {item}", $"[DISM] Enabling: {item}"));
            var res = await _processRunner.RunAsync(
                SystemTools.Dism,
                args,
                onOutputLine,
                onOutputLine,
                SystemTools.OemEncoding,
                cancellationToken).ConfigureAwait(false);

            if (res.ExitCode == 3010)
            {
                rebootRequired = true;
                continue;
            }

            if (!res.IsSuccess)
            {
                return new QueueJobOutcome(false, L.T($"DISM hatası (kod {res.ExitCode}): {item}", $"DISM error (code {res.ExitCode}): {item}"));
            }
        }

        string msg = rebootRequired
            ? L.T($"{feature.NameTr} etkinleştirildi (yeniden başlatma gerekli).", $"{feature.NameEn} enabled (restart required).")
            : L.T($"{feature.NameTr} etkinleştirildi.", $"{feature.NameEn} enabled.");
        return new QueueJobOutcome(true, msg, rebootRequired);
    }

    public async Task<QueueJobOutcome> CreateRestorePointAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        onOutputLine?.Invoke(L.T("[Sistem] Sistem geri yükleme noktası oluşturuluyor...", "[System] Creating system restore point..."));
        var res = await _processRunner.RunAsync(
            SystemTools.PowerShell,
            [
                "-NoProfile",
                "-NonInteractive",
                "-Command",
                "Enable-ComputerRestore -Drive $env:SystemDrive -ErrorAction SilentlyContinue; Checkpoint-Computer -Description 'Edict of Obliteration' -RestorePointType 'MODIFY_SETTINGS'"
            ],
            onOutputLine,
            onOutputLine,
            SystemTools.OemEncoding,
            cancellationToken).ConfigureAwait(false);

        return res.IsSuccess
            ? new QueueJobOutcome(true, L.T("Sistem geri yükleme noktası oluşturuldu.", "System restore point created."))
            : new QueueJobOutcome(false, L.T("Geri yükleme noktası oluşturulamadı (son 24 saatte oluşturulmuş veya Sistem Koruması kapalı olabilir).", "Could not create restore point (one may already exist within 24h or System Protection is disabled)."));
    }

    public async Task<QueueJobOutcome> AddUltimatePerformancePlanAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        onOutputLine?.Invoke(L.T("[Güç] Mevcut güç planları denetleniyor...", "[Power] Checking existing power plans..."));
        var listRes = await _processRunner.RunAsync(SystemTools.PowerCfg, ["/list"], null, null, SystemTools.OemEncoding, cancellationToken).ConfigureAwait(false);
        if (listRes.IsSuccess)
        {
            var existingPlans = PowerService.ParsePowerPlans(listRes.StandardOutput);
            var existing = existingPlans.FirstOrDefault(p =>
                p.Guid.Equals(Guid.Parse(UltimatePerformanceGuid))
                || p.Name.Contains("Ultimate Performance", StringComparison.OrdinalIgnoreCase)
                || p.Name.Contains("Nihai Performans", StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                if (!existing.IsActive)
                {
                    await _processRunner.RunAsync(SystemTools.PowerCfg, ["/setactive", existing.Guid.ToString("D")], onOutputLine, onOutputLine, SystemTools.OemEncoding, cancellationToken).ConfigureAwait(false);
                }

                _powerService?.NotifyPowerPlansChanged();
                return new QueueJobOutcome(true, L.T("Nihai Performans planı zaten mevcut; etkinleştirildi.", "Ultimate Performance plan already exists; activated."));
            }
        }

        onOutputLine?.Invoke(L.T("[Güç] Nihai Performans güç planı ekleniyor...", "[Power] Adding Ultimate Performance power plan..."));
        var res = await _processRunner.RunAsync(
            SystemTools.PowerCfg,
            ["-duplicatescheme", UltimatePerformanceGuid],
            onOutputLine,
            onOutputLine,
            SystemTools.OemEncoding,
            cancellationToken).ConfigureAwait(false);

        if (res.IsSuccess)
        {
            var guidMatch = System.Text.RegularExpressions.Regex.Match(res.StandardOutput, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
            if (guidMatch.Success)
            {
                await _processRunner.RunAsync(SystemTools.PowerCfg, ["/setactive", guidMatch.Value], onOutputLine, onOutputLine, SystemTools.OemEncoding, cancellationToken).ConfigureAwait(false);
            }
            _powerService?.NotifyPowerPlansChanged();
            return new QueueJobOutcome(true, L.T("Nihai Performans güç planı eklendi ve etkinleştirildi.", "Ultimate Performance plan added and activated."));
        }

        return new QueueJobOutcome(false, L.T($"Güç planı eklenemedi (kod {res.ExitCode}).", $"Could not add power plan (code {res.ExitCode})."));
    }

    public async Task<QueueJobOutcome> RemoveUltimatePerformancePlanAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        onOutputLine?.Invoke(L.T("[Güç] Dengeli güç planına geçilip Nihai Performans kaldırılıyor...", "[Power] Switching to Balanced and removing Ultimate Performance..."));
        await _processRunner.RunAsync(SystemTools.PowerCfg, ["-setactive", "381b4222-f694-41f0-9685-ff5bb260df2e"], onOutputLine, onOutputLine, SystemTools.OemEncoding, cancellationToken).ConfigureAwait(false);
        var listRes = await _processRunner.RunAsync(SystemTools.PowerCfg, ["/list"], null, null, SystemTools.OemEncoding, cancellationToken).ConfigureAwait(false);
        int removed = 0;
        foreach (string line in listRes.StandardOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Contains("Ultimate Performance", StringComparison.OrdinalIgnoreCase)
                || line.Contains("Nihai Performans", StringComparison.OrdinalIgnoreCase))
            {
                var match = System.Text.RegularExpressions.Regex.Match(line, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                if (match.Success)
                {
                    var del = await _processRunner.RunAsync(SystemTools.PowerCfg, ["-delete", match.Value], onOutputLine, onOutputLine, SystemTools.OemEncoding, cancellationToken).ConfigureAwait(false);
                    if (del.IsSuccess) removed++;
                }
            }
        }

        _powerService?.NotifyPowerPlansChanged();
        return new QueueJobOutcome(true, removed > 0
            ? L.T($"{removed} Nihai Performans planı kaldırıldı.", $"Removed {removed} Ultimate Performance plan(s).")
            : L.T("Sistemde kaldırılacak Nihai Performans planı bulunamadı.", "No Ultimate Performance plan found to remove."));
    }

    public async Task<QueueJobOutcome> ResyncTimeAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        onOutputLine?.Invoke(L.T("[Saat] Windows Saat hizmeti eşitleniyor (w32tm)...", "[Time] Synchronizing Windows Time service (w32tm)..."));
        await _processRunner.RunAsync(SystemTools.Net, ["start", "w32time"], onOutputLine, onOutputLine, SystemTools.OemEncoding, cancellationToken).ConfigureAwait(false);
        var res = await _processRunner.RunAsync(SystemTools.W32tm, ["/resync", "/nowait"], onOutputLine, onOutputLine, SystemTools.OemEncoding, cancellationToken).ConfigureAwait(false);

        return res.IsSuccess
            ? new QueueJobOutcome(true, L.T("Sistem saati başarıyla eşitlendi.", "System clock synchronized."))
            : new QueueJobOutcome(false, L.T($"Saat eşitleme başarısız (kod {res.ExitCode}).", $"Time synchronization failed (code {res.ExitCode})."));
    }

    public async Task<QueueJobOutcome> ResetWindowsUpdateComponentsAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        string[] services = ["wuauserv", "bits", "cryptsvc"];
        onOutputLine?.Invoke(L.T("[Windows Update] Hizmetler durduruluyor...", "[Windows Update] Stopping services..."));
        foreach (string svc in services)
        {
            await _processRunner.RunAsync(SystemTools.Net, ["stop", svc], onOutputLine, onOutputLine, SystemTools.OemEncoding, cancellationToken).ConfigureAwait(false);
        }

        onOutputLine?.Invoke(L.T("[Windows Update] Hizmetler yeniden başlatılıyor...", "[Windows Update] Restarting services..."));
        bool allStarted = true;
        foreach (string svc in services)
        {
            var r = await _processRunner.RunAsync(SystemTools.Net, ["start", svc], onOutputLine, onOutputLine, SystemTools.OemEncoding, cancellationToken).ConfigureAwait(false);
            if (!r.IsSuccess && !r.StandardError.Contains("2182", StringComparison.OrdinalIgnoreCase))
            {
                allStarted = false;
            }
        }

        return allStarted
            ? new QueueJobOutcome(true, L.T("Windows Update hizmetleri sıfırlandı ve yeniden başlatıldı.", "Windows Update services reset and restarted."))
            : new QueueJobOutcome(false, L.T("Bazı Windows Update hizmetleri yeniden başlatılamadı; günlüğü kontrol edin.", "Some Windows Update services could not be restarted; check logs."));
    }

    public async Task<QueueJobOutcome> RefreshWingetSourcesAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        string wingetPath = SystemTools.ResolveWingetPath();
        if (!File.Exists(wingetPath))
        {
            return new QueueJobOutcome(false, L.T("winget bulunamadı (Uygulama Yükleyicisi gerekli).", "winget not found (App Installer required)."));
        }

        onOutputLine?.Invoke(L.T("[Winget] Kaynak önbelleği güncelleniyor...", "[Winget] Updating source indexes..."));
        var res = await _processRunner.RunAsync(wingetPath, ["source", "update", "--disable-interactivity"], onOutputLine, onOutputLine, System.Text.Encoding.UTF8, cancellationToken).ConfigureAwait(false);
        return new QueueJobOutcome(res.IsSuccess, res.IsSuccess
            ? L.T("Winget kaynakları başarıyla güncellendi.", "Winget sources updated successfully.")
            : L.T($"Winget kaynak güncellemesi başarısız (kod {res.ExitCode}).", $"Winget source update failed (code {res.ExitCode})."));
    }

    public async Task<QueueJobOutcome> SetLegacyF8BootMenuAsync(
        bool enable,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        string policy = enable ? "legacy" : "standard";
        var res = await _processRunner.RunAsync(
            SystemTools.BcdEdit,
            ["/set", "{default}", "bootmenupolicy", policy],
            onOutputLine,
            onOutputLine,
            SystemTools.OemEncoding,
            cancellationToken).ConfigureAwait(false);

        return res.IsSuccess
            ? new QueueJobOutcome(true, enable
                ? L.T("Klasik F8 önyükleme kurtarma menüsü etkinleştirildi.", "Legacy F8 boot recovery menu enabled.")
                : L.T("Standart Windows önyükleme menüsüne dönüldü.", "Restored standard Windows boot menu."))
            : new QueueJobOutcome(false, L.T($"bcdedit hatası (kod {res.ExitCode}).", $"bcdedit error (code {res.ExitCode})."));
    }

    public bool LaunchLegacyPanel(LegacyPanelItem panel, out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            if (!Path.IsPathFullyQualified(panel.ToolPath) || !File.Exists(panel.ToolPath))
            {
                errorMessage = L.T($"Sistem aracı bulunamadı: {panel.ToolPath}", $"System tool not found: {panel.ToolPath}");
                return false;
            }

            var psi = new ProcessStartInfo
            {
                FileName = panel.ToolPath,
                WorkingDirectory = Environment.SystemDirectory,
                UseShellExecute = false
            };
            foreach (string arg in panel.Arguments)
            {
                psi.ArgumentList.Add(arg);
            }

            using var _ = Process.Start(psi);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            return false;
        }
    }
}

using System.Net;
using System.Text.Json;
using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;

static void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine($"OK  {name}");
}

var assembly = typeof(TaskQueueService).Assembly;
if (args.Length == 1)
    Check(assembly.GetName().Version == Version.Parse(args[0]), "Assembly version");

foreach (string file in new[] { "apps", "store_apps", "dns", "updates" })
{
    byte[] bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Data", file + ".json"));
    using var doc = JsonDocument.Parse(bytes);
    if (file == "updates")
    {
        Check(doc.RootElement.GetProperty("repository").ValueKind == JsonValueKind.String, file);
        continue;
    }
    using var resource = assembly.GetManifestResourceStream($"SistemKontrolMerkezi.Data.{file}.json");
    using var buffer = new MemoryStream();
    resource!.CopyTo(buffer);
    Check(bytes.SequenceEqual(buffer.ToArray()), file + " embedded copy");
    var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var row in doc.RootElement.GetProperty(file == "dns" ? "presets" : "apps").EnumerateArray())
    {
        string? id = row.GetProperty("id").GetString();
        if (string.IsNullOrWhiteSpace(id) || !ids.Add(id)) throw new Exception($"Invalid ID in {file}: {id}");
        if (file is "apps" or "store_apps" && !SistemKontrolMerkezi.UI.Themes.CogitatorAppIconRenderer.HasCustomVectorIcon(id))
            throw new Exception($"Missing custom vector icon in {file}: {id}");
        if (file == "dns" && !row.GetProperty("isDhcp").GetBoolean())
            foreach (string key in new[] { "primaryIpv4", "secondaryIpv4", "primaryIpv6", "secondaryIpv6" })
                if (IPAddress.Parse(row.GetProperty(key).GetString()!).GetAddressBytes().Length != (key.EndsWith('4') ? 4 : 16))
                    throw new Exception(id + key);
    }
    Check(ids.Count > 0, $"{file} ({ids.Count})");
}

var runner = new ProcessRunner();
Check(!(await runner.RunAsync("relative.exe", [])).IsSuccess, "Relative path rejected");
Check((await runner.RunAsync(Environment.ProcessPath!, [], cancellationToken: new(true))).IsCancelled, "Cancelled before launch");

using var queue = new TaskQueueService();
var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var finish = new TaskCompletionSource<QueueJobOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
QueueJobRequest Job(string key, Func<Task<QueueJobOutcome>> run) => new()
{
    DedupeKey = key, DisplayName = key, JobType = QueueJobType.SystemHealthCheck,
    ExecuteAsync = (_, _, _) => run()
};
var first = queue.Enqueue(Job("a", () => { started.SetResult(); return finish.Task; }));
await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
Check(!queue.RemoveQueuedJob(first.JobId!.Value), "Running job protected");
var failing = Job("A", () => throw new InvalidOperationException("test"));
Check(queue.Enqueue(failing).Status == QueueEnqueueStatus.DuplicateRejected, "Duplicate rejected");
queue.Enqueue(Job("b", () => throw new Exception()));
Check(queue.CancelRemainingQueue() == 1, "Pending cancellation");
queue.Enqueue(Job("c", () => throw new InvalidOperationException("test")));
queue.Enqueue(Job("d", () => Task.FromResult(new QueueJobOutcome(true, "ok", true))));
finish.SetResult(new(true, "ok"));
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
while (queue.HasPendingOrRunningWork) await Task.Delay(10, timeout.Token);
Check(queue.GetSnapshot().Select(j => j.Status).SequenceEqual(new[] {
    QueueJobStatus.Completed, QueueJobStatus.Cancelled, QueueJobStatus.Failed, QueueJobStatus.Completed
}), "Queue continues after failure");
Check(queue.IsRebootRequired && queue.ClearFinishedJobs() == 4, "Restart flag and history");
queue.Dispose();
Check(queue.Enqueue(failing).Status == QueueEnqueueStatus.QueueDisposed, "Closed queue");

var fake = new RecordingRunner();
var power = new PowerService(fake);
await power.ScheduleShutdownAsync(60);
Check(power.ScheduledShutdownAt != null && fake.Calls.Single() == "shutdown.exe /s /t 60", "Shutdown scheduled");
await power.CancelShutdownAsync();
Check(power.ScheduledShutdownAt == null && fake.Calls.Last() == "shutdown.exe /a", "Shutdown cancelled");
fake.FailAt = fake.Calls.Count + 1;
await power.ScheduleShutdownAsync(60);
Check(power.ScheduledShutdownAt == null, "Failed shutdown does not start timer");
var dns = new DnsService(fake);
var adapter = new NetworkAdapterInfo("Test Adapter", "", System.Net.NetworkInformation.NetworkInterfaceType.Ethernet, true, true, [], []);
foreach (var preset in await dns.LoadPresetsAsync())
{
    fake.Calls.Clear();
    fake.FailAt = -1;
    var applied = await dns.ApplyDnsPresetAsync(adapter, preset);
    Check(applied.SettingsApplied && fake.Calls.Last().Contains("/flushdns"), "DNS " + preset.Id);
}
var maintenance = new MaintenanceService(fake);
for (int failure = 0; failure <= 3; failure++)
{
    fake.Calls.Clear();
    fake.FailAt = failure;
    var result = await maintenance.ResetNetworkStackAsync();
    Check(result.Succeeded == (failure == 0) && fake.Calls.Count == (failure == 1 ? 1 : 3), $"Network reset failure step {failure}");
}

await FileChecks.RunAsync(Check);

const string wingetUpgradeSample = """
Name                                Id                             Version   Available Source
---------------------------------------------------------------------------------------------
Microsoft ASP.NET Core 8.0 Runtime Microsoft.DotNet.AspNetCore.8   < 8.0.10   8.0.11   winget
Paint.NET dotPDN.PaintDotNet   5.0.13   5.1.0   winget
""";
var upgrades = WingetService.ParseUpgradeOutput(wingetUpgradeSample);
Check(upgrades.Count == 2
    && upgrades[0].Id == "Microsoft.DotNet.AspNetCore.8"
    && upgrades[0].CurrentVersion == "< 8.0.10"
    && upgrades[0].AvailableVersion == "8.0.11"
    && upgrades[1].Id == "dotPDN.PaintDotNet"
    && upgrades[1].CurrentVersion == "5.0.13"
    && upgrades[1].AvailableVersion == "5.1.0", "Winget upgrade fallback parser");

const string wingetInstalledSample = """
Name                                Id                             Version  Source
----------------------------------------------------------------------------------
Paint.NET dotPDN.PaintDotNet   5.0.13   winget
Microsoft ASP.NET Core 8.0 Microsoft.DotNet.AspNetCore.8   8.0.10   winget
""";
var installedIds = WingetService.ParseInstalledIds(wingetInstalledSample);
Check(installedIds.Contains("dotPDN.PaintDotNet")
    && installedIds.Contains("Microsoft.DotNet.AspNetCore.8")
    && !installedIds.Contains("Paint.NET")
    && !installedIds.Contains("ASP.NET"), "Winget installed ID fallback parser");

const string wingetSearchSample = """
Name                                Id                             Version  Match            Source
---------------------------------------------------------------------------------------------------
7-Zip                               7zip.7zip                      24.09    Tag: zip         winget
Paint.NET dotPDN.PaintDotNet   5.1.0   winget
""";
var searchResults = WingetService.ParseSearchOutput(wingetSearchSample);
Check(searchResults.Count == 2
    && searchResults[0].Id == "7zip.7zip"
    && searchResults[0].Version == "24.09"
    && searchResults[1].Id == "dotPDN.PaintDotNet"
    && searchResults[1].Version == "5.1.0", "Winget search parser");

var savedLang = L.Current;
try
{
    L.Apply(AppLanguage.English);
    Check(!WingetService.TryValidateBaseInstallDirectory("", out _, out string enErr)
        && enErr.Contains("installation folder", StringComparison.OrdinalIgnoreCase), "Winget install dir validation EN");
    L.Apply(AppLanguage.Turkish);
    Check(!WingetService.TryValidateBaseInstallDirectory("", out _, out string trErr)
        && trErr.Contains("kurulum klasörü", StringComparison.OrdinalIgnoreCase), "Winget install dir validation TR");
}
finally
{
    L.Apply(savedLang);
}

// 1) WingetTableParser & MsStoreService ayrıştırıcı sınır durumları
const string trickyTableSample = "\x1b[32mName                                Id                             Version      Available Source\x1b[0m\n"
    + "-----------------------------------------------------------------------------------------------------\n"
    + "\x1b[33mFooApp\x1b[0m Vendor.AnsiApp               1.0.0        2.0.0     winget\n"
    + "App Beta 1.2.3-beta                 Vendor.BetaApp                 Bilinmiyor   3.1.0     winget\n"
    + "Turkish App                         Vendor.TrApp                   Bilinmeyen   2.0.0     winget\n"
    + "\n"
    + "2 upgrades available.\n"
    + "The following packages require explicit targeting:\n"
    + "Name                                Id                             Version      Available Source\n"
    + "-----------------------------------------------------------------------------------------------------\n"
    + "Explicit Tool                       Vendor.Explicit                < 1.4.0      1.5.0     winget\n";

var trickyUpgrades = WingetService.ParseUpgradeOutput(trickyTableSample);
Check(trickyUpgrades.Any(u => u.Id == "Vendor.AnsiApp" && u.Name == "FooApp" && u.CurrentVersion == "1.0.0")
    && trickyUpgrades.Any(u => u.Id == "Vendor.BetaApp" && u.CurrentVersion == "Bilinmiyor" && u.AvailableVersion == "3.1.0")
    && trickyUpgrades.Any(u => u.Id == "Vendor.TrApp" && u.CurrentVersion == "Bilinmeyen" && u.AvailableVersion == "2.0.0")
    && trickyUpgrades.Any(u => u.Id == "Vendor.Explicit" && u.CurrentVersion == "< 1.4.0" && u.AvailableVersion == "1.5.0")
    && !trickyUpgrades.Any(u => u.Id == "1.2.3-beta"),
    "WingetTableParser ANSI, localized unknowns, and multi-table explicit targeting");

var trickySearch = WingetService.ParseSearchOutput(
    "Name   Id   Version   Match   Source\n"
    + "------------------------------------\n"
    + "Tag Tool Vendor.TagTool 1.0 Tag: sample.tag winget\n");
Check(trickySearch.Count == 1 && trickySearch[0].Id == "Vendor.TagTool" && trickySearch[0].Version == "1.0",
    "WingetTableParser search ignores Tag: dotted values");

const string storeUpgradeSample = """
Name                 Id             Version    Available Source
---------------------------------------------------------------
Windows Terminal     9N0DX20HK701   Bilinmiyor 1.21.0    msstore
Bad Header Row       Id             Unknown    1.0.0     msstore
XP App Example       XPDNZDCF6071   < 1.2.3    1.3.0     msstore
""";
var storeUpgrades = MsStoreService.ParseUpgradeOutput(storeUpgradeSample);
Check(storeUpgrades.Count == 2
    && storeUpgrades[0].Id == "9N0DX20HK701"
    && storeUpgrades[1].Id == "XPDNZDCF6071"
    && storeUpgrades[1].CurrentVersion == "< 1.2.3"
    && !storeUpgrades.Any(s => s.Id is "Id" or "Unknown"),
    "MsStoreService ParseUpgradeOutput filters headers and handles Unknown/< versions");

// 2) WingetService & MsStoreService yeniden deneme matrisi (mock runner)
if (File.Exists(SystemTools.ResolveWingetPath()))
{
    var wgRunner = new RecordingRunner();
    var wg = new WingetService(wgRunner);
    string customBase = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EdictChecksCustomInstall_" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(customBase);
    try
    {
        var sampleApp = new WingetAppItem { Id = "Vendor.Sample", Name = "Sample App", Category = "Test" };

        // a) --location reddi (0x8A150059) -> konumsuz yeniden deneme
        wgRunner.Calls.Clear();
        wgRunner.Handler = (_, args, _) => args.Contains("--location")
            ? new CommandResult(unchecked((int)0x8A150059), "", "Location not supported")
            : new CommandResult(0, "Successfully installed", "");
        var locFallback59 = await wg.InstallAppAsync(sampleApp, customBase);
        Check(locFallback59.FinalState == WingetInstallState.Installed
            && wgRunner.Calls.Count == 2
            && wgRunner.Calls[0].Contains("--location")
            && !wgRunner.Calls[1].Contains("--location"),
            "WingetService 0x8A150059 falls back to default location");

        // b) --location + genel hata (0x8A150010) -> konumsuz yeniden deneme
        wgRunner.Calls.Clear();
        wgRunner.Handler = (_, args, _) => args.Contains("--location")
            ? new CommandResult(unchecked((int)0x8A150010), "", "0x8a150010")
            : new CommandResult(0, "Successfully installed", "");
        var locFallback10 = await wg.InstallAppAsync(sampleApp, customBase);
        Check(locFallback10.FinalState == WingetInstallState.Installed && wgRunner.Calls.Count == 2,
            "WingetService 0x8A150010 falls back when --location was passed");

        // c) 0x8A15005F (konum zorunlu) -> ProgramFiles altında --location ile yeniden deneme
        wgRunner.Calls.Clear();
        wgRunner.Handler = (_, args, _) => !args.Contains("--location")
            ? new CommandResult(unchecked((int)0x8A15005F), "", "Installer requires location")
            : new CommandResult(0, "Successfully installed", "");
        var locRequired = await wg.InstallAppAsync(sampleApp, null);
        Check(locRequired.FinalState == WingetInstallState.Installed
            && wgRunner.Calls.Count == 2
            && !wgRunner.Calls[0].Contains("--location")
            && wgRunner.Calls[1].Contains("--location"),
            "WingetService 0x8A15005F retries with mandatory --location");

        // d) 0x8A150056 (yükseltilmiş bağlam engeli) -> yükseltmesiz yeniden deneme
        wgRunner.Calls.Clear();
        wgRunner.Handler = (_, _, unelevated) => !unelevated
            ? new CommandResult(unchecked((int)0x8A150056), "", "Running as admin unsupported")
            : new CommandResult(0, "Successfully installed", "");
        var unelevRetry = await wg.InstallAppAsync(sampleApp, null);
        Check(unelevRetry.FinalState == WingetInstallState.Installed
            && wgRunner.Calls.Count == 2
            && !wgRunner.Calls[0].StartsWith("unelevated ")
            && wgRunner.Calls[1].StartsWith("unelevated "),
            "WingetService 0x8A150056 retries unelevated");

        // e) 0x8A15010E (güncel/kurulu) başarılı sayılır
        wgRunner.Calls.Clear();
        wgRunner.Handler = (_, _, _) => new CommandResult(unchecked((int)0x8A15010E), "No applicable upgrade", "");
        var upgOutcome = await wg.UpgradeAppAsync(new WingetUpgradeItem("Vendor.Sample", "Sample App", "1.0", "1.1"));
        Check(upgOutcome.Succeeded, "WingetService Upgrade 0x8A15010E treated as succeeded");

        // f) Uninstall --accept-source-agreements & 0x8A150056 unelevated retry
        wgRunner.Calls.Clear();
        wgRunner.Handler = (_, _, unelevated) => !unelevated
            ? new CommandResult(unchecked((int)0x8A150056), "", "Running as admin unsupported")
            : new CommandResult(0, "Successfully uninstalled", "");
        var uninstOutcome = await wg.UninstallAppAsync(sampleApp);
        Check(uninstOutcome.Succeeded
            && wgRunner.Calls.Count == 2
            && wgRunner.Calls[0].Contains("--accept-source-agreements")
            && wgRunner.Calls[1].StartsWith("unelevated "),
            "WingetService Uninstall passes --accept-source-agreements and retries unelevated");
    }
    finally
    {
        try { Directory.Delete(customBase, true); } catch { }
    }

    // Junction / ReparsePoint doğrulaması (%LocalAppData% altında gerçek reparse check testi, %TEMP% engeliyle çakışmaz)
    string reparseRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EdictChecksReparse_" + Guid.NewGuid().ToString("N"));
    string realTarget = Path.Combine(reparseRoot, "RealTarget");
    string junctionDir = Path.Combine(reparseRoot, "JunctionDir");
    Directory.CreateDirectory(realTarget);
    try
    {
        using var mk = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            Arguments = $"/c mklink /J \"{junctionDir}\" \"{realTarget}\"",
            CreateNoWindow = true,
            UseShellExecute = false
        });
        mk?.WaitForExit(5000);
        if (Directory.Exists(junctionDir) && (File.GetAttributes(junctionDir) & FileAttributes.ReparsePoint) != 0)
        {
            Check(!WingetService.TryValidateBaseInstallDirectory(junctionDir, out _, out _),
                "TryValidateBaseInstallDirectory rejects ReparsePoint/Junction");
        }
    }
    finally
    {
        try { if (Directory.Exists(junctionDir)) Directory.Delete(junctionDir, false); } catch { }
        try { if (Directory.Exists(reparseRoot)) Directory.Delete(reparseRoot, true); } catch { }
    }

    // MsStoreService testleri
    var storeRunner = new RecordingRunner();
    var store = new MsStoreService(storeRunner);
    var uwpStoreApp = new MsStoreAppItem { Id = "9N0DX20HK701", Name = "Windows Terminal" };

    storeRunner.Calls.Clear();
    storeRunner.Handler = (_, _, _) => new CommandResult(0, "Successfully installed", "");
    var storeOk = await store.InstallStoreAppAsync(uwpStoreApp);
    Check(storeOk.Succeeded
        && storeRunner.Calls.Count == 1
        && storeRunner.Calls[0].StartsWith("unelevated ")
        && storeRunner.Calls[0].Contains("--source msstore")
        && storeRunner.Calls[0].Contains("--scope user"),
        "MsStoreService uses RunUnelevatedAsync and --scope user for 9... IDs");

    storeRunner.Calls.Clear();
    await store.ScanUpgradesAsync();
    Check(storeRunner.Calls[0].StartsWith("unelevated ")
        && storeRunner.Calls[0].Contains("--include-unknown"),
        "MsStoreService ScanUpgradesAsync runs unelevated with --include-unknown");

    storeRunner.Calls.Clear();
    storeRunner.Handler = (_, _, unelevated) => unelevated
        ? new CommandResult(unchecked((int)0x8A150019), "", "Elevation required")
        : new CommandResult(0, "Successfully installed", "");
    var storeElev = await store.InstallStoreAppAsync(uwpStoreApp);
    Check(storeElev.Succeeded
        && storeRunner.Calls.Count == 2
        && storeRunner.Calls[0].StartsWith("unelevated ")
        && !storeRunner.Calls[1].StartsWith("unelevated "),
        "MsStoreService 0x8A150019 retries elevated");

    storeRunner.Calls.Clear();
    storeRunner.Handler = (_, args, _) => args.Contains("--silent")
        ? new CommandResult(unchecked((int)0x8A150059), "", "Silent not supported")
        : new CommandResult(0, "Successfully installed", "");
    var storeNoSilent = await store.InstallStoreAppAsync(uwpStoreApp);
    Check(storeNoSilent.Succeeded
        && storeRunner.Calls.Count == 2
        && storeRunner.Calls[0].Contains("--silent")
        && !storeRunner.Calls[1].Contains("--silent"),
        "MsStoreService 0x8A150059 retries without --silent");

    storeRunner.Calls.Clear();
    storeRunner.Handler = (_, _, _) => new CommandResult(unchecked((int)0x8A15010E), "Already up to date", "");
    var storeUpToDate = await store.UpgradeStoreAppAsync(uwpStoreApp);
    Check(storeUpToDate.Succeeded, "MsStoreService 0x8A15010E treated as succeeded");
}

// 3) UI sütun yerleşim matematiği
foreach (int width in new[] { 200, 260, 320, 480, 720, 1200 })
{
    var c5 = SistemKontrolMerkezi.UI.Controls.CogitatorRowList<object>.Compute5Columns(width, 34, 80, 90, 96);
    Check(c5.W0 >= 0 && c5.W1 >= 0 && c5.W2 >= 0 && c5.W3 >= 0 && c5.W4 >= 0
        && c5.X0 >= 0
        && c5.X0 + c5.W0 <= c5.X1
        && c5.X1 + c5.W1 <= c5.X2
        && c5.X2 + c5.W2 <= c5.X3
        && c5.X3 + c5.W3 <= c5.X4
        && c5.X4 + c5.W4 <= width,
        $"Compute5Columns invariant w={width}");

    var c2 = SistemKontrolMerkezi.UI.Controls.CogitatorRowList<object>.Compute2Columns(width);
    Check(c2.W0 >= 0 && c2.W1 >= 0 && c2.X0 >= 0 && c2.X0 + c2.W0 <= c2.X1 && c2.X1 + c2.W1 <= width,
        $"Compute2Columns invariant w={width}");
}

// 4) Kataloglar arası tekrarsızlık ve AdvancedSystemService çakışma koruması
{
    using var appsDoc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Data", "apps.json")));
    using var storeDoc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Data", "store_apps.json")));
    var wingetIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var wingetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var el in appsDoc.RootElement.GetProperty("apps").EnumerateArray())
    {
        wingetIds.Add(el.GetProperty("id").GetString()!);
        wingetNames.Add(el.GetProperty("name").GetString()!.Trim());
    }
    foreach (var el in storeDoc.RootElement.GetProperty("apps").EnumerateArray())
    {
        string sid = el.GetProperty("id").GetString()!;
        string sname = el.GetProperty("name").GetString()!.Trim();
        Check(!wingetIds.Contains(sid) && !wingetNames.Contains(sname),
            $"No cross-catalog duplicate between apps.json & store_apps.json: {sname}");
    }
    Check(true, "Cross-catalog uniqueness (apps.json vs store_apps.json)");

    var adv = new AdvancedSystemService(fake);
    var tweaks = adv.GetTweaks();
    var tweakIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var t in tweaks)
    {
        Check(tweakIds.Add(t.Id), $"Unique tweak ID: {t.Id}");
    }
    foreach (string removed in new[] { "WPFTweaksHiber", "WPFTweaksDeleteTempFiles", "WPFTweaksDiskCleanup", "WPFTweaksRestorePoint", "WPFTweaksRazerBlock" })
    {
        Check(!tweakIds.Contains(removed), $"Removed duplicate tweak stays absent: {removed}");
    }

    var allowedPairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "WPFTweaksDisableIPv6|WPFTweaksIPv46",
        "WPFToggleS3Sleep|WPFToggleStandbyFix"
    };
    var regOwners = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
    foreach (var t in tweaks)
    {
        foreach (var e in t.Entries)
        {
            string regKey = $"{e.Hive}|{e.SubKeyPath}|{e.ValueName}";
            if (!regOwners.TryGetValue(regKey, out var list))
            {
                list = [];
                regOwners[regKey] = list;
            }
            if (!list.Contains(t.Id, StringComparer.OrdinalIgnoreCase))
            {
                list.Add(t.Id);
            }
        }
    }
    foreach (var kv in regOwners.Where(kv => kv.Value.Count > 1))
    {
        var sorted = kv.Value.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        string pairKey = string.Join('|', sorted);
        Check(sorted.Length == 2 && allowedPairs.Contains(pairKey),
            $"Registry key conflict check ({kv.Key} -> {pairKey})");
    }
    Check(true, "AdvancedSystemService tweak uniqueness & Registry conflict guard");
}

sealed class RecordingRunner : IProcessRunner
{
    public List<string> Calls { get; } = [];
    public int FailAt { get; set; } = -1;
    public Func<string, IReadOnlyList<string>, bool, CommandResult>? Handler { get; set; }

    public Task<CommandResult> RunAsync(string fileName, IReadOnlyList<string> arguments,
        Action<string>? onOutputLine = null, Action<string>? onErrorLine = null,
        System.Text.Encoding? outputEncoding = null, CancellationToken cancellationToken = default)
    {
        Calls.Add(Path.GetFileName(fileName).ToLowerInvariant() + " " + string.Join(" ", arguments));
        if (Handler is not null)
        {
            return Task.FromResult(Handler(fileName, arguments, false));
        }
        return Task.FromResult(new CommandResult(Calls.Count == FailAt ? 1 : 0, "", ""));
    }

    public Task<CommandResult> RunUnelevatedAsync(string fileName, IReadOnlyList<string> arguments,
        Action<string>? onOutputLine = null, Action<string>? onErrorLine = null,
        System.Text.Encoding? outputEncoding = null, CancellationToken cancellationToken = default)
    {
        Calls.Add("unelevated " + Path.GetFileName(fileName).ToLowerInvariant() + " " + string.Join(" ", arguments));
        if (Handler is not null)
        {
            return Task.FromResult(Handler(fileName, arguments, true));
        }
        return Task.FromResult(new CommandResult(Calls.Count == FailAt ? 1 : 0, "", ""));
    }
}

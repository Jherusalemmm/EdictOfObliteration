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

sealed class RecordingRunner : IProcessRunner
{
    public List<string> Calls { get; } = [];
    public int FailAt { get; set; } = -1;
    public Task<CommandResult> RunAsync(string fileName, IReadOnlyList<string> arguments,
        Action<string>? onOutputLine = null, Action<string>? onErrorLine = null,
        System.Text.Encoding? outputEncoding = null, CancellationToken cancellationToken = default)
    {
        Calls.Add(Path.GetFileName(fileName).ToLowerInvariant() + " " + string.Join(" ", arguments));
        return Task.FromResult(new CommandResult(Calls.Count == FailAt ? 1 : 0, "", ""));
    }
}

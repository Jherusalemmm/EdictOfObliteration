using System.Text;
using System.Text.RegularExpressions;
using SistemKontrolMerkezi.Models;
using static SistemKontrolMerkezi.Services.WingetCommandResults;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Resmi winget (--source msstore) altyapısını ArgumentList ve katı Store ID Regex doğrulamasıyla
/// çalıştırarak Microsoft Store uygulama arama, kurulum ve güncelleme işlemlerini yürütür.
/// --ignore-security-hash ve --force kesinlikle kullanılmaz.
/// </summary>
public sealed partial class MsStoreService : IMsStoreService
{
    // Harf/rakamla başlayan güvenli Store ID formatı (flag enjeksiyonuna kapalı; 9WZDNCRFJ3TJ veya XP... destekli)
    [GeneratedRegex(@"^[a-zA-Z0-9][a-zA-Z0-9._-]{1,127}$", RegexOptions.Compiled)]
    private static partial Regex ValidStoreIdRegex();

    private readonly IProcessRunner _processRunner;

    private string CatalogFilePath { get; }

    public MsStoreService(IProcessRunner processRunner, string? catalogFilePath = null)
    {
        _processRunner = processRunner;
        CatalogFilePath = string.IsNullOrWhiteSpace(catalogFilePath)
            ? Path.Combine(AppContext.BaseDirectory, "Data", "store_apps.json")
            : catalogFilePath;
    }

    public static bool IsValidStoreId(string? storeId)
    {
        return !string.IsNullOrWhiteSpace(storeId)
            && storeId.Length <= 128
            && ValidStoreIdRegex().IsMatch(storeId);
    }

    public async Task<IReadOnlyList<MsStoreAppItem>> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        var apps = await CatalogReader.LoadAsync<MsStoreAppCatalog, MsStoreAppItem>(
            CatalogFilePath,
            "store_apps.json",
            static catalog =>
            {
                if (catalog.Apps is null)
                {
                    return null;
                }

                var items = catalog.Apps
                    .Where(a => a is not null && IsValidStoreId(a.Id?.Trim()) && !string.IsNullOrWhiteSpace(a.Name))
                    .Select(a => new MsStoreAppItem
                    {
                        Id = a.Id!.Trim(),
                        Name = a.Name.Trim(),
                        Description = a.Description?.Trim() ?? string.Empty,
                        IsUpgradeCandidate = false
                    })
                    .ToList();
                return catalog.Apps.Count == 0 || items.Count > 0 ? items : null;
            },
            cancellationToken).ConfigureAwait(false);
        return apps ?? [];
    }

    public async Task<IReadOnlyList<MsStoreAppItem>> SearchStoreAsync(string query, CancellationToken cancellationToken = default)
    {
        string cleaned = (query ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleaned) || cleaned.Any(char.IsControl) || cleaned.Length > 100)
        {
            return [];
        }

        string wingetPath = SystemTools.ResolveWingetPath();
        if (!File.Exists(wingetPath))
        {
            throw new FileNotFoundException(L.T("winget bulunamadı (Microsoft Store 'Uygulama Yükleyicisi' gerekli).", "winget not found (Microsoft Store 'App Installer' is required)."), wingetPath);
        }

        // --query parametresiyle argüman enjeksiyonu olmadan yalnızca msstore kaynağında ara
        var result = await _processRunner.RunAsync(
            wingetPath,
            ["search", "--query", cleaned, "--source", "msstore", "--accept-source-agreements", "--disable-interactivity"],
            outputEncoding: Encoding.UTF8,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return ParseSearchOutput(ReadScanOutput(result, cancellationToken));
    }

    public async Task<IReadOnlyList<MsStoreAppItem>> ScanUpgradesAsync(CancellationToken cancellationToken = default)
    {
        string wingetPath = SystemTools.ResolveWingetPath();
        if (!File.Exists(wingetPath))
        {
            throw new FileNotFoundException(L.T("winget bulunamadı (Microsoft Store 'Uygulama Yükleyicisi' gerekli).", "winget not found (Microsoft Store 'App Installer' is required)."), wingetPath);
        }

        // Store uygulamalarının çoğu sürümü Unknown/Bilinmiyor bildirdiği için --include-unknown ve kullanıcı bağlamı kullanılır.
        var result = await _processRunner.RunUnelevatedAsync(
            wingetPath,
            ["upgrade", "--source", "msstore", "--include-unknown", "--accept-source-agreements", "--disable-interactivity"],
            outputEncoding: Encoding.UTF8,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return ParseUpgradeOutput(ReadScanOutput(result, cancellationToken, isUpgrade: true));
    }

    public Task<QueueJobOutcome> InstallStoreAppAsync(
        MsStoreAppItem app,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default)
    {
        return RunStorePackageActionAsync(app, isUpgrade: false, onOutputLine, onProgressLine, cancellationToken);
    }

    public Task<QueueJobOutcome> UpgradeStoreAppAsync(
        MsStoreAppItem app,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default)
    {
        return RunStorePackageActionAsync(app, isUpgrade: true, onOutputLine, onProgressLine, cancellationToken);
    }

    private async Task<QueueJobOutcome> RunStorePackageActionAsync(
        MsStoreAppItem app,
        bool isUpgrade,
        Action<string>? onOutputLine,
        Action<string>? onProgressLine,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new QueueJobOutcome(false, L.T("İşlem başlatılmadan iptal edildi.", "Operation cancelled before starting."));
        }

        if (!IsValidStoreId(app.Id))
        {
            string msg = L.T($"[GÜVENLİK ENGELİ] Geçersiz Microsoft Store kimliği reddedildi: '{app.Id}'", $"[SECURITY BLOCK] Rejected invalid Microsoft Store ID: '{app.Id}'");
            onOutputLine?.Invoke(msg);
            return new QueueJobOutcome(false, L.T("Güvenlik reddi: Geçersiz Store ID.", "Security block: Invalid Store ID."));
        }

        string wingetPath = SystemTools.ResolveWingetPath();
        if (!File.Exists(wingetPath))
        {
            onOutputLine?.Invoke(L.T($"[Hata] winget bulunamadı: {wingetPath}", $"[Error] winget not found: {wingetPath}"));
            return new QueueJobOutcome(false, L.T("winget bulunamadı (Uygulama Yükleyicisi gerekli).", "winget not found (App Installer required)."));
        }

        string verb = isUpgrade ? "upgrade" : "install";
        bool isUwpStoreId = app.Id.StartsWith('9');
        bool includeUnknown = isUpgrade;

        List<string> BuildArgs(bool useSilent, bool forceUserScope)
        {
            var args = new List<string>(13)
            {
                verb,
                "--id", app.Id,
                "--exact",
                "--source", "msstore"
            };
            if (forceUserScope)
            {
                args.Add("--scope");
                args.Add("user");
            }
            if (includeUnknown)
            {
                args.Add("--include-unknown");
            }
            if (useSilent)
            {
                args.Add("--silent");
            }
            args.Add("--disable-interactivity");
            args.Add("--accept-package-agreements");
            args.Add("--accept-source-agreements");
            return args;
        }

        Task<CommandResult> ExecuteAsync(List<string> args, bool unelevated)
        {
            onOutputLine?.Invoke($"    winget {string.Join(' ', args)}");
            // Aktif kurulum asla zorla öldürülmez (CancellationToken.None)
            return unelevated
                ? _processRunner.RunUnelevatedAsync(
                    wingetPath,
                    args,
                    onOutputLine: line => RouteOutputLine(line, isErrorStream: false, onOutputLine, onProgressLine),
                    onErrorLine: line => RouteOutputLine(line, isErrorStream: true, onOutputLine, onProgressLine),
                    outputEncoding: Encoding.UTF8,
                    cancellationToken: CancellationToken.None)
                : _processRunner.RunAsync(
                    wingetPath,
                    args,
                    onOutputLine: line => RouteOutputLine(line, isErrorStream: false, onOutputLine, onProgressLine),
                    onErrorLine: line => RouteOutputLine(line, isErrorStream: true, onOutputLine, onProgressLine),
                    outputEncoding: Encoding.UTF8,
                    cancellationToken: CancellationToken.None);
        }

        bool useSilent = true;
        bool useUserScope = isUwpStoreId;
        bool unelevated = true;

        var result = await ExecuteAsync(BuildArgs(useSilent, useUserScope), unelevated).ConfigureAwait(false);

        // Bazı Store yükleyicileri --silent veya --scope user parametresini desteklemez (0x8A150059 / 0x8A150010)
        if (result.ExitCode == ExitCodeUnsupportedArgument && useSilent)
        {
            onOutputLine?.Invoke(L.T(
                $"[BİLGİ] {app.Name} sessiz kurulum (--silent) parametresini desteklemiyor; standart Store akışıyla deneniyor...",
                $"[INFO] {app.Name} does not support --silent; retrying without --silent..."));
            useSilent = false;
            result = await ExecuteAsync(BuildArgs(useSilent, useUserScope), unelevated).ConfigureAwait(false);
        }

        if (result.ExitCode is ExitCodeInstallSystemNotSupported or ExitCodeNoApplicableInstaller && !useUserScope)
        {
            onOutputLine?.Invoke(L.T(
                $"[BİLGİ] {app.Name} kullanıcı kapsamıyla (--scope user) yeniden deneniyor...",
                $"[INFO] Retrying {app.Name} with --scope user..."));
            useUserScope = true;
            result = await ExecuteAsync(BuildArgs(useSilent, useUserScope), unelevated).ConfigureAwait(false);
        }

        // Bazı XP... Win32 Store yükleyicileri yönetici yetkisi isteyebilir (0x8A150019)
        if (unelevated && result.ExitCode == ExitCodeCommandRequiresAdmin)
        {
            onOutputLine?.Invoke(L.T(
                $"[BİLGİ] {app.Name} yönetici yetkisi gerektiriyor; yükseltilmiş bağlamda yeniden deneniyor...",
                $"[INFO] {app.Name} requires administrator privileges; retrying elevated..."));
            unelevated = false;
            useUserScope = false;
            result = await ExecuteAsync(BuildArgs(useSilent, useUserScope), unelevated).ConfigureAwait(false);
        }

        // Eğer kullanıcı bağlamında Store oturumu/hizmeti beklenmedik şekilde 0x8A15001E verirse elevated değil ama scope'suz bir kez daha dene
        if (useUserScope && result.ExitCode is ExitCodeUnsupportedArgument or ExitCodeNoApplicableInstaller)
        {
            useUserScope = false;
            result = await ExecuteAsync(BuildArgs(useSilent, useUserScope), unelevated).ConfigureAwait(false);
        }

        return InterpretOutcome(result, isUpgrade);
    }

    private static QueueJobOutcome InterpretOutcome(CommandResult result, bool isUpgrade)
    {
        if (result.ExitCode == 0)
        {
            return new QueueJobOutcome(true, isUpgrade
                ? L.T("Store uygulaması güncellendi.", "Store app updated.")
                : L.T("Store uygulaması kuruldu.", "Store app installed."));
        }

        if (CompletedWithReboot(result.ExitCode))
        {
            return new QueueJobOutcome(true, L.T("Tamamlandı (yeniden başlatma önerilir).", "Completed (restart recommended)."), RebootRequired: true);
        }

        if (result.ExitCode == RebootRequiredBeforeInstall)
        {
            return new QueueJobOutcome(false, L.T("İşleme devam etmek için Windows'u yeniden başlatın.", "Restart Windows before continuing."), RebootRequired: true);
        }

        if (IsAlreadyInstalledOrUpToDate(result.ExitCode))
        {
            return new QueueJobOutcome(true, L.T("Zaten güncel sürüm kurulu.", "Already up to date."));
        }

        return new QueueJobOutcome(false, FormatFailureSummary(result));
    }

    internal static IReadOnlyList<MsStoreAppItem> ParseSearchOutput(string rawOutput)
    {
        var items = new List<MsStoreAppItem>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in WingetTableParser.Parse(rawOutput, IsValidStoreId, isStore: true, expectedSource: "msstore"))
        {
            if (!seenIds.Add(row.Id))
            {
                continue;
            }

            string version = string.Equals(row.Col3, "msstore", StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : row.Col3;
            items.Add(new MsStoreAppItem
            {
                Id = row.Id,
                Name = row.Name,
                AvailableVersion = version,
                IsUpgradeCandidate = false
            });
        }

        return items;
    }

    internal static IReadOnlyList<MsStoreAppItem> ParseUpgradeOutput(string rawOutput)
    {
        var items = new List<MsStoreAppItem>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in WingetTableParser.Parse(rawOutput, IsValidStoreId, isStore: true, expectedSource: "msstore"))
        {
            if (string.IsNullOrWhiteSpace(row.Col3) || string.IsNullOrWhiteSpace(row.Col4))
            {
                continue;
            }

            if (string.Equals(row.Col4, "msstore", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (seenIds.Add(row.Id))
            {
                items.Add(new MsStoreAppItem
                {
                    Name = row.Name,
                    Id = row.Id,
                    CurrentVersion = row.Col3,
                    AvailableVersion = row.Col4,
                    IsUpgradeCandidate = true
                });
            }
        }

        return items;
    }

    private static void RouteOutputLine(
        string rawLine,
        bool isErrorStream,
        Action<string>? onOutputLine,
        Action<string>? onProgressLine)
    {
        if (onOutputLine is null && onProgressLine is null)
        {
            return;
        }

        foreach (string segment in rawLine.Split('\r', StringSplitOptions.RemoveEmptyEntries))
        {
            string trimmed = StripAnsi(segment).Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            if (trimmed.Length <= 2 && trimmed.All(c => c is '-' or '\\' or '|' or '/'))
            {
                continue;
            }

            if (!isErrorStream && IsProgressOrSpinnerFrame(trimmed))
            {
                onProgressLine?.Invoke(ExtractReadableProgress(trimmed));
                continue;
            }

            onOutputLine?.Invoke(isErrorStream ? $"    [STDERR] {trimmed}" : $"    {trimmed}");
        }
    }
}

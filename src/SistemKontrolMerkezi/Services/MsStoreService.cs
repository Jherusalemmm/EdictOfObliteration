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

    [GeneratedRegex(@"\s{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiSpaceSplitRegex();

    [GeneratedRegex(@"\b(9[A-Z0-9]{11}|XP[A-Z0-9]{12})\b", RegexOptions.Compiled)]
    private static partial Regex CanonicalStoreIdTokenRegex();

    [GeneratedRegex(@"^(\d+([.,]\d+)?\s*(KB|MB|GB)\s*/\s*\d+([.,]\d+)?\s*(KB|MB|GB)|%?\d{1,3}%?)$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex DownloadProgressLineRegex();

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

        var result = await _processRunner.RunAsync(
            wingetPath,
            ["upgrade", "--source", "msstore", "--accept-source-agreements", "--disable-interactivity"],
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
        var arguments = new List<string>(11)
        {
            verb,
            "--id", app.Id,
            "--exact",
            "--source", "msstore",
            "--silent",
            "--disable-interactivity",
            "--accept-package-agreements",
            "--accept-source-agreements"
        };

        onOutputLine?.Invoke($"    winget {verb} --id {app.Id} --exact --source msstore --silent --disable-interactivity --accept-package-agreements --accept-source-agreements");

        // Aktif kurulum asla zorla öldürülmez (CancellationToken.None)
        var result = await _processRunner.RunAsync(
            wingetPath,
            arguments,
            onOutputLine: line => RouteOutputLine(line, isErrorStream: false, onOutputLine, onProgressLine),
            onErrorLine: line => RouteOutputLine(line, isErrorStream: true, onOutputLine, onProgressLine),
            outputEncoding: Encoding.UTF8,
            cancellationToken: CancellationToken.None).ConfigureAwait(false);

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

        if (result.ExitCode is ExitCodeUpdateNotApplicable or ExitCodePackageAlreadyInstalled or ExitCodeInstallAlreadyInstalled)
        {
            return new QueueJobOutcome(true, L.T("Zaten güncel sürüm kurulu.", "Already up to date."));
        }

        if (result.ExitCode == ExitCodeMsiAlreadyRunning)
        {
            return new QueueJobOutcome(false, L.T("Başka bir Windows kurulumu çalışıyor (Kod: 1618).", "Another Windows installer is already running (Code: 1618)."));
        }

        string source = !string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardError : result.StandardOutput;
        string? lastLine = source
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .LastOrDefault(l => l.Length > 2 && !IsProgressBarFrame(l));

        string summary = string.IsNullOrWhiteSpace(lastLine)
            ? L.T($"Hata (Kod: 0x{result.ExitCode:X8})", $"Error (Code: 0x{result.ExitCode:X8})")
            : L.T($"{lastLine} (Kod: 0x{result.ExitCode:X8})", $"{lastLine} (Code: 0x{result.ExitCode:X8})");

        return new QueueJobOutcome(false, summary);
    }

    internal static IReadOnlyList<MsStoreAppItem> ParseSearchOutput(string rawOutput)
    {
        var items = new List<MsStoreAppItem>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        bool pastSeparator = false;
        foreach (string rawLine in rawOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (!pastSeparator)
            {
                if (IsSeparatorLine(line))
                {
                    pastSeparator = true;
                }
                continue;
            }

            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("---", StringComparison.Ordinal))
            {
                continue;
            }

            if (!TryExtractNameAndStoreId(line, out string name, out string id, out string version))
            {
                continue;
            }

            if (IsValidStoreId(id) && seenIds.Add(id))
            {
                items.Add(new MsStoreAppItem
                {
                    Id = id,
                    Name = name,
                    AvailableVersion = version,
                    IsUpgradeCandidate = false
                });
            }
        }

        return items;
    }

    internal static IReadOnlyList<MsStoreAppItem> ParseUpgradeOutput(string rawOutput)
    {
        var items = new List<MsStoreAppItem>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        bool pastSeparator = false;
        foreach (string rawLine in rawOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (!pastSeparator)
            {
                if (IsSeparatorLine(line))
                {
                    pastSeparator = true;
                }
                continue;
            }

            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("---", StringComparison.Ordinal))
            {
                continue;
            }

            string[] parts = MultiSpaceSplitRegex().Split(line);
            if (parts.Length >= 4 && IsValidStoreId(parts[1]) && seenIds.Add(parts[1]))
            {
                items.Add(new MsStoreAppItem
                {
                    Name = parts[0].Trim(),
                    Id = parts[1].Trim(),
                    CurrentVersion = parts[2].Trim(),
                    AvailableVersion = parts[3].Trim(),
                    IsUpgradeCandidate = true
                });
                continue;
            }

            // Uzun uygulama adı sütuna yapıştıysa kanonik Store ID'sini yakala
            var idMatch = CanonicalStoreIdTokenRegex().Match(line);
            if (idMatch.Success && IsValidStoreId(idMatch.Value) && seenIds.Add(idMatch.Value))
            {
                string name = line[..idMatch.Index].Trim();
                string tail = line[(idMatch.Index + idMatch.Length)..].Trim();
                string[] tailParts = tail.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                string currentVer = tailParts.Length >= 1 ? tailParts[0] : string.Empty;
                string availVer = tailParts.Length >= 2 ? tailParts[1] : string.Empty;

                if (!string.IsNullOrWhiteSpace(name))
                {
                    items.Add(new MsStoreAppItem
                    {
                        Name = name,
                        Id = idMatch.Value,
                        CurrentVersion = currentVer,
                        AvailableVersion = availVer,
                        IsUpgradeCandidate = true
                    });
                }
            }
        }

        return items;
    }

    private static bool TryExtractNameAndStoreId(string line, out string name, out string id, out string version)
    {
        name = string.Empty;
        id = string.Empty;
        version = string.Empty;

        // Önce kanonik Store ID (9XXXXXXXXXXX veya XPXXXXXXXXXXXX) ile yüksek kesinlikli ayrıştırma
        var tokenMatch = CanonicalStoreIdTokenRegex().Match(line);
        if (tokenMatch.Success && tokenMatch.Index > 0)
        {
            name = line[..tokenMatch.Index].Trim();
            id = tokenMatch.Value.Trim();
            string tail = line[(tokenMatch.Index + tokenMatch.Length)..].Trim();
            string[] tailParts = MultiSpaceSplitRegex().Split(tail);
            if (tailParts.Length >= 1 && !string.Equals(tailParts[0], "msstore", StringComparison.OrdinalIgnoreCase))
            {
                version = tailParts[0].Trim();
            }
            return !string.IsNullOrWhiteSpace(name);
        }

        string[] parts = MultiSpaceSplitRegex().Split(line);
        if (parts.Length >= 2 && IsValidStoreId(parts[1]))
        {
            name = parts[0].Trim();
            id = parts[1].Trim();
            version = parts.Length >= 3 ? parts[2].Trim() : string.Empty;
            return !string.IsNullOrWhiteSpace(name);
        }

        return false;
    }

    private static bool IsSeparatorLine(string line)
    {
        return line.Length >= 12 && line.All(c => c == '-');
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
            string trimmed = segment.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            if (trimmed.Length <= 2 && trimmed.All(c => c is '-' or '\\' or '|' or '/'))
            {
                continue;
            }

            if (!isErrorStream && IsProgressBarFrame(trimmed))
            {
                onProgressLine?.Invoke(ExtractReadableProgress(trimmed));
                continue;
            }

            onOutputLine?.Invoke(isErrorStream ? $"    [STDERR] {trimmed}" : $"    {trimmed}");
        }
    }

    private static bool IsProgressBarFrame(string line)
    {
        return line.Any(c => c is '█' or '▓' or '▒' or '░' or '■' or '□')
            || DownloadProgressLineRegex().IsMatch(line);
    }

    private static string ExtractReadableProgress(string progressLine)
    {
        var cleaned = new StringBuilder(progressLine.Length);
        foreach (char c in progressLine)
        {
            if (c is not ('█' or '▓' or '▒' or '░' or '■' or '□'))
            {
                cleaned.Append(c);
            }
        }

        string text = cleaned.ToString().Trim();
        return string.IsNullOrEmpty(text) ? L.T("İndiriliyor...", "Downloading...") : text;
    }
}

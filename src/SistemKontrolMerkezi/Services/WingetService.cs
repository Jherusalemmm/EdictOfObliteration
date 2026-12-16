using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SistemKontrolMerkezi.Models;
using static SistemKontrolMerkezi.Services.WingetCommandResults;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Uygulama listesini harici Data/apps.json dosyasından okur ve Windows Paket Yöneticisi (winget)
/// üzerinden resmi kaynak, kesin kimlik, SHA-256 doğrulaması ve ArgumentList korumasıyla kurulum yapar.
/// </summary>
public sealed partial class WingetService : IWingetService
{
    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    // Harf/rakamla başlayan resmi Yayinci.Paket kimlik formatı (flag/komut enjeksiyonuna kapalı; Notepad++.Notepad++ destekli)
    [GeneratedRegex(@"^[a-zA-Z0-9][a-zA-Z0-9._+-]*\.[a-zA-Z0-9._+-]+$", RegexOptions.Compiled)]
    private static partial Regex ValidPackageIdRegex();

    private readonly IProcessRunner _processRunner;

    public string CatalogFilePath { get; }

    public WingetService(IProcessRunner processRunner, string? catalogFilePath = null)
    {
        _processRunner = processRunner;
        CatalogFilePath = string.IsNullOrWhiteSpace(catalogFilePath)
            ? Path.Combine(AppContext.BaseDirectory, "Data", "apps.json")
            : catalogFilePath;
    }

    public static bool IsValidPackageId(string? packageId)
    {
        return !string.IsNullOrWhiteSpace(packageId)
            && packageId.Length <= 128
            && ValidPackageIdRegex().IsMatch(packageId);
    }

    public static bool IsValidScope(string? scope)
    {
        return string.IsNullOrWhiteSpace(scope)
            || scope.Equals("machine", StringComparison.OrdinalIgnoreCase)
            || scope.Equals("user", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Kullanıcının seçtiği ana kurulum klasörünü güvenlik ve Windows stabilitesi açısından doğrular.
    /// </summary>
    public static bool TryValidateBaseInstallDirectory(
        string? candidatePath,
        out string normalizedPath,
        out string errorMessage)
    {
        normalizedPath = string.Empty;
        errorMessage = string.Empty;

        if (string.IsNullOrWhiteSpace(candidatePath) || candidatePath.Any(char.IsControl))
        {
            errorMessage = L.T("Geçerli bir kurulum klasörü belirtilmedi.", "No valid installation folder was specified.");
            return false;
        }

        string trimmed = candidatePath.Trim();
        if (trimmed.StartsWith(@"\\", StringComparison.Ordinal))
        {
            errorMessage = L.T("Ağ paylaşımlarına (UNC) uygulama kurulumu güvenlik nedeniyle desteklenmiyor.", "Installing applications to network shares (UNC) is not supported for security reasons.");
            return false;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(trimmed);
        }
        catch (Exception ex)
        {
            errorMessage = L.T($"Geçersiz klasör yolu: {ex.Message}", $"Invalid folder path: {ex.Message}");
            return false;
        }

        if (!Path.IsPathFullyQualified(fullPath))
        {
            errorMessage = L.T("Kurulum klasörü tam yol (ör. D:\\Programlar) olmalıdır.", "The installation folder must be a full path (e.g. D:\\Apps).");
            return false;
        }

        string? root = Path.GetPathRoot(fullPath);
        if (string.IsNullOrWhiteSpace(root))
        {
            errorMessage = L.T("Sürücü kökü tespit edilemedi.", "Could not determine the drive root.");
            return false;
        }

        string cleanFull = Path.TrimEndingDirectorySeparator(fullPath);
        string cleanRoot = Path.TrimEndingDirectorySeparator(root);

        // Doğrudan sürücü köküne (C:\ veya D:\) kurulum yerine bir alt klasör (ör. D:\Programlar) zorunlu tutulur
        if (string.Equals(cleanFull, cleanRoot, StringComparison.OrdinalIgnoreCase))
        {
            errorMessage = L.T(
                $"Doğrudan sürücü köküne ({root}) kurulum yapılamaz; lütfen bir klasör seçin (ör. {root}Programlar).",
                $"Cannot install directly to the drive root ({root}); please select a subfolder (e.g. {root}Apps).");
            return false;
        }

        try
        {
            var drive = new DriveInfo(root);
            if (!drive.IsReady || drive.DriveType != DriveType.Fixed)
            {
                errorMessage = L.T("Kurulum klasörü hazır bir yerel sabit diskte olmalıdır.", "The installation folder must be on a ready local fixed drive.");
                return false;
            }
        }
        catch
        {
            errorMessage = L.T("Seçilen sürücü bilgisi doğrulanamadı.", "Could not verify the selected drive.");
            return false;
        }

        // Tehlikeli sistem, geçici ve uygulama dizinlerini engelle
        string windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string tempDir = Path.GetTempPath();
        string windowsAppsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
        string ownAppDir = AppContext.BaseDirectory;

        if (IsSameOrSubdirectoryOf(cleanFull, windowsDir))
        {
            errorMessage = L.T("Windows sistem klasörü içine uygulama kurulamaz.", "Cannot install applications into the Windows system folder.");
            return false;
        }

        if (IsSameOrSubdirectoryOf(cleanFull, tempDir))
        {
            errorMessage = L.T("Geçici dosyalar (Temp) klasörü içine uygulama kurulamaz.", "Cannot install applications into the Temp folder.");
            return false;
        }

        if (IsSameOrSubdirectoryOf(cleanFull, windowsAppsDir))
        {
            errorMessage = L.T("Korumalı WindowsApps klasörü içine kurulum yapılamaz.", "Cannot install into the protected WindowsApps folder.");
            return false;
        }

        if (IsSameOrSubdirectoryOf(cleanFull, ownAppDir))
        {
            errorMessage = L.T("Sistem Kontrol Merkezi'nin kendi çalışma klasörü içine kurulum yapılamaz.", "Cannot install into this application's own working folder.");
            return false;
        }

        if (!Directory.Exists(cleanFull))
        {
            errorMessage = L.T($"Seçilen klasör bulunamadı: {cleanFull}", $"Selected folder not found: {cleanFull}");
            return false;
        }

        try
        {
            FileOperationPaths.EnsureRegularDirectory(cleanFull);
        }
        catch (IOException ex)
        {
            errorMessage = ex.Message;
            return false;
        }

        normalizedPath = cleanFull;
        return true;
    }

    /// <summary>
    /// Ana kurulum klasörü altında her uygulama için izole, temizlenmiş alt klasör yolu üretir (ör. D:\Programlar\7-Zip).
    /// </summary>
    public static string BuildAppSubdirectoryPath(string validatedBaseDirectory, WingetAppItem app)
    {
        string folderName = SanitizeFolderName(app.Name);
        if (string.IsNullOrWhiteSpace(folderName))
        {
            folderName = SanitizeFolderName(app.Id);
        }

        if (string.IsNullOrWhiteSpace(folderName))
        {
            folderName = "App";
        }

        string combined = Path.Combine(validatedBaseDirectory, folderName);
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(combined));
    }

    public async Task<IReadOnlyList<WingetAppItem>> LoadAppsAsync(CancellationToken cancellationToken = default)
    {
        var apps = await CatalogReader.LoadAsync<WingetAppCatalog, WingetAppItem>(
            CatalogFilePath,
            "apps.json",
            static catalog =>
            {
                if (catalog.Apps is null)
                {
                    return null;
                }

                var items = catalog.Apps
                    .Where(a => a is not null && !string.IsNullOrWhiteSpace(a.Id) && !string.IsNullOrWhiteSpace(a.Name))
                    .Select(a => new WingetAppItem
                    {
                        Id = a.Id.Trim(),
                        Name = a.Name.Trim(),
                        Category = string.IsNullOrWhiteSpace(a.Category) ? "Uygulamalar" : a.Category.Trim(),
                        Description = a.Description?.Trim() ?? string.Empty,
                        Scope = string.IsNullOrWhiteSpace(a.Scope) ? null : a.Scope.Trim().ToLowerInvariant(),
                        SupportsCustomLocation = a.SupportsCustomLocation,
                        DirectDownloadUrl = string.IsNullOrWhiteSpace(a.DirectDownloadUrl) ? null : a.DirectDownloadUrl.Trim(),
                        DirectDownloadFileName = string.IsNullOrWhiteSpace(a.DirectDownloadFileName) ? null : a.DirectDownloadFileName.Trim(),
                        ShortNotice = string.IsNullOrWhiteSpace(a.ShortNotice) ? null : a.ShortNotice.Trim()
                    })
                    .ToList();
                return catalog.Apps.Count == 0 || items.Count > 0 ? items : null;
            },
            cancellationToken).ConfigureAwait(false);

        return apps ?? throw new FileNotFoundException(
            L.T($"Uygulama listesi okunamadı: {CatalogFilePath}", $"Could not read application catalog: {CatalogFilePath}"),
            CatalogFilePath);
    }

    public async Task<WingetInstallResult> InstallAppAsync(
        WingetAppItem app,
        string? customBaseDirectory = null,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default)
    {
        // Yumuşak iptal: token yalnızca kurulum BAŞLAMADAN önce kontrol edilir.
        if (cancellationToken.IsCancellationRequested)
        {
            return new WingetInstallResult(app, WingetInstallState.Cancelled, -1, L.T("Kurulum başlatılmadan iptal edildi.", "Installation cancelled before starting."));
        }

        if (app.IsDirectDownload)
        {
            return new WingetInstallResult(app, WingetInstallState.Failed, -1, L.T("Doğrudan indirmeli araç Winget üzerinden kurulmaz.", "Direct-download tool is not installed via Winget."));
        }

        if (!IsValidPackageId(app.Id))
        {
            string securityMessage = L.T(
                $"[GÜVENLİK ENGELİ] Geçersiz Winget paket kimliği reddedildi: '{app.Id}' (Beklenen biçim: Yayinci.Paket)",
                $"[SECURITY BLOCK] Rejected invalid Winget package ID: '{app.Id}' (Expected format: Publisher.Package)");
            onOutputLine?.Invoke(securityMessage);
            return new WingetInstallResult(app, WingetInstallState.Failed, -1, L.T("Güvenlik reddi: Geçersiz paket kimliği.", "Security block: Invalid package ID."));
        }

        if (!IsValidScope(app.Scope))
        {
            string scopeError = L.T(
                $"[GÜVENLİK ENGELİ] Geçersiz kurulum kapsamı (scope) reddedildi: '{app.Scope}' (Yalnızca 'machine' veya 'user' olabilir).",
                $"[SECURITY BLOCK] Rejected invalid install scope: '{app.Scope}' (Only 'machine' or 'user' allowed).");
            onOutputLine?.Invoke(scopeError);
            return new WingetInstallResult(app, WingetInstallState.Failed, -1, L.T("Güvenlik reddi: Geçersiz kurulum kapsamı.", "Security block: Invalid scope value."));
        }

        // SHA-256 doğrulaması her zaman aktif: --ignore-security-hash ve --force kesinlikle kullanılmaz.
        List<string> BuildInstallArgs(string? locationDir)
        {
            var args = new List<string>(14)
            {
                "install",
                "--id", app.Id,
                "--exact",
                "--source", "winget",
                "--silent",
                "--disable-interactivity",
                "--accept-package-agreements",
                "--accept-source-agreements"
            };

            if (!string.IsNullOrWhiteSpace(app.Scope))
            {
                args.Add("--scope");
                args.Add(app.Scope);
            }

            if (!string.IsNullOrWhiteSpace(locationDir))
            {
                args.Add("--location");
                args.Add(locationDir);
            }

            return args;
        }

        string? validBaseDir = null;
        string? targetAppDir = null;
        bool usedCustomLocation = false;
        if (!string.IsNullOrWhiteSpace(customBaseDirectory))
        {
            if (!TryValidateBaseInstallDirectory(customBaseDirectory, out string validated, out string dirError))
            {
                onOutputLine?.Invoke(L.T($"[GÜVENLİK ENGELİ] {dirError}", $"[SECURITY BLOCK] {dirError}"));
                return new WingetInstallResult(app, WingetInstallState.Failed, -1, dirError);
            }

            validBaseDir = validated;
            if (app.SupportsCustomLocation)
            {
                targetAppDir = BuildAppSubdirectoryPath(validBaseDir, app);
                usedCustomLocation = true;
                onOutputLine?.Invoke(L.T($"[KONUM] Hedef kurulum klasörü: {targetAppDir}", $"[LOCATION] Target install folder: {targetAppDir}"));
            }
            else
            {
                onOutputLine?.Invoke(L.T(
                    $"[BİLGİ] {app.Name} özel klasör seçimini desteklemiyor (sabit konumlu istisna); kendi standart konumuna kuruluyor.",
                    $"[INFO] {app.Name} does not support custom install folders (fixed-path installer); using its default location."));
            }
        }

        string wingetPath = SystemTools.ResolveWingetPath();
        if (!File.Exists(wingetPath))
        {
            onOutputLine?.Invoke(L.T($"[HATA] winget bulunamadı: {wingetPath}", $"[Error] winget not found: {wingetPath}"));
            onOutputLine?.Invoke(L.T("[HATA] Microsoft Store'dan 'Uygulama Yükleyicisi' (App Installer) kurulu olmalıdır.", "[Error] Microsoft Store 'App Installer' must be installed."));
            return new WingetInstallResult(app, WingetInstallState.Failed, -1, L.T("winget bulunamadı (Uygulama Yükleyicisi gerekli).", "winget not found (App Installer required)."));
        }

        Task<CommandResult> RunInstallAsync(List<string> args, bool unelevated)
        {
            onOutputLine?.Invoke($"    winget {string.Join(' ', args)}");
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

        // Çalışan kurulum programı ASLA zorla sonlandırılmaz (yarım kurulum ve bozuk
        // kaldırma kayıtlarını önlemek için). Bu yüzden işleme iptal belirteci verilmez.
        bool runUnelevated = false;
        var currentArgs = BuildInstallArgs(targetAppDir);
        var result = await RunInstallAsync(currentArgs, runUnelevated).ConfigureAwait(false);

        // 1) Sabit konumlu veya --location parametresini reddeden paketlerde otomatik Windows varsayılan konumuna geri dön
        if (usedCustomLocation && IsLocationUnsupportedFailure(result))
        {
            onOutputLine?.Invoke(L.T(
                $"[BİLGİ] {app.Name} özel kurulum klasörünü desteklemiyor; Windows varsayılan konumuna yeniden kuruluyor...",
                $"[INFO] {app.Name} does not support custom install folders; retrying with Windows default location..."));
            targetAppDir = null;
            usedCustomLocation = false;
            currentArgs = BuildInstallArgs(locationDir: null);
            result = await RunInstallAsync(currentArgs, runUnelevated).ConfigureAwait(false);
        }

        // 2) Özel konum seçilmemişken yükleyici --location zorunlu kılıyorsa (ör. Blizzard.BattleNet) Program Files altına kur
        if (!usedCustomLocation && result.ExitCode == ExitCodeInstallLocationRequired)
        {
            string defaultProgramFilesDir = BuildAppSubdirectoryPath(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                app);
            onOutputLine?.Invoke(L.T(
                $"[BİLGİ] {app.Name} açık kurulum klasörü gerektiriyor; '{defaultProgramFilesDir}' konumuna kuruluyor...",
                $"[INFO] {app.Name} requires an explicit install folder; installing to '{defaultProgramFilesDir}'..."));
            targetAppDir = defaultProgramFilesDir;
            usedCustomLocation = true;
            currentArgs = BuildInstallArgs(targetAppDir);
            result = await RunInstallAsync(currentArgs, runUnelevated).ConfigureAwait(false);
        }

        // 3) Yönetici yükseltmesini reddeden (elevationProhibited) veya kullanıcı kapsamı bekleyen yükleyicilerde standart kullanıcıyla tekrar dene
        if (!runUnelevated && (result.ExitCode == ExitCodeInstallerProhibitsElevation
            || (result.ExitCode == ExitCodeNoApplicableInstaller && string.IsNullOrWhiteSpace(app.Scope) && !usedCustomLocation)))
        {
            onOutputLine?.Invoke(L.T(
                $"[BİLGİ] {app.Name} yönetici yetkisi olmadan (standart kullanıcı bağlamında) yeniden deneniyor...",
                $"[INFO] Retrying {app.Name} without administrator elevation (standard user context)..."));
            runUnelevated = true;
            result = await RunInstallAsync(currentArgs, runUnelevated).ConfigureAwait(false);

            if (usedCustomLocation && IsLocationUnsupportedFailure(result))
            {
                onOutputLine?.Invoke(L.T(
                    $"[BİLGİ] {app.Name} özel kurulum klasörünü desteklemiyor; Windows varsayılan konumuna yeniden kuruluyor...",
                    $"[INFO] {app.Name} does not support custom install folders; retrying with Windows default location..."));
                targetAppDir = null;
                usedCustomLocation = false;
                currentArgs = BuildInstallArgs(locationDir: null);
                result = await RunInstallAsync(currentArgs, runUnelevated).ConfigureAwait(false);
            }
        }

        if (result.IsCancelled)
        {
            return new WingetInstallResult(app, WingetInstallState.Cancelled, result.ExitCode, L.T("Kurulum iptal edildi.", "Installation cancelled."));
        }

        var interpreted = InterpretExitCode(app, result);
        if (usedCustomLocation && interpreted.FinalState == WingetInstallState.AlreadyInstalled)
        {
            onOutputLine?.Invoke(L.T(
                $"[BİLGİ] {app.Name} bilgisayarda zaten kurulu olduğu için mevcut kurulum yeri değiştirilmedi.",
                $"[INFO] {app.Name} is already installed; existing install location was not changed."));
        }

        return interpreted;
    }

    private static bool IsLocationUnsupportedFailure(CommandResult result)
    {
        if (result.ExitCode is ExitCodeUnsupportedArgument or ExitCodeNoApplicableInstaller)
        {
            return true;
        }

        string combined = StripAnsi(result.StandardOutput + "\n" + result.StandardError);
        return combined.Contains("--location", StringComparison.OrdinalIgnoreCase)
            || combined.Contains("install location", StringComparison.OrdinalIgnoreCase)
            || combined.Contains("kurulum konumu", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlySet<string>> GetInstalledPackageIdsAsync(CancellationToken cancellationToken = default)
    {
        string wingetPath = SystemTools.ResolveWingetPath();
        if (!File.Exists(wingetPath))
        {
            throw new FileNotFoundException(L.T("winget bulunamadı (Uygulama Yükleyicisi gerekli).", "winget not found (App Installer required)."), wingetPath);
        }

        var result = await _processRunner.RunAsync(
            wingetPath,
            ["list", "--source", "winget", "--accept-source-agreements", "--disable-interactivity"],
            outputEncoding: Encoding.UTF8,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return ParseInstalledIds(ReadScanOutput(result, cancellationToken));
    }

    public async Task<IReadOnlyList<WingetInstalledAppItem>> ScanInstalledAppsAsync(CancellationToken cancellationToken = default)
    {
        string wingetPath = SystemTools.ResolveWingetPath();
        if (!File.Exists(wingetPath))
        {
            throw new FileNotFoundException(L.T("winget bulunamadı (Uygulama Yükleyicisi gerekli).", "winget not found (App Installer required)."), wingetPath);
        }

        var result = await _processRunner.RunAsync(
            wingetPath,
            ["list", "--source", "winget", "--accept-source-agreements", "--disable-interactivity"],
            outputEncoding: Encoding.UTF8,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return ParseInstalledApps(ReadScanOutput(result, cancellationToken));
    }

    public async Task ExportBackupAsync(
        string filePath,
        IReadOnlyList<WingetInstalledAppItem> items,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException(L.T("Geçerli bir hedef dosya yolu belirtilmedi.", "No valid destination file path was specified."), nameof(filePath));
        }

        var validItems = new List<WingetInstalledAppItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (item is not null
                && IsValidPackageId(item.Id)
                && item.Id.Any(char.IsLetter)
                && seen.Add(item.Id))
            {
                validItems.Add(item);
            }
        }

        if (validItems.Count == 0)
        {
            throw new InvalidOperationException(L.T("Dışa aktarılacak geçerli Winget paketi bulunamadı.", "No valid Winget packages to export."));
        }

        string? directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var writerOptions = new JsonWriterOptions { Indented = true };
        await using var stream = new FileStream(
            filePath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            useAsync: true);
        await using var writer = new Utf8JsonWriter(stream, writerOptions);

        writer.WriteStartObject();
        writer.WriteString("$schema", "https://aka.ms/winget-packages.schema.2.0.json");
        writer.WriteString("CreationDate", DateTimeOffset.Now.ToString("O"));

        writer.WriteStartArray("Sources");
        writer.WriteStartObject();

        writer.WriteStartObject("SourceDetails");
        writer.WriteString("Argument", "https://cdn.winget.microsoft.com/cache");
        writer.WriteString("Identifier", "Microsoft.Winget.Source_8wekyb3d8bbwe");
        writer.WriteString("Name", "winget");
        writer.WriteString("Type", "Microsoft.PreIndexed.Package");
        writer.WriteEndObject();

        writer.WriteStartArray("Packages");
        foreach (var item in validItems)
        {
            writer.WriteStartObject();
            writer.WriteString("PackageIdentifier", item.Id);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        writer.WriteEndObject();
        writer.WriteEndArray();

        // Edict of Obliteration için dost canlısı uygulama adı/sürüm ek bilgisi (winget import ile uyumlu)
        writer.WriteStartObject("EdictMetadata");
        writer.WriteString("ExportedBy", "Edict of Obliteration");

        writer.WriteStartObject("AppNames");
        foreach (var item in validItems)
        {
            writer.WriteString(item.Id, string.IsNullOrWhiteSpace(item.Name) ? item.Id : item.Name);
        }
        writer.WriteEndObject();

        writer.WriteStartObject("AppVersions");
        foreach (var item in validItems)
        {
            writer.WriteString(item.Id, string.IsNullOrWhiteSpace(item.InstalledVersion) ? "-" : item.InstalledVersion);
        }
        writer.WriteEndObject();

        writer.WriteEndObject();
        writer.WriteEndObject();

        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<WingetBackupLoadResult> LoadBackupFileAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            throw new FileNotFoundException(L.T("Yedek dosyası bulunamadı.", "Backup file not found."), filePath);
        }

        const long maxBackupBytes = 5 * 1024 * 1024;
        var fileInfo = new FileInfo(filePath);
        if (fileInfo.Length > maxBackupBytes)
        {
            throw new InvalidOperationException(L.T("Seçilen JSON dosyası güvenlik sınırını (5 MB) aşıyor.", "Selected JSON file exceeds the 5 MB safety limit."));
        }

        var docOptions = new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        await using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite,
            bufferSize: 4096,
            useAsync: true);
        using var document = await JsonDocument.ParseAsync(stream, docOptions, cancellationToken).ConfigureAwait(false);

        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException(L.T("Geçersiz yedek JSON biçimi.", "Invalid backup JSON format."));
        }

        var appNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var appVersions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (TryGetPropertyIgnoreCase(document.RootElement, "EdictMetadata", out var metaEl)
            && metaEl.ValueKind == JsonValueKind.Object)
        {
            ReadStringMap(metaEl, "AppNames", appNames);
            ReadStringMap(metaEl, "AppVersions", appVersions);
        }

        var items = new List<WingetInstalledAppItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int skippedInvalid = 0;

        // 1. Resmi Winget Export 2.0 şeması: Sources[].Packages[].PackageIdentifier
        if (TryGetPropertyIgnoreCase(document.RootElement, "Sources", out var sourcesEl)
            && sourcesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var sourceEl in sourcesEl.EnumerateArray())
            {
                if (sourceEl.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                // Yalnızca resmi winget kaynağına ait paketleri kabul et
                if (TryGetPropertyIgnoreCase(sourceEl, "SourceDetails", out var detailsEl)
                    && detailsEl.ValueKind == JsonValueKind.Object
                    && TryGetPropertyIgnoreCase(detailsEl, "Name", out var sourceNameEl)
                    && sourceNameEl.ValueKind == JsonValueKind.String)
                {
                    string srcName = sourceNameEl.GetString()?.Trim() ?? string.Empty;
                    if (!string.IsNullOrEmpty(srcName) && !string.Equals(srcName, "winget", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                }

                if (!TryGetPropertyIgnoreCase(sourceEl, "Packages", out var packagesEl)
                    || packagesEl.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var pkgEl in packagesEl.EnumerateArray())
                {
                    if (pkgEl.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    string rawId = TryGetStringProperty(pkgEl, "PackageIdentifier") ?? string.Empty;
                    rawId = rawId.Trim();
                    if (string.IsNullOrEmpty(rawId))
                    {
                        continue;
                    }

                    if (!IsValidPackageId(rawId) || !rawId.Any(char.IsLetter))
                    {
                        skippedInvalid++;
                        continue;
                    }

                    if (!seen.Add(rawId))
                    {
                        continue;
                    }

                    string name = appNames.TryGetValue(rawId, out string? friendlyName) && !string.IsNullOrWhiteSpace(friendlyName)
                        ? friendlyName
                        : rawId;

                    string pkgVersion = TryGetStringProperty(pkgEl, "Version") ?? string.Empty;
                    string version = !string.IsNullOrWhiteSpace(pkgVersion)
                        ? pkgVersion.Trim()
                        : (appVersions.TryGetValue(rawId, out string? metaVer) && !string.IsNullOrWhiteSpace(metaVer)
                            ? metaVer
                            : L.T("En Güncel", "Latest"));

                    items.Add(new WingetInstalledAppItem(rawId, name, version));
                }
            }
        }
        // 2. Katalog (apps.json) uyumlu yedek: { "apps": [ { "id": "...", "name": "..." } ] }
        else if (TryGetPropertyIgnoreCase(document.RootElement, "Apps", out var appsEl)
            && appsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var appEl in appsEl.EnumerateArray())
            {
                if (appEl.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                // Doğrudan indirmeli (Winget dışı) girdileri atla
                if (!string.IsNullOrWhiteSpace(TryGetStringProperty(appEl, "DirectDownloadUrl")))
                {
                    continue;
                }

                string rawId = (TryGetStringProperty(appEl, "Id") ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(rawId))
                {
                    continue;
                }

                if (!IsValidPackageId(rawId) || !rawId.Any(char.IsLetter))
                {
                    skippedInvalid++;
                    continue;
                }

                if (!seen.Add(rawId))
                {
                    continue;
                }

                string name = (TryGetStringProperty(appEl, "Name") ?? rawId).Trim();
                items.Add(new WingetInstalledAppItem(rawId, string.IsNullOrEmpty(name) ? rawId : name, L.T("En Güncel", "Latest")));
            }
        }

        items.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return new WingetBackupLoadResult(items, skippedInvalid);
    }

    public async Task<IReadOnlyList<WingetUpgradeItem>> ScanUpgradesAsync(CancellationToken cancellationToken = default)
    {
        string wingetPath = SystemTools.ResolveWingetPath();
        if (!File.Exists(wingetPath))
        {
            throw new FileNotFoundException(L.T("winget bulunamadı (Uygulama Yükleyicisi gerekli).", "winget not found (App Installer required)."), wingetPath);
        }

        var result = await _processRunner.RunAsync(
            wingetPath,
            ["upgrade", "--source", "winget", "--include-unknown", "--accept-source-agreements", "--disable-interactivity"],
            outputEncoding: Encoding.UTF8,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return ParseUpgradeOutput(ReadScanOutput(result, cancellationToken, isUpgrade: true));
    }

    public async Task<IReadOnlyList<WingetSearchResultItem>> SearchPackagesAsync(
        string query,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string trimmed = (query ?? string.Empty).Trim();
        if (trimmed.Length < 2 || trimmed.Length > 100 || trimmed.Any(char.IsControl) || trimmed.StartsWith('-'))
        {
            throw new ArgumentException(
                L.T("Arama sorgusu en az 2 karakter olmalı ve '-' ile başlamamalıdır.", "Search query must be at least 2 characters and must not start with '-'."),
                nameof(query));
        }

        string wingetPath = SystemTools.ResolveWingetPath();
        if (!File.Exists(wingetPath))
        {
            throw new FileNotFoundException(L.T("winget bulunamadı (Uygulama Yükleyicisi gerekli).", "winget not found (App Installer required)."), wingetPath);
        }

        var result = await _processRunner.RunAsync(
            wingetPath,
            ["search", "--query", trimmed, "--source", "winget", "--accept-source-agreements", "--disable-interactivity", "--count", "60"],
            outputEncoding: Encoding.UTF8,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return ParseSearchOutput(ReadScanOutput(result, cancellationToken));
    }

    public async Task<QueueJobOutcome> UpgradeAppAsync(
        WingetUpgradeItem item,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new QueueJobOutcome(false, L.T("Güncelleme başlatılmadan iptal edildi.", "Update cancelled before starting."));
        }

        if (!IsValidPackageId(item.Id))
        {
            onOutputLine?.Invoke(L.T($"[GÜVENLİK ENGELİ] Geçersiz Winget paket kimliği reddedildi: '{item.Id}'", $"[SECURITY BLOCK] Rejected invalid Winget package ID: '{item.Id}'"));
            return new QueueJobOutcome(false, L.T("Güvenlik reddi: Geçersiz paket kimliği.", "Security block: Invalid package ID."));
        }

        string wingetPath = SystemTools.ResolveWingetPath();
        if (!File.Exists(wingetPath))
        {
            onOutputLine?.Invoke(L.T($"[Hata] winget bulunamadı: {wingetPath}", $"[Error] winget not found: {wingetPath}"));
            return new QueueJobOutcome(false, L.T("winget bulunamadı (Uygulama Yükleyicisi gerekli).", "winget not found (App Installer required)."));
        }

        // SHA-256 doğrulaması her zaman aktif; --ignore-security-hash ve --force kesinlikle kullanılmaz.
        List<string> BuildUpgradeArgs(bool includeUnknown, string? locationDir)
        {
            var args = new List<string>(12)
            {
                "upgrade",
                "--id", item.Id,
                "--exact",
                "--source", "winget",
                "--silent",
                "--disable-interactivity",
                "--accept-package-agreements",
                "--accept-source-agreements"
            };
            if (includeUnknown)
            {
                args.Add("--include-unknown");
            }
            if (!string.IsNullOrWhiteSpace(locationDir))
            {
                args.Add("--location");
                args.Add(locationDir);
            }
            return args;
        }

        bool needsIncludeUnknown = IsUnknownVersionString(item.CurrentVersion);
        var arguments = BuildUpgradeArgs(needsIncludeUnknown, locationDir: null);
        onOutputLine?.Invoke($"    winget {string.Join(' ', arguments)}");

        var result = await _processRunner.RunAsync(
            wingetPath,
            arguments,
            onOutputLine: line => RouteOutputLine(line, isErrorStream: false, onOutputLine, onProgressLine),
            onErrorLine: line => RouteOutputLine(line, isErrorStream: true, onOutputLine, onProgressLine),
            outputEncoding: Encoding.UTF8,
            cancellationToken: CancellationToken.None).ConfigureAwait(false);

        if (result.ExitCode == ExitCodeInstallLocationRequired)
        {
            string fallbackDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                string.IsNullOrWhiteSpace(SanitizeFolderName(item.Name)) ? SanitizeFolderName(item.Id) : SanitizeFolderName(item.Name));
            var locArgs = BuildUpgradeArgs(needsIncludeUnknown, fallbackDir);
            onOutputLine?.Invoke($"    winget {string.Join(' ', locArgs)}");
            result = await _processRunner.RunAsync(
                wingetPath,
                locArgs,
                onOutputLine: line => RouteOutputLine(line, isErrorStream: false, onOutputLine, onProgressLine),
                onErrorLine: line => RouteOutputLine(line, isErrorStream: true, onOutputLine, onProgressLine),
                outputEncoding: Encoding.UTF8,
                cancellationToken: CancellationToken.None).ConfigureAwait(false);
        }

        if (result.ExitCode == ExitCodeInstallerProhibitsElevation)
        {
            onOutputLine?.Invoke(L.T(
                $"[BİLGİ] {item.Name} yönetici yetkisi olmadan (standart kullanıcı bağlamında) yeniden deneniyor...",
                $"[INFO] Retrying {item.Name} without administrator elevation (standard user context)..."));
            result = await _processRunner.RunUnelevatedAsync(
                wingetPath,
                arguments,
                onOutputLine: line => RouteOutputLine(line, isErrorStream: false, onOutputLine, onProgressLine),
                onErrorLine: line => RouteOutputLine(line, isErrorStream: true, onOutputLine, onProgressLine),
                outputEncoding: Encoding.UTF8,
                cancellationToken: CancellationToken.None).ConfigureAwait(false);
        }

        if (result.ExitCode == 0)
        {
            return new QueueJobOutcome(true, L.T("Başarıyla güncellendi.", "Updated successfully."));
        }

        if (CompletedWithReboot(result.ExitCode))
        {
            return new QueueJobOutcome(true, L.T("Güncellendi (yeniden başlatma önerilir).", "Updated (restart recommended)."), RebootRequired: true);
        }

        if (result.ExitCode == RebootRequiredBeforeInstall)
        {
            return new QueueJobOutcome(false, L.T("Güncelleme için Windows'u yeniden başlatın.", "Restart Windows before updating."), RebootRequired: true);
        }

        if (IsAlreadyInstalledOrUpToDate(result.ExitCode))
        {
            return new QueueJobOutcome(true, L.T("Zaten güncel sürüm kurulu.", "Already up to date."));
        }

        return new QueueJobOutcome(false, FormatFailureSummary(result));
    }

    private static bool IsUnknownVersionString(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return true;
        }

        string v = version.Trim();
        return v is "-" or "Unknown" or "Bilinmiyor" or "Bilinmeyen"
            || v.Equals("Unknown", StringComparison.OrdinalIgnoreCase)
            || v.Equals("Bilinmiyor", StringComparison.OrdinalIgnoreCase)
            || v.Equals("Bilinmeyen", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<QueueJobOutcome> UninstallAppAsync(
        WingetAppItem app,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new QueueJobOutcome(false, L.T("Kaldırma başlatılmadan iptal edildi.", "Uninstall cancelled before starting."));
        }

        if (app.IsDirectDownload)
        {
            return new QueueJobOutcome(false, L.T("Doğrudan indirmeli araç Winget ile kaldırılamaz.", "Direct-download tool cannot be uninstalled via Winget."));
        }

        if (!IsValidPackageId(app.Id))
        {
            onOutputLine?.Invoke(L.T($"[GÜVENLİK ENGELİ] Geçersiz Winget paket kimliği reddedildi: '{app.Id}'", $"[SECURITY BLOCK] Rejected invalid Winget package ID: '{app.Id}'"));
            return new QueueJobOutcome(false, L.T("Güvenlik reddi: Geçersiz paket kimliği.", "Security block: Invalid package ID."));
        }

        string wingetPath = SystemTools.ResolveWingetPath();
        if (!File.Exists(wingetPath))
        {
            onOutputLine?.Invoke(L.T($"[Hata] winget bulunamadı: {wingetPath}", $"[Error] winget not found: {wingetPath}"));
            return new QueueJobOutcome(false, L.T("winget bulunamadı (Uygulama Yükleyicisi gerekli).", "winget not found (App Installer required)."));
        }

        var arguments = new List<string>(9)
        {
            "uninstall",
            "--id", app.Id,
            "--exact",
            "--source", "winget",
            "--silent",
            "--disable-interactivity",
            "--accept-source-agreements"
        };

        onOutputLine?.Invoke($"    winget {string.Join(' ', arguments)}");

        var result = await _processRunner.RunAsync(
            wingetPath,
            arguments,
            onOutputLine: line => RouteOutputLine(line, isErrorStream: false, onOutputLine, onProgressLine),
            onErrorLine: line => RouteOutputLine(line, isErrorStream: true, onOutputLine, onProgressLine),
            outputEncoding: Encoding.UTF8,
            cancellationToken: CancellationToken.None).ConfigureAwait(false);

        if (result.ExitCode == ExitCodeInstallerProhibitsElevation)
        {
            onOutputLine?.Invoke(L.T(
                $"[BİLGİ] {app.Name} kaldırma işlemi standart kullanıcı bağlamında yeniden deneniyor...",
                $"[INFO] Retrying uninstall of {app.Name} without administrator elevation..."));
            result = await _processRunner.RunUnelevatedAsync(
                wingetPath,
                arguments,
                onOutputLine: line => RouteOutputLine(line, isErrorStream: false, onOutputLine, onProgressLine),
                onErrorLine: line => RouteOutputLine(line, isErrorStream: true, onOutputLine, onProgressLine),
                outputEncoding: Encoding.UTF8,
                cancellationToken: CancellationToken.None).ConfigureAwait(false);
        }

        if (result.ExitCode == 0)
        {
            return new QueueJobOutcome(true, L.T("Başarıyla kaldırıldı.", "Uninstalled successfully."));
        }

        if (CompletedWithReboot(result.ExitCode))
        {
            return new QueueJobOutcome(true, L.T("Kaldırıldı (yeniden başlatma önerilir).", "Uninstalled (restart recommended)."), RebootRequired: true);
        }

        if (result.ExitCode == RebootRequiredBeforeInstall)
        {
            return new QueueJobOutcome(false, L.T("Kaldırma için Windows'u yeniden başlatın.", "Restart Windows before uninstalling."), RebootRequired: true);
        }

        return new QueueJobOutcome(false, FormatFailureSummary(result));
    }

    internal static IReadOnlyList<WingetInstalledAppItem> ParseInstalledApps(string rawOutput)
    {
        var items = new List<WingetInstalledAppItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in WingetTableParser.Parse(rawOutput, IsValidPackageId, isStore: false, expectedSource: "winget"))
        {
            if (!seen.Add(row.Id))
            {
                continue;
            }

            string version = string.IsNullOrWhiteSpace(row.Col3) || string.Equals(row.Col3, "winget", StringComparison.OrdinalIgnoreCase)
                ? "-"
                : row.Col3;
            items.Add(new WingetInstalledAppItem(row.Id, row.Name, version));
        }

        items.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return items;
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.TryGetProperty(name, out value))
        {
            return true;
        }

        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string? TryGetStringProperty(JsonElement obj, string name)
    {
        return TryGetPropertyIgnoreCase(obj, name, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;
    }

    private static void ReadStringMap(JsonElement parent, string propertyName, Dictionary<string, string> target)
    {
        if (!TryGetPropertyIgnoreCase(parent, propertyName, out var mapEl) || mapEl.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var prop in mapEl.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.String)
            {
                string? val = prop.Value.GetString();
                if (!string.IsNullOrWhiteSpace(val))
                {
                    target[prop.Name] = val.Trim();
                }
            }
        }
    }

    internal static HashSet<string> ParseInstalledIds(string rawOutput)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in WingetTableParser.Parse(rawOutput, IsValidPackageId, isStore: false, expectedSource: "winget"))
        {
            ids.Add(row.Id);
        }

        return ids;
    }

    internal static IReadOnlyList<WingetUpgradeItem> ParseUpgradeOutput(string rawOutput)
    {
        var items = new List<WingetUpgradeItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in WingetTableParser.Parse(rawOutput, IsValidPackageId, isStore: false, expectedSource: "winget"))
        {
            if (string.IsNullOrWhiteSpace(row.Col3) || string.IsNullOrWhiteSpace(row.Col4))
            {
                continue;
            }

            if (string.Equals(row.Col4, "winget", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (seen.Add(row.Id))
            {
                items.Add(new WingetUpgradeItem(row.Id, row.Name, row.Col3, row.Col4));
            }
        }

        return items;
    }

    internal static IReadOnlyList<WingetSearchResultItem> ParseSearchOutput(string rawOutput)
    {
        var items = new List<WingetSearchResultItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in WingetTableParser.Parse(rawOutput, IsValidPackageId, isStore: false, expectedSource: "winget"))
        {
            if (!seen.Add(row.Id))
            {
                continue;
            }

            string version = string.IsNullOrWhiteSpace(row.Col3) || string.Equals(row.Col3, "winget", StringComparison.OrdinalIgnoreCase)
                ? "-"
                : row.Col3;
            items.Add(new WingetSearchResultItem(row.Id, row.Name, version));
        }

        return items;
    }

    private static bool IsSameOrSubdirectoryOf(string candidateDir, string protectedDir)
    {
        if (string.IsNullOrWhiteSpace(protectedDir))
        {
            return false;
        }

        try
        {
            string cleanProtected = Path.TrimEndingDirectorySeparator(Path.GetFullPath(protectedDir));
            return string.Equals(candidateDir, cleanProtected, StringComparison.OrdinalIgnoreCase)
                || candidateDir.StartsWith(cleanProtected + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string SanitizeFolderName(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return string.Empty;
        }

        char[] invalidChars = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(rawName.Length);
        foreach (char c in rawName)
        {
            if (Array.IndexOf(invalidChars, c) >= 0 || char.IsControl(c))
            {
                sb.Append(' ');
            }
            else
            {
                sb.Append(c);
            }
        }

        // Fazla boşlukları tek boşluğa indir, baştaki/sondaki boşluk ve sondaki noktaları temizle
        string collapsed = string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Trim()
            .TrimEnd('.');

        if (string.IsNullOrWhiteSpace(collapsed))
        {
            return string.Empty;
        }

        string baseWithoutExt = collapsed.Split('.')[0];
        if (ReservedWindowsNames.Contains(collapsed) || ReservedWindowsNames.Contains(baseWithoutExt))
        {
            return $"_{collapsed}";
        }

        return collapsed;
    }

    private static WingetInstallResult InterpretExitCode(WingetAppItem app, CommandResult result)
    {
        if (result.ExitCode == 0)
        {
            return new WingetInstallResult(app, WingetInstallState.Installed, 0, L.T("Başarıyla kuruldu.", "Installed successfully."));
        }

        if (CompletedWithReboot(result.ExitCode))
        {
            return new WingetInstallResult(
                app,
                WingetInstallState.InstalledRebootRequired,
                result.ExitCode,
                L.T("Kuruldu (yeniden başlatma önerilir).", "Installed (restart recommended)."));
        }

        if (result.ExitCode == RebootRequiredBeforeInstall)
        {
            return new WingetInstallResult(app, WingetInstallState.Failed, result.ExitCode,
                L.T("Kurulum için Windows'u yeniden başlatın.", "Restart Windows before installing."))
            {
                RequiresRestartBeforeInstall = true
            };
        }

        if (IsAlreadyInstalledOrUpToDate(result.ExitCode))
        {
            return new WingetInstallResult(
                app,
                WingetInstallState.AlreadyInstalled,
                result.ExitCode,
                L.T("Zaten güncel sürüm kurulu.", "Already up to date."));
        }

        return new WingetInstallResult(app, WingetInstallState.Failed, result.ExitCode, FormatFailureSummary(result));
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

        string[] segments = rawLine.Split('\r', StringSplitOptions.RemoveEmptyEntries);
        foreach (string segment in segments)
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

            onOutputLine?.Invoke(isErrorStream ? $"[STDERR] {trimmed}" : trimmed);
        }
    }
}

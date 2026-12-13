using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Yalnızca System32 içindeki resmi Windows yerleşik araçlarını ArgumentList ve UseShellExecute=false
/// güvenliğiyle çalıştırarak DISM/SFC onarımı, ağ yığını sıfırlama ve resmi araç kısayolları sunar.
/// </summary>
public sealed class MaintenanceService : IMaintenanceService
{
    private const int DownloadConnectTimeoutSeconds = 30;
    private const int DownloadTimeoutSeconds = 1800;
    private const int CurlTimeoutExitCode = 28;

    private readonly IProcessRunner _processRunner;

    public MaintenanceService(IProcessRunner processRunner)
    {
        _processRunner = processRunner;
    }

    public async Task<QueueJobOutcome> RunDismRestoreHealthAsync(
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new QueueJobOutcome(false, L.T("DISM onarımı başlatılmadan iptal edildi.", "DISM repair cancelled before starting."));
        }

        onOutputLine?.Invoke("    dism.exe /Online /Cleanup-Image /RestoreHealth");
        onProgressLine?.Invoke(L.T("DISM sistem imajı onarılıyor...", "Repairing Windows image with DISM..."));

        // Aktif sistem imajı onarımı asla zorla kesilmez (CancellationToken.None)
        var result = await _processRunner.RunAsync(
            SystemTools.Dism,
            ["/Online", "/Cleanup-Image", "/RestoreHealth"],
            onOutputLine: line => RouteMaintenanceLine(line, onOutputLine, onProgressLine),
            onErrorLine: line =>
            {
                string trimmed = line.Trim();
                if (!string.IsNullOrEmpty(trimmed))
                {
                    onOutputLine?.Invoke($"    [STDERR] {trimmed}");
                }
            },
            outputEncoding: SystemTools.OemEncoding,
            cancellationToken: CancellationToken.None).ConfigureAwait(false);

        if (result.IsSuccess)
        {
            return new QueueJobOutcome(true, L.T("DISM sistem imajı onarımı başarıyla tamamlandı.", "DISM system image repair completed successfully."));
        }

        return new QueueJobOutcome(false, L.T($"DISM onarımı hata koduyla bitti (Kod: {result.ExitCode}).", $"DISM repair failed (Code: {result.ExitCode})."));
    }

    public async Task<QueueJobOutcome> RunSfcScanNowAsync(
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new QueueJobOutcome(false, L.T("SFC taraması başlatılmadan iptal edildi.", "SFC scan cancelled before starting."));
        }

        onOutputLine?.Invoke("    sfc.exe /scannow");
        onProgressLine?.Invoke(L.T("SFC sistem dosyaları doğrulanıyor...", "Verifying Windows system files with SFC..."));

        // sfc.exe yönlendirilmiş çıktıda UTF-16LE (Unicode) kullanır; ProcessRunner bunu temiz çözer
        var result = await _processRunner.RunAsync(
            SystemTools.Sfc,
            ["/scannow"],
            onOutputLine: line => RouteMaintenanceLine(line, onOutputLine, onProgressLine),
            onErrorLine: line =>
            {
                string trimmed = line.Trim();
                if (!string.IsNullOrEmpty(trimmed))
                {
                    onOutputLine?.Invoke($"    [STDERR] {trimmed}");
                }
            },
            outputEncoding: Encoding.Unicode,
            cancellationToken: CancellationToken.None).ConfigureAwait(false);

        if (result.IsSuccess)
        {
            return new QueueJobOutcome(true, L.T("SFC /scannow doğrulaması başarıyla tamamlandı.", "SFC /scannow verification completed successfully."));
        }

        return new QueueJobOutcome(false, L.T($"SFC /scannow hata koduyla bitti (Kod: {result.ExitCode}).", $"SFC /scannow failed (Code: {result.ExitCode})."));
    }

    public async Task<QueueJobOutcome> ResetNetworkStackAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new QueueJobOutcome(false, L.T("Ağ sıfırlama başlatılmadan iptal edildi.", "Network reset cancelled before starting."));
        }

        onOutputLine?.Invoke("    netsh.exe winsock reset");
        var winsock = await _processRunner.RunAsync(
            SystemTools.Netsh,
            ["winsock", "reset"],
            onOutputLine: line => LogIfNotEmpty(line, onOutputLine),
            onErrorLine: line => LogIfNotEmpty(line, onOutputLine),
            outputEncoding: SystemTools.OemEncoding,
            cancellationToken: CancellationToken.None).ConfigureAwait(false);

        if (!winsock.IsSuccess)
        {
            return new QueueJobOutcome(false, L.T($"Winsock sıfırlanamadı (Kod: {winsock.ExitCode}).", $"Winsock reset failed (Code: {winsock.ExitCode})."));
        }

        onOutputLine?.Invoke("    netsh.exe int ip reset");
        var ipReset = await _processRunner.RunAsync(
            SystemTools.Netsh,
            ["int", "ip", "reset"],
            onOutputLine: line => LogIfNotEmpty(line, onOutputLine),
            onErrorLine: line => LogIfNotEmpty(line, onOutputLine),
            outputEncoding: SystemTools.OemEncoding,
            cancellationToken: CancellationToken.None).ConfigureAwait(false);

        onOutputLine?.Invoke("    ipconfig.exe /flushdns");
        var cacheFlush = await _processRunner.RunAsync(
            SystemTools.IpConfig,
            ["/flushdns"],
            onOutputLine: line => LogIfNotEmpty(line, onOutputLine),
            outputEncoding: SystemTools.OemEncoding,
            cancellationToken: CancellationToken.None).ConfigureAwait(false);

        if (!ipReset.IsSuccess || !cacheFlush.IsSuccess)
        {
            var failures = new List<string>(2);
            if (!ipReset.IsSuccess)
            {
                failures.Add(L.T($"TCP/IP sıfırlanamadı (kod {ipReset.ExitCode}).", $"Could not reset TCP/IP (code {ipReset.ExitCode})."));
            }

            if (!cacheFlush.IsSuccess)
            {
                failures.Add(L.T($"DNS önbelleği temizlenemedi (kod {cacheFlush.ExitCode}).", $"Could not flush the DNS cache (code {cacheFlush.ExitCode})."));
            }

            string partial = L.T("Ağ kısmen sıfırlandı.", "Network reset partially completed.");
            return new QueueJobOutcome(false, $"{partial} {string.Join(" ", failures)}", RebootRequired: true);
        }

        return new QueueJobOutcome(true, L.T("Ağ yığını (Winsock + TCP/IP + DNS) sıfırlandı. Yeniden başlatma önerilir.", "Network stack (Winsock + TCP/IP + DNS) reset. Restart recommended."), RebootRequired: true);
    }

    public bool LaunchOfficialTool(OfficialWindowsTool tool, out string description)
    {
        (string exePath, string[] args, string desc) = tool switch
        {
            OfficialWindowsTool.DiskCleanup => (SystemTools.CleanMgr, Array.Empty<string>(), L.T("Disk Temizleme (cleanmgr.exe)", "Disk Cleanup (cleanmgr.exe)")),
            OfficialWindowsTool.SystemRestore => (SystemTools.Rstrui, Array.Empty<string>(), L.T("Sistem Geri Yükleme (rstrui.exe)", "System Restore (rstrui.exe)")),
            OfficialWindowsTool.ProgramsAndFeatures => (SystemTools.Control, new[] { "appwiz.cpl" }, L.T("Programlar ve Özellikler (appwiz.cpl)", "Programs and Features (appwiz.cpl)")),
            OfficialWindowsTool.NetworkConnections => (SystemTools.Control, new[] { "ncpa.cpl" }, L.T("Ağ Bağlantıları (ncpa.cpl)", "Network Connections (ncpa.cpl)")),
            OfficialWindowsTool.WindowsFirewall => (SystemTools.Control, new[] { "firewall.cpl" }, L.T("Windows Defender Güvenlik Duvarı (firewall.cpl)", "Windows Defender Firewall (firewall.cpl)")),
            OfficialWindowsTool.ComputerManagement => (SystemTools.Mmc, new[] { Path.Combine(Environment.SystemDirectory, "compmgmt.msc") }, L.T("Bilgisayar Yönetimi (compmgmt.msc)", "Computer Management (compmgmt.msc)")),
            OfficialWindowsTool.SystemProperties => (SystemTools.Control, new[] { "sysdm.cpl" }, L.T("Sistem Özellikleri (sysdm.cpl)", "System Properties (sysdm.cpl)")),
            OfficialWindowsTool.Services => (SystemTools.Mmc, new[] { Path.Combine(Environment.SystemDirectory, "services.msc") }, L.T("Windows Hizmetleri (services.msc)", "Windows Services (services.msc)")),
            _ => (string.Empty, Array.Empty<string>(), L.T("Bilinmeyen araç", "Unknown tool"))
        };
        description = desc;

        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            description = L.T($"{desc} açılamadı (sistem aracı bulunamadı: {exePath}).", $"Could not open {desc} (system tool not found: {exePath}).");
            return false;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Environment.SystemDirectory,
                UseShellExecute = false
            };
            foreach (string arg in args)
            {
                startInfo.ArgumentList.Add(arg);
            }

            using var _ = Process.Start(startInfo);
            return true;
        }
        catch (Exception ex)
        {
            description = L.T($"{desc} açılamadı: {ex.Message}", $"Could not open {desc}: {ex.Message}");
            return false;
        }
    }

    public async Task<DirectDownloadResult> DownloadDirectReleaseAsync(
        WingetAppItem app,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new DirectDownloadResult(false, L.T("İndirme başlatılmadan iptal edildi.", "Download cancelled before starting."));
        }

        if (string.IsNullOrWhiteSpace(app.DirectDownloadUrl)
            || !Uri.TryCreate(app.DirectDownloadUrl.Trim(), UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
        {
            onOutputLine?.Invoke(L.T("    [GÜVENLİK ENGELİ] Yalnızca resmi https://github.com/ sürüm adreslerine izin verilir.", "    [SECURITY BLOCK] Only official https://github.com/ release URLs are permitted."));
            return new DirectDownloadResult(false, L.T("Geçersiz veya izin verilmeyen indirme adresi.", "Invalid or disallowed download URL."));
        }

        if (!File.Exists(SystemTools.Curl))
        {
            return new DirectDownloadResult(false, L.T("Windows yerleşik curl.exe bulunamadı.", "Windows built-in curl.exe not found."));
        }

        string rawName = !string.IsNullOrWhiteSpace(app.DirectDownloadFileName)
            ? app.DirectDownloadFileName
            : Path.GetFileName(uri.LocalPath);

        string fileName = rawName.Trim();
        if (!IsValidDownloadFileName(fileName))
        {
            return new DirectDownloadResult(false, L.T("Geçersiz hedef dosya adı.", "Invalid target file name."));
        }

        return await DownloadToDirectoryAsync(
            app.Name, uri, fileName, FileOperationPaths.ResolveDownloadsDirectory(requireExistingKnownFolder: false),
            onOutputLine, onProgressLine, cancellationToken).ConfigureAwait(false);
    }

    private async Task<DirectDownloadResult> DownloadToDirectoryAsync(
        string appName,
        Uri uri,
        string fileName,
        string downloadsDir,
        Action<string>? onOutputLine,
        Action<string>? onProgressLine,
        CancellationToken cancellationToken)
    {
        string targetPath = Path.Combine(downloadsDir, fileName);
        string partialPath = Path.Combine(downloadsDir, $"{Guid.NewGuid():N}.part");
        bool ownsPartial = false;
        using var transferDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            if (!Directory.Exists(downloadsDir))
            {
                var directory = new DirectoryInfo(downloadsDir);
                var existingParent = directory.Parent;
                while (existingParent is not null && !existingParent.Exists)
                {
                    existingParent = existingParent.Parent;
                }

                FileOperationPaths.EnsureRegularDirectory(existingParent?.FullName ?? downloadsDir, allowVolumeRoot: true);
                directory.Create();
            }

            FileOperationPaths.EnsureRegularDirectory(downloadsDir);
            if (Path.Exists(targetPath))
            {
                return new DirectDownloadResult(false, L.T($"İndirilenler'de {fileName} zaten var.", $"{fileName} already exists in Downloads."));
            }

            cancellationToken.ThrowIfCancellationRequested();
            using (File.Open(partialPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                ownsPartial = true;
            }

            string connectTimeout = DownloadConnectTimeoutSeconds.ToString(CultureInfo.InvariantCulture);
            string transferTimeout = DownloadTimeoutSeconds.ToString(CultureInfo.InvariantCulture);
            onOutputLine?.Invoke($"    curl.exe --disable --globoff --proto =https --proto-redir =https --fail --location --connect-timeout {connectTimeout} --max-time {transferTimeout} --silent --show-error --output \"{fileName}\" \"{uri.AbsoluteUri}\"");
            onProgressLine?.Invoke(L.T($"{appName} indiriliyor...", $"Downloading {appName}..."));
            cancellationToken.ThrowIfCancellationRequested();
            // curl sonucunu raporlayabilsin, süreç takılırsa uygulama da beklemeyi sonlandırsın.
            transferDeadline.CancelAfter(TimeSpan.FromSeconds(DownloadTimeoutSeconds + 5));

            var result = await _processRunner.RunAsync(
                SystemTools.Curl,
                ["--disable", "--globoff", "--proto", "=https", "--proto-redir", "=https", "--fail", "--location",
                    "--connect-timeout", connectTimeout, "--max-time", transferTimeout,
                    "--silent", "--show-error", "--output", partialPath, uri.AbsoluteUri],
                onOutputLine: line => LogIfNotEmpty(line, onOutputLine),
                onErrorLine: line =>
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        onOutputLine?.Invoke($"    [STDERR] {line.Trim()}");
                    }
                },
                outputEncoding: Encoding.UTF8,
                cancellationToken: transferDeadline.Token).ConfigureAwait(false);

            if (cancellationToken.IsCancellationRequested)
            {
                return new DirectDownloadResult(false, L.T("İndirme iptal edildi.", "Download cancelled."));
            }

            if (result.ExitCode == CurlTimeoutExitCode || transferDeadline.IsCancellationRequested)
            {
                return new DirectDownloadResult(false, L.T("İndirme zaman aşımına uğradı.", "The download timed out."));
            }

            transferDeadline.CancelAfter(Timeout.InfiniteTimeSpan);
            if (result.IsCancelled)
            {
                return new DirectDownloadResult(false, L.T("İndirme iptal edildi.", "Download cancelled."));
            }

            if (!result.IsSuccess)
            {
                return new DirectDownloadResult(false, L.T($"curl indirme hatası (kod {result.ExitCode}).", $"curl download failed (code {result.ExitCode})."));
            }

            FileOperationPaths.EnsureRegularDirectory(downloadsDir);
            if ((File.GetAttributes(partialPath) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            {
                return new DirectDownloadResult(false, L.T("Geçici indirme dosyası geçersiz.", "Invalid temporary download file."));
            }

            string sha256;
            long size;
            await using (var file = File.OpenRead(partialPath))
            {
                size = file.Length;
                if (size == 0)
                {
                    return new DirectDownloadResult(false, L.T("İndirilen dosya boş.", "Downloaded file is empty."));
                }

                byte[] hash = await SHA256.HashDataAsync(file, cancellationToken).ConfigureAwait(false);
                sha256 = Convert.ToHexStringLower(hash);
            }

            cancellationToken.ThrowIfCancellationRequested();
            FileOperationPaths.EnsureRegularDirectory(downloadsDir);
            File.Move(partialPath, targetPath, overwrite: false);
            ownsPartial = false;
            double sizeMb = size / (1024.0 * 1024.0);
            onOutputLine?.Invoke(L.T($"    İndirildi: {targetPath} ({sizeMb:F2} MB)", $"    Downloaded: {targetPath} ({sizeMb:F2} MB)"));
            onOutputLine?.Invoke($"    SHA-256 : {sha256}");
            return new DirectDownloadResult(true, L.T("İndirildi (İndirilenler)", "Downloaded (Downloads)"), targetPath, sha256);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new DirectDownloadResult(false, L.T("İndirme iptal edildi.", "Download cancelled."));
        }
        catch (OperationCanceledException) when (transferDeadline.IsCancellationRequested)
        {
            return new DirectDownloadResult(false, L.T("İndirme zaman aşımına uğradı.", "The download timed out."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new DirectDownloadResult(false, L.T($"İndirme dosyası kaydedilemedi: {ex.Message}", $"Could not save the download: {ex.Message}"));
        }
        finally
        {
            if (ownsPartial)
            {
                TryDeletePartialFile(downloadsDir, partialPath, onOutputLine);
            }
        }
    }

    public bool OpenFileInExplorer(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath) || !File.Exists(SystemTools.Explorer))
        {
            return false;
        }

        try
        {
            string fullPath = Path.GetFullPath(filePath);
            var startInfo = new ProcessStartInfo
            {
                FileName = SystemTools.Explorer,
                UseShellExecute = false
            };
            startInfo.ArgumentList.Add("/select,");
            startInfo.ArgumentList.Add(fullPath);
            using var _ = Process.Start(startInfo);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<(bool Succeeded, string Summary)> LaunchInteractiveInstallerAsync(
        string filePath, string expectedSha256, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !Path.IsPathFullyQualified(filePath)
            || expectedSha256 is not { Length: 64 } || !expectedSha256.All(Uri.IsHexDigit))
        {
            return (false, L.T("Kurulum dosyasının yolu veya SHA-256 özeti geçersiz.", "The installer path or SHA-256 digest is invalid."));
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            string fullPath = Path.GetFullPath(filePath);
            string directory = Path.GetDirectoryName(fullPath) ?? throw new IOException(L.T("Kurulum klasörü geçersiz.", "Invalid installer directory."));
            FileOperationPaths.EnsureRegularDirectory(directory);
            if ((File.GetAttributes(fullPath) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            {
                return (false, L.T("Kurulum dosyası normal bir dosya değil.", "The installer is not a regular file."));
            }

            // Doğrulama ile Windows'a teslim arasında dosyanın yazılmasını ve silinmesini engelle.
            await using var installer = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
            if (!await HasExpectedSha256Async(installer, expectedSha256, cancellationToken).ConfigureAwait(false))
            {
                return (false, L.T("İndirilen dosya değişmiş. Kurulum açılmadı.", "The downloaded file has changed. Setup was not opened."));
            }

            cancellationToken.ThrowIfCancellationRequested();
            FileOperationPaths.EnsureRegularDirectory(directory);
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = fullPath,
                WorkingDirectory = directory,
                UseShellExecute = true
            });
            return (true, L.T("Kurulum sihirbazı açıldı.", "Setup wizard opened."));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return (false, L.T("Kurulum dosyası doğrulaması iptal edildi.", "Installer verification was cancelled."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            return (false, L.T($"Kurulum dosyası açılamadı: {ex.Message}", $"Could not open the installer: {ex.Message}"));
        }
    }

    private static async Task<bool> HasExpectedSha256Async(Stream file, string expectedSha256, CancellationToken cancellationToken)
    {
        byte[] actualHash = await SHA256.HashDataAsync(file, cancellationToken).ConfigureAwait(false);
        return string.Equals(Convert.ToHexString(actualHash), expectedSha256, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsValidDownloadFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.EndsWith('.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return false;
        }

        string stem = name.Split('.', 2)[0].TrimEnd().ToUpperInvariant();
        return stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$")
            && !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal))
                && "0123456789¹²³".Contains(stem[3]));
    }

    private static void TryDeletePartialFile(string directory, string path, Action<string>? onOutputLine)
    {
        try
        {
            FileOperationPaths.EnsureRegularDirectory(directory);
            FileOperationPaths.DeleteFile(path);
        }
        catch (FileNotFoundException)
        {
            // Geçici dosya zaten kaldırılmış.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            onOutputLine?.Invoke(L.T($"    [Uyarı] Geçici dosya temizlenemedi: {ex.Message}", $"    [Warning] Could not remove the partial file: {ex.Message}"));
        }
    }

    private static void RouteMaintenanceLine(string rawLine, Action<string>? onOutputLine, Action<string>? onProgressLine)
    {
        string trimmed = rawLine.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return;
        }

        if (trimmed.Contains('%', StringComparison.Ordinal) && (trimmed.Contains('[', StringComparison.Ordinal) || trimmed.Length < 48))
        {
            onProgressLine?.Invoke(trimmed);
            return;
        }

        onOutputLine?.Invoke($"    {trimmed}");
    }

    private static void LogIfNotEmpty(string rawLine, Action<string>? onOutputLine)
    {
        string trimmed = rawLine.Trim();
        if (!string.IsNullOrEmpty(trimmed))
        {
            onOutputLine?.Invoke($"    {trimmed}");
        }
    }
}

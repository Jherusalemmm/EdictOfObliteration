using System.Diagnostics;
using System.Runtime.InteropServices;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Sıfır Kayıt Defteri müdahalesi ve ReparsePoint korumasıyla güvenli disk alanı tarama ve temizleme motoru.
/// </summary>
public sealed class DiskCleanupService : IDiskCleanupService
{
    private const uint SherbNoConfirmation = 0x00000001;
    private const uint SherbNoProgressUi = 0x00000002;
    private const uint SherbNoSound = 0x00000004;

    private readonly IProcessRunner _processRunner;

    public DiskCleanupService(IProcessRunner processRunner)
    {
        _processRunner = processRunner;
    }

    // 64-bit Windows SHQUERYRBINFO varsayılan 8 bayt hizalama (24 bayt) kullanır; Pack=4 x64'te 0x80070057 hatası verir
    [StructLayout(LayoutKind.Sequential)]
    private struct ShQueryRbInfo
    {
        public int CbSize;
        public long Size;
        public long NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string? pszRootPath, ref ShQueryRbInfo pSHQueryRBInfo);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBinW(IntPtr hwnd, string? pszRootPath, uint dwFlags);

    public Task<IReadOnlyList<CleanupCategoryScanItem>> ScanCategoriesAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<CleanupCategoryScanItem>>(() =>
        {
            var results = new List<CleanupCategoryScanItem>(6);

            foreach (var def in GetCategoryDefinitions())
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (def.Id == CleanupCategoryId.RecycleBin)
                {
                    var (rbSize, rbItems, ok) = QueryRecycleBin();
                    results.Add(new CleanupCategoryScanItem(
                        def.Id,
                        def.Name,
                        def.Description,
                        rbSize,
                        rbItems,
                        IsAvailable: ok));
                    continue;
                }

                long totalBytes = 0;
                long totalFiles = 0;
                bool anyExists = false;

                foreach (string dir in def.Paths)
                {
                    try
                    {
                        FileOperationPaths.EnsureRegularDirectory(dir);
                        var (bytes, count) = MeasureDirectorySafe(dir, cancellationToken);
                        anyExists = true;
                        totalBytes += bytes;
                        totalFiles += count;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        System.Diagnostics.Debug.WriteLine(ex.Message);
                    }
                }

                results.Add(new CleanupCategoryScanItem(
                    def.Id,
                    def.Name,
                    def.Description,
                    totalBytes,
                    totalFiles,
                    IsAvailable: anyExists));
            }

            return results;
        }, cancellationToken);
    }

    public Task<QueueJobOutcome> CleanCategoriesAsync(
        IReadOnlyList<CleanupCategoryId> selectedIds,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(new QueueJobOutcome(false, L.T("Alan temizliği başlatılmadan iptal edildi.", "Disk cleanup cancelled before starting.")));
        }

        if (selectedIds.Count == 0)
        {
            return Task.FromResult(new QueueJobOutcome(false, L.T("Temizlenecek kategori seçilmedi.", "No cleanup category selected.")));
        }

        return Task.Run(() =>
        {
            var selectedSet = new HashSet<CleanupCategoryId>(selectedIds);
            long grandFreedBytes = 0;
            long grandDeletedFiles = 0;
            long grandSkippedFiles = 0;
            bool cancelled = false;

            foreach (var def in GetCategoryDefinitions())
            {
                if (!selectedSet.Contains(def.Id))
                {
                    continue;
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }

                onProgressLine?.Invoke(L.T($"{def.Name} temizleniyor...", $"Cleaning {def.Name}..."));

                if (def.Id == CleanupCategoryId.RecycleBin)
                {
                    var (beforeSize, beforeItems, ok) = QueryRecycleBin();
                    if (!ok)
                    {
                        grandSkippedFiles++;
                        onOutputLine?.Invoke(L.T($"    [Uyarı] {def.Name} okunamadı.", $"    [Warning] Could not read {def.Name}."));
                        continue;
                    }

                    if (beforeSize == 0 && beforeItems == 0)
                    {
                        onOutputLine?.Invoke(L.T($"    [Temizlik] {def.Name}: Zaten boş.", $"    [Cleanup] {def.Name}: Already empty."));
                        continue;
                    }

                    int hr = SHEmptyRecycleBinW(IntPtr.Zero, null, SherbNoConfirmation | SherbNoProgressUi | SherbNoSound);
                    if (hr == 0)
                    {
                        grandFreedBytes += beforeSize;
                        grandDeletedFiles += beforeItems;
                        onOutputLine?.Invoke(L.T(
                            $"    [Temizlik] {def.Name}: {FormatSize(beforeSize)} ({beforeItems} öğe) boşaltıldı.",
                            $"    [Cleanup] {def.Name}: Freed {FormatSize(beforeSize)} ({beforeItems} items)."));
                    }
                    else
                    {
                        grandSkippedFiles++;
                        onOutputLine?.Invoke(L.T(
                            $"    [Uyarı] {def.Name} boşaltılamadı (HRESULT: 0x{hr:X8}).",
                            $"    [Warning] Could not empty {def.Name} (HRESULT: 0x{hr:X8})."));
                    }

                    continue;
                }

                long catFreed = 0;
                long catDeleted = 0;
                long catSkipped = 0;

                foreach (string dir in def.Paths)
                {
                    var (freed, deleted, skipped, stopped) = CleanDirectorySafe(dir, cancellationToken, onOutputLine);
                    catFreed += freed;
                    catDeleted += deleted;
                    catSkipped += skipped;
                    if (stopped)
                    {
                        cancelled = true;
                        break;
                    }
                }

                grandFreedBytes += catFreed;
                grandDeletedFiles += catDeleted;
                grandSkippedFiles += catSkipped;

                string skippedNote = catSkipped > 0
                    ? L.T($", {catSkipped} öğe atlandı", $", {catSkipped} item(s) skipped")
                    : string.Empty;
                onOutputLine?.Invoke(L.T(
                    $"    [Temizlik] {def.Name}: {FormatSize(catFreed)} açıldı ({catDeleted} dosya silindi{skippedNote}).",
                    $"    [Cleanup] {def.Name}: Freed {FormatSize(catFreed)} ({catDeleted} file(s) removed{skippedNote})."));
                if (cancelled)
                {
                    break;
                }
            }

            string summary = grandSkippedFiles > 0
                ? L.T(
                    $"{FormatSize(grandFreedBytes)} alan açıldı ({grandDeletedFiles} öğe silindi, {grandSkippedFiles} öğe atlandı).",
                    $"Freed {FormatSize(grandFreedBytes)} ({grandDeletedFiles} item(s) removed, {grandSkippedFiles} item(s) skipped).")
                : L.T(
                    $"{FormatSize(grandFreedBytes)} alan açıldı ({grandDeletedFiles} öğe temizlendi).",
                    $"Freed {FormatSize(grandFreedBytes)} ({grandDeletedFiles} item(s) cleaned).");

            if (cancelled)
            {
                summary = L.T($"Temizlik iptal edildi. {summary}", $"Cleanup cancelled. {summary}");
            }

            return new QueueJobOutcome(!cancelled && (grandSkippedFiles == 0 || grandDeletedFiles > 0), summary);
        }, CancellationToken.None);
    }

    public async Task<QueueJobOutcome> RunWinSxSCleanupAsync(
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new QueueJobOutcome(false, L.T("WinSxS temizliği başlatılmadan iptal edildi.", "WinSxS cleanup cancelled before starting."));
        }

        // /ResetBase bilinçli olarak KULLANILMAZ; son Windows güncellemelerini geri alma güvenliği korunur.
        onOutputLine?.Invoke("    dism.exe /Online /Cleanup-Image /StartComponentCleanup");
        onProgressLine?.Invoke(L.T("WinSxS eski güncelleme yedekleri temizleniyor...", "Cleaning superseded WinSxS update backups..."));

        var result = await _processRunner.RunAsync(
            SystemTools.Dism,
            ["/Online", "/Cleanup-Image", "/StartComponentCleanup"],
            onOutputLine: line => RouteProgressOrLog(line, onOutputLine, onProgressLine),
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
            return new QueueJobOutcome(true, L.T("WinSxS bileşen deposu temizliği başarıyla tamamlandı.", "WinSxS component store cleanup completed successfully."));
        }

        return new QueueJobOutcome(false, L.T($"DISM WinSxS temizliği hata koduyla bitti (Kod: {result.ExitCode}).", $"DISM WinSxS cleanup failed (Code: {result.ExitCode})."));
    }

    public Task<HibernationStatus> GetHibernationStatusAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            string sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
            string hiberPath = Path.Combine(sysRoot, "hiberfil.sys");

            try
            {
                if (File.Exists(hiberPath))
                {
                    var info = new FileInfo(hiberPath);
                    return new HibernationStatus(IsEnabled: true, HiberFileSizeBytes: Math.Max(0, info.Length));
                }
            }
            catch
            {
                // Dosya gizli/sistem özniteliğiyle kilitliyse mevcut varsayılan durum kontrol edilir.
            }

            return new HibernationStatus(IsEnabled: false, HiberFileSizeBytes: 0);
        }, cancellationToken);
    }

    public async Task<QueueJobOutcome> SetHibernationEnabledAsync(
        bool enable,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new QueueJobOutcome(false, L.T("Hazırda bekletme işlemi başlatılmadan iptal edildi.", "Hibernation toggle cancelled before starting."));
        }

        string modeArg = enable ? "on" : "off";
        onOutputLine?.Invoke($"    powercfg.exe /h {modeArg}");

        var result = await _processRunner.RunAsync(
            SystemTools.PowerCfg,
            ["/h", modeArg],
            onOutputLine: line =>
            {
                string trimmed = line.Trim();
                if (!string.IsNullOrEmpty(trimmed))
                {
                    onOutputLine?.Invoke($"    {trimmed}");
                }
            },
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
            return new QueueJobOutcome(
                true,
                enable
                    ? L.T("Hazırda bekletme (hiberfil.sys) yeniden etkinleştirildi.", "Hibernation (hiberfil.sys) re-enabled.")
                    : L.T("Hazırda bekletme kapatıldı ve hiberfil.sys alanı boşaltıldı.", "Hibernation disabled and hiberfil.sys freed."));
        }

        return new QueueJobOutcome(false, L.T($"powercfg /h {modeArg} başarısız oldu (Kod: {result.ExitCode}).", $"powercfg /h {modeArg} failed (Code: {result.ExitCode})."));
    }

    public static string FormatSize(long bytes)
    {
        if (bytes >= 1024L * 1024L * 1024L)
        {
            return $"{bytes / (1024.0 * 1024.0 * 1024.0):0.00} GB";
        }

        if (bytes >= 1024L * 1024L)
        {
            return $"{bytes / (1024.0 * 1024.0):0.0} MB";
        }

        if (bytes >= 1024L)
        {
            return $"{bytes / 1024.0:0.0} KB";
        }

        return $"{Math.Max(0, bytes)} B";
    }

    private sealed record CategoryDef(CleanupCategoryId Id, string Name, string Description, string[] Paths);

    private static CategoryDef[] GetCategoryDefinitions()
    {
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

        return
        [
            new(
                CleanupCategoryId.UserTemp,
                L.T("Kullanıcı Geçici Dosyaları", "User Temporary Files"),
                L.T("Uygulamaların %TEMP% klasöründe bıraktığı geçici kurulum ve çalışma kalıntıları", "Temporary setup and runtime files left by apps in %TEMP%"),
                [Path.GetTempPath()]),
            new(
                CleanupCategoryId.WindowsTemp,
                L.T("Windows Geçici Dosyaları", "Windows Temporary Files"),
                L.T("Windows hizmetlerinin C:\\Windows\\Temp klasöründe bıraktığı geçici dosyalar", "Temporary files left by Windows services in C:\\Windows\\Temp"),
                [Path.Combine(winDir, "Temp")]),
            new(
                CleanupCategoryId.RecycleBin,
                L.T("Geri Dönüşüm Kutusu", "Recycle Bin"),
                L.T("Tüm sürücülerdeki Geri Dönüşüm Kutusu öğeleri (resmi Windows Shell API)", "Recycle Bin items across all drives (official Windows Shell API)"),
                []),
            new(
                CleanupCategoryId.ErrorReports,
                L.T("Windows Hata Raporları (WER)", "Windows Error Reports (WER)"),
                L.T("Eski uygulama çökme ve tanı rapor arşivleri", "Old application crash and diagnostic report archives"),
                [
                    Path.Combine(progData, "Microsoft", "Windows", "WER", "ReportQueue"),
                    Path.Combine(progData, "Microsoft", "Windows", "WER", "ReportArchive")
                ]),
            new(
                CleanupCategoryId.DeliveryOptimization,
                L.T("Teslim En İyileştirme Önbelleği", "Delivery Optimization Cache"),
                L.T("Windows Update / Store P2P teslimat önbelleğindeki eski parçalar", "Old Windows Update / Store P2P delivery cache chunks"),
                [
                    Path.Combine(winDir, "SoftwareDistribution", "DeliveryOptimization", "Cache"),
                    Path.Combine(winDir, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache")
                ]),
            new(
                CleanupCategoryId.WindowsUpdateCache,
                L.T("Windows Update İndirme Kalıntıları", "Windows Update Download Cache"),
                L.T("Tamamlanmış Windows Update paketlerinden kalan eski indirme dosyaları (kilitli olanlar atlanır)", "Old downloaded Windows Update package remnants (in-use files are skipped)"),
                [Path.Combine(winDir, "SoftwareDistribution", "Download")])
        ];
    }

    private static (long SizeBytes, long ItemCount, bool Available) QueryRecycleBin()
    {
        try
        {
            var info = new ShQueryRbInfo { CbSize = Marshal.SizeOf<ShQueryRbInfo>() };
            int hr = SHQueryRecycleBinW(null, ref info);
            if (hr == 0)
            {
                return (Math.Max(0, info.Size), Math.Max(0, info.NumItems), true);
            }
        }
        catch
        {
            // Shell32 çağrısı başarısızsa mevcut değil döner.
        }

        return (0, 0, false);
    }

    private static (long Bytes, long Files) MeasureDirectorySafe(string rootDir, CancellationToken ct)
    {
        long totalBytes = 0;
        long totalFiles = 0;
        var stack = new Stack<string>();
        stack.Push(rootDir);

        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            string current = stack.Pop();

            try
            {
                FileOperationPaths.EnsureRegularDirectory(current);
                foreach (var entry in new DirectoryInfo(current).EnumerateFileSystemInfos())
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            continue;
                        }

                        if (entry is FileInfo file)
                        {
                            totalBytes += file.Length;
                            totalFiles++;
                        }
                        else
                        {
                            stack.Push(entry.FullName);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        Debug.WriteLine(ex.Message);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine(ex.Message);
            }
        }

        return (totalBytes, totalFiles);
    }

    private static (long FreedBytes, long DeletedFiles, long Skipped, bool Cancelled) CleanDirectorySafe(
        string rootDir,
        CancellationToken cancellationToken,
        Action<string>? onOutputLine)
    {
        long freedBytes = 0;
        long deletedFiles = 0;
        long skipped = 0;
        if (!Path.IsPathFullyQualified(rootDir))
        {
            ReportSkipped(rootDir, L.T("Klasör yolu tam olmalıdır.", "The directory path must be fully qualified."));
            return (0, 0, skipped, false);
        }

        rootDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDir));
        var pending = new Stack<(DirectoryInfo Directory, bool RemoveIfEmpty)>();
        pending.Push((new DirectoryInfo(rootDir), false));

        while (pending.TryPop(out var next))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return (freedBytes, deletedFiles, skipped, true);
            }

            var directory = next.Directory;
            try
            {
                FileOperationPaths.EnsureRegularDirectory(directory.FullName);
                if (next.RemoveIfEmpty)
                {
                    if (!directory.EnumerateFileSystemInfos().Any())
                    {
                        directory.Delete(recursive: false);
                    }
                    continue;
                }

                if (!string.Equals(directory.FullName, rootDir, StringComparison.OrdinalIgnoreCase))
                {
                    pending.Push((directory, true));
                }

                foreach (var entry in directory.EnumerateFileSystemInfos())
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return (freedBytes, deletedFiles, skipped, true);
                    }

                    try
                    {
                        var attributes = File.GetAttributes(entry.FullName);
                        if ((attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            ReportSkipped(entry.FullName, L.T("Bağlantı atlandı.", "Link skipped."));
                        }
                        else if (entry is DirectoryInfo child)
                        {
                            pending.Push((child, false));
                        }
                        else if (entry is FileInfo file)
                        {
                            FileOperationPaths.EnsureRegularDirectory(directory.FullName);
                            long length = file.Length;
                            FileOperationPaths.DeleteFile(file.FullName);
                            freedBytes += length;
                            deletedFiles++;
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        ReportSkipped(entry.FullName, ex.Message);
                    }
                }
            }
            catch (DirectoryNotFoundException) when (string.Equals(directory.FullName, rootDir, StringComparison.OrdinalIgnoreCase))
            {
                // İsteğe bağlı temizlik klasörü henüz oluşmamış veya kaldırılmış olabilir.
            }
            catch (FileNotFoundException) when (string.Equals(directory.FullName, rootDir, StringComparison.OrdinalIgnoreCase))
            {
                // İsteğe bağlı temizlik klasörü henüz oluşmamış veya kaldırılmış olabilir.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ReportSkipped(directory.FullName, ex.Message);
            }
        }

        return (freedBytes, deletedFiles, skipped, false);

        void ReportSkipped(string path, string reason)
        {
            skipped++;
            onOutputLine?.Invoke(L.T($"    [Atlandı] {path}: {reason}", $"    [Skipped] {path}: {reason}"));
        }
    }

    private static void RouteProgressOrLog(string rawLine, Action<string>? onOutputLine, Action<string>? onProgressLine)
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
}

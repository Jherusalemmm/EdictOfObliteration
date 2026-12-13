using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// İndirilenler klasörünü ve isteğe bağlı alt klasörleri salt okunur tarar.
/// </summary>
public interface IDownloadsCleanerService
{
    /// <summary>Sonuçları boyuta, ardından değişiklik tarihine göre azalan sırada döndürür.</summary>
    Task<DownloadsScanResult> ScanDownloadsAsync(
        CancellationToken cancellationToken = default, bool includeSubfolders = false);

    Task<QueueJobOutcome> RecycleFilesAsync(
        IReadOnlyList<DownloadFileItem> files,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> DeleteFilesPermanentlyAsync(
        IReadOnlyList<DownloadFileItem> files,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default);

    bool OpenDownloadsFolder();

    bool RevealFileInExplorer(string fullPath);
}

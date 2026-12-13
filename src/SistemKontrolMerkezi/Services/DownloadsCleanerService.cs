using System.Diagnostics;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// İndirilenler klasörünü tarar. Kalıcı silme yalnızca ana klasörde yapılabilir.
/// </summary>
public sealed class DownloadsCleanerService : IDownloadsCleanerService
{
    public Task<DownloadsScanResult> ScanDownloadsAsync(
        CancellationToken cancellationToken = default, bool includeSubfolders = false) =>
        Task.Run(() => DownloadsScanner.Scan(
            FileOperationPaths.ResolveDownloadsDirectory(requireExistingKnownFolder: true),
            includeSubfolders, cancellationToken), cancellationToken);

    public Task<QueueJobOutcome> RecycleFilesAsync(IReadOnlyList<DownloadFileItem> files,
        Action<string>? onOutputLine = null, Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default) =>
        DownloadDeletionService.RunAsync(files, false, onOutputLine, onProgressLine, cancellationToken);

    public Task<QueueJobOutcome> DeleteFilesPermanentlyAsync(IReadOnlyList<DownloadFileItem> files,
        Action<string>? onOutputLine = null, Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default) =>
        DownloadDeletionService.RunAsync(files, true, onOutputLine, onProgressLine, cancellationToken);

    public bool OpenDownloadsFolder()
    {
        try
        {
            string dir = FileOperationPaths.ResolveDownloadsDirectory(requireExistingKnownFolder: true);
            if (!Directory.Exists(dir))
            {
                return false;
            }

            var psi = new ProcessStartInfo
            {
                FileName = SystemTools.Explorer,
                UseShellExecute = false
            };
            psi.ArgumentList.Add(dir);

            using var _ = Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool RevealFileInExplorer(string fullPath)
    {
        try
        {
            string downloadsDir = FileOperationPaths.ResolveDownloadsDirectory(requireExistingKnownFolder: true);
            string canonicalPath = Path.GetFullPath(fullPath);
            if (!Path.IsPathFullyQualified(fullPath)
                || !canonicalPath.StartsWith(Path.TrimEndingDirectorySeparator(downloadsDir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || !File.Exists(canonicalPath)
                || (File.GetAttributes(canonicalPath) & FileAttributes.ReparsePoint) != 0)
            {
                return false;
            }
            FileOperationPaths.EnsureRegularDirectory(Path.GetDirectoryName(canonicalPath)!);

            var psi = new ProcessStartInfo
            {
                FileName = SystemTools.Explorer,
                UseShellExecute = false
            };
            psi.ArgumentList.Add($"/select,{canonicalPath}");

            using var _ = Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string GetCategoryDisplayName(DownloadFileCategory category) => category switch
    {
        DownloadFileCategory.Installer => L.T("Kurulum", "Installer"),
        DownloadFileCategory.Image => L.T("Resim", "Image"),
        DownloadFileCategory.Video => L.T("Video", "Video"),
        DownloadFileCategory.Archive => L.T("Arşiv", "Archive"),
        DownloadFileCategory.Document => L.T("Belge", "Document"),
        DownloadFileCategory.Audio => L.T("Ses", "Audio"),
        DownloadFileCategory.DiskImage => L.T("Disk imajı", "Disk image"),
        DownloadFileCategory.Code => L.T("Kod ve betik", "Code and scripts"),
        DownloadFileCategory.Partial => L.T("Yarım indirme", "Partial download"),
        DownloadFileCategory.Other => L.T("Diğer", "Other"),
        _ => category.ToString()
    };

    internal static bool IsStrictlyInsideDownloadsRoot(string candidatePath, string downloadsRoot, out string canonicalPath)
    {
        canonicalPath = string.Empty;
        if (string.IsNullOrWhiteSpace(candidatePath) || !Path.IsPathFullyQualified(candidatePath)
            || candidatePath.Any(char.IsControl))
        {
            return false;
        }

        try
        {
            string full = Path.GetFullPath(candidatePath);
            string? parent = Path.GetDirectoryName(full);
            if (string.IsNullOrWhiteSpace(parent))
            {
                return false;
            }

            string cleanParent = Path.TrimEndingDirectorySeparator(parent);
            string cleanRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(downloadsRoot));
            if (!string.Equals(cleanParent, cleanRoot, StringComparison.OrdinalIgnoreCase)
                || Path.GetFileName(full).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return false;
            }

            canonicalPath = full;
            return true;
        }
        catch
        {
            return false;
        }
    }
}

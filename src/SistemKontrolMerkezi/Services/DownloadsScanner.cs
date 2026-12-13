using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

internal static class DownloadsScanner
{
    private const FileAttributes Excluded = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint;

    internal static DownloadsScanResult Scan(string root, bool includeSubfolders, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var files = new List<DownloadFileItem>();
        var pending = new Stack<DirectoryInfo>();
        var start = new DirectoryInfo(root);
        pending.Push(start);
        int skipped = 0;
        while (pending.TryPop(out var directory))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                // Beklerken bağlantıya dönüştürülen klasörlere girmeyin.
                FileOperationPaths.EnsureRegularDirectory(directory.FullName);
                if (directory != start && (File.GetAttributes(directory.FullName) & Excluded) != 0)
                    continue;

                foreach (var entry in directory.EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        if ((entry.Attributes & Excluded) != 0)
                            continue;
                        if (entry is DirectoryInfo child)
                        {
                            if (includeSubfolders)
                                pending.Push(child);
                            continue;
                        }

                        var file = (FileInfo)entry;
                        string extension = file.Extension.ToLowerInvariant();
                        files.Add(new DownloadFileItem(file.Name, file.FullName, extension,
                            Classify(extension), file.Length, file.LastWriteTime));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        skipped++;
                    }
                }
            }
            catch (IOException ex) when (directory == start && files.Count == 0 && pending.Count == 0
                && ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return new DownloadsScanResult(root, []);
            }
            catch (Exception ex) when (directory != start && (ex is IOException or UnauthorizedAccessException))
            {
                skipped++;
            }
        }

        token.ThrowIfCancellationRequested();
        files.Sort((a, b) =>
        {
            int size = b.SizeBytes.CompareTo(a.SizeBytes);
            return size != 0 ? size : b.LastModifiedLocal.CompareTo(a.LastModifiedLocal);
        });
        token.ThrowIfCancellationRequested();
        return new DownloadsScanResult(start.FullName, files, skipped);
    }

    private static DownloadFileCategory Classify(string extension) => extension switch
    {
        ".exe" or ".msi" or ".msix" or ".appx" or ".msp" or ".msixbundle" or ".appxbundle"
            or ".appinstaller" or ".apk" => DownloadFileCategory.Installer,
        ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".bmp" or ".heic" or ".heif" or ".ico"
            or ".svg" or ".tif" or ".tiff" or ".avif" or ".psd" or ".dng" => DownloadFileCategory.Image,
        ".mp4" or ".mkv" or ".avi" or ".mov" or ".webm" or ".wmv" or ".flv" or ".m4v" or ".mpeg"
            or ".mpg" or ".3gp" or ".m2ts" => DownloadFileCategory.Video,
        ".zip" or ".rar" or ".7z" or ".tar" or ".gz" or ".cab" or ".bz2" or ".xz" or ".tgz"
            or ".zst" or ".lzma" => DownloadFileCategory.Archive,
        ".pdf" or ".doc" or ".docx" or ".docm" or ".xls" or ".xlsx" or ".xlsm" or ".ppt" or ".pptx"
            or ".odt" or ".ods" or ".odp" or ".txt" or ".rtf" or ".csv" or ".md" or ".epub" => DownloadFileCategory.Document,
        ".mp3" or ".wav" or ".flac" or ".ogg" or ".m4a" or ".aac" or ".wma" or ".opus"
            or ".aiff" or ".mid" or ".alac" => DownloadFileCategory.Audio,
        ".iso" or ".img" or ".vhd" or ".vhdx" or ".vmdk" or ".vdi" or ".dmg" or ".wim"
            or ".esd" or ".nrg" => DownloadFileCategory.DiskImage,
        ".cs" or ".cpp" or ".c" or ".h" or ".hpp" or ".java" or ".py" or ".rb" or ".php" or ".js"
            or ".ts" or ".tsx" or ".jsx" or ".html" or ".htm" or ".css" or ".sql" or ".go" or ".rs"
            or ".sh" or ".ps1" or ".bat" or ".cmd" or ".vbs" or ".json" or ".xml" or ".yml" or ".yaml"
            => DownloadFileCategory.Code,
        ".crdownload" or ".part" or ".partial" or ".download" or ".opdownload" or ".filepart"
            or ".bc!" or ".!ut" => DownloadFileCategory.Partial,
        _ => DownloadFileCategory.Other
    };
}

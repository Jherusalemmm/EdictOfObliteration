using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

internal static class DownloadDeletionService
{
    internal static Task<QueueJobOutcome> RunAsync(IReadOnlyList<DownloadFileItem> files, bool permanent,
        Action<string>? log, Action<string>? progress, CancellationToken token)
    {
        var completion = new TaskCompletionSource<QueueJobOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try
            {
                string root = FileOperationPaths.ResolveDownloadsDirectory(requireExistingKnownFolder: true);
                completion.SetResult(ProcessFiles(root, files, permanent, WindowsRecycleBin.Send, log, progress, token));
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        }) { IsBackground = true, Name = "Downloads file operations" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return completion.Task;
    }

    internal static QueueJobOutcome ProcessFiles(string root, IReadOnlyList<DownloadFileItem> files,
        bool permanent, Action<string> recycle, Action<string>? log, Action<string>? progress, CancellationToken token)
    {
        int completed = 0;
        long bytes = 0;
        string action = permanent ? L.T("Kalıcı silme", "Permanent deletion") : L.T("Geri Dönüşüm Kutusu", "Recycle Bin");
        log?.Invoke($"[{action}] {files.Count}");
        for (int i = 0; i < files.Count && !token.IsCancellationRequested; i++)
        {
            var file = files[i];
            progress?.Invoke($"{i + 1}/{files.Count} — {file.FileName}");
            try
            {
                string path = file.FullPath;
                if (!Path.IsPathFullyQualified(path) || !string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase)
                    || !path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(Path.GetFileName(path), file.FileName, StringComparison.OrdinalIgnoreCase) || !DownloadTransferService.ValidName(file.FileName)
                    || (permanent && !DownloadsCleanerService.IsStrictlyInsideDownloadsRoot(path, root, out _)))
                    throw new IOException(L.T("Dosya kapsam dışında.", "File outside the selected scope."));

                FileOperationPaths.EnsureRegularDirectory(root);
                if (!FileOperationPaths.Unchanged(file) || (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                    throw new IOException(L.T("Dosya değişti, korumalı veya erişilemiyor.", "File changed, protected or unavailable."));

                // Başka bir yazıcı veya kilitli bir dosya varsa işlemi başlatma.
                using (var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    if (RandomAccess.GetLength(handle) != file.SizeBytes || File.GetLastWriteTime(handle) != file.LastModifiedLocal)
                        throw new IOException(L.T("Dosya taramadan sonra değişti.", "File changed since the scan."));
                }
                if (token.IsCancellationRequested)
                    break;
                if (permanent)
                    File.Delete(path);
                else
                    recycle(path);

                completed++;
                bytes += file.SizeBytes;
                log?.Invoke($"[{action}] {path} ({DiskCleanupService.FormatSize(file.SizeBytes)})");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                or System.Runtime.InteropServices.COMException or NotSupportedException or OperationCanceledException)
            {
                log?.Invoke(L.T($"[Atlandı] {file.FullPath} — {ex.Message}", $"[Skipped] {file.FullPath} — {ex.Message}"));
            }
        }

        int skipped = files.Count - completed;
        string size = DiskCleanupService.FormatSize(bytes);
        string summary = L.T($"{action} · {completed} dosya ({size}) · {skipped} atlandı",
            $"{action} · {completed} files ({size}) · {skipped} skipped");
        if (token.IsCancellationRequested)
            summary = L.T("İptal edildi. ", "Cancelled. ") + summary;
        log?.Invoke(summary);
        return new QueueJobOutcome(!token.IsCancellationRequested && skipped == 0, summary);
    }
}

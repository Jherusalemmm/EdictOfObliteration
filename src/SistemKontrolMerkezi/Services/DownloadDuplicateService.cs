using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

internal static class DownloadDuplicateService
{
    // Birden fazla dizin kaydı olan dosyalar ayrı kopyalar gibi sayılmamalı.
    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public FileAttributes Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation info);

    internal static Task<DuplicateResult> FindAsync(string root, IReadOnlyList<DownloadFileItem> files,
        IProgress<DuplicateProgress> progress, CancellationToken token) =>
        Task.Run(() => Find(root, files, progress, token), token);

    private static DuplicateResult Find(string root, IReadOnlyList<DownloadFileItem> files,
        IProgress<DuplicateProgress> progress, CancellationToken token)
    {
        FileOperationPaths.EnsureRegularDirectory(root);
        string prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        var candidates = files.DistinctBy(f => f.FullPath, StringComparer.Ordinal)
            .GroupBy(f => f.SizeBytes).Where(g => g.Count() > 1).OrderByDescending(g => g.Key).ToArray();
        int count = candidates.Sum(g => g.Count());
        long total = candidates.Sum(g => g.Key * g.Count());
        long processed = 0, potential = 0;
        int completed = 0, skipped = 0, groups = 0;
        var byPath = new Dictionary<string, DuplicateGroup>(StringComparer.Ordinal);
        var timer = Stopwatch.StartNew();
        var buffer = new byte[128 * 1024];

        void Report(long current, bool force = false)
        {
            if (!force && timer.ElapsedMilliseconds < 100)
                return;
            timer.Restart();
            int percent = completed == count ? 100 : (int)Math.Min(99, 100.0 * (processed + current) / Math.Max(1, total));
            progress.Report(new DuplicateProgress(completed, count, percent));
        }

        Report(0, true);
        foreach (var sizeGroup in candidates)
        {
            var matches = new Dictionary<string, List<DownloadFileItem>>();
            foreach (var file in sizeGroup)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    string path = Path.GetFullPath(file.FullPath);
                    if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !string.Equals(path, file.FullPath, StringComparison.OrdinalIgnoreCase) || !FileOperationPaths.Unchanged(file))
                    {
                        skipped++;
                        continue;
                    }

                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                        bufferSize: 1, FileOptions.SequentialScan);
                    if (!GetFileInformationByHandle(stream.SafeFileHandle, out var info) || info.Links != 1
                        || stream.Length != file.SizeBytes)
                    {
                        skipped++;
                        continue;
                    }

                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    int read;
                    while ((read = stream.Read(buffer)) > 0)
                    {
                        token.ThrowIfCancellationRequested();
                        hash.AppendData(buffer, 0, read);
                        Report(stream.Position);
                    }

                    if (stream.Position != file.SizeBytes || !FileOperationPaths.Unchanged(file))
                    {
                        skipped++;
                        continue;
                    }
                    string digest = Convert.ToHexString(hash.GetHashAndReset());
                    if (!matches.TryGetValue(digest, out var copies))
                        matches[digest] = copies = [];
                    copies.Add(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    skipped++;
                }
                finally
                {
                    completed++;
                    processed += file.SizeBytes;
                    Report(0);
                }
            }

            foreach (var copies in matches.Values)
            {
                if (copies.Count < 2)
                    continue;
                token.ThrowIfCancellationRequested();
                // İlk dosya okunurken geçerli olan kopya, tarama bitmeden değişmiş olabilir.
                skipped += copies.RemoveAll(f =>
                {
                    token.ThrowIfCancellationRequested();
                    return !FileOperationPaths.Unchanged(f);
                });
                if (copies.Count < 2)
                    continue;
                var retained = copies.OrderBy(f => f.LastModifiedLocal)
                    .ThenBy(f => f.FullPath, StringComparer.Ordinal).First();
                var group = new DuplicateGroup(++groups, retained.FullPath);
                foreach (var copy in copies)
                    byPath.Add(copy.FullPath, group);
                potential += sizeGroup.Key * (copies.Count - 1);
            }
        }
        token.ThrowIfCancellationRequested();
        Report(0, true);
        return new DuplicateResult(byPath, groups, potential, skipped);
    }
}
